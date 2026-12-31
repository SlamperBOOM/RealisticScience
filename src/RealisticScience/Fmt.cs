using System;
using System.Collections.Generic;

namespace RealisticScience
{
	/// <summary>Text formatting for the UI.</summary>
	public static class Fmt
	{
		public static string Size(double mb)
		{
			if (double.IsInfinity(mb)) return Loc.T("unlimited");
			double a = Math.Abs(mb);
			if (a < 0.001) return (Loc.Ru ? $"{mb * 1e6:F0} Б" : $"{mb * 1e6:F0} B");
			if (a < 1) return (Loc.Ru ? $"{mb * 1000:F1} кБ" : $"{mb * 1000:F1} kB");
			if (a < 1000) return (Loc.Ru ? $"{mb:F1} МБ" : $"{mb:F1} MB");
			if (a < 1e6) return (Loc.Ru ? $"{mb / 1000:F2} ГБ" : $"{mb / 1000:F2} GB");
			return (Loc.Ru ? $"{mb / 1e6:F2} ТБ" : $"{mb / 1e6:F2} TB");
		}

		public static string Rate(double mbPerSecond) => Size(mbPerSecond) + Loc.T("/s");

		/// <summary>game-calendar duration, at most three units, e.g. "2y 14d 3h"</summary>
		public static string Time(double seconds)
		{
			if (double.IsNaN(seconds) || double.IsInfinity(seconds)) return "--";
			if (seconds < 1) return Loc.T("<1s");
			if (seconds < 60) return (Loc.Ru ? $"{seconds:F0} с" : $"{seconds:F0}s");

			double day = KSPUtil.dateTimeFormatter.Day, year = KSPUtil.dateTimeFormatter.Year;
			var parts = new List<string>();
			double s = seconds;
			void take(double unit, string suffix)
			{
				int n = (int)(s / unit);
				if (n > 0 && parts.Count < 3) parts.Add(n + suffix);
				s -= n * unit;
			}
			take(year, Loc.T("y"));
			take(day, Loc.T("d"));
			take(3600, Loc.T("h"));
			take(60, Loc.T("m"));
			if (parts.Count == 0) parts.Add((Loc.Ru ? $"{s:F0} с" : $"{s:F0}s"));
			return string.Join(" ", parts);
		}

		/// <summary>"1.5 of 2 subjects": supplies left out of the capacity, in whole subjects (one subject = one full run)</summary>
		public static string Supply(double left, double capacity) => (Loc.Ru ? $"{Math.Max(left, 0):0.##} из {capacity:0.##}" : $"{Math.Max(left, 0):0.##} of {capacity:0.##} subjects");

		public static string Science(double points) => $"{points:F1}";

		static readonly string[] situationNames = { Loc.T("Landed"), Loc.T("Splashed"), Loc.T("Flying low"), Loc.T("Flying high"), Loc.T("In space low"), Loc.T("In space high") };

		/// <summary>"Landed*, Splashed*, In space low" where * marks biome-dependent situations</summary>
		public static string Situations(uint situationMask, uint biomeMask)
		{
			var names = new List<string>();
			for (int i = 0; i < situationNames.Length; i++)
				if ((situationMask & (1u << i)) != 0)
					names.Add(situationNames[i] + ((biomeMask & (1u << i)) != 0 ? "*" : ""));
			return names.Count == 0 ? Loc.T("any") : string.Join(", ", names);
		}
	}
}
