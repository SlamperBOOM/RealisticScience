using System.Linq;
using UnityEngine;

namespace RealisticScience
{
	/// <summary>
	/// Experiment selection window, like Kerbalism's setup dialog: every candidate with its data size, duration,
	/// electric charge, situations and conditions, and buttons to put it into a slot.
	/// Drawn from OnGUI of EditorGui (VAB/SPH) and RealisticWindow (flight).
	/// </summary>
	public static class ChooserPopup
	{
		static RealisticConfigure target;
		static Rect rect = new Rect(260, 90, 560, 560);
		static Vector2 scroll;
		static readonly int windowId = "RealisticScienceChooser".GetHashCode();

		public static bool IsOpen => target != null;

		public static void Open(RealisticConfigure c) { target = c; scroll = Vector2.zero; }

		public static void Close() => target = null;

		public static void OnGUI()
		{
			if (target == null) return;
			if (target.part == null) { target = null; return; }
			GUI.skin = HighLogic.Skin;
			rect = GUILayout.Window(windowId, rect, Draw, string.Empty);
		}

		static void Draw(int id)
		{
			RealisticConfigure c = target;
			GUILayout.BeginHorizontal();
			GUILayout.Label($"{c.title}: {c.part.partInfo.title}", Ui.Title);
			GUILayout.FlexibleSpace();
			if (GUILayout.Button("x", GUILayout.Width(24))) { target = null; GUI.DragWindow(); return; }
			GUILayout.EndHorizontal();

			bool canChange = c.CanChange;
			if (!canChange)
				GUILayout.Label("<color=#ffb030>A laboratory with power and a scientist aboard is needed to reconfigure in flight.</color>", Ui.Clip);

			scroll = GUILayout.BeginScrollView(scroll);

			GUILayout.BeginHorizontal();
			GUILayout.Label("<b>None</b>   (saves mass and cost)", Ui.Clip);
			for (int s = 0; s < c.slots; s++)
			{
				GUI.enabled = canChange && c.GetSlot(s) != RealisticConfigure.None;
				if (GUILayout.Button(c.slots > 1 ? "Clear " + (s + 1) : "Clear", GUILayout.Width(72))) c.SetSlot(s, RealisticConfigure.None);
				GUI.enabled = true;
			}
			GUILayout.EndHorizontal();

			foreach (RealisticExperiment e in c.Candidates)
			{
				GUILayout.Space(4);
				GUILayout.BeginVertical(HighLogic.Skin.box);

				GUILayout.BeginHorizontal();
				GUILayout.Label("<b>" + e.DisplayTitle + "</b>", Ui.Clip);
				for (int s = 0; s < c.slots; s++)
				{
					bool selected = c.GetSlot(s) == e.experimentID;
					GUI.enabled = canChange && !selected;
					string label = selected ? (c.slots > 1 ? "Slot " + (s + 1) + " *" : "Selected") : (c.slots > 1 ? "Slot " + (s + 1) : "Select");
					if (GUILayout.Button(label, GUILayout.Width(80))) c.SetSlot(s, e.experimentID);
					GUI.enabled = true;
				}
				GUILayout.EndHorizontal();

				foreach (var row in e.InfoRows())
				{
					GUILayout.BeginHorizontal();
					GUILayout.Label(row.Key, Ui.Grey, GUILayout.Width(120));
					GUILayout.Label(row.Value, Ui.Clip, GUILayout.ExpandWidth(true));
					GUILayout.EndHorizontal();
				}
				GUILayout.EndVertical();
			}

			GUILayout.EndScrollView();
			GUI.DragWindow(new Rect(0, 0, rect.width - 30, 24));
		}
	}

}
