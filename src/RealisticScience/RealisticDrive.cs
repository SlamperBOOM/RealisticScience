using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RealisticScience
{
	public class DataFile
	{
		public string subject = string.Empty;
		public string title = string.Empty;
		public double size;    // MB still on the drive
		public double science; // science points still to credit for this data
		public bool send = true;
	}

	public class DataSample
	{
		public string subject = string.Empty;
		public string title = string.Empty;
		public double size;    // MB of data left to analyse
		public double science;
		public bool analyze = true;
	}

	/// <summary>
	/// Hard drive: holds data files (MB) and samples (slots). Files flagged "send" are transmitted automatically
	/// at a rate derived from the vessel's antennas. One drive per vessel (lowest persistentId) runs transmission.
	/// Capacities grow with researched technologies (<see cref="DriveUpgrades"/>); a negative base means unlimited.
	/// </summary>
	public class RealisticDrive : PartModule, IPartMassModifier
	{
		const double CreditChunk = 0.02;     // science points per flush, avoids float dust in R&D

		[KSPField] public string title = Loc.T("Data storage");
		[KSPField] public double dataCapacity = 1;  // MB, base value before upgrades
		[KSPField] public int sampleCapacity = 1;   // slots, base value before upgrades

		[KSPField(isPersistant = true)] public bool autoSend;     // new files are flagged "send"
		[KSPField(isPersistant = true)] public bool settingsApplied;
		[KSPField(isPersistant = true)] public double lastRate;   // MB/s of the link at the last look; the space center has no CommNet

		[KSPField(guiActive = true, guiName = "#RealisticScience_Storage")] public string info = string.Empty;

		// read by BRP (BRP.cfg): the vessel keeps sending flagged files while unloaded
		public bool bgTransmit;
		public double bgEc;

		// samples have mass: size * Settings.SampleMassPerMB, at most MaxSampleMass each
		public float GetModuleMass(float defaultMass, ModifierStagingSituation sit) =>
			(float)samples.Sum(s => Math.Min(s.size * Settings.SampleMassPerMB, Settings.MaxSampleMass));
		public ModifierChangeWhen GetModuleMassChangeWhen() => ModifierChangeWhen.CONSTANTLY;

		public readonly List<DataFile> files = new List<DataFile>();
		public readonly List<DataSample> samples = new List<DataSample>();

		public class LinkInfo
		{
			public string status = Loc.T("nothing to send");
			public double rate;      // MB/s actually available
			public double queueMB;   // flagged files
			public double ecRate;    // EC/s while transmitting
		}

		static readonly Dictionary<Guid, LinkInfo> links = new Dictionary<Guid, LinkInfo>();
		public static LinkInfo Link(Vessel v) => links.TryGetValue(v.id, out LinkInfo l) ? l : new LinkInfo();

		public bool Unlimited => dataCapacity < 0;
		public double Capacity => Unlimited ? double.PositiveInfinity : dataCapacity * DriveUpgrades.Multiplier(true, dataCapacity);
		public int SlotCapacity => sampleCapacity < 0 ? int.MaxValue
			: (int)Math.Round(sampleCapacity * DriveUpgrades.Multiplier(false, sampleCapacity));
		public double Used => files.Sum(f => f.size);
		public double FreeData => Math.Max(Capacity - Used, 0); // imported stock results may exceed the capacity
		public int FreeSlots => SlotCapacity == int.MaxValue ? int.MaxValue : SlotCapacity - samples.Count;

		public static IEnumerable<RealisticDrive> On(Vessel v) => v.FindPartModulesImplementing<RealisticDrive>();

		/// <param name="force">ignore the capacity (data that already exists, imported from a stock container)</param>
		/// <returns>MB actually stored (may be less than asked if the drive is nearly full)</returns>
		public double AddFile(string subject, string subjectTitle, double size, double science, bool force = false)
		{
			double fit = force ? size : Math.Min(size, FreeData);
			if (fit <= 0) return 0;
			DataFile f = files.Find(x => x.subject == subject);
			if (f == null) files.Add(f = new DataFile { subject = subject, title = subjectTitle, send = autoSend });
			f.size += fit;
			f.science += science * (fit / size);
			return fit;
		}

		/// <returns>MB actually stored; samples take one slot per subject regardless of size</returns>
		public double AddSample(string subject, string subjectTitle, double size, double science, bool force = false)
		{
			DataSample s = samples.Find(x => x.subject == subject);
			if (s == null)
			{
				if (FreeSlots < 1 && !force) return 0;
				samples.Add(s = new DataSample { subject = subject, title = subjectTitle });
			}
			s.size += size;
			s.science += science;
			return size;
		}

		/// <summary>moves (part of) a file to another drive; returns MB moved</summary>
		public double MoveFile(DataFile f, RealisticDrive to)
		{
			if (to == this || !files.Contains(f)) return 0;
			double moved = to.AddFile(f.subject, f.title, f.size, f.science);
			if (moved <= 0) return 0;
			f.science *= 1 - moved / f.size;
			f.size -= moved;
			if (f.size <= 1e-9) files.Remove(f);
			return moved;
		}

		public bool MoveSample(DataSample s, RealisticDrive to)
		{
			if (to == this || !samples.Contains(s)) return false;
			if (to.AddSample(s.subject, s.title, s.size, s.science) <= 0) return false;
			samples.Remove(s);
			return true;
		}

		public bool CanTake(string subject, bool sample) =>
			sample ? FreeSlots >= 1 || samples.Any(x => x.subject == subject) : FreeData > 0;

		public override void OnStart(StartState state)
		{
			if (settingsApplied || !HighLogic.LoadedSceneIsFlight) return;
			autoSend = Settings.AutoSendNewFiles;
			settingsApplied = true;
		}

		public override string GetInfo() =>
			(Loc.Ru ? $"{title}\nДанные: {dataCapacity:N2} МБ (зависит от технологий)\nМест для образцов: {sampleCapacity}" : $"{title}\nData: {dataCapacity:N2} MB (grows with technology)\nSample slots: {sampleCapacity}");

		public override void OnSave(ConfigNode node)
		{
			base.OnSave(node);
			foreach (DataFile f in files)
			{
				ConfigNode n = node.AddNode("FILE");
				n.AddValue("subject", f.subject);
				n.AddValue("title", f.title);
				n.AddValue("size", f.size);
				n.AddValue("science", f.science);
				n.AddValue("send", f.send);
			}
			foreach (DataSample s in samples)
			{
				ConfigNode n = node.AddNode("SAMPLE");
				n.AddValue("subject", s.subject);
				n.AddValue("title", s.title);
				n.AddValue("size", s.size);
				n.AddValue("science", s.science);
				n.AddValue("analyze", s.analyze);
			}
		}

		public override void OnLoad(ConfigNode node)
		{
			base.OnLoad(node);
			files.Clear();
			samples.Clear();
			foreach (ConfigNode n in node.GetNodes("FILE"))
			{
				var f = new DataFile { subject = n.GetValue("subject"), title = n.GetValue("title") };
				n.TryGetValue("size", ref f.size);
				n.TryGetValue("science", ref f.science);
				n.TryGetValue("send", ref f.send);
				files.Add(f);
			}
			foreach (ConfigNode n in node.GetNodes("SAMPLE"))
			{
				var s = new DataSample { subject = n.GetValue("subject"), title = n.GetValue("title") };
				n.TryGetValue("size", ref s.size);
				n.TryGetValue("science", ref s.science);
				n.TryGetValue("analyze", ref s.analyze);
				samples.Add(s);
			}
		}

		[KSPEvent(guiActive = true, guiActiveUncommand = true, guiActiveUnfocused = true, unfocusedRange = 5f,
			externalToEVAOnly = true, requireFullControl = false, guiName = "#RealisticScience_Storagewindow")]
		public void OpenStorage() => RealisticWindow.Show(RealisticWindow.TabStorage);

		public void Update()
		{
			if (!HighLogic.LoadedSceneIsFlight) return;
			info = (Unlimited ? Fmt.Size(Used) : $"{Fmt.Size(Used)} / {Fmt.Size(Capacity)}")
				+ (SlotCapacity == int.MaxValue ? (Loc.Ru ? $", образцов: {samples.Count}" : $", {samples.Count} samples") : (Loc.Ru ? $", образцов: {samples.Count}/{SlotCapacity}" : $", {samples.Count}/{SlotCapacity} samples"));
		}

		double lastTickUT;

		public void FixedUpdate()
		{
			if (!HighLogic.LoadedSceneIsFlight) return;
			double tick = RealisticExperiment.Tick(ref lastTickUT);
			if (On(vessel).OrderBy(d => d.part.persistentId).First() != this) return;
			Transmit(tick);
		}

		void Transmit(double dt)
		{
			if (!links.TryGetValue(vessel.id, out LinkInfo link)) links[vessel.id] = link = new LinkInfo();

			var queue = new List<KeyValuePair<RealisticDrive, DataFile>>();
			link.queueMB = 0;
			foreach (RealisticDrive d in On(vessel))
				foreach (DataFile f in d.files)
					if (f.send && f.size > 0) { queue.Add(new KeyValuePair<RealisticDrive, DataFile>(d, f)); link.queueMB += f.size; }

			bool connected = Antennas.Path(vessel, out double rate, out double ec, out bool hasAntenna);
			link.rate = connected ? rate : 0;
			lastRate = link.rate;
			link.ecRate = ec;
			bgTransmit = connected && queue.Count > 0;
			bgEc = bgTransmit ? ec : 0;
			string noLink = hasAntenna ? Loc.T("no link to the DSN") : Loc.T("no working antenna");
			if (queue.Count == 0) { link.status = connected ? Loc.T("ready, nothing flagged to send") : noLink; return; }
			if (!connected) { link.status = noLink; return; }

			double needEC = ec * dt;
			double got = needEC > 0 ? part.RequestResource(PartResourceLibrary.ElectricityHashcode, needEC) : 0;
			double frac = needEC > 0 ? got / needEC : 1;
			link.rate = rate * frac;
			link.status = frac > 0 ? Loc.T("transmitting") : Loc.T("no electric charge");
			double budget = rate * dt * frac;
			if (budget <= 0) return;

			// most valuable per MB first
			queue.Sort((a, b) => (b.Value.science / b.Value.size).CompareTo(a.Value.science / a.Value.size));
			foreach (var kv in queue)
			{
				if (budget <= 0) break;
				DataFile f = kv.Value;
				double x = Math.Min(f.size, budget);
				budget -= x;

				double portion = f.science * (x / f.size);
				f.science -= portion;
				f.size -= x;
				ScienceCredit.Add(f.subject, portion, vessel.protoVessel, f.title, f.size <= 1e-9, CreditChunk);
				if (f.size <= 1e-9) kv.Key.files.Remove(f);
			}
		}
	}

	/// <summary>
	/// Credits science straight to a subject, linearly. Like Kerbalism this skips the stock diminishing-returns
	/// formula: a subject's data is worth subject.scienceCap in total, spread evenly over its MB.
	/// </summary>
	public static class ScienceCredit
	{
		static readonly Dictionary<string, double> unsent = new Dictionary<string, double>();

		// A file that a laboratory keeps refilling is finished again and again: one message per subject per minute of
		// real time, with what came in meanwhile added up.
		const float AnnounceEvery = 60f;
		static readonly Dictionary<string, float> announcedAt = new Dictionary<string, float>();
		static readonly Dictionary<string, double> announcedGain = new Dictionary<string, double>();

		static void Announce(string subjectID, string title, double gain)
		{
			announcedGain.TryGetValue(subjectID, out double sum);
			sum += gain;
			if (announcedAt.TryGetValue(subjectID, out float t) && Time.realtimeSinceStartup - t < AnnounceEvery)
			{
				announcedGain[subjectID] = sum;
				return;
			}
			announcedAt[subjectID] = Time.realtimeSinceStartup;
			announcedGain.Remove(subjectID);
			RealisticExperiment.Msg((Loc.Ru ? $"Получены научные данные: {title} (+{sum:F1})" : $"Science received: {title} (+{sum:F1})"));
		}

		public static void Add(string subjectID, double science, ProtoVessel source, string title, bool flush, double chunk)
		{
			unsent.TryGetValue(subjectID, out double pending);
			pending += science;
			if (!flush && pending < chunk) { unsent[subjectID] = pending; return; }
			unsent.Remove(subjectID);

			ScienceSubject s = ResearchAndDevelopment.GetSubjectByID(subjectID);
			if (s == null || ResearchAndDevelopment.Instance == null) return;

			double gain = Math.Max(0, Math.Min(pending, s.scienceCap - s.science));
			if (gain <= 0) return;

			s.science += (float)gain;
			ResearchAndDevelopment.Instance.AddScience((float)gain, TransactionReasons.ScienceTransmission);
			GameEvents.OnScienceRecieved.Fire((float)gain, s, source, false);
			if (flush) Announce(subjectID, title, gain);
		}
	}
}
