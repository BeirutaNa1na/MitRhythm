using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;
using ECommons.DalamudServices;

namespace MitRhythm.UI;

/// <summary>
/// Pieces of the game's own UI textures (ui/uld/*_hr1.tex), for drawing controls that look like the game's: buttons,
/// check boxes, drop-downs, sliders, tabs, toggle tiles, text fields, the close button and icon frames. Coordinates
/// are the game's layout ones (the high-resolution textures are twice that), and the same in all of the game's themes; the
/// textures come from the one picked (<see cref="Theme"/>). A texture not loaded yet draws nothing, and the caller falls back
/// to a flat shape.
/// </summary>
internal static class GameParts
{
	/// <summary>A rectangle of a game UI texture, in layout (1x) pixels.</summary>
	/// <param name="Themed">False for a part that stays the Dark theme's in MitRhythm's light theme too (it reads better).</param>
	/// <param name="Top">Where what's seen of it starts, below its clear margin.</param>
	/// <param name="Bottom">Where that ends, above its drop shadow; 0 = at the part's own bottom.</param>
	public readonly record struct Part(string Texture, float U, float V, float W, float H, bool Themed = true, float Top = 0f, float Bottom = 0f)
	{
		/// <summary>The middle of what's seen of it, as a share of its height: where a label goes.</summary>
		public float Centre => (Top + (Bottom > 0f ? Bottom : H)) * 0.5f / H;

		/// <summary>What's seen of it when it's drawn over min..max: without the margin and the shadow.</summary>
		public (float Top, float Bottom) Face(Vector2 min, Vector2 max)
		{
			var scale = (max.Y - min.Y) / H;
			return (min.Y + (Top * scale), min.Y + ((Bottom > 0f ? Bottom : H) * scale));
		}
	}

	public static readonly Part CheckBox = new("CheckBoxA", 0, 0, 16, 16);
	public static readonly Part CheckBoxCheck = new("CheckBoxA", 16, 0, 16, 16);
	public static readonly Part Radio = new("RadioButtonA", 0, 0, 16, 16);
	public static readonly Part RadioDot = new("RadioButtonA", 16, 0, 16, 16);

	public static readonly Part Button = new("ButtonA", 0, 0, 100, 28, Top: 2f, Bottom: 22f);

	public static readonly Part DropDown = new("DropDownA", 0, 0, 44, 23, Top: 1f, Bottom: 21f);
	public static readonly Part DropDownArrow = new("DropDownA", 44, 0, 12, 12);

	public static readonly Part Tab = new("TabButtonA", 0, 0, 88, 26, Top: 2f, Bottom: 22f);
	public static readonly Part TabSelected = new("TabButtonA", 0, 26, 88, 26, Top: 2f, Bottom: 22f);

	public static readonly Part SliderTrack = new("SliderGaugeHorizontalA", 16, 0, 40, 8);
	public static readonly Part SliderFill = new("SliderGaugeHorizontalA", 16, 8, 40, 7);
	public static readonly Part SliderKnob = new("SliderGaugeHorizontalA", 1, 1, 14, 15);

	// The two-piece toggle tile (left half, right half); its middle has the seam between the halves.
	public static readonly Part Toggle = new("ToggleButton", 0, 0, 50, 32, Top: 2f, Bottom: 28f);
	public static readonly Part ToggleSelected = new("ToggleButton", 0, 32, 50, 32, Top: 2f, Bottom: 28f);

	public static readonly Part TextField = new("TextInputA", 24, 0, 24, 24);
	public static readonly Part TextFieldFocus = new("TextInputA", 0, 0, 24, 24);

	public static readonly Part ListHighlight = new("ListItemA", 0, 0, 64, 22);
	public static readonly Part ListShade = new("ListItemA", 0, 22, 64, 22);

	public static readonly Part Line = new("WindowA_Line", 0, 0, 32, 4);
	public static readonly Part Close = new("WindowA_Button", 0, 0, 28, 28);

	// The hotbar's glass cover: 44 x 47 (the bottom is its shadow), laid 1.5 px left of / 2 px above a 41 px icon.
	public static readonly Part IconFrame = new("IconA_Frame", 2, 0, 44, 47);
	// The empty hotbar slot stays dark in the light theme: the Light one is too faint to see over a bright scene.
	public static readonly Part IconSlot = new("IconA_Frame", 0, 96, 48, 48, Themed: false);

	private const float HighResolution = 2f;

	/// <summary>A texture of the picked game theme (the Dark one's when the theme has none of its own).</summary>
	public static bool TryGet(Part part, out IDalamudTextureWrap wrap)
	{
		if (part.Themed && Theme.Folder.Length > 0 && TryLoad($"ui/uld/{Theme.Folder}{part.Texture}_hr1.tex", out wrap))
		{
			return true;
		}

		return TryLoad($"ui/uld/{part.Texture}_hr1.tex", out wrap);
	}

	private static bool TryLoad(string path, out IDalamudTextureWrap wrap)
	{
		wrap = null!;
		try
		{
			if (Svc.Texture.GetFromGame(path).TryGetWrap(out var loaded, out _) && loaded != null)
			{
				wrap = loaded;
				return true;
			}
		}
		catch
		{
			// Missing in this game version: the caller draws its flat fallback.
		}

		return false;
	}

	/// <summary>The whole part stretched over min..max.</summary>
	public static bool Draw(ImDrawListPtr drawList, Part part, Vector2 min, Vector2 max, uint tint = uint.MaxValue)
	{
		if (!TryGet(part, out var wrap))
		{
			return false;
		}

		var size = new Vector2(wrap.Width, wrap.Height);
		var uv0 = new Vector2(part.U, part.V) * HighResolution / size;
		var uv1 = new Vector2(part.U + part.W, part.V + part.H) * HighResolution / size;
		drawList.AddImage(wrap.Handle, min, max, uv0, uv1, tint);
		return true;
	}

	/// <summary>
	/// The part over min..max, its edges (left, top, right, bottom, in layout pixels) kept at <paramref name="scale"/>
	/// screen pixels per layout pixel and the middle stretched. <paramref name="middle"/> (layout x range inside the
	/// part) picks the strip that stretches across, for parts whose own middle has a seam.
	/// </summary>
	public static bool DrawSliced(ImDrawListPtr drawList, Part part, Vector4 edges, Vector2 min, Vector2 max, float scale,
		uint tint = uint.MaxValue, Vector2? middle = null)
	{
		if (!TryGet(part, out var wrap))
		{
			return false;
		}

		var texSize = new Vector2(wrap.Width, wrap.Height);
		var width = max.X - min.X;
		var height = max.Y - min.Y;

		// Screen edge sizes, shrunk together when the box is smaller than both edges.
		var left = edges.X * scale;
		var right = edges.Z * scale;
		var top = edges.Y * scale;
		var bottom = edges.W * scale;
		if (left + right > width && left + right > 0f)
		{
			var k = width / (left + right);
			left *= k;
			right *= k;
		}

		if (top + bottom > height && top + bottom > 0f)
		{
			var k = height / (top + bottom);
			top *= k;
			bottom *= k;
		}

		var midU = middle ?? new Vector2(edges.X, part.W - edges.Z);

		// Source columns / rows (layout px inside the part) and screen columns / rows.
		Span<float> srcX = [0f, edges.X, midU.X, midU.Y, part.W - edges.Z, part.W];
		Span<float> dstX = [min.X, min.X + left, max.X - right, max.X];
		Span<float> srcY = [0f, edges.Y, part.H - edges.W, part.H];
		Span<float> dstY = [min.Y, min.Y + top, max.Y - bottom, max.Y];

		for (var row = 0; row < 3; row++)
		{
			if (dstY[row + 1] - dstY[row] <= 0.01f)
			{
				continue;
			}

			for (var col = 0; col < 3; col++)
			{
				if (dstX[col + 1] - dstX[col] <= 0.01f)
				{
					continue;
				}

				// Columns: left edge = src 0..1, middle = src 2..3, right edge = src 4..5.
				var u0 = srcX[col * 2];
				var u1 = srcX[(col * 2) + 1];
				var v0 = srcY[row];
				var v1 = srcY[row + 1];
				var uvMin = new Vector2(part.U + u0, part.V + v0) * HighResolution / texSize;
				var uvMax = new Vector2(part.U + u1, part.V + v1) * HighResolution / texSize;
				drawList.AddImage(wrap.Handle, new Vector2(dstX[col], dstY[row]), new Vector2(dstX[col + 1], dstY[row + 1]),
					uvMin, uvMax, tint);
			}
		}

		return true;
	}

	/// <summary>A part with only left and right edges kept (height scaled to fit).</summary>
	public static bool DrawThreeSlice(ImDrawListPtr drawList, Part part, float leftEdge, float rightEdge, Vector2 min,
		Vector2 max, uint tint = uint.MaxValue)
	{
		var scale = (max.Y - min.Y) / part.H;
		return DrawSliced(drawList, part, new Vector4(leftEdge, 0f, rightEdge, 0f), min, max, scale, tint);
	}

	/// <summary>
	/// The game's window frame (WindowA) over min..max: a rounded panel with its header band, built from nine pieces
	/// across four textures (corners, top / bottom edges, side edges, middle) as the game lays them out. The focused
	/// window takes the "selected" frame, with the gold (Dark) or bronze (Light) border. <paramref name="scale"/> is
	/// screen pixels per layout pixel. False while the textures load.
	/// </summary>
	public static bool DrawWindowFrame(ImDrawListPtr drawList, Vector2 min, Vector2 max, bool focused, float scale, uint tint = uint.MaxValue)
	{
		if (Theme.Clear && focused && !DrawFrame(drawList, min, max, false, scale, tint, 64f))
		{
			return false;
		}

		return DrawFrame(drawList, min, max, focused, scale, tint, 64f);
	}

	/// <summary>
	/// How far past a small window's edges <see cref="DrawPanelFrame"/> draws (left, top, right, bottom), in layout
	/// pixels: the texture's clear margin and drop shadow, so the panel's own edge lands on the window's edge.
	/// </summary>
	public static readonly Vector4 PanelOutset = new(6f, 6f, 6f, 14.5f);

	/// <summary>
	/// The game's window frame without its header band, for a small window with no title (the Control window, the
	/// timeline strips): the panel fills min..max and its margin and shadow go outside (see <see cref="PanelOutset"/>),
	/// so the caller's clip rect must allow that. The plain (unfocused) frame. False while the textures load.
	/// </summary>
	public static bool DrawPanelFrame(ImDrawListPtr drawList, Vector2 min, Vector2 max, float scale, uint tint = uint.MaxValue) =>
		DrawFrame(drawList, min - (new Vector2(PanelOutset.X, PanelOutset.Y) * scale),
			max + (new Vector2(PanelOutset.Z, PanelOutset.W) * scale), false, scale, tint, 24f);

	/// <summary>
	/// Paints the current window's background as the game's frame without a header (<see cref="DrawPanelFrame"/>),
	/// faded to <paramref name="background"/>'s alpha so the window stays as see-through as its background setting;
	/// a flat <paramref name="background"/> while the textures load. Call first in Draw, with ImGui's own window
	/// background made clear.
	/// </summary>
	public static void DrawWindowPanel(Vector4 background)
	{
		var drawList = ImGui.GetWindowDrawList();
		var min = ImGui.GetWindowPos();
		var max = min + ImGui.GetWindowSize();
		var scale = ImGuiHelpers.GlobalScale;
		drawList.PushClipRect(min - (new Vector2(PanelOutset.X, PanelOutset.Y) * scale),
			max + (new Vector2(PanelOutset.Z, PanelOutset.W) * scale), false);
		if (!DrawPanelFrame(drawList, min, max, scale, Fade(background.W)))
		{
			drawList.AddRectFilled(min, max, ImGui.GetColorU32(background), 6f * scale);
		}

		drawList.PopClipRect();
	}

	// The nine pieces. topBand: how much of the texture's 64-pixel top row is used (24 keeps the rounded top and the
	// fade into the plain middle, without the header band).
	private static bool DrawFrame(ImDrawListPtr drawList, Vector2 min, Vector2 max, bool focused, float scale, uint tint,
		float topBand)
	{
		var kind = focused ? "WindowA_BgSelected" : "WindowA_BgNormal";
		var corner = new Part($"{kind}_Corner", 0, 0, 32, 96);
		var horizontal = new Part($"{kind}_H", 0, 0, 32, 96);
		var vertical = new Part($"{kind}_V", 0, 0, 32, 32);
		var middle = new Part($"{kind}_HV", 0, 0, 32, 32);
		if (!TryGet(corner, out var cornerTex) || !TryGet(horizontal, out var hTex) || !TryGet(vertical, out var vTex)
			|| !TryGet(middle, out var mTex))
		{
			return false;
		}

		// Columns: 16 / stretch / 16; rows: the top band / stretch / 32, shrunk together in a small window.
		var side = 16f * scale;
		var top = topBand * scale;
		var bottom = 32f * scale;
		var width = max.X - min.X;
		var height = max.Y - min.Y;
		if (side * 2f > width)
		{
			side = width * 0.5f;
		}

		if (top + bottom > height)
		{
			var k = height / (top + bottom);
			top *= k;
			bottom *= k;
		}

		float[] xs = [min.X, min.X + side, max.X - side, max.X];
		float[] ys = [min.Y, min.Y + top, max.Y - bottom, max.Y];

		void Piece(IDalamudTextureWrap wrap, float u, float v, float w, float h, int col, int row)
		{
			if (xs[col + 1] - xs[col] <= 0.01f || ys[row + 1] - ys[row] <= 0.01f)
			{
				return;
			}

			var texSize = new Vector2(wrap.Width, wrap.Height);
			drawList.AddImage(wrap.Handle, new Vector2(xs[col], ys[row]), new Vector2(xs[col + 1], ys[row + 1]),
				new Vector2(u, v) * HighResolution / texSize, new Vector2(u + w, v + h) * HighResolution / texSize, tint);
		}

		Piece(cornerTex, 0, 0, 16, topBand, 0, 0);
		Piece(hTex, 0, 0, 32, topBand, 1, 0);
		Piece(cornerTex, 16, 0, 16, topBand, 2, 0);
		Piece(vTex, 0, 0, 16, 32, 0, 1);
		Piece(mTex, 0, 0, 32, 32, 1, 1);
		Piece(vTex, 16, 0, 16, 32, 2, 1);
		Piece(cornerTex, 0, 64, 16, 32, 0, 2);
		Piece(hTex, 0, 64, 32, 32, 1, 2);
		Piece(cornerTex, 16, 64, 16, 32, 2, 2);
		return true;
	}

	/// <summary>The part centred at <paramref name="center"/>, turned clockwise by <paramref name="angle"/> radians.</summary>
	public static bool DrawRotated(ImDrawListPtr drawList, Part part, Vector2 center, Vector2 size, float angle, uint tint = uint.MaxValue)
	{
		if (!TryGet(part, out var wrap))
		{
			return false;
		}

		var texSize = new Vector2(wrap.Width, wrap.Height);
		var uv0 = new Vector2(part.U, part.V) * HighResolution / texSize;
		var uv1 = new Vector2(part.U + part.W, part.V + part.H) * HighResolution / texSize;
		var cos = MathF.Cos(angle);
		var sin = MathF.Sin(angle);
		var half = size * 0.5f;
		Vector2 Corner(float x, float y) => center + new Vector2((x * cos) - (y * sin), (x * sin) + (y * cos));

		drawList.AddImageQuad(wrap.Handle, Corner(-half.X, -half.Y), Corner(half.X, -half.Y), Corner(half.X, half.Y), Corner(-half.X, half.Y),
			uv0, new Vector2(uv1.X, uv0.Y), uv1, new Vector2(uv0.X, uv1.Y), tint);
		return true;
	}

	/// <summary>Text colours on the game's parts, for the theme in use.</summary>
	public static class Ink
	{
		/// <summary>On buttons, drop-downs and tabs (dark or strongly coloured in every theme).</summary>
		public static Vector4 OnButton => new(0.98f, 0.97f, 0.95f, 1f);

		/// <summary>On a toggle tile.</summary>
		public static Vector4 OnToggle(bool selected) => selected ? new Vector4(1f, 0.97f, 0.88f, 1f) : new Vector4(0.94f, 0.94f, 0.94f, 1f);

		/// <summary>In a text field.</summary>
		public static Vector4 OnTextField => Theme.TextFieldInk;
	}

	/// <summary>White at the given alpha, as a tint (fades a part).</summary>
	public static uint Fade(float alpha) => ImGui.GetColorU32(new Vector4(1f, 1f, 1f, Math.Clamp(alpha, 0f, 1f)));
}
