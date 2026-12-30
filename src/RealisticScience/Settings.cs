namespace RealisticScience
{
	/// <summary>Global tuning, read from LONGSCIENCE_SETTINGS (Settings.cfg).</summary>
	public static class Settings
	{
		static ConfigNode node;

		static ConfigNode Node
		{
			get
			{
				if (node != null) return node;
				node = new ConfigNode();
				foreach (ConfigNode n in GameDatabase.Instance.GetConfigNodes("LONGSCIENCE_SETTINGS"))
					n.CopyTo(node, "LONGSCIENCE_SETTINGS");
				return node;
			}
		}

		static double D(string key, double fallback)
		{
			double v = fallback;
			Node.TryGetValue(key, ref v);
			return v;
		}

		/// <summary>multiplies the antenna data rate</summary>
		public static double TransmitRateMultiplier => D("transmitRateMultiplier", 20);

		/// <summary>data rate falls with signalStrength^exponent</summary>
		public static double SignalExponent => D("signalExponent", 2);

		/// <summary>whether newly written files are flagged "send"</summary>
		public static bool AutoSendNewFiles { get { bool b = false; Node.TryGetValue("autoSendNewFiles", ref b); return b; } }

		/// <summary>space center: work the link of unloaded vessels out from orbits and antennas (else the last stored rate)</summary>
		public static bool EstimateLink { get { bool b = true; Node.TryGetValue("estimateLink", ref b); return b; } }

		/// <summary>analysis rate gain per scientist level in the lab part</summary>
		public static double ScientistLevelBonus => D("scientistLevelBonus", 0.25);

		/// <summary>upper limit of the lab rate multiplier</summary>
		public static double MaxLabBonus => D("maxLabBonus", 3);

		/// <summary>tons per MB of sample</summary>
		public static double SampleMassPerMB => D("sampleMassPerMB", 0.000005);

		/// <summary>tons, upper limit for one sample</summary>
		public static double MaxSampleMass => D("maxSampleMass", 0.05);
	}
}
