using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using ECommons.DalamudServices;

namespace MitRhythm.UI;

/// <summary>The settings window, drawn as one of the game's own in the picked theme.</summary>
internal sealed partial class MainWindow : Window
{
	private enum Tab
	{
		Fights,
		Plan,
		Lane,
		SemiAuto,
		Timing,
		FFLogs,
		Results,
		Theme,
	}

	private static readonly Tab[] Tabs = Enum.GetValues<Tab>();

	private Tab _tab = Tab.Fights;
	private UiStyle.Scope _style;

	private static Config C => Plugin.Config;

	private static float Scale => Ui.Scale;

	public MainWindow()
		: base("###MitRhythmMain", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar
			| ImGuiWindowFlags.NoScrollWithMouse)
	{
		Size = new Vector2(780f, 620f);
		SizeCondition = ImGuiCond.FirstUseEver;
		SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(420f, 340f), MaximumSize = new Vector2(5000f, 5000f) };
		AllowPinning = false;
		AllowClickthrough = false;
	}

	public override void OnClose() => C.Save();

	public override void PreDraw()
	{
		_style = UiStyle.Push(UiStyle.DefaultDensity);
		ImGui.PushStyleColor(ImGuiCol.WindowBg, Vector4.Zero);
		ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(16f, 14f) * ImGuiHelpers.GlobalScale);
	}

	public override void PostDraw()
	{
		ImGui.PopStyleVar();
		ImGui.PopStyleColor();
		_style.Dispose();
		_style = default;
	}

	public override void Draw()
	{
		DrawFrame();
		var origin = ImGui.GetCursorScreenPos();
		var size = ImGui.GetContentRegionAvail();
		DrawHeader();
		using (var page = ImRaii.Child("##page", new Vector2(-1f, -1f)))
		{
			if (page)
			{
				try
				{
					Follow();
					DrawPage();
				}
				catch (IOException ex)
				{
					Error($"A file couldn't be read: {ex.Message}");
				}
			}
		}

		UiSnackbar.Draw(origin, origin + size);
	}

	private void DrawPage()
	{
		switch (_tab)
		{
			case Tab.Fights:
				DrawFights();
				break;
			case Tab.Plan:
				DrawPlan();
				break;
			case Tab.Lane:
				DrawLane();
				break;
			case Tab.SemiAuto:
				DrawSemiAuto();
				break;
			case Tab.Timing:
				DrawTiming();
				break;
			case Tab.FFLogs:
				DrawFFLogs();
				break;
			case Tab.Results:
				DrawResults();
				break;
			case Tab.Theme:
				DrawTheme();
				break;
		}
	}

	private static void DrawFrame()
	{
		var dl = ImGui.GetWindowDrawList();
		var min = ImGui.GetWindowPos();
		var max = min + ImGui.GetWindowSize();
		dl.PushClipRect(min, max, false);
		if (!GameParts.DrawWindowFrame(dl, min, max, ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows), ImGuiHelpers.GlobalScale))
		{
			dl.AddRectFilled(min, max, Ui.U32(Ui.Scheme.Surface), 10f * ImGuiHelpers.GlobalScale);
		}

		dl.PopClipRect();
	}

	private void DrawHeader()
	{
		var s = Ui.Scheme;
		var dl = ImGui.GetWindowDrawList();
		var start = ImGui.GetCursorScreenPos();
		var width = ImGui.GetContentRegionAvail().X;
		var close = UiWidgets.IconButtonSize;

		float titleHeight;
		ImGui.PushFont(Ui.Heading);
		titleHeight = ImGui.GetTextLineHeight();
		var row = MathF.Max(titleHeight, close);
		dl.AddText(new Vector2(start.X + Ui.Space1, start.Y + ((row - titleHeight) * 0.5f)), Ui.U32(s.OnSurface), "MitRhythm");
		ImGui.PopFont();
		ImGui.SetCursorScreenPos(new Vector2(start.X + width - close, start.Y + ((row - close) * 0.5f)));
		if (UiWidgets.CloseButton("##close"))
		{
			IsOpen = false;
		}

		// The game's tabs, wrapping onto a new row in a narrow window.
		var height = ImGui.GetTextLineHeight() + (12f * Scale);
		var part = height / GameParts.Tab.H;
		var x = start.X;
		var y = start.Y + row + Ui.Space1;
		foreach (var tab in Tabs)
		{
			var label = tab == Tab.SemiAuto ? "Semi-auto" : tab.ToString();
			var w = ImGui.CalcTextSize(label).X + (32f * part);
			if (x > start.X && x + w > start.X + width)
			{
				x = start.X;
				y += height + Ui.Space1;
			}

			ImGui.SetCursorScreenPos(new Vector2(x, y));
			if (ImGui.InvisibleButton($"##tab_{label}", new Vector2(w, height)))
			{
				_tab = tab;
			}

			var hovered = ImGui.IsItemHovered();
			var selected = _tab == tab;
			var (min, max) = (new Vector2(x, y), new Vector2(x + w, y + height));
			if (!GameParts.DrawThreeSlice(dl, selected ? GameParts.TabSelected : GameParts.Tab, 19f, 13f, min, max))
			{
				dl.AddRectFilled(min, max, Ui.U32(new Vector4(0.2f, 0.2f, 0.24f, 1f), selected ? 1f : 0.7f), height * 0.5f);
			}
			else if (hovered && !selected)
			{
				_ = GameParts.DrawThreeSlice(dl, GameParts.TabSelected, 19f, 13f, min, max, GameParts.Fade(0.35f));
			}

			if (hovered)
			{
				ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
			}

			dl.AddText(new Vector2(x + (19f * part), y + (height * GameParts.Tab.Centre) - (ImGui.GetTextLineHeight() * 0.5f)),
				Ui.U32(GameParts.Ink.OnButton, selected || hovered ? 1f : 0.8f), label);
			x += w + (2f * Scale);
		}

		var lineY = y + height + Ui.Space1;
		var lineMax = new Vector2(start.X + width, lineY + (GameParts.Line.H * ImGuiHelpers.GlobalScale));
		_ = GameParts.DrawSliced(dl, GameParts.Line, new Vector4(4f, 0f, 4f, 0f), new Vector2(start.X, lineY), lineMax, ImGuiHelpers.GlobalScale);
		ImGui.SetCursorScreenPos(new Vector2(start.X, lineMax.Y));
		ImGui.Dummy(new Vector2(0f, Ui.Space1));
	}

	#region Rows

	private static void Muted(string text) => UiText.Draw(text, UiTextStyle.Muted, wrap: true);

	private static void Error(string text) => _ = UiWidgets.Banner("##error", text, UiSeverity.Error, FontAwesomeIcon.ExclamationTriangle);

	private static void Gap() => ImGui.Dummy(new Vector2(0f, Ui.Space2));

	private static float ComboWidthFor(IEnumerable<string> labels)
	{
		var width = 120f * Scale;
		foreach (var l in labels)
		{
			width = MathF.Max(width, UiWidgets.ComboWidthFor(l));
		}

		return MathF.Min(width, UiRow.MaxControlWidth());
	}

	private static bool Toggle(string label, ref bool value, string? note = null)
	{
		var row = UiRow.Begin(label, note, UiRow.ToggleSize());
		var changed = UiRow.Toggle($"##{label}", ref value);
		UiRow.End(row);
		if (changed)
		{
			C.Save();
		}

		return changed;
	}

	private static bool Slider(string label, ref float value, float min, float max, float step, string shown, string? note = null)
	{
		var width = MathF.Min(300f * Scale, UiRow.MaxControlWidth() * 0.75f);
		var gutter = ImGui.CalcTextSize("100.0s").X + Ui.Space2;
		var row = UiRow.Begin(label, note, new Vector2(width + gutter, UiWidgets.ComboHeight));
		var text = ImGui.CalcTextSize(shown);
		ImGui.GetWindowDrawList().AddText(row.ControlPosition + new Vector2(gutter - Ui.Space2 - text.X, (UiWidgets.ComboHeight - text.Y) * 0.5f),
			Ui.U32(Ui.Scheme.OnSurface), shown);
		ImGui.SetCursorScreenPos(row.ControlPosition + new Vector2(gutter, 0f));
		var changed = UiWidgets.Slider($"##{label}", ref value, min, max, string.Empty, width, step: step);
		if (ImGui.IsItemDeactivatedAfterEdit() || (changed && !ImGui.IsMouseDown(ImGuiMouseButton.Left)))
		{
			C.Save();
		}

		UiRow.End(row);
		return changed;
	}

	// A few choices side by side, or a list where they don't fit.
	private static bool Choice(string label, ref int index, string[] items, string? note = null)
	{
		var segments = Array.ConvertAll(items, static i => new UiSegment(i));
		var width = UiWidgets.SegmentedWidth(segments);
		if (width > UiRow.MaxControlWidth())
		{
			return Pick(label, ref index, items, note);
		}

		var row = UiRow.Begin(label, note, new Vector2(width, UiWidgets.SegmentedHeight));
		var picked = UiWidgets.SegmentedButtons($"##{label}", segments, index);
		UiRow.End(row);
		if (picked < 0 || picked == index)
		{
			return false;
		}

		index = picked;
		return true;
	}

	private static bool Pick(string label, ref int index, IReadOnlyList<string> items, string? note = null)
	{
		var width = ComboWidthFor(items);
		var row = UiRow.Begin(label, note, new Vector2(width, UiWidgets.ComboHeight));
		var before = index;
		_ = UiWidgets.Combo($"##{label}", ref index, items, width);
		UiRow.End(row);
		return index != before;
	}

	// A colour of the player's own, or the theme's.
	private static void Color(string label, ref Vector4? own, Vector4 theme, string? note = null)
	{
		const string Reset = "Use the theme's";
		var color = own ?? theme;
		var swatch = ImGui.GetFrameHeight();
		var button = UiWidgets.ButtonWidth(FontAwesomeIcon.None, Reset);
		var row = UiRow.Begin(label, note, new Vector2(swatch + Ui.Space2 + button, UiWidgets.ButtonHeight));
		ImGui.SetCursorScreenPos(row.ControlPosition + new Vector2(0f, (UiWidgets.ButtonHeight - swatch) * 0.5f));
		var changed = UiWidgets.ColorSwatch($"##{label}", ref color, alpha: false);
		ImGui.SetCursorScreenPos(row.ControlPosition + new Vector2(swatch + Ui.Space2, 0f));
		if (UiWidgets.Button($"##reset_{label}", Reset, enabled: own != null))
		{
			own = null;
			C.Save();
		}

		UiRow.End(row);
		if (changed)
		{
			own = color;
			C.Save();
		}
	}

	private static void OpenFolder(string folder)
	{
		try
		{
			_ = Directory.CreateDirectory(folder);
			_ = System.Diagnostics.Process.Start("explorer.exe", $"\"{folder}\"");
		}
		catch (Exception ex)
		{
			Svc.Log.Warning($"Couldn't open {folder}: {ex.Message}");
		}
	}

	#endregion
}
