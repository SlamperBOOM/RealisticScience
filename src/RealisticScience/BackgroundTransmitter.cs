using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RealisticScience
{
	/// <summary>
	/// Sends flagged files from vessels that are not loaded (on rails). Works on the saved drive nodes of the
	/// proto vessels and uses the vessel's CommNet path (Flight and Tracking Station). The space center has no CommNet,
	/// so there the link is estimated (LinkEstimate).
	/// Only the "send" flag of a file decides whether it goes: no other mod's switch is consulted.
	/// While unloaded the EC of the transmission is drained by BRP (BRP.cfg), the data itself is moved here.
	/// shortcut: the EC check is the state at unload time, a vessel that runs dry while on rails keeps sending.
	/// shortcut: in the space center a vessel not seen in flight / tracking station this session sends nothing.
	/// </summary>
	[KSPAddon(KSPAddon.Startup.MainMenu, true)]
	public class BackgroundTransmitter : MonoBehaviour
	{
		const double CreditChunk = 0.02;

		double lastUT = -1;
		float lastPass;
		const float MinRealInterval = 0.5f; // at high warp one physics tick is minutes of game time: do not run every tick
		GameScenes lastScene = GameScenes.LOADING;

		// the unloaded vessels' state is reported at most every 20 s of real time per vessel (KSP.log, "[RealisticScience] background")
		static readonly Dictionary<Guid, float> lastReport = new Dictionary<Guid, float>();

		static void Report(ProtoVessel pv, string message)
		{
			if (lastReport.TryGetValue(pv.vesselID, out float t) && Time.realtimeSinceStartup - t < 20) return;
			lastReport[pv.vesselID] = Time.realtimeSinceStartup;
			Debug.Log($"[RealisticScience] background {pv.vesselName}: {message}");
		}

		static double Flagged(ProtoVessel pv)
		{
			double mb = 0;
			foreach (ProtoPartSnapshot p in pv.protoPartSnapshots)
				foreach (ProtoPartModuleSnapshot m in p.modules)
				{
					if (m.moduleName != nameof(RealisticDrive)) continue;
					foreach (ConfigNode n in m.moduleValues.GetNodes("FILE"))
					{
						bool send = false;
						double size = 0;
						n.TryGetValue("send", ref send);
						n.TryGetValue("size", ref size);
						if (send && size > 0) mb += size;
					}
				}
			return mb;
		}

		// KSP gives every addon its own GameObject, and "once" does not keep it across scenes
		void Awake() => DontDestroyOnLoad(gameObject);

		// The link rate is written into the drives' saved values (RealisticDrive.lastRate) whenever it is computed, in flight
		// and in the tracking station; the space center, which has no CommNet, reads it from there.
		static void StoreRate(ProtoVessel pv, double rate)
		{
			foreach (ProtoPartSnapshot p in pv.protoPartSnapshots)
				foreach (ProtoPartModuleSnapshot m in p.modules)
					if (m.moduleName == nameof(RealisticDrive)) m.moduleValues.SetValue("lastRate", rate, true);
		}

		static double StoredRate(ProtoVessel pv)
		{
			double best = 0;
			foreach (ProtoPartSnapshot p in pv.protoPartSnapshots)
				foreach (ProtoPartModuleSnapshot m in p.modules)
				{
					double r = 0;
					if (m.moduleName == nameof(RealisticDrive) && m.moduleValues.TryGetValue("lastRate", ref r) && r > best) best = r;
				}
			return best;
		}

		// debris, asteroids and flags carry no science equipment
		static bool Idle(ProtoVessel pv) =>
			pv.vesselType == VesselType.Debris || pv.vesselType == VesselType.SpaceObject || pv.vesselType == VesselType.Flag;

		void FixedUpdate()
		{
			if (HighLogic.CurrentGame == null || ResearchAndDevelopment.Instance == null) return;
			bool live = HighLogic.LoadedSceneIsFlight || HighLogic.LoadedScene == GameScenes.TRACKSTATION;
			if (!live && HighLogic.LoadedScene != GameScenes.SPACECENTER) { lastUT = -1; return; }
			if (lastScene != HighLogic.LoadedScene)
			{
				lastScene = HighLogic.LoadedScene;
				Debug.Log($"[RealisticScience] background transmitter running in {lastScene}");
			}

			double now = Planetarium.GetUniversalTime();
			if (lastUT < 0) { lastUT = now; return; }
			double dt = now - lastUT;
			if (dt < 1 || Time.realtimeSinceStartup - lastPass < MinRealInterval) return;
			lastUT = now;
			lastPass = Time.realtimeSinceStartup;

			if (live)
			{
				// the live vessels carry the current proto vessel; flightState.protoVessels can be older than that
				foreach (Vessel v in FlightGlobals.Vessels)
				{
					ProtoVessel pv = v.protoVessel;
					if (pv == null || v.loaded || Idle(pv)) continue;
					BackgroundWork.Run(pv, () => BrpLink.Rates(v), dt);
					double flagged = Flagged(pv);
					if (flagged <= 0) continue;
					if (v.connection == null) { Report(pv, $"{Fmt.Size(flagged)} flagged to send, the vessel has no CommNet connection object"); continue; }

					string why = string.Empty;
					Send(pv, dt, flagged, () =>
					{
						bool ok = Antennas.Path(v, out double rate, out double _, out bool any);
						StoreRate(pv, ok ? rate : 0);
						if (Settings.EstimateLink) LinkEstimate.Compare(pv, now, ok ? rate : 0);
						if (!ok) why = any ? "no link to the DSN (connected home: " + v.connection.IsConnectedHome + ")" : "no working antenna";
						return ok ? rate : 0;
					}, () => why);
				}
				return;
			}

			foreach (ProtoVessel pv in HighLogic.CurrentGame.flightState.protoVessels)
			{
				if (Idle(pv)) continue;
				BackgroundWork.Run(pv, () => null, dt);
				double flagged = Flagged(pv);
				if (flagged <= 0) continue;
				bool estimated = false;
				Send(pv, dt, flagged, () =>
				{
					// once a game minute from orbits and antennas; what was last seen in flight is the fallback
					estimated = Settings.EstimateLink && LinkEstimate.TryRate(pv, now, out double r);
					if (!estimated) return StoredRate(pv);
					LinkEstimate.TryRate(pv, now, out double rate);
					StoreRate(pv, rate);
					return rate;
				}, () => estimated ? "no estimated link to the DSN (out of range or behind a body)"
					: "no link rate saved: the vessel was not in contact when it was last seen (or never loaded since this version)");
			}
		}

		struct Entry
		{
			public ConfigNode node;
			public ConfigNode owner; // drive module values
		}

		static void Send(ProtoVessel pv, double dt, double flagged, Func<double> linkRate, Func<string> whyNot)
		{
			var queue = new List<Entry>();
			foreach (ProtoPartSnapshot p in pv.protoPartSnapshots)
				foreach (ProtoPartModuleSnapshot m in p.modules)
				{
					if (m.moduleName != nameof(RealisticDrive)) continue;
					foreach (ConfigNode n in m.moduleValues.GetNodes("FILE"))
					{
						bool send = false;
						double size = 0;
						n.TryGetValue("send", ref send);
						n.TryGetValue("size", ref size);
						if (send && size > 0) queue.Add(new Entry { node = n, owner = m.moduleValues });
					}
				}
			if (queue.Count == 0) return;

			double rate = linkRate();
			if (rate <= 0) { Report(pv, $"{Fmt.Size(flagged)} flagged to send, not sending: {whyNot()}"); return; }
			Report(pv, $"sending, {Fmt.Size(flagged)} queued at {Fmt.Rate(rate)}");
			double budget = rate * dt;

			double perMB(ConfigNode n)
			{
				double size = 0, sci = 0;
				n.TryGetValue("size", ref size);
				n.TryGetValue("science", ref sci);
				return size > 0 ? sci / size : 0;
			}
			queue.Sort((a, b) => perMB(b.node).CompareTo(perMB(a.node)));

			foreach (Entry e in queue)
			{
				if (budget <= 0) break;
				double size = 0, science = 0;
				e.node.TryGetValue("size", ref size);
				e.node.TryGetValue("science", ref science);

				double x = Math.Min(size, budget);
				budget -= x;
				double portion = science * (x / size);
				size -= x;
				science -= portion;

				bool done = size <= 1e-9;
				ScienceCredit.Add(e.node.GetValue("subject"), portion, pv, e.node.GetValue("title"), done, CreditChunk);
				if (done) { e.owner.RemoveNode(e.node); continue; }
				e.node.SetValue("size", size, true);
				e.node.SetValue("science", science, true);
			}
		}
	}
}
