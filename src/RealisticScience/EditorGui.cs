using System.Collections.Generic;
using System.Linq;
using KSP.UI.Screens;
using UnityEngine;

namespace RealisticScience
{
	/// <summary>
	/// VAB/SPH: app launcher button + window with the science equipment of the ship being built:
	/// totals (experiments, storage, labs, setup mass and cost) and, per part, the chosen experiments with
	/// their numbers and a button to change them. Also draws the experiment chooser popup.
	/// </summary>
	[KSPAddon(KSPAddon.Startup.EditorAny, false)]
	public class EditorGui : MonoBehaviour
	{
		static bool visible;

		ApplicationLauncherButton button;
		Rect rect = new Rect(120, 100, 640, 520);
		Vector2 scroll;
		readonly int windowId = "RealisticScienceEditorWindow".GetHashCode();

		void Start()
		{
			if (ApplicationLauncher.Instance != null) AddButton();
			GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
		}

		void OnDestroy()
		{
			GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
			if (button != null && ApplicationLauncher.Instance != null) ApplicationLauncher.Instance.RemoveModApplication(button);
			ChooserPopup.Close();
		}

		void AddButton()
		{
			if (button != null || ApplicationLauncher.Instance == null) return;
			button = ApplicationLauncher.Instance.AddModApplication(
				() => visible = true, () => visible = false, null, null, null, null,
				ApplicationLauncher.AppScenes.VAB | ApplicationLauncher.AppScenes.SPH, Ui.Icon());
			if (visible) button.SetTrue(false);
		}

		void OnGUI()
		{
			ChooserPopup.OnGUI();
			if (!visible || EditorLogic.fetch == null || EditorLogic.fetch.ship == null) return;
			GUI.skin = HighLogic.Skin;
			rect = GUILayout.Window(windowId, rect, Draw, string.Empty, GUILayout.MinWidth(640), GUILayout.MinHeight(420));
		}

		void Close()
		{
			visible = false;
			if (button != null) button.SetFalse(false);
		}

		static void Metric(string title, string value)
		{
			GUILayout.BeginVertical(GUILayout.Width(145));
			GUILayout.Label(title, Ui.Wrap);
			GUILayout.Label("<b><color=#b4db78>" + value + "</color></b>", Ui.Wrap);
			GUILayout.EndVertical();
		}

		void Draw(int id)
		{
			GUILayout.BeginHorizontal();
			GUILayout.Label(Loc.T("RealisticScience  <color=#c0c0c0>ship science</color>"), Ui.Title);
			GUILayout.FlexibleSpace();
			if (GUILayout.Button("x", GUILayout.Width(24))) Close();
			GUILayout.EndHorizontal();

			List<Part> parts = EditorLogic.fetch.ship.parts
				.Where(p => p.Modules.OfType<RealisticExperiment>().Any() || p.Modules.OfType<RealisticDrive>().Any() || p.Modules.OfType<RealisticLab>().Any())
				.ToList();

			var experiments = parts.SelectMany(p => p.Modules.OfType<RealisticExperiment>()).Where(e => e.Selected).ToList();
			var drives = parts.SelectMany(p => p.Modules.OfType<RealisticDrive>()).ToList();
			var labs = parts.SelectMany(p => p.Modules.OfType<RealisticLab>()).ToList();
			double mass = experiments.Where(e => e.configureId.Length > 0).Sum(e => e.setupMass);
			double cost = experiments.Where(e => e.configureId.Length > 0).Sum(e => e.setupCost);

			GUILayout.BeginVertical(HighLogic.Skin.box);
			GUILayout.BeginHorizontal();
			Metric(Loc.T("Experiments"), experiments.Count + " (" + Loc.T("Types: ") + experiments.Select(e => e.experimentID).Distinct().Count() + ")");
			Metric(Loc.T("Storage"), drives.Any(d => d.Unlimited) ? Loc.T("unlimited") : Fmt.Size(drives.Sum(d => d.Capacity)));
			Metric(Loc.T("Sample slots"), drives.Any(d => d.SlotCapacity == int.MaxValue) ? Loc.T("unlimited") : drives.Sum(d => d.SlotCapacity).ToString());
			Metric(Loc.T("Laboratories"), labs.Count.ToString());
			GUILayout.EndHorizontal();
			GUILayout.Label(Loc.T("Experiment setups: +") + (mass * 1000).ToString("F0") + Loc.T(" kg, +") + cost.ToString("F0") + Loc.T(" funds")
				+ Loc.T("  <color=#9a9a9a>(with the technologies researched now)</color>"), Ui.Wrap);
			GUILayout.EndVertical();

			scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
			if (parts.Count == 0)
				GUILayout.Label(Loc.T("No science equipment on this ship yet."), Ui.Wrap);

			foreach (Part p in parts)
			{
				GUILayout.Space(6);
				GUILayout.Label("<b><color=#b4db78>" + p.partInfo.title + "</color></b>", Ui.Wrap);

				foreach (RealisticConfigure c in p.Modules.OfType<RealisticConfigure>())
				{
					GUILayout.BeginVertical(HighLogic.Skin.box);
					GUILayout.BeginHorizontal();
					var chosen = c.Candidates.Where(e => c.IsSelected(e.experimentID)).Select(e => e.DisplayTitle).ToList();
					GUILayout.Label(c.title + "  " + chosen.Count + " / " + c.slots
						+ (chosen.Count == 0 ? "  " + Loc.T("<color=#ffb030>nothing chosen</color>") : "\n" + string.Join(", ", chosen)), Ui.Wrap, GUILayout.ExpandWidth(true));
					if (GUILayout.Button(Loc.T("Change..."), GUILayout.Width(110))) ChooserPopup.Open(c);
					GUILayout.EndHorizontal();
					GUILayout.EndVertical();
				}

				foreach (RealisticExperiment e in p.Modules.OfType<RealisticExperiment>().Where(e => e.Selected))
				{
					GUILayout.BeginVertical(HighLogic.Skin.box);
					GUILayout.Label("<b>" + e.DisplayTitle + "</b>", Ui.Wrap);
					string line = "<color=#c0c0c0>" + Fmt.Time(e.duration) + ", " + Fmt.Size(e.TotalSize)
						+ ", " + e.ecRate.ToString("F2") + Loc.T(" EC/s") + (e.TotalResources.Length > 0 ? Loc.T(", total ") + e.TotalResources : "") + (e.isSample ? Loc.T(", sample") : "")
						+ (e.crew.Length > 0 ? Loc.T(", crew: ") + Loc.Terms(e.crew) : "") + "</color>";
					GUILayout.Label(line, Ui.Wrap);
					GUILayout.EndVertical();
				}

				foreach (RealisticDrive d in p.Modules.OfType<RealisticDrive>())
					GUILayout.Label("<color=#9a9a9a>" + d.title + ": " + (d.Unlimited ? Loc.T("unlimited") : Fmt.Size(d.Capacity))
						+ (d.SlotCapacity == int.MaxValue ? "" : ", " + d.SlotCapacity + Loc.T(" slots")) + "</color>", Ui.Wrap);

				foreach (RealisticLab l in p.Modules.OfType<RealisticLab>())
					GUILayout.Label(Loc.T("<color=#9a9a9a>Laboratory: ") + Fmt.Rate(l.analysisRate) + ", " + l.ecRate.ToString("F2") + Loc.T(" EC/s")
						+ (l.requireScientist ? Loc.T(", needs a scientist") : "") + "</color>", Ui.Wrap);

			}
			GUILayout.EndScrollView();

			GUI.DragWindow(new Rect(0, 0, rect.width - 30, 24));
		}
	}
}
