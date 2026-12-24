using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using ECommons.DalamudServices;
using System.Globalization;

namespace MitRhythm.UI;

/// <summary>
/// The game's fonts for MitRhythm's windows: AXIS (the game's text font) and TrumpGothic (its window titles), each at the
/// sizes asked for. Glyphs the game font lacks (arrows, some punctuation) come from the Windows default font.
/// Sizes are before Dalamud's global scale; the atlas applies it. A font still building draws in the current font.
/// </summary>
internal static class UiFonts
{
	private enum Kind
	{
		Axis,
		Trump,
	}

	private sealed class Entry(IFontHandle handle)
	{
		public IFontHandle Handle { get; } = handle;
		public int ResolvedFrame { get; set; } = -1;
		public ImFontPtr Resolved { get; set; }
	}

	// Latin-1, general punctuation, arrows, maths, geometric shapes: what MitRhythm's texts use beyond ASCII.
	private static readonly ushort[] FallbackRanges =
		[0x0020, 0x00FF, 0x2000, 0x206F, 0x2190, 0x21FF, 0x2200, 0x22FF, 0x25A0, 0x25FF, 0];

	private static readonly Dictionary<(Kind, int), Entry> Handles = [];

	/// <summary>Dalamud's font size (its setting), in pixels before the global scale.</summary>
	public static float DefaultSizePx
	{
		get
		{
			try
			{
				return Svc.PluginInterface.UiBuilder.FontDefaultSizePx;
			}
			catch
			{
				return 16f;
			}
		}
	}

	public static ImFontPtr Axis(float px) => Get(Kind.Axis, px);

	public static ImFontPtr Trump(float px) => Get(Kind.Trump, px);

	private static ImFontPtr Get(Kind kind, float px)
	{
		var key = (kind, Math.Clamp((int)MathF.Round(px), 6, 96));
		if (!Handles.TryGetValue(key, out var entry))
		{
			if (Handles.Count >= 24)
			{
				DisposeAll();
			}

			try
			{
				entry = new Entry(Create(key.Item1, key.Item2));
			}
			catch
			{
				return ImGui.GetFont();
			}

			Handles[key] = entry;
		}

		var frame = ImGui.GetFrameCount();
		if (entry.ResolvedFrame == frame)
		{
			return entry.Resolved;
		}

		if (!entry.Handle.Available)
		{
			return ImGui.GetFont();
		}

		try
		{
			using (entry.Handle.Push())
			{
				entry.Resolved = ImGui.GetFont();
			}
		}
		catch
		{
			return ImGui.GetFont();
		}

		entry.ResolvedFrame = frame;
		return entry.Resolved;
	}

	private static IFontHandle Create(Kind kind, int px)
	{
		var family = kind == Kind.Axis ? GameFontFamily.Axis : GameFontFamily.TrumpGothic;
		return Svc.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(tk =>
		{
			var font = tk.AddGameGlyphs(new GameFontStyle(family, px), null, default);
			var fallback = new SafeFontConfig { SizePx = px, MergeFont = font, GlyphRanges = FallbackRanges };
			try
			{
				tk.AttachWindowsDefaultFont(CultureInfo.InvariantCulture, fallback);
			}
			catch
			{
				// Missing symbols then show as the fallback glyph; the text itself is all in the game font.
			}

			tk.AttachExtraGlyphsForDalamudLanguage(new SafeFontConfig { SizePx = px, MergeFont = font });
		}));
	}

	public static void DisposeAll()
	{
		foreach (var entry in Handles.Values)
		{
			entry.Handle.Dispose();
		}

		Handles.Clear();
	}
}
