using System.Collections.Generic;
using System.Linq;
using KSP.UI.Screens;
using UnityEngine;

namespace RealisticScience
{
	/// <summary>
	/// Flight window (app launcher button), laid out like Kerbalism's file manager / monitor.
	/// In the space center and the tracking station the same button opens the vessels summary only.
	///   Experiments - status, subject progress and ETA of every installed experiment (identical ones grouped)
	///   Storage     - data files and samples per drive: send / analyse flags, move between parts, delete
	///   Laboratory  - every laboratory with its state and the reason it is idle, and the samples to analyse
	/// </summary>
	public abstract class RealisticWindow : MonoBehaviour
	{
		public const int TabExperiments = 0, TabStorage = 1, TabLaboratory = 2, TabVessels = 3, TabPlanner = 4;
		static readonly string[] tabNames = { Loc.T("Experiments"), Loc.T("Storage"), Loc.T("Laboratory"), Loc.T("Vessels"), Loc.T("Planner") };

		static bool visible;
		static int tab;
		static RealisticWindow instance;

		Rect rect = new Rect(120, 100, 700, 540);
		Vector2 scroll;
		object moving, deleting;
		Vessel storageVessel;

		void ClearStorageAction()
		{
			moving = deleting = null;
		}

		ApplicationLauncherButton button;
		readonly int windowId = "RealisticScienceWindow".GetHashCode();

		public static void Show(int tabIndex)
		{
			visible = true;
			tab = tabIndex;
			if (instance != null && instance.button != null) instance.button.SetTrue(false);
		}

		void Start()
		{
			instance = this;
			if (ApplicationLauncher.Instance != null) AddButton();
			GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
		}

		void OnDestroy()
		{
			LockSearch(false);
			instance = null;
			GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
			if (button != null && ApplicationLauncher.Instance != null) ApplicationLauncher.Instance.RemoveModApplication(button);
			ChooserPopup.Close();
		}

		void AddButton()
		{
			if (button != null || ApplicationLauncher.Instance == null) return;
			button = ApplicationLauncher.Instance.AddModApplication(
				() => visible = true, () => { visible = false; LockSearch(false); ClearStorageAction(); }, null, null, null, null,
				ApplicationLauncher.AppScenes.FLIGHT | ApplicationLauncher.AppScenes.SPACECENTER | ApplicationLauncher.AppScenes.TRACKSTATION,
				Ui.Icon());
			if (visible) button.SetTrue(false);
		}

		void OnGUI()
		{
			ChooserPopup.OnGUI();
			if (!visible || (HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel == null)) { LockSearch(false); return; }
			GUI.skin = HighLogic.Skin;
			rect = GUILayout.Window(windowId, rect, Draw, string.Empty, GUILayout.MinWidth(700), GUILayout.MinHeight(540));
		}

		void Close()
		{
			visible = false;
			LockSearch(false);
			ClearStorageAction();
			if (button != null) button.SetFalse(false);
		}

		void Draw(int id)
		{
			bool flight = HighLogic.LoadedSceneIsFlight;
			Vessel v = flight ? FlightGlobals.ActiveVessel : null;

			// title bar
			GUILayout.BeginHorizontal();
			GUILayout.Label("RealisticScience  <color=#c0c0c0>" + (flight ? v.vesselName : Loc.T("science on vessels")) + "</color>", Ui.Title);
			GUILayout.FlexibleSpace();
			if (GUILayout.Button("x", GUILayout.Width(24))) Close();
			GUILayout.EndHorizontal();

			if (flight) tab = GUILayout.Toolbar(tab, tabNames);
			if (!flight || tab != TabStorage || storageVessel != v) ClearStorageAction();

			if (!flight || tab == TabVessels) DrawVessels();
			else
			{
				LockSearch(false);
				scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
				switch (tab)
				{
					case TabExperiments: DrawExperiments(v); break;
					case TabStorage: DrawStorage(v); break;
					case TabPlanner: DrawPlanner(v); break;
					default: DrawLaboratory(v); break;
				}
				GUILayout.EndScrollView();
			}

			GUI.DragWindow(new Rect(0, 0, rect.width - 30, 24));
		}

		// ------------------------------------------------------------------ experiments
		void DrawExperiments(Vessel v)
		{
			List<RealisticExperiment> list = v.FindPartModulesImplementing<RealisticExperiment>().Where(e => e.Selected).ToList();
			if (list.Count == 0)
			{
				GUILayout.Label(Loc.T("No experiments installed. Choose them in the VAB: part menu, \"Experiments\"."), Ui.Wrap);
				return;
			}

			var groups = list.GroupBy(e => e.experimentID).Select(group => group.ToList()).ToList();
			int enabledCount = groups.Count(group => group.Any(e => e.running));
			GUILayout.Space(6);
			GUILayout.BeginHorizontal();
			GUILayout.Label($"{Loc.T("Enabled")}  {enabledCount} / {groups.Count}", Ui.Bold);
			GUILayout.FlexibleSpace();
			if (GUILayout.Button(Loc.T("Start all"), GUILayout.Width(136))) foreach (var e in list) e.running = true;
			if (GUILayout.Button(Loc.T("Stop all"), GUILayout.Width(146))) foreach (var e in list) e.running = false;
			GUILayout.EndHorizontal();

			foreach (var g in groups)
			{
				RealisticExperiment first = g[0];
				bool running = g.Any(e => e.running);
				// A blocked copy should neither hide an active one nor shorten its ETA.
				int working = g.Count(e => e.running && e.Collecting);
				var lead = g.FirstOrDefault(e => e.running && e.Collecting)
					?? g.FirstOrDefault(e => e.running && e.subjectDone)
					?? g.FirstOrDefault(e => e.running) ?? first;
				bool blocked = running && working == 0 && !lead.subjectDone;
				string tint = !running ? "#76baff" : blocked ? "#ffc365" : "#9ddb68";
				string state = !running ? Loc.T("stopped") : working > 0 ? Loc.T("Collecting data") : lead.status;

				GUILayout.Space(6);
				GUILayout.BeginVertical(Ui.ListItem);
				GUILayout.Space(4);
				GUILayout.BeginHorizontal();
				GUILayout.Label("<b>" + first.DisplayTitle + "</b>" + (g.Count > 1 ? "  <color=#b7c8d6>×" + g.Count + "</color>" : ""),
					Ui.Wrap, GUILayout.ExpandWidth(true));
				if (GUILayout.Button(running ? Loc.T("Stop") : Loc.T("Start"), GUILayout.Width(96)))
					foreach (var e in g) e.running = !running;
				GUILayout.EndHorizontal();

				string where = string.Join(", ", g.Select(e => e.part.partInfo.title).Distinct());
				GUILayout.Label("<color=#b7c8d6>" + where + (lead.SubjectTitle.Length > 0 ? " · " + lead.SubjectTitle : "") + "</color>", Ui.Wrap);

				GUILayout.BeginHorizontal();
				GUILayout.BeginVertical();
				GUILayout.Space(5);
				Ui.Bar(lead.Collected, !running ? Ui.Blue : blocked ? Ui.Orange : Ui.Green, 14);
				GUILayout.EndVertical();
				GUILayout.Label(lead.Collected.ToString("P0"), Ui.Bold, GUILayout.Width(58));
				GUILayout.EndHorizontal();

				string eta = !blocked && lead.Eta > 0 && !double.IsInfinity(lead.Eta)
					? (running ? Loc.T("   ETA ") : Loc.T("   to go ")) + Fmt.Time(lead.Eta / System.Math.Max(working, 1)) : "";
				GUILayout.BeginHorizontal();
				GUILayout.Label($"<color={tint}><b>{state}</b></color>{eta}", Ui.Wrap, GUILayout.ExpandWidth(true));
				string stats = Fmt.Time(first.duration) + " · " + Fmt.Size(first.TotalSize) + " · "
					+ first.ecRate.ToString("0.###") + Loc.T(" EC/s");
				GUILayout.Label("<color=#b7c8d6>" + stats + "</color>", Ui.ExperimentStats, GUILayout.Width(304));
				GUILayout.EndHorizontal();
				if (first.TotalResources.Length > 0 || first.isSample)
					GUILayout.Label((first.isSample ? Loc.T("Sample for lab analysis") : "")
						+ (first.TotalResources.Length > 0 ? "  " + Loc.T("Resources in total") + ": " + first.TotalResources : ""), Ui.Wrap);

				if (first.UsesSupply)
				{
					double left = g.Sum(e => System.Math.Max(e.supply, 0)), cap = g.Sum(e => e.supplyCapacity);
					GUILayout.BeginHorizontal();
					GUILayout.Label(Loc.T("Supplies: ") + Fmt.Supply(left, cap) + Loc.T(" left"), Ui.Wrap, GUILayout.Width(250));
					Ui.Bar(left / cap, left / cap > 0.25 ? Ui.Blue : Ui.Orange);
					GUILayout.Label(((int)(left + 1e-9)) + Loc.T(" whole"), Ui.Wrap, GUILayout.Width(76));
					GUILayout.EndHorizontal();
				}

				List<RealisticExperiment> spent = g.Where(e => e.resetRequired).ToList();
				if (spent.Count > 0)
				{
					GUILayout.BeginHorizontal();
					GUILayout.Label(Loc.T("<color=#ffb030>Supplies used up: needs a reset by ") + Loc.Terms(first.crewReset) + Loc.T(" (or a working laboratory).</color>"),
						Ui.Wrap, GUILayout.ExpandWidth(true));
					if (GUILayout.Button(Loc.T("Reset"), GUILayout.Width(136)))
						foreach (RealisticExperiment e in spent) e.TryReset();
					GUILayout.EndHorizontal();
				}

				GUILayout.Space(4);
				GUILayout.EndVertical();
			}

			// reconfiguration
			var configs = list.Select(e => e.part).Distinct().SelectMany(p => p.Modules.OfType<RealisticConfigure>()).ToList();
			if (configs.Count > 0)
			{
				Ui.Section(Loc.T("Reconfigure"));
				if (!configs.First().CanChange)
					GUILayout.Label(Loc.T("<color=#ffb030>Needs a running laboratory with power and a scientist aboard.</color>"), Ui.Wrap);
				foreach (RealisticConfigure c in configs)
				{
					GUILayout.BeginHorizontal(Ui.ListItem);
					GUILayout.Label(c.part.partInfo.title + ": " + c.title + "  <b>" + c.Selection() + "</b>", Ui.Wrap, GUILayout.ExpandWidth(true));
					GUI.enabled = c.CanChange;
					if (GUILayout.Button(Loc.T("Change..."), GUILayout.Width(90))) ChooserPopup.Open(c);
					GUI.enabled = true;
					GUILayout.EndHorizontal();
				}
			}
		}

		// ------------------------------------------------------------------ storage
		static void StorageMeter(string title, string amount, double used, double capacity, Color color, float width)
		{
			GUILayout.BeginVertical(GUILayout.Width(width));
			GUILayout.Label("<b>" + title + "</b>   " + amount, Ui.Wrap);
			if (!double.IsInfinity(capacity))
				Ui.Bar(capacity > 0 ? used / capacity : used > 0 ? 1 : 0, used > capacity ? Ui.Orange : color, 12);
			GUILayout.EndVertical();
		}

		void DrawStorage(Vessel v)
		{
			storageVessel = v;
			var drives = RealisticDrive.On(v).ToList();
			if (drives.Count == 0) { GUILayout.Label(Loc.T("No data storage on this vessel."), Ui.Wrap); return; }

			var link = RealisticDrive.Link(v);
			double used = drives.Sum(d => d.Used), total = drives.Sum(d => d.Capacity);
			int slotsUsed = drives.Sum(d => d.samples.Count);
			double slots = drives.Any(d => d.SlotCapacity == int.MaxValue)
				? double.PositiveInfinity : drives.Sum(d => (double)d.SlotCapacity);

			GUILayout.Space(8);
			GUILayout.BeginHorizontal();
			StorageMeter(Loc.T("Data"), Fmt.Size(used) + " / " + Fmt.Size(total), used, total, Ui.Blue, 388);
			GUILayout.Space(14);
			StorageMeter(Loc.T("Samples"), slotsUsed + " / " + (double.IsInfinity(slots) ? Loc.T("unlimited") : slots.ToString()),
				slotsUsed, slots, Ui.Green, 220);
			GUILayout.EndHorizontal();
			GUILayout.Space(6);

			GUILayout.BeginHorizontal();
			string color = link.rate > 0 ? "#9ddb68" : "#ffc365";
			GUILayout.Label("<color=" + color + ">" + Loc.T("Link: ") + link.status + "</color>"
				+ (link.rate > 0 ? " · " + Fmt.Rate(link.rate) : ""), Ui.Wrap, GUILayout.ExpandWidth(true));
			GUILayout.Label(Loc.T("Queued: ") + Fmt.Size(link.queueMB)
				+ (link.queueMB > 0 && link.rate > 0 ? " · " + Fmt.Time(link.queueMB / link.rate) : ""),
				Ui.ExperimentStats, GUILayout.Width(258));
			GUILayout.EndHorizontal();

			GUILayout.BeginHorizontal();
			bool auto = drives.All(d => d.autoSend);
			bool newAuto = GUILayout.Toggle(auto, Loc.T("Auto-send new files"), GUILayout.ExpandWidth(true));
			if (newAuto != auto) foreach (var d in drives) d.autoSend = newAuto;
			if (GUILayout.Button(Loc.T("Send all"), GUILayout.Width(136)))
				foreach (var d in drives) foreach (var f in d.files) f.send = true;
			if (GUILayout.Button(Loc.T("Hold all"), GUILayout.Width(164)))
				foreach (var d in drives) foreach (var f in d.files) f.send = false;
			GUILayout.EndHorizontal();

			int count = drives.Sum(d => d.files.Count);
			Ui.Section(Loc.T("Files") + " · " + count);
			if (count == 0) GUILayout.Label(Loc.T("<i>no files</i>"), Ui.Grey);
			foreach (var drive in drives)
				foreach (var file in drive.files.ToList())
					DrawStoredItem(drives, drive, file, null, link.rate);

			Ui.Section(Loc.T("Samples") + " · " + slotsUsed);
			if (slotsUsed == 0) GUILayout.Label(Loc.T("<i>no samples</i>"), Ui.Grey);
			double labRate = RealisticLab.VesselRate(v);
			foreach (var drive in drives)
				foreach (var sample in drive.samples.ToList())
					DrawStoredItem(drives, drive, null, sample, labRate);

			DrawStockContainers(v);
		}

		static void StorageHeading(string title, string part)
		{
			GUILayout.BeginHorizontal();
			GUILayout.Label("<b>" + title + "</b>", Ui.Wrap, GUILayout.ExpandWidth(true));
			GUILayout.Label("<color=#b7c8d6>" + part + "</color>", Ui.ExperimentStats, GUILayout.Width(220));
			GUILayout.EndHorizontal();
		}

		void DrawStoredItem(List<RealisticDrive> drives, RealisticDrive drive, DataFile file, DataSample sample, double rate)
		{
			object item = (object)file ?? sample;
			double size = file?.size ?? sample.size;
			double science = file?.science ?? sample.science;
			GUILayout.BeginVertical(Ui.ListItem);
			StorageHeading(file != null ? file.title : sample.title, drive.part.partInfo.title);
			GUILayout.BeginHorizontal();
			bool active = GUILayout.Toggle(file != null ? file.send : sample.analyze,
				file != null ? Loc.T("Send") : Loc.T("Analyse"), GUILayout.Width(116));
			if (file != null) file.send = active;
			else sample.analyze = active;
			GUILayout.Label(Fmt.Size(size) + " · " + Fmt.Science(science) + Loc.T(" sci"), Ui.Wrap, GUILayout.Width(166));
			string timing = rate > 0 ? "<color=#9ddb68>" + Fmt.Time(size / rate) + "</color>"
				: "<color=#ffc365>" + (file != null ? Loc.T("Waiting to send") : Loc.T("Waiting for lab")) + "</color>";
			GUILayout.Label(active ? timing : "", Ui.Wrap, GUILayout.ExpandWidth(true));
			if (GUILayout.Button(moving == item ? Loc.T("Cancel") : Loc.T("Move"), GUILayout.Width(110)))
			{
				deleting = null;
				moving = moving == item ? null : item;
			}
			if (GUILayout.Button(Loc.T("Delete"), GUILayout.Width(92)))
			{
				moving = null;
				deleting = item;
			}
			GUILayout.EndHorizontal();

			if (moving == item) DrawMoveTargets(drives, drive, file, sample);
			if (deleting == item)
			{
				GUILayout.BeginHorizontal();
				GUILayout.Label("<color=#ffbfb5>" + Loc.T("Delete permanently?") + "</color>", Ui.Wrap, GUILayout.ExpandWidth(true));
				if (GUILayout.Button(Loc.T("Cancel"), GUILayout.Width(100))) ClearStorageAction();
				if (GUILayout.Button(Loc.T("Confirm delete"), GUILayout.Width(132)))
				{
					if (file != null) drive.files.Remove(file);
					else drive.samples.Remove(sample);
					ClearStorageAction();
				}
				GUILayout.EndHorizontal();
			}
			GUILayout.EndVertical();
		}

		// results in stock science containers: show them, let them be imported onto the drives
		void DrawStockContainers(Vessel v)
		{
			List<StockData.Item> stock = StockData.Items(v);
			if (stock.Count == 0) return;

			Ui.Section(Loc.T("Stock containers   ") + stock.Count + Loc.T(" results"));
			GUILayout.BeginHorizontal();
			GUILayout.Label(Loc.T("<color=#9a9a9a>Collected the stock way. Import puts them into this vessel's storage, ") +
				Loc.T("where they are sent (files) or analysed (samples) like the rest.</color>"), Ui.Wrap, GUILayout.ExpandWidth(true));
			if (GUILayout.Button(Loc.T("Import all"), GUILayout.Width(172))) StockData.ImportAll(v);
			GUILayout.EndHorizontal();

			foreach (StockData.Item i in stock)
			{
				GUILayout.BeginVertical(Ui.ListItem);
				StorageHeading(i.title, i.container.part.partInfo.title);
				GUILayout.BeginHorizontal();
				GUILayout.Label(i.sample ? Loc.T("<color=#ffb030>sample</color>") : Loc.T("file"), Ui.Clip, GUILayout.Width(80));
				GUILayout.Label(Fmt.Size(i.size), Ui.Clip, GUILayout.Width(90));
				GUILayout.Label(i.Known ? Fmt.Science(i.science) + Loc.T(" sci") : Loc.T("unknown subject"), Ui.Wrap, GUILayout.ExpandWidth(true));
				GUI.enabled = i.Known;
				if (GUILayout.Button(Loc.T("Import"), GUILayout.Width(98))) StockData.Import(v, i);
				GUI.enabled = true;
				GUILayout.EndHorizontal();
				GUILayout.EndVertical();
			}
		}

		void DrawMoveTargets(List<RealisticDrive> drives, RealisticDrive from, DataFile file, DataSample sample)
		{
			if (drives.Count == 1) { GUILayout.Label(Loc.T("No other storage on board."), Ui.Wrap); return; }
			GUILayout.Label(Loc.T("Move to:"), Ui.Grey);
			foreach (var target in drives)
			{
				if (target == from) continue;
				bool fits = target.CanTake(file != null ? file.subject : sample.subject, sample != null);
				string detail;
				if (!fits) detail = Loc.T("No space");
				else if (file != null)
					detail = target.FreeData < file.size ? Loc.T("Partial transfer: ") + Fmt.Size(target.FreeData)
						: target.Unlimited ? Loc.T("unlimited") : Loc.T("Free: ") + Fmt.Size(target.FreeData);
				else if (target.samples.Any(x => x.subject == sample.subject)) detail = Loc.T("Merge samples");
				else detail = target.FreeSlots == int.MaxValue ? Loc.T("unlimited") : Loc.T("Free slots: ") + target.FreeSlots;
				GUILayout.BeginHorizontal();
				GUILayout.Label(target.part.partInfo.title + " · " + detail, Ui.Wrap, GUILayout.ExpandWidth(true));
				if (fits && GUILayout.Button(Loc.T("Move"), GUILayout.Width(110)))
				{
					if (file != null) from.MoveFile(file, target);
					else from.MoveSample(sample, target);
					ClearStorageAction();
				}
				GUILayout.EndHorizontal();
			}
		}

		// ------------------------------------------------------------------ planner
		// What could be done right here, right now: one block per installed experiment, runnable ones first.
		void DrawPlanner(Vessel v)
		{
			List<RealisticExperiment> list = v.FindPartModulesImplementing<RealisticExperiment>().Where(e => e.Selected).ToList();

			// experiments a kerbal of this vessel could run outside (they live on the EVA kerbal part, not on the vessel)
			var eva = new List<RealisticExperiment>();
			if (!v.isEVA && v.GetCrewCount() > 0)
			{
				AvailablePart kerbal = PartLoader.getPartInfoByName("kerbalEVA");
				if (kerbal != null && kerbal.partPrefab != null)
					eva = kerbal.partPrefab.FindModulesImplementing<RealisticExperiment>().Where(e => e.Valid).ToList();
			}

			if (list.Count == 0 && eva.Count == 0)
			{
				GUILayout.Label(Loc.T("No experiments installed."), Ui.Wrap);
				return;
			}

			GUILayout.Label(Loc.T("<color=#9a9a9a>At ") + v.mainBody.bodyDisplayName.Replace("^N", "") + ", "
				+ Loc.Term(v.situation.ToString()) + Loc.T(". What each installed experiment can do right here.</color>"), Ui.Wrap);

			var rows = list.GroupBy(e => e.experimentID).Select(g => new PlanRow {
				e = g.First(), group = g.ToList(), plan = g.First().Evaluate()
			}).ToList();
			int ready = rows.Count(r => r.State == PlanState.Ready);
			GUILayout.BeginHorizontal();
			GUILayout.Label(Loc.T("Ready to start") + ": " + ready + " / " + rows.Count, Ui.Wrap);
			readyOnly = GUILayout.Toggle(readyOnly, Loc.T("Ready only"));
			GUILayout.EndHorizontal();

			if (readyOnly && ready == 0) GUILayout.Label(Loc.T("No experiments ready."), Ui.Wrap);
			foreach (var section in rows.GroupBy(r => r.State).OrderBy(g => g.Key))
			{
				if (readyOnly && section.Key != PlanState.Ready) continue;
				string title = section.Key == PlanState.Ready ? Loc.T("Ready to start")
					: section.Key == PlanState.Running ? Loc.T("Running")
					: section.Key == PlanState.Blocked ? Loc.T("Unavailable") : Loc.T("Completed");
				Ui.Section(title + " · " + section.Count());
				DrawPlanRows(section.ToList());
			}

			if (!readyOnly && eva.Count > 0)
			{
				Ui.Section(Loc.T("EVA: a kerbal has to leave the vessel"));
				DrawPlanRows(eva.Select(e => new PlanRow { e = e, group = new List<RealisticExperiment>(), plan = e.EvaluateFor(v) }).ToList());
			}
		}

		bool readyOnly;
		enum PlanState { Ready, Running, Blocked, Completed }

		class PlanRow
		{
			public RealisticExperiment e;
			public List<RealisticExperiment> group; // empty: cannot be started from here (EVA)
			public RealisticExperiment.Plan plan;
			public PlanState State => plan.blockers.Count > 0 ? PlanState.Blocked
				: plan.complete ? PlanState.Completed
				: group.Any(x => x.running) ? PlanState.Running : PlanState.Ready;
		}

		void DrawPlanRows(List<PlanRow> rows)
		{
			foreach (PlanRow r in rows.OrderBy(x => x.plan.CanRun ? 0 : x.plan.complete ? 2 : 1))
			{
				RealisticExperiment.Plan plan = r.plan;
				int count = System.Math.Max(r.group.Count, 1);
				string chip = plan.CanRun ? Loc.T("<color=#80d060>can run here</color>")
					: plan.complete && plan.blockers.Count == 0 ? Loc.T("<color=#9a9a9a>done here</color>")
					: Loc.T("<color=#ffb030>blocked</color>");

				GUILayout.BeginVertical(Ui.ListItem);
				GUILayout.BeginHorizontal();
				GUILayout.Label("<b>" + r.e.DisplayTitle + "</b>" + (count > 1 ? "  <color=#9a9a9a>x" + count + "</color>" : ""),
					Ui.Wrap, GUILayout.ExpandWidth(true));
				if (r.group.Count == 0) GUILayout.Label(chip, Ui.Wrap, GUILayout.Width(120));
				else if (r.State == PlanState.Ready && GUILayout.Button(Loc.T("Start"), GUILayout.Width(100)))
					foreach (RealisticExperiment e in r.group) e.running = true;
				GUILayout.EndHorizontal();

				if (plan.subject.Length > 0)
					GUILayout.Label("<color=#9a9a9a>" + plan.subject + "</color>", Ui.Wrap);

				if (!plan.complete && plan.subject.Length > 0)
				{
					double rate = r.e.TotalSize / System.Math.Max(r.e.duration, 1) * count;
					GUILayout.Label(Loc.T("Left: ") + Fmt.Science(plan.sciLeft) + Loc.T(" science, ") + Fmt.Size(plan.mbLeft)
						+ (rate > 0 ? ", " + Fmt.Time(plan.mbLeft / rate) + Loc.T(" of work") : ""), Ui.Wrap);
				}
				else if (plan.complete)
					GUILayout.Label(Loc.T("Everything is collected for this subject."), Ui.Grey);

				if (!plan.complete && r.e.ecRate > 0)
					GUILayout.Label((r.e.ecRate * count).ToString("F2") + Loc.T(" EC/s"), Ui.Grey);

				if (r.e.UsesSupply && r.group.Count > 0)
					GUILayout.Label(Loc.T("Supplies: ") + Fmt.Supply(r.group.Sum(x => x.supply), r.group.Sum(x => x.supplyCapacity)) + Loc.T(" left"), Ui.Grey);

				foreach (string b in plan.blockers)
					GUILayout.Label("<color=#ffb030>- " + b + "</color>", Ui.Wrap);

				GUILayout.EndVertical();
			}
		}

		// ------------------------------------------------------------------ vessels (monitor)
		class VesselLine
		{
			public string name = string.Empty, body = "?", situation = string.Empty, lab = Loc.T("no laboratory");
			public int experiments, running, done, samples, needReset, stock;
			public bool eva;
			// experimentID -> 0 stopped, 1 running but done (nothing left to collect), 2 working; identical experiments on several parts count once, the most active wins
			public readonly Dictionary<string, int> kinds = new Dictionary<string, int>();
			public void Add(string id, bool run, bool done)
			{
				int s = !run ? 0 : done ? 1 : 2;
				kinds[id] = kinds.TryGetValue(id, out int was) ? System.Math.Max(was, s) : s;
			}
			public void Count() { experiments = kinds.Count; running = kinds.Values.Count(s => s == 2); done = kinds.Values.Count(s => s == 1); }
			public double used, capacity, queued;
			public bool unlimited;
			public bool Full => !unlimited && capacity > 0 && used >= capacity;
			public bool Attention => Full || needReset > 0 || stock > 0;
		}

		// v: the live vessel when there is one (flight, tracking station); in the space center only proto vessels exist
		static VesselLine Summarize(ProtoVessel pv, Vessel v)
		{
			var l = new VesselLine { name = pv.vesselName };
			int body = pv.orbitSnapShot != null ? pv.orbitSnapShot.ReferenceBodyIndex : -1;
			l.body = (body >= 0 && body < FlightGlobals.Bodies.Count ? FlightGlobals.Bodies[body].bodyDisplayName.Replace("^N", "") : "?");
			l.situation = Loc.Term(pv.situation.ToString());

			if (v != null && v.loaded)
			{
				l.name = v.vesselName;
				l.body = v.mainBody.bodyDisplayName.Replace("^N", "");
				l.situation = Loc.Term(v.situation.ToString());
				foreach (RealisticExperiment e in v.FindPartModulesImplementing<RealisticExperiment>().Where(e => e.Selected))
				{
					l.Add(e.experimentID, e.running, e.subjectDone);
					if (e.resetRequired) l.needReset++;
				}
				l.Count();
				l.stock = StockData.Items(v).Count;
				foreach (RealisticDrive d in RealisticDrive.On(v))
				{
					l.used += d.Used;
					l.capacity += d.Capacity;
					l.unlimited |= d.Unlimited;
					l.samples += d.samples.Count;
					l.queued += d.files.Where(f => f.send).Sum(f => f.size);
				}
				var labs = v.FindPartModulesImplementing<RealisticLab>().ToList();
				if (labs.Count > 0) l.lab = labs.Any(x => x.CurrentRate > 0 && x.running) ? Loc.T("analysing") : labs.Any(x => x.running) ? Loc.T("idle") : Loc.T("off");
				return l;
			}

			foreach (ProtoPartSnapshot p in pv.protoPartSnapshots)
			{
				Part prefab = p.partInfo != null ? p.partInfo.partPrefab : null;
				foreach (var kv in BackgroundWork.Installed(p))
				{
					bool run = false, reset = false, finished = false;
					kv.Key.moduleValues.TryGetValue("running", ref run);
					kv.Key.moduleValues.TryGetValue("resetRequired", ref reset);
					kv.Key.moduleValues.TryGetValue("subjectDone", ref finished);
					l.Add(kv.Value.experimentID, run, finished);
					if (reset) l.needReset++;
				}

				foreach (ProtoPartModuleSnapshot m in p.modules)
				{
					if (m.moduleName == nameof(ModuleScienceContainer))
						l.stock += m.moduleValues.GetNodes("ScienceData").Length;
					else if (m.moduleName == nameof(RealisticDrive))
					{
						RealisticDrive drive = prefab != null ? prefab.FindModuleImplementing<RealisticDrive>() : null;
						if (drive != null) { l.capacity += drive.Capacity; l.unlimited |= drive.Unlimited; }
						foreach (ConfigNode f in m.moduleValues.GetNodes("FILE"))
						{
							double size = 0;
							bool send = false;
							f.TryGetValue("size", ref size);
							f.TryGetValue("send", ref send);
							l.used += size;
							if (send) l.queued += size;
						}
						l.samples += m.moduleValues.GetNodes("SAMPLE").Length;
					}
					else if (m.moduleName == nameof(RealisticLab))
					{
						bool run = false;
						m.moduleValues.TryGetValue("running", ref run);
						if (run || l.lab == Loc.T("no laboratory")) l.lab = run ? Loc.T("on") : Loc.T("off");
					}
				}
			}
			l.Count();
			return l;
		}

		void DrawVessels()
		{
			// flight / tracking station: the live vessels (their proto vessels are current); space center: the saved state
			IEnumerable<KeyValuePair<ProtoVessel, Vessel>> all = HighLogic.LoadedSceneIsFlight || HighLogic.LoadedScene == GameScenes.TRACKSTATION
				? FlightGlobals.Vessels.Where(x => x.protoVessel != null).Select(x => new KeyValuePair<ProtoVessel, Vessel>(x.protoVessel, x))
				: HighLogic.CurrentGame.flightState.protoVessels.Select(x => new KeyValuePair<ProtoVessel, Vessel>(x, null));
			var lines = all
				.Where(kv => kv.Key.vesselType != VesselType.Debris && kv.Key.vesselType != VesselType.Flag && kv.Key.vesselType != VesselType.SpaceObject
					&& kv.Key.protoPartSnapshots.Any(p => p.modules.Any(m => m.moduleName == nameof(RealisticExperiment) || m.moduleName == nameof(RealisticDrive))))
				.Select(kv =>
				{
					VesselLine l = Summarize(kv.Key, kv.Value);
					l.eva = kv.Key.vesselType == VesselType.EVA;
					return l;
				})
				// only vessels where science can be done (a kerbal outside always could: not counted), or with data
				// left to send / samples left to analyse
				.Where(l => (l.experiments > 0 && !l.eva) || l.used > 0 || l.samples > 0 || l.stock > 0).ToList();
			GUILayout.BeginHorizontal();
			FleetMetric(Loc.T("Vessels"), lines.Count.ToString());
			FleetMetric(Loc.T("Attention"), lines.Count(l => l.Attention).ToString());
			FleetMetric(Loc.T("To send"), Fmt.Size(lines.Sum(l => l.queued)));
			FleetMetric(Loc.T("Samples"), lines.Sum(l => l.samples).ToString());
			GUILayout.EndHorizontal();

			GUILayout.BeginHorizontal();
			int filter = GUILayout.Toolbar(fleetFilter, fleetFilters);
			bool grouped = GUILayout.Toggle(groupByBody, Loc.T("Group by body"), GUILayout.Width(188));
			GUILayout.EndHorizontal();
			GUILayout.BeginHorizontal();
			GUILayout.Label(Loc.T("Vessel or body"), Ui.Wrap, GUILayout.Width(170));
			GUI.SetNextControlName(SearchKey);
			string query = GUILayout.TextField(fleetQuery, 128, GUILayout.ExpandWidth(true));
			bool focused = GUI.GetNameOfFocusedControl() == SearchKey;
			if (GUILayout.Button(Loc.T("Clear"), GUILayout.Width(106)))
			{
				query = "";
				filter = 0;
				GUI.FocusControl(null);
				focused = false;
			}
			if (focused && Event.current.type == EventType.KeyDown &&
				(Event.current.keyCode == KeyCode.Escape || Event.current.keyCode == KeyCode.Return))
			{
				GUI.FocusControl(null);
				focused = false;
				Event.current.Use();
			}
			LockSearch(focused);
			GUILayout.EndHorizontal();
			if (filter != fleetFilter || grouped != groupByBody || query != fleetQuery) fleetScroll = Vector2.zero;
			fleetFilter = filter;
			groupByBody = grouped;
			fleetQuery = query;
			string term = query.Trim();
			var matches = lines.Where(l => (filter == 0 || (filter == 1 && l.Attention)
				|| (filter == 2 && l.queued > 0) || (filter == 3 && l.samples > 0))
				&& (l.name.IndexOf(term, System.StringComparison.OrdinalIgnoreCase) >= 0
					|| l.body.IndexOf(term, System.StringComparison.OrdinalIgnoreCase) >= 0)).ToList();

			fleetScroll = GUILayout.BeginScrollView(fleetScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
			if (matches.Count == 0)
				GUILayout.Label(lines.Count == 0 ? Loc.T("No vessels with science equipment.") : Loc.T("No matches. Change the filter or search."), Ui.Wrap);
			else if (grouped)
			{
				foreach (var group in matches.GroupBy(l => l.body).OrderBy(g => g.Key))
				{
					Ui.Section(group.Key + " · " + group.Count(), celestialBody: true);
					foreach (var line in group) DrawVesselLine(line, true);
				}
			}
			else foreach (var line in matches) DrawVesselLine(line, false);
			GUILayout.EndScrollView();
		}

		const string SearchKey = "RealisticScienceFleetSearch";
		static readonly string[] fleetFilters = { Loc.T("All"), Loc.T("Attention"), Loc.T("To send"), Loc.T("Samples") };
		static bool groupByBody;
		int fleetFilter;
		string fleetQuery = "";
		bool searchLocked;
		Vector2 fleetScroll;

		void LockSearch(bool value)
		{
			if (searchLocked == value) return;
			if (value) InputLockManager.SetControlLock(ControlTypes.KEYBOARDINPUT, SearchKey);
			else InputLockManager.RemoveControlLock(SearchKey);
			searchLocked = value;
		}

		static void FleetMetric(string label, string value)
		{
			GUILayout.BeginVertical(GUILayout.Width(146));
			GUILayout.Label(label, Ui.Wrap);
			GUILayout.Label(value, Ui.Bold);
			GUILayout.EndVertical();
		}

		static void DrawVesselLine(VesselLine l, bool grouped)
		{
			GUILayout.Space(5);
			GUILayout.BeginVertical(Ui.ListItem);
			StorageHeading(l.name, grouped ? l.situation : l.body + " · " + l.situation);
			GUILayout.BeginHorizontal();
			GUILayout.Label(Loc.T("Enabled") + ": " + (l.running + l.done) + " / " + l.experiments, Ui.Wrap, GUILayout.Width(172));
			string limit = l.unlimited ? Loc.T("unlimited") : Fmt.Size(l.capacity);
			GUILayout.Label(Fmt.Size(l.used) + (l.capacity > 0 || l.unlimited ? " / " + limit : ""), Ui.Wrap, GUILayout.ExpandWidth(true));
			GUILayout.Label(Loc.T("To send") + ": " + Fmt.Size(l.queued), Ui.ExperimentStats, GUILayout.Width(194));
			GUILayout.EndHorizontal();
			if (!l.unlimited && l.capacity > 0) Ui.Bar(l.used / l.capacity, l.Full ? Ui.Orange : Ui.Blue, 9);
			GUILayout.BeginHorizontal();
			GUILayout.Label(Loc.T("Completed") + ": " + l.done + " · " + Loc.T("Samples") + ": " + l.samples, Ui.Wrap, GUILayout.ExpandWidth(true));
			GUILayout.Label(Loc.T("Laboratory") + ": " + l.lab, Ui.ExperimentStats, GUILayout.Width(260));
			GUILayout.EndHorizontal();
			if (l.Attention)
			{
				var issues = new List<string>();
				if (l.Full) issues.Add(Loc.T("Storage full"));
				if (l.needReset > 0) issues.Add(Loc.T("Reset needed") + ": " + l.needReset);
				if (l.stock > 0) issues.Add(Loc.T("Import from containers") + ": " + l.stock);
				GUILayout.Label("<color=#ffc365>" + string.Join(" · ", issues) + "</color>", Ui.Wrap);
			}
			GUILayout.EndVertical();
		}

		// ------------------------------------------------------------------ laboratory
		void DrawLaboratory(Vessel v)
		{
			List<RealisticLab> labs = v.FindPartModulesImplementing<RealisticLab>().ToList();
			if (labs.Count == 0)
			{
				GUILayout.Label(Loc.T("No laboratory on this vessel (a part with the stock science lab module is needed)."), Ui.Wrap);
				return;
			}

			var drives = RealisticDrive.On(v).ToList();
			int count = drives.Sum(d => d.samples.Count);
			double queued = drives.Sum(d => d.samples.Where(x => x.analyze).Sum(x => x.size));
			double rate = queued > 0 ? labs.Where(l => l.running).Sum(l => l.CurrentRate) : 0;
			string eta = queued <= 0 ? "—" : rate > 0 ? Fmt.Time(queued / rate) : Loc.T("Paused");

			GUILayout.Space(8);
			GUILayout.BeginHorizontal();
			LabMetric(Loc.T("Analysis rate"), Fmt.Rate(rate), rate > 0 ? "#9ddb68" : "#b7c8d6");
			LabMetric(Loc.T("Queued"), Fmt.Size(queued));
			LabMetric(Loc.T("Queue ETA"), eta, queued > 0 && rate == 0 ? "#ffc365" : "#e8eef4");
			GUILayout.EndHorizontal();

			Ui.Section(Loc.T("Samples") + " · " + count);
			if (count == 0) GUILayout.Label(Loc.T("<i>no samples on board</i>"), Ui.Grey);

			// Follow RealisticLab.Apply's drive and sample order. ETA includes earlier samples.
			double ahead = 0;
			foreach (var drive in drives)
			{
				foreach (var sample in drive.samples)
				{
					GUILayout.BeginVertical(Ui.ListItem);
					GUILayout.BeginHorizontal();
					LabText("<b>" + sample.title + "</b>", 412);
					LabText("<color=#b7c8d6>" + drive.part.partInfo.title + "</color>", 190, Ui.ExperimentStats);
					GUILayout.EndHorizontal();

					GUILayout.BeginHorizontal();
					sample.analyze = GUILayout.Toggle(sample.analyze, Loc.T("Analyse"), GUILayout.Width(108));
					GUILayout.Label(Fmt.Size(sample.size), Ui.Wrap, GUILayout.Width(132));
					bool current = sample.analyze && ahead == 0 && rate > 0;
					string state = Loc.T("Not selected");
					string color = "#b7c8d6";
					if (sample.analyze)
					{
						ahead += sample.size;
						state = rate <= 0 ? Loc.T("Paused") :
							(current ? Loc.T("In progress") : Loc.T("Queued")) + " · " + Fmt.Time(ahead / rate);
						color = rate <= 0 ? "#ffc365" : current ? "#9ddb68" : "#e8eef4";
					}
					GUILayout.Label($"<color={color}>{state}</color>", Ui.ExperimentStats, GUILayout.ExpandWidth(true));
					GUILayout.EndHorizontal();
					GUILayout.EndVertical();
					GUILayout.Space(3);
				}
			}

			Ui.Section(Loc.T("Laboratories"));
			for (int i = 0; i < labs.Count; i += 2)
			{
				GUILayout.BeginHorizontal();
				DrawLabModule(labs[i], i, labs.Count);
				if (i + 1 < labs.Count) DrawLabModule(labs[i + 1], i + 1, labs.Count);
				GUILayout.EndHorizontal();
			}
			GUILayout.Space(6);
			GUILayout.Label(Loc.T("Times include earlier samples. Send completed files from Storage."), Ui.Wrap);
		}

		// Reserve the full wrapped height before laying out controls on the next line.
		static void LabText(string text, float width, GUIStyle style = null)
		{
			style = style ?? Ui.Wrap;
			float height = Mathf.Ceil(style.CalcHeight(new GUIContent(text), width));
			GUILayout.Label(text, style, GUILayout.Width(width), GUILayout.Height(height));
		}

		static void LabMetric(string label, string value, string color = "#e8eef4")
		{
			GUILayout.BeginVertical(GUILayout.Width(198));
			LabText("<color=#b7c8d6>" + label + "</color>", 194);
			LabText($"<b><color={color}>{value}</color></b>", 194);
			GUILayout.EndVertical();
		}

		static void DrawLabModule(RealisticLab lab, int index, int count)
		{
			float width = count == 1 ? 612 : 302;
			GUILayout.BeginVertical(Ui.ListItem, GUILayout.Width(width));
			GUILayout.BeginHorizontal();
			string name = lab.part.partInfo.title + (count > 1 ? " · " + (index + 1) : "");
			LabText("<b>" + name + "</b>", width - 122);
			if (GUILayout.Button(lab.running ? Loc.T("Stop") : Loc.T("Start"), GUILayout.Width(88)))
				lab.running = !lab.running;
			GUILayout.EndHorizontal();
			string color = !lab.running ? "#b7c8d6" : lab.CurrentRate > 0 ? "#9ddb68" : "#ffc365";
			string staff = lab.requireScientist ? " · " + Loc.T("Scientists: ")
				+ lab.part.protoModuleCrew.Count(k => k.trait == "Scientist") : "";
			LabText($"<color={color}>{lab.Status}</color>{staff}", width - 24);
			double rate = lab.EffectiveRate;
			string stats = Fmt.Rate(rate) + " · " + lab.ecRate.ToString("0.##") + Loc.T(" EC/s")
				+ (rate > lab.analysisRate * 1.001 ? Loc.T(" (scientist bonus)") : "");
			LabText("<color=#b7c8d6>" + stats + "</color>", width - 24);
			GUILayout.EndVertical();
		}
	}

	[KSPAddon(KSPAddon.Startup.Flight, false)]
	public class RealisticWindowFlight : RealisticWindow { }

	[KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
	public class RealisticWindowSpaceCenter : RealisticWindow { }

	[KSPAddon(KSPAddon.Startup.TrackingStation, false)]
	public class RealisticWindowTrackingStation : RealisticWindow { }
}
