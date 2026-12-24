using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility.Raii;
using System.Diagnostics.CodeAnalysis;

namespace MitRhythm.UI;

/// <summary>Drawing helpers: containers, FontAwesome glyphs, wrapped and truncated text, gradients and chevrons.</summary>
internal static class UiDraw
{
	private static readonly Dictionary<FontAwesomeIcon, string> Glyphs = [];
	private static readonly Dictionary<(string, int, int), string> Truncated = [];

	public static bool MouseOver(Vector2 min, Vector2 max, bool whileActive = false)
	{
		return ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem)
			&& ImGui.IsMouseHoveringRect(min, max)
			&& (whileActive || !ImGui.IsAnyItemActive() || ImGui.IsItemActive());
	}

	public static bool Usable([NotNullWhen(true)] IDalamudTextureWrap? texture)
	{
		if (texture == null)
		{
			return false;
		}

		try
		{
			return !texture.Handle.IsNull;
		}
		catch (ObjectDisposedException)
		{
			return false;
		}
	}

	public static void Container(ImDrawListPtr drawList, Vector2 min, Vector2 max, Vector4 fill, float rounding,
		Vector4? outline = null, float outlineSize = 1f)
	{
		if (fill.W > 0f)
		{
			drawList.AddRectFilled(min, max, Ui.U32(fill), rounding);
		}

		if (outline is { W: > 0f } line)
		{
			drawList.AddRect(min, max, Ui.U32(line), rounding, ImDrawFlags.None, outlineSize * Ui.Scale);
		}
	}

	/// <summary>A soft band at the top of the window, the card colour fading into the page.</summary>
	public static void WindowBackdrop(float rounding, float height = 200f)
	{
		var s = Ui.Scheme;
		var drawList = ImGui.GetWindowDrawList();
		var pos = ImGui.GetWindowPos();
		var size = ImGui.GetWindowSize();
		var top = Ui.Alpha(s.SurfaceContainer, 0.65f);
		var max = new Vector2(pos.X + size.X, pos.Y + MathF.Min(height * Ui.Scale, size.Y));
		rounding = MathF.Min(rounding, (max.Y - pos.Y) * 0.5f);

		drawList.PushClipRect(pos, pos + size, false);
		if (rounding > 0f)
		{
			drawList.AddRectFilled(pos, new Vector2(max.X, pos.Y + rounding), Ui.U32(top), rounding, ImDrawFlags.RoundCornersTop);
		}

		VerticalGradient(drawList, new Vector2(pos.X, pos.Y + rounding), max, top, Ui.Alpha(s.Surface, 0f));
		drawList.PopClipRect();
	}

	public static void VerticalGradient(ImDrawListPtr drawList, Vector2 min, Vector2 max, Vector4 top, Vector4 bottom)
	{
		var t = Ui.U32(top);
		var b = Ui.U32(bottom);
		drawList.AddRectFilledMultiColor(min, max, t, t, b, b);
	}

	/// <summary>A vertical accent bar that fades out over <paramref name="fadeLength"/> at both ends.</summary>
	public static void AccentRail(ImDrawListPtr drawList, float x, float width, float top, float bottom, Vector4 color, float fadeLength)
	{
		if (bottom <= top)
		{
			return;
		}

		var fade = MathF.Min(fadeLength, (bottom - top) * 0.5f);
		var solid = Ui.U32(color);
		var clear = Ui.U32(color with { W = 0f });
		if (fade > 0f)
		{
			drawList.AddRectFilledMultiColor(new Vector2(x, top), new Vector2(x + width, top + fade), clear, clear, solid, solid);
			drawList.AddRectFilledMultiColor(new Vector2(x, bottom - fade), new Vector2(x + width, bottom), solid, solid, clear, clear);
		}

		if (bottom - fade > top + fade)
		{
			drawList.AddRectFilled(new Vector2(x, top + fade), new Vector2(x + width, bottom - fade), solid);
		}
	}

	public static float ResolveFade(float fadeLength, float fraction, float railHeight)
	{
		return MathF.Min(fadeLength * Ui.Scale, railHeight * fraction);
	}

	public static void Arc(ImDrawListPtr drawList, Vector2 center, float radius, float from, float to, Vector4 color, float thickness)
	{
		if (to <= from)
		{
			return;
		}

		var start = (-MathF.PI * 0.5f) + (from * MathF.Tau);
		var end = (-MathF.PI * 0.5f) + (to * MathF.Tau);
		drawList.PathArcTo(center, radius, start, end, Math.Max(8, (int)(48 * (to - from))));
		drawList.PathStroke(Ui.U32(color), ImDrawFlags.None, thickness);
	}

	public static string Glyph(FontAwesomeIcon icon)
	{
		if (!Glyphs.TryGetValue(icon, out var glyph))
		{
			glyph = icon.ToIconString();
			Glyphs[icon] = glyph;
		}

		return glyph;
	}

	public static Vector2 MeasureIcon(FontAwesomeIcon icon)
	{
		using var font = ImRaii.PushFont(UiBuilder.IconFont);
		return ImGui.CalcTextSize(Glyph(icon));
	}

	public static void Icon(ImDrawListPtr drawList, FontAwesomeIcon icon, Vector2 position, Vector4 color)
	{
		using var font = ImRaii.PushFont(UiBuilder.IconFont);
		drawList.AddText(UiBuilder.IconFont, ImGui.GetFontSize(), position, Ui.U32(color), Glyph(icon));
	}

	public static void IconCentered(ImDrawListPtr drawList, FontAwesomeIcon icon, Vector2 min, Vector2 max, Vector4 color, float scale = 1f)
	{
		using var font = ImRaii.PushFont(UiBuilder.IconFont);
		var glyph = Glyph(icon);
		var size = ImGui.CalcTextSize(glyph) * scale;
		drawList.AddText(UiBuilder.IconFont, ImGui.GetFontSize() * scale, min + ((max - min - size) * 0.5f), Ui.U32(color), glyph);
	}

	/// <summary>A chevron pointing down, turned by <paramref name="turn"/> (0 = down, 1 = up).</summary>
	public static void Chevron(ImDrawListPtr drawList, Vector2 center, float turn, Vector4 color, float arm = 0f, float thickness = 0f)
	{
		arm = arm > 0f ? arm : 5f * Ui.Scale;
		thickness = thickness > 0f ? thickness : 2f * Ui.Scale;
		var angle = turn * MathF.PI;
		var cos = MathF.Cos(angle);
		var sin = MathF.Sin(angle);
		Vector2 Rotate(float x, float y) => center + new Vector2((x * cos) - (y * sin), (x * sin) + (y * cos));

		var a = Rotate(-arm, -arm * 0.5f);
		var b = Rotate(0f, arm * 0.5f);
		var c = Rotate(arm, -arm * 0.5f);
		drawList.AddLine(a, b, Ui.U32(color), thickness);
		drawList.AddLine(b, c, Ui.U32(color), thickness);
	}

	/// <summary>Text wrapped at the window's edge (or the wrap position already pushed).</summary>
	public static void TextWrapped(string text)
	{
		ImGui.PushTextWrapPos(0f);
		ImGui.TextUnformatted(text);
		ImGui.PopTextWrapPos();
	}

	/// <summary>Text wrapped to <paramref name="wrapWidth"/> at a screen position; returns its bottom.</summary>
	public static float WrappedText(string text, Vector2 position, float wrapWidth, Vector4 color)
	{
		ImGui.SetCursorScreenPos(position);
		using (ImRaii.PushColor(ImGuiCol.Text, color))
		{
			ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrapWidth);
			ImGui.TextUnformatted(text);
			ImGui.PopTextWrapPos();
		}

		return ImGui.GetItemRectMax().Y;
	}

	/// <summary>The text, cut with an ellipsis to fit <paramref name="maxWidth"/>.</summary>
	public static string Truncate(string text, float maxWidth)
	{
		if (string.IsNullOrEmpty(text) || ImGui.CalcTextSize(text).X <= maxWidth)
		{
			return text;
		}

		var key = (text, (int)MathF.Round(maxWidth), (int)MathF.Round(ImGui.GetFontSize() * 10f));
		if (Truncated.TryGetValue(key, out var cached))
		{
			return cached;
		}

		if (Truncated.Count >= 512)
		{
			Truncated.Clear();
		}

		var room = maxWidth - ImGui.CalcTextSize("…").X;
		int low = 0, high = text.Length - 1;
		while (low < high)
		{
			var mid = (low + high + 1) / 2;
			if (ImGui.CalcTextSize(text[..mid]).X <= room)
			{
				low = mid;
			}
			else
			{
				high = mid - 1;
			}
		}

		if (low > 0 && char.IsHighSurrogate(text[low - 1]))
		{
			low--;
		}

		var kept = text.AsSpan(0, low).TrimEnd();
		var result = kept.IsEmpty ? "…" : string.Concat(kept, "…");
		Truncated[key] = result;
		return result;
	}
}

/// <summary>Text in a style: its colour, and its font for titles, headings and labels.</summary>
internal static class UiText
{
	public readonly struct Scope(bool font) : IDisposable
	{
		public void Dispose()
		{
			ImGui.PopStyleColor();
			if (font)
			{
				ImGui.PopFont();
			}
		}
	}

	public static void Draw(string text, UiTextStyle style = UiTextStyle.Body, bool wrap = false)
	{
		using (Push(style))
		{
			if (wrap)
			{
				UiDraw.TextWrapped(text);
			}
			else
			{
				ImGui.TextUnformatted(text);
			}
		}
	}

	public static void Bullet(string text, UiTextStyle style = UiTextStyle.Body, bool wrap = true, Vector4? dot = null)
	{
		var indent = 22f * Ui.Scale;
		using (Push(style))
		{
			var pos = ImGui.GetCursorScreenPos();
			ImGui.GetWindowDrawList().AddCircleFilled(new Vector2(pos.X + (9f * Ui.Scale), pos.Y + (ImGui.GetTextLineHeight() * 0.5f)),
				2.5f * Ui.Scale, Ui.U32(dot ?? Ui.Scheme.Primary, 0.9f), 12);
			ImGui.Indent(indent);
			if (wrap)
			{
				UiDraw.TextWrapped(text);
			}
			else
			{
				ImGui.TextUnformatted(text);
			}

			ImGui.Unindent(indent);
		}
	}

	public static Vector4 ColorOf(UiTextStyle style)
	{
		var s = Ui.Scheme;
		return style switch
		{
			UiTextStyle.Muted or UiTextStyle.Label => s.OnSurfaceVariant,
			UiTextStyle.Faint => Ui.Alpha(s.OnSurfaceVariant, 0.6f),
			UiTextStyle.Accent => s.Primary,
			UiTextStyle.Error => s.Error,
			UiTextStyle.Warning => s.Warning,
			UiTextStyle.Success => s.Success,
			UiTextStyle.Info => s.Info,
			_ => s.OnSurface,
		};
	}

	public static ImFontPtr? FontOf(UiTextStyle style)
	{
		return style switch
		{
			UiTextStyle.Title => Ui.TitleMedium,
			UiTextStyle.Heading => Ui.Heading,
			UiTextStyle.Label => Ui.LabelSmall,
			_ => (ImFontPtr?)null, // a plain null would be a font of its own: ImGui's default
		};
	}

	public static Scope Push(UiTextStyle style)
	{
		var font = FontOf(style);
		if (font is { } f)
		{
			ImGui.PushFont(f);
		}

		ImGui.PushStyleColor(ImGuiCol.Text, ColorOf(style));
		return new Scope(font.HasValue);
	}
}

/// <summary>Tooltips: MitRhythm's handler when set (ImguiTooltips), else a plain wrapped one.</summary>
internal static class UiTooltip
{
	public static Action<string>? Handler { get; set; }

	public static void Hovered(string? text)
	{
		if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
		{
			Show(text);
		}
	}

	public static void Show(string? text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return;
		}

		if (Handler != null)
		{
			Handler(text);
			return;
		}

		using var tooltip = ImRaii.Tooltip();
		using var wrap = ImRaii.TextWrapPos(ImGui.GetFontSize() * 28f);
		ImGui.TextUnformatted(text);
	}
}

/// <summary>Heights measured last frame, by ImGui ID, for boxes painted before their content is drawn.</summary>
internal static class UiCardHost
{
	private static readonly Dictionary<uint, float> Heights = [];

	public static float PreviousHeight(string id) => PreviousHeight(ImGui.GetID(id));

	public static float PreviousHeight(uint id) => Heights.TryGetValue(id, out var height) ? height : 0f;

	public static void RecordHeight(string id, float height) => RecordHeight(ImGui.GetID(id), height);

	public static void RecordHeight(uint id, float height)
	{
		if (Heights.Count >= 512 && !Heights.ContainsKey(id))
		{
			Heights.Clear();
		}

		Heights[id] = height;
	}

	public static void Reset() => Heights.Clear();
}

/// <summary>Settings that belong to the one above: indented, with a thin accent line down their left.</summary>
internal static class UiSubGroup
{
	public readonly struct Scope(Vector2 start, float indent, Vector4 accent) : IDisposable
	{
		public void Dispose()
		{
			if (indent <= 0f)
			{
				return;
			}

			var scale = Ui.Scale;
			ImGui.Dummy(new Vector2(0f, 2f * scale));
			var end = ImGui.GetCursorScreenPos();
			ImGui.Unindent(indent);
			var x = start.X + (8f * scale);
			if (end.Y > start.Y)
			{
				ImGui.GetWindowDrawList().AddLine(new Vector2(x, start.Y + (2f * scale)), new Vector2(x, end.Y - (4f * scale)),
					Ui.U32(accent, 0.45f), 2f * scale);
			}
		}
	}

	public static Scope Begin(Vector4? accent = null)
	{
		var scale = Ui.Scale;
		var indent = 22f * scale;
		var start = ImGui.GetCursorScreenPos();
		ImGui.Indent(indent);
		ImGui.Dummy(new Vector2(0f, 2f * scale));
		return new Scope(start, indent, accent ?? Ui.Scheme.OutlineVariant);
	}
}
