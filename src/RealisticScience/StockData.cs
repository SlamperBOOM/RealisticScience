using System;
using System.Collections.Generic;
using System.Linq;

namespace RealisticScience
{
	/// <summary>
	/// Results that sit in stock science containers (ModuleScienceContainer): experiments of other mods that stay
	/// stock, and everything collected before this mod was installed. Importing puts them on a RealisticDrive of the
	/// vessel (over its capacity: the data already exists), after which they are sent or analysed like any other
	/// file or sample.
	/// A stock result is one whole baseline result (baseValue * dataScale); its size is scaled to what the same
	/// experiment writes for a whole subject here, so sending it takes as long as collecting that subject would.
	/// </summary>
	public static class StockData
	{
		public class Item
		{
			public ModuleScienceContainer container;
			public ScienceData data;
			public string subject = string.Empty;
			public string title = string.Empty;
			public bool sample;           // needs a laboratory before it can be sent
			public double size;           // MB as RealisticScience sizes it
			public double science = -1;   // points still to credit; <0 = the subject is unknown to R&D, cannot be imported
			public bool Known => science >= 0;
		}

		// experimentID -> a RealisticExperiment that carries its tuning (size, sample flag)
		static Dictionary<string, RealisticExperiment> tuned;

		static RealisticExperiment Tuned(string experimentID)
		{
			if (tuned == null)
			{
				tuned = new Dictionary<string, RealisticExperiment>();
				foreach (AvailablePart ap in PartLoader.LoadedPartsList)
				{
					if (ap.partPrefab == null) continue;
					foreach (RealisticExperiment e in ap.partPrefab.FindModulesImplementing<RealisticExperiment>())
						if (!tuned.ContainsKey(e.experimentID)) tuned[e.experimentID] = e;
				}
			}
			return tuned.TryGetValue(experimentID, out RealisticExperiment x) ? x : null;
		}

		public static List<Item> Items(Vessel v)
		{
			var list = new List<Item>();
			foreach (ModuleScienceContainer c in v.FindPartModulesImplementing<ModuleScienceContainer>())
				foreach (ScienceData d in c.GetData())
					list.Add(Make(c, d));
			return list;
		}

		static Item Make(ModuleScienceContainer c, ScienceData d)
		{
			var item = new Item { container = c, data = d, subject = d.subjectID, title = d.title };
			string id = d.subjectID.Split('@')[0];
			RealisticExperiment tune = Tuned(id);
			item.sample = (tune != null && tune.isSample) || id.IndexOf("sample", StringComparison.OrdinalIgnoreCase) >= 0;

			ScienceSubject subject = ResearchAndDevelopment.GetSubjectByID(d.subjectID);
			ScienceExperiment exp = ResearchAndDevelopment.GetExperiment(id);
			double basis = exp != null ? exp.baseValue * exp.dataScale : 0;
			double fraction = basis > 0 ? d.dataAmount / basis : 1;
			item.size = fraction * (tune != null ? tune.TotalSize : basis > 0 ? basis : d.dataAmount);
			if (subject != null && exp != null)
			{
				item.title = subject.title;
				item.science = fraction * d.scienceValueRatio * Math.Max(subject.scienceCap - subject.science, 0);
			}
			return item;
		}

		/// <summary>
		/// Puts a result that is still in an experiment module or on its way to a transmitter onto a drive (the
		/// source part's own first). A file is flagged "send" when asked, a sample waits for the laboratory.
		/// The data exists already, so the drive's capacity is not a reason to refuse.
		/// </summary>
		public static bool Store(Vessel v, ScienceData d, Part source, bool send)
		{
			Item item = Make(null, d);
			if (!item.Known) return false;
			RealisticDrive drive = (source != null ? source.FindModuleImplementing<RealisticDrive>() : null) ?? RealisticDrive.On(v).FirstOrDefault();
			if (drive == null) return false;

			if (item.sample)
				return drive.AddSample(item.subject, item.title, item.size, item.science, true) > 0;
			if (drive.AddFile(item.subject, item.title, item.size, item.science, true) <= 0) return false;
			if (send) drive.files.Find(f => f.subject == item.subject).send = true;
			return true;
		}

		/// <summary>moves the result onto a drive of the vessel (the container's own part first)</summary>
		public static bool Import(Vessel v, Item item)
		{
			if (!item.Known) return false;
			RealisticDrive drive = item.container.part.FindModuleImplementing<RealisticDrive>() ?? RealisticDrive.On(v).FirstOrDefault();
			if (drive == null) return false;

			double stored = item.sample
				? drive.AddSample(item.subject, item.title, item.size, item.science, true)
				: drive.AddFile(item.subject, item.title, item.size, item.science, true);
			if (stored <= 0) return false;
			item.container.RemoveData(item.data);
			return true;
		}

		/// <summary>results worth nothing any more (subject already credited) stay where they are</summary>
		public static int ImportAll(Vessel v) => Items(v).Count(i => i.science > 0 && Import(v, i));
	}
}
