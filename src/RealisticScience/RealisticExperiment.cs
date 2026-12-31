using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace RealisticScience
{
	/// <summary>
	/// Timed experiment, Kerbalism style. While running it produces data at dataSize/duration MB/s into a file
	/// (or a sample) for the *current subject* (experiment + body + situation + biome). The subject is shared:
	/// what is already credited in R&amp;D or stored on this vessel counts, so a run can be paused, resumed later,
	/// or continued on another vessel. It stops producing once the subject has been fully collected.
	/// While unloaded the data is written into the saved drive nodes by <see cref="BackgroundWork"/>; BRP only serves
	/// the resources (BRP.cfg).
	/// </summary>
	public class RealisticExperiment : PartModule, IPartMassModifier, IPartCostModifier
	{
		// config
		[KSPField] public string experimentID = string.Empty;  // stock EXPERIMENT_DEFINITION id
		[KSPField] public string configureId = string.Empty;   // RealisticConfigure group; empty = always installed
		[KSPField] public double duration = 300;               // seconds to collect a whole subject
		[KSPField] public double ecRate = 0.1;                 // EC/s while running
		[KSPField] public string resources = string.Empty;     // extra consumed resources: Ore@0.001,Water@0.01
		[KSPField] public double dataSize = 0;                 // MB of a whole subject; 0 = baseValue * dataScale
		[KSPField] public bool isSample = false;               // result is a sample: needs lab analysis before transmit
		[KSPField] public bool unlockResourceSurvey = false;   // completing a subject reveals the body's resource map
		[KSPField] public string crew = string.Empty;          // "True" | "Trait" | "Trait:level", anywhere on the vessel
		[KSPField] public string crewReset = string.Empty;     // crew spec as "crew": moving to another subject needs a reset by them
		[KSPField] public double resetTime = 0;                // seconds the experiment needs to recover after a reset
		[KSPField] public double supplyCapacity = 1;           // crewReset: materials for this many whole subjects between resets
		[KSPField] public int FxModules = -1;                  // index of the part module (door, cover) opened while this runs; stock "FxModules"
		[KSPField] public string requires = string.Empty;      // CrewMin:2,AltitudeMax:-50,OrbitMinInclination:35,...
		[KSPField] public string bodyAllowed = string.Empty;   // HomeBody,HomeBodyAndMoons,Planets,Moons,Suns
		[KSPField] public string bodyNotAllowed = string.Empty;
		[KSPField] public float setupMass = 0;
		[KSPField] public float setupCost = 0;

		// persistence
		[KSPField(isPersistant = true)] public bool running;
		[KSPField(isPersistant = true)] public string subjectID = string.Empty; // subject pendingData belongs to
		[KSPField(isPersistant = true)] public bool resetRequired;              // crewReset: supplies used up, waiting for the crew
		[KSPField(isPersistant = true)] public double supply = -1;              // crewReset: supplies left, in whole subjects; <0 = not set up yet
		[KSPField(isPersistant = true)] public double resetUntil;               // UT until which the reset is still going on
		[KSPField(isPersistant = true)] public double pendingData;              // MB produced, not yet on a drive; also the BRP inventory
		[KSPField(isPersistant = true)] public bool subjectDone;                // running, but nothing left to collect here; for the vessel list (stale while unloaded)

		[KSPField(guiActive = true, guiName = "#RealisticScience_Experiment")] public string status = string.Empty;
		[KSPField(guiActive = true, guiName = "#RealisticScience_Supplies")] public string supplyText = string.Empty;

		// read by BRP (BRP.cfg)
		[KSPField(isPersistant = true)] public bool bgActive;  // keep running while unloaded; saved: BackgroundWork reads it from the vessel's save
		public double dataCap;                                 // room for pendingData: min(subject remainder, free storage)
		public double dataRate;                                // MB/s
		public List<ResourceRatio> bgInputs = new List<ResourceRatio>();

		// state for the UI
		public double Collected;        // 0..1 of the current subject (credited + on board)
		internal bool Collecting { get; private set; }
		public double Eta = double.NaN; // seconds until the subject is complete
		public string SubjectTitle = string.Empty;
		public bool Active => running;
		public bool UsesSupply => crewReset.Length > 0 && supplyCapacity > 0;
		public double SupplyFraction => UsesSupply ? Math.Max(supply, 0) / supplyCapacity : 1;

		/// <summary>what this experiment could do at the vessel's current position (for the planner tab)</summary>
		public class Plan
		{
			public string subject = string.Empty;
			public bool complete;     // nothing left to collect for this subject
			public double sciLeft;    // science points not yet credited for the subject
			public double mbLeft;     // MB still to collect (not credited, not on board)
			public readonly List<string> blockers = new List<string>();
			public bool CanRun => blockers.Count == 0 && !complete;
		}

		// the vessel this module works for; the planner asks a prefab module (the EVA kerbal's) about a vessel it is not on
		Vessel planVessel;
		Vessel Ve => vessel != null ? vessel : planVessel;

		/// <summary>what this experiment could do if a kerbal of vessel v ran it (planner: EVA experiments)</summary>
		public Plan EvaluateFor(Vessel v)
		{
			planVessel = v;
			try { return Evaluate(); }
			finally { planVessel = null; }
		}

		public Plan Evaluate()
		{
			var plan = new Plan();
			if (Exp == null) { plan.blockers.Add(Loc.T("unknown experiment definition")); return plan; }

			bool sitOk = SituationOk(out ExperimentSituations sit, out string biome, out string displayBiome, out string _);
			if (!sitOk)
			{
				string rules = Fmt.Situations(Exp.situationMask, Exp.biomeMask)
					+ (bodyAllowed.Length > 0 ? Loc.T("; only ") + Loc.Terms(bodyAllowed) : "")
					+ (bodyNotAllowed.Length > 0 ? Loc.T("; not ") + Loc.Terms(bodyNotAllowed) : "");
				plan.blockers.Add(Loc.T("not possible here (") + Loc.Term(sit.ToString()) + ", " + Ve.mainBody.bodyDisplayName.Replace("^N", "") + Loc.T("); works in: ") + rules);
			}
			else
			{
				ScienceSubject subject = ResearchAndDevelopment.GetExperimentSubject(Exp, sit, Ve.mainBody, biome, displayBiome);
				plan.subject = subject.title;
				plan.mbLeft = Math.Max(Remaining(subject), 0);
				plan.sciLeft = Math.Max(subject.scienceCap - subject.science, 0);
				plan.complete = plan.mbLeft <= 1e-9;

				// an EVA kerbal has storage of its own, and brings its data aboard
				bool eva = part != null && part.FindModuleImplementing<KerbalEVA>() != null;
				bool room = eva || isSample
					? RealisticDrive.On(Ve).Any(d => d.CanTake(subject.id, true))
					: RealisticDrive.On(Ve).Sum(d => Math.Max(d.FreeData, 0)) > 0;
				if (!plan.complete && !room) plan.blockers.Add(Loc.T("no free storage on board"));
			}

			plan.blockers.AddRange(Unmet());
			if (NeedsShadow && !InShadow()) plan.blockers.Add(Loc.T("has to be in the shadow of a body"));
			if (resetRequired) plan.blockers.Add(Loc.T("supplies used up, needs a reset by ") + Loc.Terms(crewReset) + Loc.T(" (or a working laboratory)"));
			double left = resetUntil - Planetarium.GetUniversalTime();
			if (left > 0) plan.blockers.Add(Loc.T("recovering after a reset, ") + Fmt.Time(left) + Loc.T(" left"));
			return plan;
		}

		readonly List<KeyValuePair<string, double>> inputs = new List<KeyValuePair<string, double>>();
		string currentKey = string.Empty;
		ScienceExperiment exp;
		bool expLookedUp;
		// the definition may legitimately be missing (virtual ids such as ROCScience); look it up only once
		ScienceExperiment Exp
		{
			get
			{
				if (!expLookedUp && ResearchAndDevelopment.Instance != null)
				{
					expLookedUp = true;
					exp = ResearchAndDevelopment.GetExperiment(experimentID);
				}
				return exp;
			}
		}

		/// <summary>false for modules whose experiment has no definition: they stay inert and invisible</summary>
		public bool Valid => Exp != null;
		string Title => Exp != null ? Exp.experimentTitle : experimentID;
		public string DisplayTitle => Title;
		public double TotalSize => dataSize > 0 ? dataSize : Exp != null ? Exp.baseValue * Exp.dataScale : 0;

		// OnStart derives these for experiments taken over from other mods; BackgroundWork reads them off prefabs
		public double RunDuration => duration > 0 ? duration : Exp != null ? Math.Max(120, Exp.baseValue * 120) : 0;
		public bool IsSampleKind => isSample || experimentID.IndexOf("sample", StringComparison.OrdinalIgnoreCase) >= 0;

		/// <summary>still writing data for this subject: a sample of it that ran dry is not finished yet</summary>
		public bool WorksOn(string subject) => running && subjectID == subject && (Eta > 0 || pendingData > 0);

		RealisticConfigure configure;
		bool configureSearched;
		public bool Selected
		{
			get
			{
				if (Exp == null) return false;
				if (configureId.Length == 0) return true;
				if (!configureSearched)
				{
					configureSearched = true;
					configure = part.Modules.OfType<RealisticConfigure>().FirstOrDefault(c => c.configureId == configureId);
				}
				return configure == null || configure.IsSelected(experimentID);
			}
		}

		public float GetModuleMass(float defaultMass, ModifierStagingSituation sit) => Selected && configureId.Length > 0 ? setupMass : 0;
		public ModifierChangeWhen GetModuleMassChangeWhen() => ModifierChangeWhen.CONSTANTLY;
		public float GetModuleCost(float defaultCost, ModifierStagingSituation sit) => Selected && configureId.Length > 0 ? setupCost : 0;
		public ModifierChangeWhen GetModuleCostChangeWhen() => ModifierChangeWhen.CONSTANTLY;

		public override void OnStart(StartState state)
		{
			if (Exp == null)
			{
				Debug.LogError($"[RealisticScience] unknown experimentID '{experimentID}' on {part.name}");
				enabled = false;
				return;
			}
			Fields["status"].guiName = Title;

			// experiments of other mods taken over by Catchall.cfg carry no tuning: derive it from the definition
			if (duration <= 0) duration = Math.Max(120, Exp.baseValue * 120);
			if (!isSample && experimentID.IndexOf("sample", StringComparison.OrdinalIgnoreCase) >= 0) isSample = true;

			dataRate = TotalSize / Math.Max(duration, 1);
			if (UsesSupply && supply < 0) supply = supplyCapacity;
			Fields["supplyText"].guiActive = UsesSupply;

			inputs.Clear();
			bgInputs.Clear();
			if (ecRate > 0) inputs.Add(new KeyValuePair<string, double>("ElectricCharge", ecRate));
			inputs.AddRange(ExtraResources());
			foreach (var kv in inputs)
				bgInputs.Add(new ResourceRatio { ResourceName = kv.Key, Ratio = kv.Value, FlowMode = ResourceFlowMode.ALL_VESSEL });
		}

		/// <summary>the non-EC resources (name, units/s) parsed from <see cref="resources"/></summary>
		public List<KeyValuePair<string, double>> ExtraResources()
		{
			var list = new List<KeyValuePair<string, double>>();
			foreach (string token in resources.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
			{
				string[] kv = token.Split('@');
				if (kv.Length == 2 && PartResourceLibrary.Instance.GetDefinition(kv[0].Trim()) != null
					&& double.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double r) && r > 0)
					list.Add(new KeyValuePair<string, double>(kv[0].Trim(), r));
			}
			return list;
		}

		/// <summary>what a whole run consumes besides EC, e.g. "Ore 1026"; empty when only EC is used</summary>
		public string TotalResources =>
			string.Join(", ", ExtraResources().Select(kv => $"{kv.Key} {kv.Value * duration:0.##}").ToArray());

		/// <summary>labelled facts for the experiment chooser</summary>
		public List<KeyValuePair<string, string>> InfoRows()
		{
			var rows = new List<KeyValuePair<string, string>>();
			void add(string k, string v) { if (!string.IsNullOrEmpty(v)) rows.Add(new KeyValuePair<string, string>(k, v)); }
			if (Exp == null) return rows;
			add(Loc.T("Science value"), (Loc.Ru ? $"{Exp.baseValue:F0} (× множитель условий)" : $"{Exp.baseValue:F0} (x situation multiplier)"));
			add(Loc.T("Data size"), Fmt.Size(TotalSize) + (isSample ? Loc.T(" (sample, needs a laboratory)") : ""));
			add(Loc.T("Duration"), Fmt.Time(duration));
			add(Loc.T("Supplies"), UsesSupply ? (Loc.Ru ? $"{supplyCapacity:0.##} циклов, затем перезарядка: {Loc.Terms(crewReset)}" : $"{supplyCapacity:0.##} subjects, then a reset by {Loc.Terms(crewReset)}") + (resetTime > 0 ? " (" + Fmt.Time(resetTime) + Loc.T(" to recover)") : "") : "");
			add(Loc.T("Electric charge"), (Loc.Ru ? $"{ecRate:F3}/с" : $"{ecRate:F3}/s") + (resources.Length > 0 ? " + " + resources : ""));
			add(Loc.T("Resources in total"), TotalResources);
			add(Loc.T("Situations"), Fmt.Situations(Exp.situationMask, Exp.biomeMask) + (Exp.biomeMask != 0 ? Loc.T("   (* = per biome)") : ""));
			add(Loc.T("Crew"), crew.Length == 0 ? "" : crew.Equals("True", StringComparison.OrdinalIgnoreCase) ? Loc.T("any crew on board") : Loc.Terms(crew));
			add(Loc.T("Requires"), Loc.Terms(requires));
			add(Loc.T("Body"), (bodyAllowed.Length > 0 ? Loc.T("only ") + Loc.Terms(bodyAllowed) : "") + (bodyNotAllowed.Length > 0 ? Loc.T(" not ") + Loc.Terms(bodyNotAllowed) : ""));
			add(Loc.T("Part mass / cost"), setupMass > 0 || setupCost > 0 ? (Loc.Ru ? $"+{setupMass * 1000:F0} кг / +{setupCost:F0}" : $"+{setupMass * 1000:F0} kg / +{setupCost:F0}") : "");
			return rows;
		}

		public override string GetInfo()
		{
			string s = (Loc.Ru ? $"{Title}\nДлительность: {KSPUtil.PrintDateDelta((int)duration, true, true)}\nЭлектричество: {ecRate:F2}/с" : $"{Title}\nDuration: {KSPUtil.PrintDateDelta((int)duration, true, true)}\nElectric charge: {ecRate:F2}/s");
			if (TotalResources.Length > 0) s += Loc.T("\nResources in total: ") + TotalResources;
			if (dataSize > 0) s += (Loc.Ru ? $"\nДанные: {dataSize:N1} МБ" : $"\nData: {dataSize:N1} MB");
			if (isSample) s += Loc.T("\nSample: must be analysed in a laboratory");
			if (crew.Length > 0) s += Loc.T("\nCrew: ") + Loc.Terms(crew);
			if (UsesSupply) s += (Loc.Ru ? $"\nМатериалы: {supplyCapacity:0.##} циклов, затем перезарядка: {Loc.Terms(crewReset)}" : $"\nSupplies: {supplyCapacity:0.##} subjects, then a reset by {Loc.Terms(crewReset)}");
			if (requires.Length > 0) s += Loc.T("\nRequires: ") + Loc.Terms(requires);
			return s;
		}

		[KSPEvent(guiActive = true, guiActiveUncommand = true, guiActiveUnfocused = true, unfocusedRange = 5f,
			externalToEVAOnly = true, requireFullControl = false, guiName = "#RealisticScience_Experiment", active = true)]
		public void ToggleEvent() => running = !running;

		[KSPEvent(guiActive = true, guiActiveUncommand = true, guiActiveUnfocused = true, unfocusedRange = 5f,
			externalToEVAOnly = true, requireFullControl = false, guiName = "#RealisticScience_Info", active = true)]
		public void InfoEvent() => RealisticWindow.Show(RealisticWindow.TabExperiments);

		[KSPEvent(guiActive = true, guiActiveUncommand = true, guiActiveUnfocused = true, unfocusedRange = 5f,
			externalToEVAOnly = true, requireFullControl = false, guiName = "#RealisticScience_Reset", active = false)]
		public void ResetEvent() => TryReset();

		/// <summary>refills the supplies; needs the crew member asked for or a working laboratory (as with the stock labs)</summary>
		public bool TryReset()
		{
			Vessel eva = FlightGlobals.ActiveVessel; // a kerbal standing next to the part can reset it too
			bool byEva = eva != null && eva != Ve && eva.isEVA && CrewOk(crewReset, eva, out string _);
			if (!byEva && !CrewOk(crewReset, out string issue) && !RealisticLab.AnyOperational(Ve))
			{
				Msg(Title + ": " + issue + Loc.T(" or a working laboratory needed to reset"));
				return false;
			}
			Flush();
			resetRequired = false;
			supply = supplyCapacity;
			subjectID = string.Empty;
			currentKey = string.Empty;
			resetUntil = Planetarium.GetUniversalTime() + resetTime;
			Msg(Title + Loc.T(": reset") + (resetTime > 0 ? Loc.T(", recovering for ") + Fmt.Time(resetTime) : ""));
			return true;
		}

		[KSPAction("#RealisticScience_Startexperiment")]
		public void StartAction(KSPActionParam param) => running = true;

		[KSPAction("#RealisticScience_Stopexperiment")]
		public void StopAction(KSPActionParam param) => running = false;

		float nextLabelUpdate;

		IScalarModule fx;
		bool fxSearched;

		// the door / cover / dish of the part follows the experiment: open while any experiment sharing it runs
		void DriveFx()
		{
			if (!fxSearched)
			{
				fxSearched = true;
				if (FxModules >= 0 && FxModules < part.Modules.Count) fx = part.Modules[FxModules] as IScalarModule;
			}
			if (fx == null || !fx.CanMove) return;

			bool wanted = part.Modules.OfType<RealisticExperiment>().Any(e => e.FxModules == FxModules && e.running && e.Selected);
			float now = fx.GetScalar, target = wanted ? 1f : 0f;
			if (Mathf.Abs(now - target) > 1e-3f && !fx.IsMoving())
				fx.SetScalar(Mathf.MoveTowards(now, target, Time.deltaTime * 0.5f));
		}

		public void Update()
		{
			if (!HighLogic.LoadedSceneIsFlight) return;

			bool selected = Selected;
			DriveFx();
			Fields["status"].guiActive = false; // the toggle event carries the status
			Events["ToggleEvent"].active = selected;
			Events["InfoEvent"].active = selected;
			Events["ResetEvent"].active = selected && resetRequired;
			Events["ResetEvent"].guiName = Loc.T("Reset: ") + Title;
			if (!selected || Time.realtimeSinceStartup < nextLabelUpdate) return;
			nextLabelUpdate = Time.realtimeSinceStartup + 0.5f;

			Events["ToggleEvent"].guiName = $"{(running ? Loc.T("Stop") : Loc.T("Start"))}: <b>{Title}</b> [{status}]";
			Events["InfoEvent"].guiName = Loc.T("Info: ") + Title + (running && !double.IsNaN(Eta) ? " (" + Fmt.Time(Eta) + ")" : "");
		}

		double lastPending, lastTickUT;
		float nextProgress;

		/// <summary>game time since the previous tick: at rails warp UT can advance by more than fixedDeltaTime per tick</summary>
		internal static double Tick(ref double lastUT)
		{
			double now = Planetarium.GetUniversalTime();
			double dt = lastUT > 0 ? Math.Min(Math.Max(now - lastUT, 0), 100 * TimeWarp.fixedDeltaTime) : TimeWarp.fixedDeltaTime;
			lastUT = now;
			return dt;
		}

		/// <summary>progress of the subject the experiment works on (or would work on here): credited in R&amp;D + on board</summary>
		/// <returns>MB still to collect</returns>
		double Progress(ScienceSubject subject)
		{
			SubjectTitle = subject.title;
			double remaining = Remaining(subject) - (subject.id == subjectID ? pendingData : 0);
			Collected = 1 - Math.Max(remaining, 0) / TotalSize;
			Eta = dataRate > 0 ? Math.Max(remaining, 0) / dataRate : double.NaN;
			return remaining;
		}

		void ClearProgress()
		{
			SubjectTitle = string.Empty;
			Collected = 0;
			Eta = double.NaN;
		}

		// the conditions change while the vessel is on rails: an eccentric orbit crosses altitudes and situations, any
		// orbit and any surface point goes through the shadow, buildings get upgraded
		bool PathVaries()
		{
			if (NeedsShadow || requires.Split(',').Any(t => t.Trim() == "Sunlight" || t.Trim().Contains("LevelMin"))) return true;
			bool flying = Ve.situation == Vessel.Situations.ORBITING || Ve.situation == Vessel.Situations.SUB_ORBITAL
				|| Ve.situation == Vessel.Situations.ESCAPING;
			return flying && Ve.orbit != null && Ve.orbit.eccentricity > 0.001;
		}

		// Unloaded, BackgroundWork re-checks the position-dependent conditions (situation, altitude, light) along the
		// orbit, so only what cannot change on rails (crew, orbit shape, facilities) has to hold at the moment of unloading.
		bool BackgroundPossible(List<string> unmet, bool staticOk, bool situationOk) =>
			!resetRequired && staticOk && (PathVaries() || (situationOk && unmet.Count == 0));

		public void FixedUpdate()
		{
			Collecting = false;
			if (!HighLogic.LoadedSceneIsFlight || ResearchAndDevelopment.Instance == null || Exp == null) return;
			double tick = Tick(ref lastTickUT);

			// pendingData normally grows by dataRate * dt per tick; a bigger step was delivered by BRP while unloaded
			double step = pendingData - lastPending;
			if (step > 10 * dataRate * tick + 1e-6)
				Debug.Log($"[RealisticScience] {Title} on {Ve.vesselName}: {Fmt.Size(pendingData)} of data delivered while unloaded (BRP)");
			lastPending = pendingData;

			bgActive = false;
			subjectDone = false;
			if (!Selected) return;

			Flush(); // e.g. data produced by BRP while unloaded
			if (UsesSupply) supplyText = Fmt.Supply(supply, supplyCapacity) + Loc.T(" left");
			if (UsesSupply && supply >= 0 && supply <= 1e-9 && pendingData <= 0) resetRequired = true;

			if (!running)
			{
				status = Loc.T("stopped");
				// the progress of a stopped experiment is shown too (what the archive already holds counts)
				if (Time.realtimeSinceStartup >= nextProgress)
				{
					nextProgress = Time.realtimeSinceStartup + 0.5f;
					if (SituationOk(out ExperimentSituations stoppedSit, out string stoppedBiome, out string stoppedDisplay, out string _))
						Progress(ResearchAndDevelopment.GetExperimentSubject(Exp, stoppedSit, Ve.mainBody, stoppedBiome, stoppedDisplay));
					else ClearProgress();
				}
				return;
			}
			double nowUT = Planetarium.GetUniversalTime();
			if (nowUT < resetUntil) { status = Loc.T("recovering, ") + Fmt.Time(resetUntil - nowUT) + Loc.T(" left"); Eta = double.NaN; return; }

			if (!SituationOk(out ExperimentSituations sit, out string biome, out string displayBiome, out string key))
			{
				status = Loc.T("not available here");
				ClearProgress();
				bgActive = BackgroundPossible(Unmet(out bool staticHere), staticHere, false);
				return;
			}
			if (key != currentKey || subjectID.Length == 0)
			{
				Flush(); // what is left of the old subject goes to the old subject
				currentKey = key;
				subjectID = ResearchAndDevelopment.GetExperimentSubject(Exp, sit, Ve.mainBody, biome, displayBiome).id;
			}
			ScienceSubject subject = ResearchAndDevelopment.GetSubjectByID(subjectID);
			if (subject == null) { status = Loc.T("no subject"); return; }
			double remaining = Progress(subject);

			List<string> unmet = Unmet(out bool staticOk);
			bool bgPossible = BackgroundPossible(unmet, staticOk, true);
			if (unmet.Count > 0) { status = Loc.T("blocked: ") + unmet[0]; bgActive = bgPossible; return; }
			bool needsShadow = NeedsShadow;

			if (resetRequired) { status = Loc.T("supplies used up, reset required (") + Loc.Terms(crewReset) + ")"; Eta = double.NaN; return; }
			if (remaining <= 1e-9)
			{
				Eta = 0;
				status = Loc.T("subject complete");
				subjectDone = true;
				bgActive = bgPossible && PathVaries(); // another subject along the path may be left
				if (unlockResourceSurvey && ResourceMap.Instance != null) ResourceMap.Instance.UnlockPlanet(Ve.mainBody.flightGlobalsIndex);
				return;
			}

			double room = Room(pendingData);
			double supplyMB = UsesSupply ? supply * TotalSize - pendingData : double.PositiveInfinity;
			dataCap = Math.Min(Math.Min(remaining, room), supplyMB);
			if (dataCap <= 0) { status = supplyMB <= 0 ? Loc.T("supplies used up") : Loc.T("no storage space"); return; }

			bgActive = bgPossible;
			if (needsShadow && !InShadow()) { status = Loc.T("waiting for shadow"); return; }

			double dt = tick;
			double frac = Consume(dt);
			if (frac <= 1e-9) { status = Loc.T("missing resources"); return; }

			Collecting = true;
			pendingData += Math.Min(dataRate * dt * frac, dataCap);
			Flush();
			lastPending = pendingData;
			status = (Loc.Ru ? $"{Collected:P0}, осталось {Fmt.Time(Eta)}" : $"{Collected:P0}, {Fmt.Time(Eta)} left") + (UsesSupply ? (Loc.Ru ? $", материалы: {Fmt.Supply(supply, supplyCapacity)}" : $", supplies {Fmt.Supply(supply, supplyCapacity)}") : "");
		}

		/// <summary>MB still to collect for the subject: whole size minus what is credited in R&amp;D and what sits on this vessel.</summary>
		public double Remaining(ScienceSubject subject)
		{
			double credited = subject.scienceCap > 0 ? subject.science / subject.scienceCap : 0;
			double onBoard = 0;
			foreach (Vessel holder in Holders())
				foreach (RealisticDrive d in RealisticDrive.On(holder))
				{
					foreach (DataFile f in d.files) if (f.subject == subject.id) onBoard += f.size;
					foreach (DataSample s in d.samples) if (s.subject == subject.id) onBoard += s.size;
				}
			return TotalSize * (1 - credited) - onBoard;
		}

		const double NearRange = 200; // m: a kerbal knows what the vessels around already hold

		// the vessel itself; for an EVA kerbal also the loaded vessels nearby, so it does not collect again
		// what its ship (or a neighbour) already stores
		IEnumerable<Vessel> Holders()
		{
			yield return Ve;
			if (part == null || part.FindModuleImplementing<KerbalEVA>() == null) yield break;

			Vector3d here = Ve.GetWorldPos3D();
			foreach (Vessel o in FlightGlobals.VesselsLoaded)
				if (o != Ve && Vector3d.Distance(here, o.GetWorldPos3D()) < NearRange) yield return o;
		}

		// MB that can still be written: samples only need a slot, files need free MB
		double Room(double already)
		{
			if (isSample) return RealisticDrive.On(Ve).Any(d => d.CanTake(subjectID, true)) ? double.PositiveInfinity : 0;
			return RealisticDrive.On(Ve).Sum(d => Math.Max(d.FreeData, 0)) - already;
		}

		// fraction of the step for which every input was available (inputs are drawn proportionally).
		// What is on board is checked first: drawing EC and only then finding the ore missing would burn the EC for nothing.
		double Consume(double dt)
		{
			double frac = 1;
			foreach (var kv in inputs)
			{
				double need = kv.Value * dt;
				if (need <= 0) continue;
				Ve.GetConnectedResourceTotals(PartResourceLibrary.Instance.GetDefinition(kv.Key).id, out double have, out double _);
				frac = Math.Min(frac, have / need);
			}
			if (frac <= 1e-9) return 0;

			double done = frac;
			foreach (var kv in inputs)
			{
				double need = kv.Value * dt;
				if (need <= 0) continue;
				done = Math.Min(done, part.RequestResource(kv.Key, need * frac) / need);
			}
			return done;
		}

		void Flush()
		{
			if (pendingData <= 0 || subjectID.Length == 0) return;
			ScienceSubject subject = ResearchAndDevelopment.GetSubjectByID(subjectID);
			if (subject == null) { pendingData = 0; return; }

			double sciencePerMB = subject.scienceCap / TotalSize;
			foreach (RealisticDrive d in RealisticDrive.On(Ve))
			{
				if (pendingData <= 0) break;
				double stored = isSample
					? d.AddSample(subjectID, subject.title, pendingData, pendingData * sciencePerMB)
					: d.AddFile(subjectID, subject.title, pendingData, pendingData * sciencePerMB);
				pendingData -= stored;
				if (UsesSupply) supply = Math.Max(supply - stored / TotalSize, 0);
			}
			if (pendingData < 1e-12) pendingData = 0;
		}

		bool SituationOk(out ExperimentSituations sit, out string biome, out string displayBiome, out string key)
		{
			sit = ScienceUtil.GetExperimentSituation(Ve);
			biome = string.Empty;
			displayBiome = string.Empty;
			if (Exp.BiomeIsRelevantWhile(sit))
			{
				biome = ScienceUtil.GetExperimentBiome(Ve.mainBody, Ve.latitude, Ve.longitude);
				displayBiome = ScienceUtil.GetBiomedisplayName(Ve.mainBody, biome);
			}
			key = $"{Ve.mainBody.name}/{sit}/{biome}";

			return Exp.IsAvailableWhile(sit, Ve.mainBody)
				&& (bodyAllowed.Length == 0 || BodyMatches(bodyAllowed, Ve.mainBody))
				&& (bodyNotAllowed.Length == 0 || !BodyMatches(bodyNotAllowed, Ve.mainBody));
		}

		/// <summary>
		/// Background: the subject this experiment writes to at one point of an unloaded vessel's path, null when it
		/// cannot work there (situation, body, altitude, light). The conditions that do not depend on the position
		/// were checked in flight (bgActive).
		/// </summary>
		public string SubjectAt(BackgroundWork.Sample s)
		{
			if (Exp == null || !Exp.IsAvailableWhile(s.sit, s.body)) return null;
			if (bodyAllowed.Length > 0 && !BodyMatches(bodyAllowed, s.body)) return null;
			if (bodyNotAllowed.Length > 0 && BodyMatches(bodyNotAllowed, s.body)) return null;

			foreach (string token in requires.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
			{
				string[] kv = token.Split(':');
				string name = kv[0].Trim();
				if (name == "Shadow" && !s.shadow) return null;
				if (name == "Sunlight" && s.shadow) return null;

				if (kv.Length != 2 || !double.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) continue;
				if (name == "AltitudeMin" && s.altitude < v) return null;
				if (name == "AltitudeMax" && s.altitude > v) return null;
				// buildings can be upgraded while the vessel is on rails
				if (name == "AstronautComplexLevelMin" && FacilityLevel(SpaceCenterFacility.AstronautComplex) < v) return null;
				if (name == "AdministrationLevelMin" && FacilityLevel(SpaceCenterFacility.Administration) < v) return null;
				if (name == "MissionControlLevelMin" && FacilityLevel(SpaceCenterFacility.MissionControl) < v) return null;
				if (name == "TrackingStationLevelMin" && FacilityLevel(SpaceCenterFacility.TrackingStation) < v) return null;
			}

			s.Biome(Exp, out string biome, out string displayBiome);
			return ResearchAndDevelopment.GetExperimentSubject(Exp, s.sit, s.body, biome, displayBiome).id;
		}

		static bool BodyMatches(string list, CelestialBody b)
		{
			CelestialBody home = FlightGlobals.GetHomeBody();
			bool isStar = b.referenceBody == b; // the sun is its own reference body
			foreach (string raw in list.Split(','))
			{
				switch (raw.Trim())
				{
					case "HomeBody": if (b == home) return true; break;
					case "HomeBodyAndMoons": if (b == home || b.referenceBody == home) return true; break;
					case "Suns": if (isStar) return true; break;
					case "Planets": if (!isStar && b.referenceBody != null && b.referenceBody.referenceBody == b.referenceBody) return true; break;
					case "Moons": if (!isStar && b.referenceBody != null && b.referenceBody.referenceBody != b.referenceBody) return true; break;
				}
			}
			return false;
		}

		List<string> Unmet() => Unmet(out bool _);

		/// <summary>
		/// every requirement that is not met right now (crew, orbit, altitude, facility levels...)
		/// </summary>
		/// <param name="staticOk">false when a requirement that stays the same on rails (crew, orbit shape, greenhouse) is unmet;
		/// altitude and sunlight change along the orbit, facility levels with upgrades</param>
		List<string> Unmet(out bool staticOk)
		{
			var unmet = new List<string>();
			staticOk = true;

			if (crew.Length > 0 && !CrewOk(out string crewIssue)) { unmet.Add(crewIssue); staticOk = false; }

			foreach (string token in requires.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
			{
				string[] kv = token.Split(':');
				string name = kv[0].Trim();

				// flag requirements (no value)
				if (name == "Greenhouse")
				{
					if (!HasGreenhouse()) { unmet.Add(Loc.T("a greenhouse on board")); staticOk = false; }
					continue;
				}
				if (name == "Sunlight")
				{
					if (InShadow()) unmet.Add(Loc.T("sunlight"));
					continue;
				}
				if (name == "Shadow") continue; // handled in FixedUpdate, see NeedsShadow

				if (kv.Length != 2 || !double.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) continue;

				bool ok = true;
				switch (name)
				{
					case "CrewMin": ok = Ve.GetCrewCount() >= v; break;
					case "AltitudeMin": ok = Ve.altitude >= v; break;
					case "AltitudeMax": ok = Ve.altitude <= v; break;
					case "OrbitMinInclination": ok = Ve.orbit.inclination >= v; break;
					case "OrbitMaxInclination": ok = Ve.orbit.inclination <= v; break;
					case "OrbitMinEccentricity": ok = Ve.orbit.eccentricity >= v; break;
					case "OrbitMaxEccentricity": ok = Ve.orbit.eccentricity <= v; break;
					case "AstronautComplexLevelMin": ok = FacilityLevel(SpaceCenterFacility.AstronautComplex) >= v; break;
					case "AdministrationLevelMin": ok = FacilityLevel(SpaceCenterFacility.Administration) >= v; break;
					case "MissionControlLevelMin": ok = FacilityLevel(SpaceCenterFacility.MissionControl) >= v; break;
					case "TrackingStationLevelMin": ok = FacilityLevel(SpaceCenterFacility.TrackingStation) >= v; break;
					// unknown keys are ignored (met)
				}
				if (ok) continue;
				unmet.Add(Loc.Terms(token.Trim()));
				if (!name.StartsWith("Altitude") && !name.EndsWith("LevelMin")) staticOk = false;
			}
			return unmet;
		}

		bool NeedsShadow => requires.Split(',').Any(t => t.Trim() == "Shadow");

		// occluded from the sun by any body between the vessel and the sun
		bool InShadow()
		{
			CelestialBody sun = Planetarium.fetch.Sun;
			Vector3d pos = Ve.GetWorldPos3D();
			Vector3d toSun = sun.position - pos;
			double dist = toSun.magnitude;
			Vector3d dir = toSun / dist;

			foreach (CelestialBody b in FlightGlobals.Bodies)
			{
				if (b == sun) continue;
				Vector3d toBody = b.position - pos;
				double along = Vector3d.Dot(toBody, dir);
				if (along <= 0 || along >= dist) continue;
				if (toBody.sqrMagnitude - along * along < b.Radius * b.Radius) return true;
			}
			return false;
		}

		int greenhouseCheckedParts = -1;
		bool hasGreenhouse;

		// "greenhouse" parts are recognised by name, title or tags containing greenhouse / hydroponic
		bool HasGreenhouse()
		{
			if (greenhouseCheckedParts == Ve.parts.Count) return hasGreenhouse;
			greenhouseCheckedParts = Ve.parts.Count;
			hasGreenhouse = Ve.parts.Any(p =>
			{
				string text = p.name + " " + p.partInfo?.title + " " + p.partInfo?.partConfig?.GetValue("tags");
				return text.IndexOf("greenhouse", StringComparison.OrdinalIgnoreCase) >= 0
					|| text.IndexOf("hydroponic", StringComparison.OrdinalIgnoreCase) >= 0;
			});
			return hasGreenhouse;
		}

		bool CrewOk(out string issue) => CrewOk(crew, out issue);

		bool CrewOk(string spec, out string issue) => CrewOk(spec, Ve, out issue);

		static bool CrewOk(string spec, Vessel on, out string issue)
		{
			issue = Loc.T("crew ") + Loc.Terms(spec);
			string[] p = spec.Split(':');
			string trait = p[0].Trim();
			int level = p.Length > 1 && int.TryParse(p[1], out int l) ? l : 0;
			bool any = trait.Equals("True", StringComparison.OrdinalIgnoreCase);

			foreach (ProtoCrewMember k in on.GetVesselCrew())
				if ((any || k.trait == trait) && k.experienceLevel >= level) return true;
			return false;
		}

		// 1-based level; sandbox has no upgradeable facilities, so everything is "max"
		static double FacilityLevel(SpaceCenterFacility f)
		{
			if (HighLogic.CurrentGame.Mode == Game.Modes.SANDBOX) return 99;
			int count = ScenarioUpgradeableFacilities.GetFacilityLevelCount(f);
			return 1 + Math.Round(ScenarioUpgradeableFacilities.GetFacilityLevel(f) * (count - 1));
		}

		internal static void Msg(string s) =>
			ScreenMessages.PostScreenMessage(s, 5f, ScreenMessageStyle.UPPER_CENTER);
	}
}
