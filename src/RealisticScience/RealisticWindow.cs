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
		static readonly string[] tabNames = { "Experiments", "Storage", "Laboratory", "Vessels", "Planner" };

		static bool visible;
		static int tab;
		static RealisticWindow instance;

		Rect rect = new Rect(120, 100, 700, 540);
		Vector2 scroll;
		object moving;                       // DataFile / DataSample being moved to another part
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
			instance = null;
			GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
			if (button != null && ApplicationLauncher.Instance != null) ApplicationLauncher.Instance.RemoveModApplication(button);
			ChooserPopup.Close();
		}

		void AddButton()
		{
			if (button != null || ApplicationLauncher.Instance == null) return;
			button = ApplicationLauncher.Instance.AddModApplication(
				() => visible = true, () => visible = false, null, null, null, null,
				ApplicationLauncher.AppScenes.FLIGHT | ApplicationLauncher.AppScenes.SPACECENTER | ApplicationLauncher.AppScenes.TRACKSTATION,
				Ui.Icon());
			if (visible) button.SetTrue(false);
		}

		void OnGUI()
		{
			ChooserPopup.OnGUI();
			if (!visible || (HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel == null)) return;
			GUI.skin = HighLogic.Skin;
			rect = GUILayout.Window(windowId, rect, Draw, string.Empty, GUILayout.MinWidth(700), GUILayout.MinHeight(540));
		}

		void Close()
		{
			visible = false;
			if (button != null) button.SetFalse(false);
		}

		void Draw(int id)
		{
			bool flight = HighLogic.LoadedSceneIsFlight;
			Vessel v = flight ? FlightGlobals.ActiveVessel : null;

			// title bar
			GUILayout.BeginHorizontal();
			GUILayout.Label("RealisticScience  <color=#c0c0c0>" + (flight ? v.vesselName : "science on vessels") + "</color>", Ui.Title);
			GUILayout.FlexibleSpace();
			if (GUILayout.Button("x", GUILayout.Width(24))) Close();
			GUILayout.EndHorizontal();

			if (flight) tab = GUILayout.Toolbar(tab, tabNames);

			// vertical scrolling only: long lines wrap instead
			scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
			switch (flight ? tab : TabVessels)
			{
				case TabExperiments: DrawExperiments(v); break;
				case TabStorage: DrawStorage(v); break;
				case TabVessels: DrawVessels(); break;
				case TabPlanner: DrawPlanner(v); break;
				default: DrawLaboratory(v); break;
			}
			GUILayout.EndScrollView();

			GUI.DragWindow(new Rect(0, 0, rect.width - 30, 24));
		}

		// ------------------------------------------------------------------ experiments
		void DrawExperiments(Vessel v)
		{
			List<RealisticExperiment> list = v.FindPartModulesImplementing<RealisticExperiment>().Where(e => e.Selected).ToList();
			if (list.Count == 0)
			{
				GUILayout.Label("No experiments installed. Choose them in the VAB: part menu, \"Experiments\".", Ui.Wrap);
				return;
			}

			GUILayout.BeginHorizontal();
			GUILayout.FlexibleSpace();
			if (GUILayout.Button("Start all", GUILayout.Width(90))) foreach (RealisticExperiment e in list) e.running = true;
			if (GUILayout.Button("Stop all", GUILayout.Width(90))) foreach (RealisticExperiment e in list) e.running = false;
			GUILayout.EndHorizontal();

			// identical modules (several goo canisters, ...) work on the same subject: one row per experiment
			foreach (var group in list.GroupBy(e => e.experimentID))
			{
				List<RealisticExperiment> g = group.ToList();
				RealisticExperiment first = g[0];
				bool running = g.Any(e => e.running);
				RealisticExperiment lead = g.Where(e => e.running).OrderBy(e => e.Eta).FirstOrDefault() ?? first;

				GUILayout.BeginVertical(HighLogic.Skin.box);

				GUILayout.BeginHorizontal();
				GUILayout.Label("<b>" + first.DisplayTitle + "</b>" + (g.Count > 1 ? "  <color=#9a9a9a>x" + g.Count + "</color>" : ""),
					Ui.Wrap, GUILayout.ExpandWidth(true));
				if (GUILayout.Button(running ? "Stop" : "Start", GUILayout.Width(64)))
					foreach (RealisticExperiment e in g) e.running = !running;
				GUILayout.EndHorizontal();

				string where = string.Join(", ", g.Select(e => e.part.partInfo.title).Distinct());
				GUILayout.Label("<color=#9a9a9a>" + where + (lead.SubjectTitle.Length > 0 ? " - " + lead.SubjectTitle : "") + "</color>", Ui.Wrap);

				GUILayout.BeginHorizontal();
				GUILayout.Label(running ? lead.status : "stopped", Ui.Wrap, GUILayout.Width(230));
				Ui.Bar(lead.Collected, running ? Ui.Green : Ui.Blue);
				GUILayout.Label(lead.Collected.ToString("P0"), Ui.Clip, GUILayout.Width(46));
				GUILayout.EndHorizontal();

				if (first.UsesSupply)
				{
					double left = g.Sum(e => System.Math.Max(e.supply, 0)), cap = g.Sum(e => e.supplyCapacity);
					GUILayout.BeginHorizontal();
					GUILayout.Label("Supplies: " + Fmt.Supply(left, cap) + " left", Ui.Clip, GUILayout.Width(230));
					Ui.Bar(left / cap, left / cap > 0.25 ? Ui.Blue : Ui.Orange);
					GUILayout.Label(((int)(left + 1e-9)) + " whole", Ui.Clip, GUILayout.Width(60));
					GUILayout.EndHorizontal();
				}

				List<RealisticExperiment> spent = g.Where(e => e.resetRequired).ToList();
				if (spent.Count > 0)
				{
					GUILayout.BeginHorizontal();
					GUILayout.Label("<color=#ffb030>Supplies used up: needs a reset by " + first.crewReset + " (or a working laboratory).</color>",
						Ui.Wrap, GUILayout.ExpandWidth(true));
					if (GUILayout.Button("Reset", GUILayout.Width(64)))
						foreach (RealisticExperiment e in spent) e.TryReset();
					GUILayout.EndHorizontal();
				}

				int working = g.Count(e => e.running);
				GUILayout.Label(
					"<color=#9a9a9a>whole subject: " + Fmt.Time(first.duration) + ", " + Fmt.Size(first.TotalSize) + ", "
					+ first.ecRate.ToString("F3") + " EC/s" + (first.TotalResources.Length > 0 ? ", total " + first.TotalResources : "") + (first.isSample ? ", sample" : "")
					+ (!double.IsNaN(lead.Eta) && lead.Eta > 0 ? (running ? "   ETA " : "   to go ") + Fmt.Time(lead.Eta / System.Math.Max(working, 1)) : "") + "</color>", Ui.Wrap);

				GUILayout.EndVertical();
			}

			// reconfiguration
			var configs = list.Select(e => e.part).Distinct().SelectMany(p => p.Modules.OfType<RealisticConfigure>()).ToList();
			if (configs.Count > 0)
			{
				Ui.Section("Reconfigure");
				if (!configs.First().CanChange)
					GUILayout.Label("<color=#ffb030>Needs a running laboratory with power and a scientist aboard.</color>", Ui.Wrap);
				foreach (RealisticConfigure c in configs)
				{
					GUILayout.BeginHorizontal();
					GUILayout.Label(c.part.partInfo.title + ": " + c.title + "  <b>" + c.Selection() + "</b>", Ui.Wrap, GUILayout.ExpandWidth(true));
					GUI.enabled = c.CanChange;
					if (GUILayout.Button("Change...", GUILayout.Width(90))) ChooserPopup.Open(c);
					GUI.enabled = true;
					GUILayout.EndHorizontal();
				}
			}
		}

		// ------------------------------------------------------------------ storage
		void DrawStorage(Vessel v)
		{
			List<RealisticDrive> drives = RealisticDrive.On(v).ToList();
			if (drives.Count == 0) { GUILayout.Label("No data storage on this vessel.", Ui.Wrap); return; }

			RealisticDrive.LinkInfo link = RealisticDrive.Link(v);
			double used = drives.Sum(d => d.Used);
			double total = drives.Sum(d => d.Capacity);
			bool unlimited = drives.Any(d => d.Unlimited);

			Ui.Section("Data   " + Fmt.Size(used)
				+ (unlimited || total <= 0 ? "" : " of " + Fmt.Size(total) + "  (" + System.Math.Max((total - used) / total, 0).ToString("P0") + " free)"));

			GUILayout.Label("Link: " + link.status + (link.rate > 0 ? ", " + Fmt.Rate(link.rate) : "")
				+ (link.queueMB > 0 && link.rate > 0 ? ", " + Fmt.Size(link.queueMB) + " queued, ETA " + Fmt.Time(link.queueMB / link.rate) : ""),
				Ui.Wrap);

			GUILayout.BeginHorizontal();
			bool auto = drives.All(d => d.autoSend);
			bool newAuto = GUILayout.Toggle(auto, "Auto-send new files", GUILayout.Width(190));
			if (newAuto != auto) foreach (RealisticDrive d in drives) d.autoSend = newAuto;
			GUILayout.FlexibleSpace();
			if (GUILayout.Button("Send all", GUILayout.Width(80)))
				foreach (RealisticDrive d in drives) foreach (DataFile f in d.files) f.send = true;
			if (GUILayout.Button("Hold all", GUILayout.Width(80)))
				foreach (RealisticDrive d in drives) foreach (DataFile f in d.files) f.send = false;
			GUILayout.EndHorizontal();

			bool any = false;
			foreach (RealisticDrive d in drives)
			{
				foreach (DataFile f in d.files.ToList())
				{
					any = true;
					GUILayout.BeginVertical(HighLogic.Skin.box);
					GUILayout.Label("<b>" + f.title + "</b>  <color=#9a9a9a>" + d.part.partInfo.title + "</color>", Ui.Wrap);
					GUILayout.BeginHorizontal();
					f.send = GUILayout.Toggle(f.send, "Send", GUILayout.Width(80));
					GUILayout.Label(Fmt.Size(f.size), Ui.Clip, GUILayout.Width(90));
					GUILayout.Label(Fmt.Science(f.science) + " sci", Ui.Clip, GUILayout.Width(70));
					GUILayout.Label(f.send && link.rate > 0 ? "ETA " + Fmt.Time(f.size / link.rate) : "", Ui.Clip, GUILayout.ExpandWidth(true));
					if (GUILayout.Button(moving == f ? "Cancel" : "Move", GUILayout.Width(64))) moving = moving == f ? null : (object)f;
					if (GUILayout.Button("x", GUILayout.Width(26))) d.files.Remove(f);
					GUILayout.EndHorizontal();
					if (moving == f)
					{
						DataFile file = f;
						RealisticDrive from = d;
						DrawMoveTargets(drives, d, t => { from.MoveFile(file, t); moving = null; });
					}
					GUILayout.EndVertical();
				}
			}
			if (!any) GUILayout.Label("<i>no files</i>", Ui.Grey);

			int slotsUsed = drives.Sum(d => d.samples.Count);
			bool slotsUnlimited = drives.Any(d => d.SlotCapacity == int.MaxValue);
			Ui.Section("Samples   " + slotsUsed + (slotsUnlimited ? "" : " of " + drives.Sum(d => d.SlotCapacity) + " slots"));

			any = false;
			double labRate = RealisticLab.VesselRate(v);
			foreach (RealisticDrive d in drives)
			{
				foreach (DataSample s in d.samples.ToList())
				{
					any = true;
					GUILayout.BeginVertical(HighLogic.Skin.box);
					GUILayout.Label("<b>" + s.title + "</b>  <color=#9a9a9a>" + d.part.partInfo.title + "</color>", Ui.Wrap);
					GUILayout.BeginHorizontal();
					s.analyze = GUILayout.Toggle(s.analyze, "Analyse", GUILayout.Width(80));
					GUILayout.Label(Fmt.Size(s.size), Ui.Clip, GUILayout.Width(90));
					GUILayout.Label(Fmt.Science(s.science) + " sci", Ui.Clip, GUILayout.Width(70));
					GUILayout.Label(s.analyze && labRate > 0 ? "ETA " + Fmt.Time(s.size / labRate) : "", Ui.Clip, GUILayout.ExpandWidth(true));
					if (GUILayout.Button(moving == s ? "Cancel" : "Move", GUILayout.Width(64))) moving = moving == s ? null : (object)s;
					if (GUILayout.Button("x", GUILayout.Width(26))) d.samples.Remove(s);
					GUILayout.EndHorizontal();
					if (moving == s)
					{
						DataSample sample = s;
						RealisticDrive from = d;
						DrawMoveTargets(drives, d, t => { from.MoveSample(sample, t); moving = null; });
					}
					GUILayout.EndVertical();
				}
			}
			if (!any) GUILayout.Label("<i>no samples</i>", Ui.Grey);

			DrawStockContainers(v);
		}

		// results in stock science containers: show them, let them be imported onto the drives
		void DrawStockContainers(Vessel v)
		{
			List<StockData.Item> stock = StockData.Items(v);
			if (stock.Count == 0) return;

			Ui.Section("Stock containers   " + stock.Count + " results");
			GUILayout.BeginHorizontal();
			GUILayout.Label("<color=#9a9a9a>Collected the stock way. Import puts them into this vessel's storage, " +
				"where they are sent (files) or analysed (samples) like the rest.</color>", Ui.Wrap, GUILayout.ExpandWidth(true));
			if (GUILayout.Button("Import all", GUILayout.Width(90))) StockData.ImportAll(v);
			GUILayout.EndHorizontal();

			foreach (StockData.Item i in stock)
			{
				GUILayout.BeginVertical(HighLogic.Skin.box);
				GUILayout.Label("<b>" + i.title + "</b>  <color=#9a9a9a>" + i.container.part.partInfo.title + "</color>", Ui.Wrap);
				GUILayout.BeginHorizontal();
				GUILayout.Label(i.sample ? "<color=#ffb030>sample</color>" : "file", Ui.Clip, GUILayout.Width(80));
				GUILayout.Label(Fmt.Size(i.size), Ui.Clip, GUILayout.Width(90));
				GUILayout.Label(i.Known ? Fmt.Science(i.science) + " sci" : "unknown subject", Ui.Clip, GUILayout.ExpandWidth(true));
				GUI.enabled = i.Known;
				if (GUILayout.Button("Import", GUILayout.Width(64))) StockData.Import(v, i);
				GUI.enabled = true;
				GUILayout.EndHorizontal();
				GUILayout.EndVertical();
			}
		}

		void DrawMoveTargets(List<RealisticDrive> drives, RealisticDrive from, System.Action<RealisticDrive> move)
		{
			GUILayout.Label("Move to:", Ui.Grey);
			foreach (RealisticDrive t in drives)
			{
				if (t == from) continue;
				string free = t.Unlimited ? "" : "   (" + Fmt.Size(t.FreeData) + " free)";
				if (GUILayout.Button(t.part.partInfo.title + free)) move(t);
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
				GUILayout.Label("No experiments installed.", Ui.Wrap);
				return;
			}

			GUILayout.Label("<color=#9a9a9a>At " + v.mainBody.bodyDisplayName.Replace("^N", "") + ", "
				+ v.situation.ToString().ToLowerInvariant().Replace('_', ' ') + ". What each installed experiment can do right here.</color>", Ui.Wrap);

			DrawPlanRows(list.GroupBy(e => e.experimentID).Select(g => new PlanRow { e = g.First(), group = g.ToList(), plan = g.First().Evaluate() }).ToList());

			if (eva.Count > 0)
			{
				Ui.Section("EVA: a kerbal has to leave the vessel");
				DrawPlanRows(eva.Select(e => new PlanRow { e = e, group = new List<RealisticExperiment>(), plan = e.EvaluateFor(v) }).ToList());
			}
		}

		class PlanRow
		{
			public RealisticExperiment e;
			public List<RealisticExperiment> group; // empty: cannot be started from here (EVA)
			public RealisticExperiment.Plan plan;
		}

		void DrawPlanRows(List<PlanRow> rows)
		{
			foreach (PlanRow r in rows.OrderBy(x => x.plan.CanRun ? 0 : x.plan.complete ? 2 : 1))
			{
				RealisticExperiment.Plan plan = r.plan;
				int count = System.Math.Max(r.group.Count, 1);
				string chip = plan.CanRun ? "<color=#80d060>can run here</color>"
					: plan.complete && plan.blockers.Count == 0 ? "<color=#9a9a9a>done here</color>"
					: "<color=#ffb030>blocked</color>";

				GUILayout.BeginVertical(HighLogic.Skin.box);
				GUILayout.BeginHorizontal();
				GUILayout.Label("<b>" + r.e.DisplayTitle + "</b>" + (count > 1 ? "  <color=#9a9a9a>x" + count + "</color>" : ""),
					Ui.Wrap, GUILayout.ExpandWidth(true));
				GUILayout.Label(chip, Ui.Clip, GUILayout.Width(110));
				if (r.group.Count > 0 && plan.CanRun)
				{
					bool running = r.group.Any(x => x.running);
					if (GUILayout.Button(running ? "Running" : "Start", GUILayout.Width(70)) && !running)
						foreach (RealisticExperiment e in r.group) e.running = true;
				}
				GUILayout.EndHorizontal();

				if (plan.subject.Length > 0)
					GUILayout.Label("<color=#9a9a9a>" + plan.subject + "</color>", Ui.Wrap);

				if (!plan.complete && plan.subject.Length > 0)
				{
					double rate = r.e.TotalSize / System.Math.Max(r.e.duration, 1) * count;
					GUILayout.Label("Left: " + Fmt.Science(plan.sciLeft) + " science, " + Fmt.Size(plan.mbLeft)
						+ (rate > 0 ? ", " + Fmt.Time(plan.mbLeft / rate) + " of work" : ""), Ui.Wrap);
				}
				else if (plan.complete)
					GUILayout.Label("Everything is collected for this subject.", Ui.Grey);

				if (r.e.UsesSupply && r.group.Count > 0)
					GUILayout.Label("Supplies: " + Fmt.Supply(r.group.Sum(x => x.supply), r.group.Sum(x => x.supplyCapacity)) + " left", Ui.Grey);

				foreach (string b in plan.blockers)
					GUILayout.Label("<color=#ffb030>- " + b + "</color>", Ui.Wrap);

				GUILayout.EndVertical();
			}
		}

		// ------------------------------------------------------------------ vessels (monitor)
		class VesselLine
		{
			public string name = string.Empty, where = string.Empty, lab = "no laboratory";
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
		}

		// v: the live vessel when there is one (flight, tracking station); in the space center only proto vessels exist
		static VesselLine Summarize(ProtoVessel pv, Vessel v)
		{
			var l = new VesselLine { name = pv.vesselName };
			int body = pv.orbitSnapShot != null ? pv.orbitSnapShot.ReferenceBodyIndex : -1;
			l.where = (body >= 0 && body < FlightGlobals.Bodies.Count ? FlightGlobals.Bodies[body].bodyDisplayName.Replace("^N", "") : "?")
				+ ", " + pv.situation.ToString().ToLowerInvariant().Replace('_', ' ');

			if (v != null && v.loaded)
			{
				l.name = v.vesselName;
				l.where = v.mainBody.bodyDisplayName.Replace("^N", "") + ", " + v.situation.ToString().ToLowerInvariant().Replace('_', ' ');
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
				if (labs.Count > 0) l.lab = labs.Any(x => x.Operational && x.running) ? "analysing" : labs.Any(x => x.running) ? "idle" : "off";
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
						l.lab = run ? "on" : "off";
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
			if (lines.Count == 0) { GUILayout.Label("No vessels with science equipment.", Ui.Wrap); return; }

			foreach (VesselLine l in lines)
			{
				GUILayout.BeginVertical(HighLogic.Skin.box);
				GUILayout.Label("<b>" + l.name + "</b>  <color=#9a9a9a>" + l.where + "</color>", Ui.Wrap);
				GUILayout.BeginHorizontal();
				GUILayout.Label("<color=" + (l.running > 0 ? "#80d060" : "#9a9a9a") + ">" + l.running + "/" + l.experiments + " running" + (l.done > 0 ? ", " + l.done + " done" : "") + "</color>", Ui.Clip, GUILayout.Width(170));
				GUILayout.Label("data " + Fmt.Size(l.used) + (l.unlimited || l.capacity <= 0 ? "" : " / " + Fmt.Size(l.capacity)), Ui.Clip, GUILayout.Width(190));
				GUILayout.Label(l.samples + " samples", Ui.Clip, GUILayout.Width(90));
				GUILayout.Label("lab: " + l.lab, Ui.Clip, GUILayout.Width(110));
				GUILayout.Label(l.queued > 0 ? Fmt.Size(l.queued) + " to send" : "", Ui.Clip, GUILayout.ExpandWidth(true));
				GUILayout.EndHorizontal();
				if (l.needReset > 0 || l.stock > 0)
					GUILayout.Label((l.needReset > 0 ? "<color=#ffb030>" + l.needReset + " need a reset</color>   " : "")
						+ (l.stock > 0 ? "<color=#9a9a9a>" + l.stock + " stock results in containers (import them in the Storage tab)</color>" : ""), Ui.Wrap);
				GUILayout.EndVertical();
			}
		}

		// ------------------------------------------------------------------ laboratory
		void DrawLaboratory(Vessel v)
		{
			List<RealisticLab> labs = v.FindPartModulesImplementing<RealisticLab>().ToList();
			if (labs.Count == 0)
			{
				GUILayout.Label("No laboratory on this vessel (a part with the stock science lab module is needed).", Ui.Wrap);
				return;
			}

			double rate = RealisticLab.VesselRate(v);
			Ui.Section("Laboratories" + (rate > 0 ? "   " + Fmt.Rate(rate) + " working" : ""));
			foreach (RealisticLab lab in labs)
			{
				GUILayout.BeginVertical(HighLogic.Skin.box);
				GUILayout.BeginHorizontal();
				GUILayout.Label("<b>" + lab.part.partInfo.title + "</b>", Ui.Wrap, GUILayout.ExpandWidth(true));
				if (GUILayout.Button(lab.running ? "Stop" : "Start", GUILayout.Width(64))) lab.running = !lab.running;
				GUILayout.EndHorizontal();

				string color = lab.Operational ? "#80d060" : "#ffb030";
				GUILayout.Label("<color=" + color + ">" + lab.Status + "</color>", Ui.Wrap);
				string staff = lab.requireScientist
					? ", scientists in this part: " + lab.part.protoModuleCrew.Count(k => k.trait == "Scientist")
					: "";
				GUILayout.Label("<color=#9a9a9a>" + Fmt.Rate(lab.EffectiveRate) + (lab.EffectiveRate > lab.analysisRate * 1.001 ? " (scientist bonus)" : "") + ", " + lab.ecRate.ToString("F2") + " EC/s" + staff + "</color>", Ui.Wrap);
				GUILayout.EndVertical();
			}

			Ui.Section("Samples to analyse");
			bool any = false;
			foreach (RealisticDrive d in RealisticDrive.On(v))
			{
				foreach (DataSample s in d.samples.ToList())
				{
					any = true;
					GUILayout.BeginVertical(HighLogic.Skin.box);
					GUILayout.Label("<b>" + s.title + "</b>  <color=#9a9a9a>" + d.part.partInfo.title + "</color>", Ui.Wrap);
					GUILayout.BeginHorizontal();
					s.analyze = GUILayout.Toggle(s.analyze, "Analyse", GUILayout.Width(80));
					GUILayout.Label(Fmt.Size(s.size), Ui.Clip, GUILayout.Width(90));
					GUILayout.Label(s.analyze && rate > 0 ? "ETA " + Fmt.Time(s.size / rate) : "", Ui.Clip, GUILayout.ExpandWidth(true));
					GUILayout.EndHorizontal();
					GUILayout.EndVertical();
				}
			}
			if (!any) GUILayout.Label("<i>no samples on board</i>", Ui.Grey);

			GUILayout.Space(6);
			GUILayout.Label("<color=#9a9a9a>Analysed samples become data files, which are then sent from the Storage tab. " +
				"A laboratory works on samples stored anywhere on the vessel.</color>", Ui.Wrap);
		}
	}

	[KSPAddon(KSPAddon.Startup.Flight, false)]
	public class RealisticWindowFlight : RealisticWindow { }

	[KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
	public class RealisticWindowSpaceCenter : RealisticWindow { }

	[KSPAddon(KSPAddon.Startup.TrackingStation, false)]
	public class RealisticWindowTrackingStation : RealisticWindow { }
}
