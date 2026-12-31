using System;
using System.Linq;
using UnityEngine;

namespace RealisticScience
{
	/// <summary>
	/// Laboratory. Spends EC (and a Scientist's presence) to turn samples flagged "analyze" into data files,
	/// <see cref="analysisRate"/> MB/s at a time. Work done while unloaded is accumulated by
	/// BackgroundResourceProcessing into <see cref="pendingWork"/> (see BRP.cfg) and applied after load.
	/// </summary>
	public class RealisticLab : PartModule
	{
		[KSPField] public double ecRate = 1.0;           // EC/s while analysing
		[KSPField] public double analysisRate = 0.005;   // MB/s of sample turned into file
		[KSPField] public bool requireScientist = true;  // a Scientist must be inside this part

		[KSPField(isPersistant = true)] public bool running;
		[KSPField(isPersistant = true)] public double pendingWork; // MB not yet applied; also the BRP inventory

		[KSPField(guiActive = true, guiName = "#RealisticScience_Laboratory")] public string status = Loc.T("idle");

		/// <summary>read by BRP: MB left to analyse on the vessel (inventory cap) and whether the lab works unloaded</summary>
		public double workCap;
		[KSPField(isPersistant = true)] public bool bgActive; // working while unloaded; saved for BackgroundWork

		/// <summary>
		/// analysisRate with the scientists of this part: each scientist level adds Settings.ScientistLevelBonus,
		/// at most Settings.MaxLabBonus times the base rate. Also read by BRP.
		/// </summary>
		public double effectiveRate;

		public double EffectiveRate
		{
			get
			{
				double levels = 0;
				if (part != null && part.protoModuleCrew != null)
					foreach (ProtoCrewMember k in part.protoModuleCrew)
						if (k.trait == "Scientist") levels += k.experienceLevel;
				double gain = Math.Min(1 + levels * Settings.ScientistLevelBonus, Settings.MaxLabBonus);
				return effectiveRate = analysisRate * Math.Max(gain, 1);
			}
		}

		/// <summary>working right now: switched on, powered, staffed</summary>
		public bool Operational { get; private set; }
		internal double CurrentRate { get; private set; }
		public string Status => status;

		public static bool AnyOperational(Vessel v) =>
			v != null && v.FindPartModulesImplementing<RealisticLab>().Any(l => l.running && l.Operational);

		/// <summary>MB/s of analysis the operational labs of the vessel provide together</summary>
		public static double VesselRate(Vessel v) =>
			v.FindPartModulesImplementing<RealisticLab>().Where(l => l.Operational).Sum(l => l.EffectiveRate);

		public override void OnStart(StartState state)
		{
			analysisRate *= SizeFactor(part);
		}

		/// <summary>bigger laboratories (stock dataStorage 400 .. 1500) work faster: x1 up to 500, x3 at 1500</summary>
		public static double SizeFactor(Part p)
		{
			ModuleScienceLab stock = p.FindModuleImplementing<ModuleScienceLab>();
			return stock != null ? Math.Min(Math.Max(stock.dataStorage / 500.0, 1), 3) : 1;
		}

		public override string GetInfo() =>
			(Loc.Ru ? $"Скорость анализа: {analysisRate * 1000:F1} кБ/с\nЭлектричество: {ecRate:F2}/с" : $"Analysis rate: {analysisRate * 1000:F1} kB/s\nElectric charge: {ecRate:F2}/s") +
			(requireScientist ? Loc.T("\nRequires a Scientist") : string.Empty);

		[KSPEvent(guiActive = true, guiActiveUncommand = true, guiActiveUnfocused = true, unfocusedRange = 5f,
			externalToEVAOnly = true, requireFullControl = false, guiName = "#RealisticScience_Togglelaboratory")]
		public void ToggleLab()
		{
			running = !running;
		}

		[KSPEvent(guiActive = true, guiActiveUncommand = true, guiActiveUnfocused = true, unfocusedRange = 5f,
			externalToEVAOnly = true, requireFullControl = false, guiName = "#RealisticScience_Laboratorywindow")]
		public void OpenLaboratory() => RealisticWindow.Show(RealisticWindow.TabLaboratory);

		[KSPAction("#RealisticScience_Togglelaboratory")]
		public void ToggleAction(KSPActionParam param) => ToggleLab();

		double lastPending, lastTickUT;

		public void FixedUpdate()
		{
			if (!HighLogic.LoadedSceneIsFlight) return;
			double tick = RealisticExperiment.Tick(ref lastTickUT);

			// pendingWork normally grows by EffectiveRate * dt per tick; a bigger step was delivered by BRP
			double step = pendingWork - lastPending;
			if (step > 10 * analysisRate * Settings.MaxLabBonus * tick + 1e-6)
				Debug.Log($"[RealisticScience] lab {part.partInfo.title} on {vessel.vesselName}: {Fmt.Size(pendingWork)} of analysis work delivered while unloaded (BRP)");
			lastPending = pendingWork;

			bgActive = false;
			double _ = EffectiveRate; // refreshes effectiveRate for BRP
			workCap = RemainingWork();

			Operational = false;
			CurrentRate = 0;
			bool staffed = !requireScientist || HasScientist();
			bool ready = running;
			if (!running) status = Loc.T("switched off") + (staffed ? "" : Loc.T(", no scientist in this part"));
			if (ready && !staffed) { status = Loc.T("no scientist in this part"); ready = false; }
			if (ready && workCap <= 0 && pendingWork <= 0) { status = Loc.T("no samples to analyse"); ready = false; Operational = HasPower(); }

			if (ready)
			{
				double dt = tick;
				double need = ecRate * dt;
				double got = need > 0 ? part.RequestResource(PartResourceLibrary.ElectricityHashcode, need) : 0;
				double frac = need > 0 ? got / need : 1;
				if (frac <= 1e-9) status = Loc.T("no electric charge");
				else
				{
					CurrentRate = EffectiveRate * frac;
					pendingWork += CurrentRate * dt;
					status = Loc.T("analysing");
					Operational = true;
				}
			}

			if (pendingWork > 0) pendingWork = Math.Min(Apply(pendingWork), Math.Max(workCap, 0));
			lastPending = pendingWork;

			workCap = RemainingWork();
			// a lab that keeps up with its samples finds none left at the moment of unloading: it still has to work on
			// what the sample experiments produce meanwhile, or the samples pile up unanalysed
			bgActive = running && staffed && (workCap > 0 || vessel.FindPartModulesImplementing<RealisticExperiment>().Any(e => e.bgActive && e.IsSampleKind));
		}

		double RemainingWork()
		{
			double w = 0;
			foreach (RealisticDrive d in RealisticDrive.On(vessel))
				foreach (DataSample s in d.samples)
					if (s.analyze) w += s.size;
			return w;
		}

		// moves up to `work` MB from samples into files; returns the MB not applied
		double Apply(double work)
		{
			foreach (RealisticDrive d in RealisticDrive.On(vessel).ToList())
			{
				foreach (DataSample s in d.samples.Where(x => x.analyze).ToList())
				{
					if (work <= 0) return 0;
					double take = Math.Min(work, s.size);
					double science = s.science * (take / s.size);

					double stored = 0;
					foreach (RealisticDrive target in RealisticDrive.On(vessel))
					{
						stored = target.AddFile(s.subject, s.title, take, science);
						if (stored > 0) break;
					}
					if (stored <= 0) { CurrentRate = 0; status = Loc.T("no storage for results"); return work; }

					s.size -= stored;
					s.science -= science * (stored / take);
					work -= stored;
					if (s.size <= 1e-9)
					{
						d.samples.Remove(s);
						// the sample also runs dry whenever the lab is faster than the data coming in: not "complete" then
						if (!vessel.FindPartModulesImplementing<RealisticExperiment>().Any(e => e.WorksOn(s.subject)))
							RealisticExperiment.Msg(Loc.T("Analysis complete: ") + s.title);
					}
				}
			}
			return work;
		}

		// powered while idle: some electric charge is available to the lab
		bool HasPower()
		{
			vessel.GetConnectedResourceTotals(PartResourceLibrary.ElectricityHashcode, out double amount, out double _);
			return amount > 0;
		}

		bool HasScientist()
		{
			foreach (ProtoCrewMember k in part.protoModuleCrew)
				if (k.trait == "Scientist") return true;
			return false;
		}
	}
}
