using System;
using System.Collections.Generic;
using System.Linq;
using CommNet;
using UnityEngine;

namespace RealisticScience
{
	/// <summary>
	/// Link of unloaded vessels to the space center, worked out from the saved state once per game minute. The
	/// space center scene has no CommNet (no vessels, no network), and in flight a vessel's link changes while
	/// it is on rails, so a rate stored at unloading goes stale.
	///
	/// The network is rebuilt from orbits / landed positions, the antennas (<see cref="Antennas.Of(ProtoVessel)"/>),
	/// the stock range model and the line of sight past the bodies; the best path is the one whose slowest hop is
	/// fastest, with the same per-hop rate as <see cref="Antennas.Path"/>.
	/// shortcut: only the space center is a ground station (no other stations), the path is the widest one rather
	/// than CommNet's own, signal losses by plasma / atmosphere are ignored. In flight and the tracking station
	/// the real CommNet result is logged next to the estimate ("link check") so its accuracy can be judged.
	/// </summary>
	public static class LinkEstimate
	{
		class Node
		{
			public ProtoVessel pv;
			public Vector3d pos;
			public Antennas.Info info;
			public double LinkPower => info.relayPower > 0 ? info.relayPower : info.power;
		}

		const double Every = 60; // game seconds between rebuilds

		static double builtAt = double.NegativeInfinity;
		static float builtReal = -100f;
		static readonly Dictionary<Guid, double> rates = new Dictionary<Guid, double>();
		static readonly Dictionary<Guid, float> lastCheck = new Dictionary<Guid, float>();

		/// <returns>false when it could not be worked out (no CommNet data); the stored rate is the fallback then</returns>
		public static bool TryRate(ProtoVessel pv, double ut, out double rate)
		{
			// once per game minute, and not more than every 5 s of real time (a warp tick is minutes of game time)
			if ((ut - builtAt >= Every || ut < builtAt) && Time.realtimeSinceStartup - builtReal >= 5f)
			{
				builtAt = ut;
				builtReal = Time.realtimeSinceStartup;
				Rebuild(ut);
			}
			return rates.TryGetValue(pv.vesselID, out rate);
		}

		/// <summary>flight / tracking station: put the real CommNet rate next to the estimate in the log</summary>
		public static void Compare(ProtoVessel pv, double ut, double real)
		{
			// the throttle first: asking for the estimate may rebuild the whole network
			if (lastCheck.TryGetValue(pv.vesselID, out float t) && Time.realtimeSinceStartup - t < 120) return;
			if (!TryRate(pv, ut, out double estimate)) return;
			lastCheck[pv.vesselID] = Time.realtimeSinceStartup;
			Debug.Log($"[RealisticScience] link check {pv.vesselName}: CommNet {Fmt.Rate(real)}, estimate {Fmt.Rate(estimate)}");
		}

		static readonly Dictionary<Guid, int> zeroStreak = new Dictionary<Guid, int>();

		static void Rebuild(double ut)
		{
			var previous = new Dictionary<Guid, double>(rates);
			Calculate(ut);

			// the estimate flickers to zero now and then while the real link stays: a single zero is not believed
			foreach (KeyValuePair<Guid, double> kv in previous)
			{
				rates.TryGetValue(kv.Key, out double now);
				zeroStreak.TryGetValue(kv.Key, out int streak);
				if (now <= 0 && kv.Value > 0 && streak < 1)
				{
					rates[kv.Key] = kv.Value;
					zeroStreak[kv.Key] = streak + 1;
				}
				else zeroStreak[kv.Key] = 0;
			}
		}

		static void Calculate(double ut)
		{
			rates.Clear();
			try
			{
				double mult = Settings.TransmitRateMultiplier, exp = Settings.SignalExponent;
				List<ProtoVessel> all = HighLogic.CurrentGame.flightState.protoVessels
					.Where(pv => pv.vesselType != VesselType.Debris && pv.vesselType != VesselType.Flag
						&& pv.vesselType != VesselType.SpaceObject && pv.orbitSnapShot != null).ToList();

				if (!CommNetScenario.CommNetEnabled)
				{
					foreach (ProtoVessel pv in all)
					{
						Antennas.Info i = Antennas.Of(pv);
						if (i.any) rates[pv.vesselID] = i.rate * mult;
					}
					return;
				}

				CommNetHome ksc = UnityEngine.Object.FindObjectsOfType<CommNetHome>().FirstOrDefault(h => h.isKSC);
				IRangeModel range = CommNetScenario.RangeModel;
				CelestialBody homeBody = FlightGlobals.GetHomeBody();
				if (ksc == null || range == null || homeBody == null) return;

				// everything in the Planetarium frame: the base's offset from the center of its body is in world axes
				Vector3d kscPos = homeBody.getTruePositionAtUT(ut) + (ksc.nodeTransform.position - homeBody.position).xzy;
				double kscPower = ksc.antennaPower;
				if (kscPower <= 0) // not set up in this scene: the tracking station level decides the DSN range
					kscPower = GameVariables.Instance.GetDSNRange(ScenarioUpgradeableFacilities.GetFacilityLevel(SpaceCenterFacility.TrackingStation))
						* HighLogic.CurrentGame.Parameters.CustomParams<CommNetParams>().DSNModifier;

				var nodes = new List<Node>();
				foreach (ProtoVessel pv in all)
				{
					Antennas.Info info = Antennas.Of(pv);
					if (!info.any || info.power <= 0) continue;
					nodes.Add(new Node { pv = pv, pos = Position(pv, ut), info = info });
				}

				List<CelestialBody> bodies = FlightGlobals.Bodies;
				Vector3d[] centers = bodies.Select(b => b.getTruePositionAtUT(ut)).ToArray();

				bool Blocked(Vector3d a, Vector3d b)
				{
					Vector3d ab = b - a;
					double len2 = ab.sqrMagnitude;
					for (int i = 0; i < bodies.Count; i++)
					{
						double t = len2 > 0 ? Math.Max(0, Math.Min(1, Vector3d.Dot(centers[i] - a, ab) / len2)) : 0;
						double r = bodies[i].Radius * 0.999;
						if ((a + ab * t - centers[i]).sqrMagnitude < r * r) return true;
					}
					return false;
				}

				// widest path outwards from the base: best[n] = the slowest hop of the best way n can send home
				var best = new double[nodes.Count];
				var done = new bool[nodes.Count];
				var reached = new bool[nodes.Count];

				// what a listener at `from` (the base or a relay) hears of the vessels not settled yet
				void Relax(Vector3d from, double fromPower, double fromBest)
				{
					for (int v = 0; v < nodes.Count; v++)
					{
						if (done[v]) continue;
						double d = (nodes[v].pos - from).magnitude;
						double power = nodes[v].LinkPower;
						if (power <= 0 || !range.InRange(fromPower, power, d * d) || Blocked(from, nodes[v].pos)) continue;

						double strength = Math.Max(range.GetNormalizedRange(fromPower, power, d), 0);
						double hop = nodes[v].info.rate * mult * Math.Pow(strength, exp);
						double value = Math.Min(fromBest, hop);
						if (hop > 0 && (!reached[v] || value > best[v])) { best[v] = value; reached[v] = true; }
					}
				}

				Relax(kscPos, kscPower, double.PositiveInfinity);
				while (true)
				{
					int u = -1;
					for (int i = 0; i < nodes.Count; i++)
						if (reached[i] && !done[i] && (u < 0 || best[i] > best[u])) u = i;
					if (u < 0) break;

					done[u] = true;
					if (nodes[u].info.relayPower > 0) Relax(nodes[u].pos, nodes[u].info.relayPower, best[u]);
				}

				for (int i = 0; i < nodes.Count; i++)
					rates[nodes[i].pv.vesselID] = reached[i] ? best[i] : 0;
			}
			catch (Exception e)
			{
				rates.Clear();
				Debug.LogWarning("[RealisticScience] link estimate failed, stored rates are used: " + e.Message);
			}
		}

		static Vector3d Position(ProtoVessel pv, double ut)
		{
			bool onSurface = pv.situation == Vessel.Situations.LANDED || pv.situation == Vessel.Situations.SPLASHED
				|| pv.situation == Vessel.Situations.PRELAUNCH;
			if (onSurface)
			{
				CelestialBody b = FlightGlobals.Bodies[pv.orbitSnapShot.ReferenceBodyIndex];
				return b.getTruePositionAtUT(ut) + b.GetRelSurfacePosition(pv.latitude, pv.longitude, pv.altitude).xzy;
			}
			return pv.orbitSnapShot.Load().getTruePositionAtUT(ut);
		}
	}
}
