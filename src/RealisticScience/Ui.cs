using UnityEngine;

namespace RealisticScience
{
	/// <summary>Small IMGUI helpers shared by the windows.</summary>
	static class Ui
	{
		static Texture2D white;
		static GUIStyle clip, wrap, grey, bold, title, experimentStats;

		public static Texture2D White
		{
			get
			{
				if (white == null)
				{
					white = new Texture2D(1, 1);
					white.SetPixel(0, 0, Color.white);
					white.Apply();
				}
				return white;
			}
		}

		static GUIStyle Make(System.Action<GUIStyle> setup)
		{
			var s = new GUIStyle(HighLogic.Skin.label) { richText = true, wordWrap = false, clipping = TextClipping.Clip };
			setup(s);
			return s;
		}

		/// <summary>single line, clipped instead of wrapped (no overlapping text)</summary>
		public static GUIStyle Clip => clip ?? (clip = Make(s => { }));
		/// <summary>wraps onto several lines instead of running off the window</summary>
		public static GUIStyle Wrap => wrap ?? (wrap = Make(s => { s.wordWrap = true; s.clipping = TextClipping.Overflow; }));
		public static GUIStyle Grey => grey ?? (grey = Make(s =>
		{
			s.normal.textColor = new Color(0.7f, 0.7f, 0.7f);
			s.fontSize = 11;
			s.wordWrap = true;
			s.clipping = TextClipping.Overflow;
		}));
		public static GUIStyle ExperimentStats => experimentStats ?? (experimentStats = Make(s =>
		{
			s.alignment = TextAnchor.UpperRight;
			s.wordWrap = true;
			s.fontSize = 13;
		}));
		public static GUIStyle Bold => bold ?? (bold = Make(s => s.fontStyle = FontStyle.Bold));
		public static GUIStyle Title => title ?? (title = Make(s =>
		{
			s.fontStyle = FontStyle.Bold;
			s.alignment = TextAnchor.MiddleLeft;
			s.normal.textColor = new Color(0.72f, 0.95f, 0.2f);
		}));

		public static Color Green = new Color(0.35f, 0.8f, 0.3f);
		public static Color Blue = new Color(0.25f, 0.6f, 0.9f);
		public static Color Orange = new Color(0.95f, 0.65f, 0.15f);
		public static Color Red = new Color(0.9f, 0.3f, 0.25f);

		static Texture2D icon;

		/// <summary>38x38 app launcher icon, drawn in code</summary>
		public static Texture2D Icon()
		{
			if (icon != null) return icon;
			icon = new Texture2D(38, 38, TextureFormat.ARGB32, false);
			for (int y = 0; y < 38; y++)
				for (int x = 0; x < 38; x++)
				{
					float dx = x - 18.5f, dy = y - 18.5f;
					bool disc = dx * dx + dy * dy < 17 * 17;
					bool bar = x > 10 && x < 27 && (y == 12 || y == 19 || y == 26);
					icon.SetPixel(x, y, bar ? Color.white : disc ? new Color(0.1f, 0.35f, 0.6f) : Color.clear);
				}
			icon.Apply();
			return icon;
		}

		/// <summary>horizontal progress bar filling the available width</summary>
		public static void Bar(double fraction, Color fill, float height = 12)
		{
			Rect r = GUILayoutUtility.GetRect(0, height, GUILayout.ExpandWidth(true));
			GUI.color = new Color(0, 0, 0, 0.65f);
			GUI.DrawTexture(r, White);
			GUI.color = fill;
			float w = (r.width - 2) * (float)System.Math.Min(System.Math.Max(fraction, 0), 1);
			GUI.DrawTexture(new Rect(r.x + 1, r.y + 1, w, r.height - 2), White);
			GUI.color = Color.white;
		}

		static GUIStyle listItem, sectionTitle;
		static Texture2D itemBackground;

		// A sliced texture keeps the bottom rule one pixel high even on tall, wrapped rows.
		public static GUIStyle ListItem
		{
			get
			{
				if (itemBackground == null)
				{
					itemBackground = new Texture2D(1, 3, TextureFormat.RGBA32, false);
					itemBackground.filterMode = FilterMode.Point;
					itemBackground.wrapMode = TextureWrapMode.Clamp;
					itemBackground.SetPixel(0, 0, new Color(0.52f, 0.60f, 0.67f, 0.85f));
					itemBackground.SetPixel(0, 1, new Color(0.11f, 0.12f, 0.15f, 0.82f));
					itemBackground.SetPixel(0, 2, new Color(0.11f, 0.12f, 0.15f, 0.82f));
					itemBackground.Apply();
					listItem = new GUIStyle {
						border = new RectOffset(0, 0, 0, 1),
						padding = new RectOffset(4, 4, 4, 6),
						margin = new RectOffset(0, 0, 3, 3),
						stretchWidth = true
					};
					listItem.normal.background = itemBackground;
				}
				return listItem;
			}
		}

		public static void Section(string text, bool celestialBody = false)
		{
			if (sectionTitle == null)
			{
				sectionTitle = new GUIStyle(Wrap) {
					fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft,
					padding = new RectOffset(12, 6, 6, 6), margin = new RectOffset()
				};
			}
			GUILayout.Space(celestialBody ? 9 : 6);
			var content = new GUIContent("<color=#f2f7ff>" + text + "</color>");
			Rect r = GUILayoutUtility.GetRect(content, sectionTitle, GUILayout.ExpandWidth(true));
			if (Event.current.type != EventType.Repaint) return;
			Color previous = GUI.color;
			GUI.color = celestialBody ? new Color(0.12f, 0.23f, 0.33f, 0.98f) : new Color(0.17f, 0.20f, 0.24f, 0.98f);
			GUI.DrawTexture(r, White);
			GUI.color = celestialBody ? new Color(0.42f, 0.79f, 1f) : new Color(0.72f, 0.95f, 0.2f);
			GUI.DrawTexture(new Rect(r.x, r.y, 4, r.height), White);
			GUI.color = previous;
			GUI.Label(r, content, sectionTitle);
		}
	}
}
