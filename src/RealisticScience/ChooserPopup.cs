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
		static Rect rect = new Rect(260, 90, 640, 560);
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
			GUILayout.Label("<b>" + c.title + " · " + c.part.partInfo.title + "</b>", Ui.Wrap, GUILayout.ExpandWidth(true));
			bool close = GUILayout.Button("x", GUILayout.Width(24));
			GUILayout.EndHorizontal();
			if (close) { Close(); return; }

			bool enabled = GUI.enabled;
			bool canChange = c.CanChange;
			if (!canChange)
				GUILayout.Label(Loc.T("<color=#ffb030>A laboratory with power and a scientist aboard is needed to reconfigure in flight.</color>"), Ui.Wrap);

			var candidates = c.Candidates;
			double mass = 0, cost = 0;
			GUILayout.BeginVertical(HighLogic.Skin.box);
			for (int s = 0; s < c.slots; s++)
			{
				var current = candidates.FirstOrDefault(e => e.experimentID == c.GetSlot(s));
				if (current != null)
				{
					mass += current.setupMass;
					cost += current.setupCost;
				}
				GUILayout.BeginHorizontal();
				GUILayout.Label(Loc.T("Slot ") + (s + 1), Ui.Wrap, GUILayout.Width(74));
				GUILayout.Label(current == null ? Loc.T("Empty slot") : "<b><color=#b4db78>" + current.DisplayTitle + "</color></b>",
					Ui.Wrap, GUILayout.ExpandWidth(true));
				GUI.enabled = enabled && canChange && c.GetSlot(s) != RealisticConfigure.None;
				if (GUILayout.Button(Loc.T("Clear"), GUILayout.Width(106))) c.SetSlot(s, RealisticConfigure.None);
				GUI.enabled = enabled;
				GUILayout.EndHorizontal();
			}
			GUILayout.Label(Loc.T("Experiment setups: +") + (mass * 1000).ToString("F0") + Loc.T(" kg, +")
				+ cost.ToString("F0") + Loc.T(" funds"), Ui.Wrap);
			GUILayout.EndVertical();

			scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
			foreach (RealisticExperiment e in candidates)
			{
				GUILayout.Space(4);
				GUILayout.BeginVertical(HighLogic.Skin.box);
				GUILayout.BeginHorizontal();
				GUILayout.Label("<b>" + e.DisplayTitle + "</b>", Ui.Wrap, GUILayout.ExpandWidth(true));
				for (int s = 0; s < c.slots; s++)
				{
					bool selected = c.GetSlot(s) == e.experimentID;
					string label = c.slots > 1 ? Loc.T("Slot ") + (s + 1) : Loc.T("Select");
					if (selected)
						GUILayout.Label("<color=#b4db78>" + Loc.T("Selected") + (c.slots > 1 ? " · " + (s + 1) : "") + "</color>", Ui.Wrap, GUILayout.Width(110));
					else
					{
						GUI.enabled = enabled && canChange;
						if (GUILayout.Button(label, GUILayout.Width(110))) c.SetSlot(s, e.experimentID);
						GUI.enabled = enabled;
					}
				}
				GUILayout.EndHorizontal();

				foreach (var row in e.InfoRows())
				{
					GUILayout.BeginHorizontal();
					GUILayout.Label(row.Key, Ui.Wrap, GUILayout.Width(165));
					GUILayout.Label(row.Value, Ui.Wrap, GUILayout.ExpandWidth(true));
					GUILayout.EndHorizontal();
				}
				GUILayout.EndVertical();
			}

			GUILayout.EndScrollView();
			GUI.DragWindow(new Rect(0, 0, rect.width - 30, 24));
		}
	}

}
