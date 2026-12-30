using System.Collections.Generic;
using UnityEngine;

namespace RealisticScience
{
	/// <summary>
	/// Drive capacity multipliers unlocked by researching technologies (LONGSCIENCE_DRIVE_UPGRADES in Upgrades.cfg).
	/// A tier applies to a drive only if the drive's base capacity is above the tier's minBase,
	/// so tiny drives (pods) get the early tiers and only large ones benefit from the late ones.
	/// </summary>
	public static class DriveUpgrades
	{
		class Tier
		{
			public string tech = string.Empty;
			public double multiplier = 1;
			public double minBase;
		}

		static List<Tier> data, samples;

		static void Load()
		{
			if (data != null) return;
			data = new List<Tier>();
			samples = new List<Tier>();
			foreach (ConfigNode root in GameDatabase.Instance.GetConfigNodes("LONGSCIENCE_DRIVE_UPGRADES"))
			{
				Parse(root.GetNode("DATA"), data);
				Parse(root.GetNode("SAMPLES"), samples);
			}
		}

		static void Parse(ConfigNode node, List<Tier> into)
		{
			if (node == null) return;
			foreach (ConfigNode t in node.GetNodes("TIER"))
			{
				var tier = new Tier { tech = t.GetValue("tech") ?? string.Empty };
				t.TryGetValue("multiplier", ref tier.multiplier);
				t.TryGetValue("minBase", ref tier.minBase);
				into.Add(tier);
			}
		}

		public static double Multiplier(bool forData, double baseCapacity)
		{
			Load();
			double best = 1;
			foreach (Tier t in forData ? data : samples)
				if (baseCapacity > t.minBase && t.multiplier > best && Unlocked(t.tech))
					best = t.multiplier;
			return best;
		}

		static bool Unlocked(string tech)
		{
			if (HighLogic.CurrentGame == null || HighLogic.CurrentGame.Mode == Game.Modes.SANDBOX) return true;
			if (ResearchAndDevelopment.Instance == null) return false;
			return ResearchAndDevelopment.GetTechnologyState(tech) == RDTech.State.Available;
		}
	}
}
