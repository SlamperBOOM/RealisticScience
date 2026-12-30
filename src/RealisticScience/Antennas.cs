using System;
using System.Collections.Generic;
using System.Linq;
using CommNet;
using UnityEngine;

namespace RealisticScience
{
	/// <summary>
	/// Data rate of a vessel's antennas (Kerbalism's formulas on the stock antenna stats), for loaded and
	/// unloaded vessels, and of a whole CommNet path (the slowest hop wins).
	/// Only real antennas count: internal antennas of pods and probe cores do not send science.
	/// </summary>
	public static class Antennas
	{
		public struct Info
		{
			public double rate;       // MB/s, geometric mean of the working antennas, before multipliers
			public double ec;         // EC/s while transmitting with all of them
			public bool any;
			public double power;      // CommNet range power of the antennas, combined the way CommNet does it
			public double relayPower; // the same for relay antennas only: what the vessel offers as a relay
		}

		static double Rate(ModuleDataTransmitter t) => Math.Pow(t.DataRate * t.antennaPower / 10000.0, 0.415) / 5000.0;

		static double Ec(ModuleDataTransmitter t, double rate) =>
			Math.Pow(rate * t.packetResourceCost, 0.55) * Math.Pow(t.packetInterval, 0.55)
			/ (t.antennaType == AntennaType.RELAY ? 4.0 : 7.0);

		// CommNet's combination of several antennas: strongest * (sum / strongest) ^ exponent
		static double Combine(List<ModuleDataTransmitter> list)
		{
			if (list.Count == 0) return 0;
			double max = list.Max(t => t.antennaPower);
			List<ModuleDataTransmitter> combinable = list.Where(t => t.antennaCombinable).ToList();
			if (combinable.Count < 2 || max <= 0) return max;
			return max * Math.Pow(combinable.Sum(t => t.antennaPower) / max, combinable.Average(t => t.antennaCombinableExponent));
		}

		static Info Summarize(IEnumerable<ModuleDataTransmitter> transmitters)
		{
			var info = new Info();
			var real = new List<ModuleDataTransmitter>();
			int n = 0;
			double product = 1;

			foreach (ModuleDataTransmitter t in transmitters)
			{
				if (t.antennaType == AntennaType.INTERNAL) continue;
				double r = Rate(t);
				if (r <= 0) continue;
				n++;
				product *= r;
				info.ec += Ec(t, r);
				real.Add(t);
			}

			double mod = HighLogic.CurrentGame != null ? HighLogic.CurrentGame.Parameters.CustomParams<CommNetParams>().rangeModifier : 1;
			info.any = n > 0;
			info.rate = n > 0 ? Math.Pow(product, 1.0 / n) : 0;
			info.power = Combine(real) * mod;
			info.relayPower = Combine(real.Where(t => t.antennaType == AntennaType.RELAY).ToList()) * mod;
			return info;
		}

		public static Info Of(Vessel v)
		{
			var transmitters = new List<ModuleDataTransmitter>();
			if (v.loaded)
			{
				foreach (ModuleDataTransmitter t in v.FindPartModulesImplementing<ModuleDataTransmitter>())
					if (t.isEnabled && t.CanComm()) transmitters.Add(t);
			}
			else if (v.protoVessel != null)
				Collect(v.protoVessel, transmitters);
			return Summarize(transmitters);
		}

		/// <summary>from the saved state only, so it also serves the space center (no Vessel objects there)</summary>
		public static Info Of(ProtoVessel pv)
		{
			var transmitters = new List<ModuleDataTransmitter>();
			Collect(pv, transmitters);
			return Summarize(transmitters);
		}

		static void Collect(ProtoVessel pv, List<ModuleDataTransmitter> into)
		{
			foreach (ProtoPartSnapshot p in pv.protoPartSnapshots)
			{
				if (p.partInfo == null || p.partInfo.partPrefab == null) continue;
				for (int i = 0; i < p.partInfo.partPrefab.Modules.Count && i < p.modules.Count; i++)
				{
					if (!(p.partInfo.partPrefab.Modules[i] is ModuleDataTransmitter t)) continue;
					ProtoPartModuleSnapshot m = p.modules[i];
					bool enabled = true, canComm = true;
					m.moduleValues.TryGetValue("isEnabled", ref enabled);
					m.moduleValues.TryGetValue("canComm", ref canComm); // saved by the module (deployed / not broken)
					if (enabled && canComm) into.Add(t);
				}
			}
		}

		static Vessel NodeVessel(CommNode node) => node?.transform?.gameObject.GetComponent<Vessel>();

		/// <summary>
		/// Effective MB/s of the vessel's link to the DSN: every hop is limited by its sender's antennas and the
		/// signal of that hop, the slowest hop wins. ec is what the vessel itself spends while transmitting.
		/// </summary>
		public static bool Path(Vessel v, out double rate, out double ec, out bool hasAntenna)
		{
			rate = 0;
			Info own = Of(v);
			ec = own.ec;
			hasAntenna = own.any;
			if (!own.any) return false;

			double mult = Settings.TransmitRateMultiplier, exp = Settings.SignalExponent;
			if (!CommNetScenario.CommNetEnabled)
			{
				rate = own.rate * mult;
				return rate > 0;
			}

			if (v.connection == null || !v.connection.IsConnectedHome) return false;

			rate = double.PositiveInfinity;
			foreach (CommLink link in v.connection.ControlPath)
			{
				Vessel sender = NodeVessel(link.start);
				Info info = sender == null || sender == v ? own : Of(sender);
				if (!info.any) return false;
				rate = Math.Min(rate, info.rate * mult * Math.Pow(Math.Max(link.signalStrength, 0), exp));
			}
			if (double.IsInfinity(rate)) rate = own.rate * mult * Math.Pow(Math.Max(v.connection.SignalStrength, 0), exp);
			return rate > 0;
		}
	}
}
