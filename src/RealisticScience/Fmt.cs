using System;
using System.Collections.Generic;

namespace RealisticScience
{
	/// <summary>Text formatting for the UI.</summary>
	public static class Fmt
	{
		public static string Size(double mb)
		{
			if (double.IsInfinity(mb)) return "unlimited";
			double a = Math.Abs(mb);
			if (a < 0.001) return $"{mb * 1e6:F0} B";
			if (a < 1) return $"{mb * 1000:F1} kB";
			if (a < 1000) return $"{mb:F1} MB";
			if (a < 1e6) return $"{mb / 1000:F2} GB";
			return $"{mb / 1e6:F2} TB";
		}

		public static string Rate(double mbPerSecond) => Size(mbPerSecond) + "/s";

		/// <summary>game-calendar duration, at most three units, e.g. "2y 14d 3h"</summary>
		public static string Time(double seconds)
		{
			if (double.IsNaN(seconds) || double.IsInfinity(seconds)) return "--";
			if (seconds < 1) return "<1s";
			if (seconds < 60) return $"{seconds:F0}s";

			double day = KSPUtil.dateTimeFormatter.Day, year = KSPUtil.dateTimeFormatter.Year;
			var parts = new List<string>();
			double s = seconds;
			void take(double unit, string suffix)
			{
				int n = (int)(s / unit);
				if (n > 0 && parts.Count < 3) parts.Add(n + suffix);
				s -= n * unit;
			}
			take(year, "y");
			take(day, "d");
			take(3600, "h");
			take(60, "m");
			if (parts.Count == 0) parts.Add($"{s:F0}s");
			return string.Join(" ", parts);
		}

		/// <summary>"1.5 of 2 subjects": supplies left out of the capacity, in whole subjects (one subject = one full run)</summary>
		public static string Supply(double left, double capacity) => $"{Math.Max(left, 0):0.##} of {capacity:0.##} subjects";

		public static string Science(double points) => $"{points:F1}";

		static readonly string[] situationNames = { "Landed", "Splashed", "Flying low", "Flying high", "In space low", "In space high" };

		/// <summary>"Landed*, Splashed*, In space low" where * marks biome-dependent situations</summary>
		public static string Situations(uint situationMask, uint biomeMask)
		{
			var names = new List<string>();
			for (int i = 0; i < situationNames.Length; i++)
				if ((situationMask & (1u << i)) != 0)
					names.Add(situationNames[i] + ((biomeMask & (1u << i)) != 0 ? "*" : ""));
			return names.Count == 0 ? "any" : string.Join(", ", names);
		}
	}
}
