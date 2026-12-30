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

		void Draw(int id)
		{
			GUILayout.BeginHorizontal();
			GUILayout.Label("RealisticScience  <color=#c0c0c0>ship science</color>", Ui.Title);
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

			Ui.Section("Summary");
			GUILayout.Label(
				experiments.Count + " experiments installed (" + experiments.Select(e => e.experimentID).Distinct().Count() + " kinds), "
				+ labs.Count + " laboratories", Ui.Wrap);
			GUILayout.Label(
				"Storage: " + (drives.Any(d => d.Unlimited) ? "unlimited" : Fmt.Size(drives.Sum(d => d.Capacity)))
				+ ", " + drives.Where(d => d.SlotCapacity != int.MaxValue).Sum(d => d.SlotCapacity) + " sample slots"
				+ "  <color=#9a9a9a>(with the technologies researched now)</color>", Ui.Wrap);
			GUILayout.Label("Experiment setups: +" + (mass * 1000).ToString("F0") + " kg, +" + cost.ToString("F0") + " funds", Ui.Wrap);

			scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
			if (parts.Count == 0)
				GUILayout.Label("No science equipment on this ship yet.", Ui.Wrap);

			foreach (Part p in parts)
			{
				GUILayout.BeginVertical(HighLogic.Skin.box);
				GUILayout.Label("<b>" + p.partInfo.title + "</b>", Ui.Wrap);

				foreach (RealisticConfigure c in p.Modules.OfType<RealisticConfigure>())
				{
					GUILayout.BeginHorizontal();
					List<RealisticExperiment> chosen = c.Candidates.Where(e => c.IsSelected(e.experimentID)).ToList();
					GUILayout.Label(c.title + ": " + (chosen.Count == 0 ? "<color=#ffb030>nothing chosen</color>" : string.Join(", ", chosen.Select(e => e.DisplayTitle))),
						Ui.Wrap, GUILayout.ExpandWidth(true));
					if (GUILayout.Button("Change...", GUILayout.Width(90))) ChooserPopup.Open(c);
					GUILayout.EndHorizontal();
				}

				foreach (RealisticExperiment e in p.Modules.OfType<RealisticExperiment>().Where(e => e.Selected))
				{
					string line = "<b>" + e.DisplayTitle + "</b>  <color=#9a9a9a>" + Fmt.Time(e.duration) + ", " + Fmt.Size(e.TotalSize)
						+ ", " + e.ecRate.ToString("F2") + " EC/s" + (e.TotalResources.Length > 0 ? ", total " + e.TotalResources : "") + (e.isSample ? ", sample" : "")
						+ (e.crew.Length > 0 ? ", crew: " + e.crew : "") + "</color>";
					GUILayout.Label(line, Ui.Wrap);
				}

				foreach (RealisticDrive d in p.Modules.OfType<RealisticDrive>())
					GUILayout.Label("<color=#9a9a9a>" + d.title + ": " + (d.Unlimited ? "unlimited" : Fmt.Size(d.Capacity))
						+ (d.SlotCapacity == int.MaxValue ? "" : ", " + d.SlotCapacity + " slots") + "</color>", Ui.Wrap);

				foreach (RealisticLab l in p.Modules.OfType<RealisticLab>())
					GUILayout.Label("<color=#9a9a9a>Laboratory: " + Fmt.Rate(l.analysisRate) + ", " + l.ecRate.ToString("F2") + " EC/s"
						+ (l.requireScientist ? ", needs a scientist" : "") + "</color>", Ui.Wrap);

				GUILayout.EndVertical();
			}
			GUILayout.EndScrollView();

			GUI.DragWindow(new Rect(0, 0, rect.width - 30, 24));
		}
	}
}
