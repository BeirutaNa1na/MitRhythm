using Dalamud.Interface.Utility;
using System.Globalization;

namespace MitRhythm.UI;

public enum UiSeverity
{
	Neutral,
	Info,
	Success,
	Warning,
	Error,
}

public enum UiButtonStyle
{
	Filled,
	Tonal,
	Outlined,
	Text,
	Danger,
}

public enum UiTextStyle
{
	Body,
	Muted,
	Faint,
	Accent,
	Title,
	Heading,
	Label,
	Error,
	Warning,
	Success,
	Info,
}

/// <summary>One button of <see cref="UiWidgets.SegmentedButtons"/>; Accent colours it while picked.</summary>
public readonly record struct UiSegment(string Label, FontAwesomeIcon Icon = FontAwesomeIcon.None, string? Tooltip = null,
	Vector4? Accent = null);

/// <summary>One icon button of <see cref="UiWidgets.WindowActions"/>.</summary>
public readonly record struct UiWindowAction(string Id, FontAwesomeIcon Icon, string Tooltip);

/// <summary>What <see cref="UiActionIcon.Draw"/> shows over an action's icon.</summary>
public readonly record struct UiCooldown(bool IsCoolingDown, float RecastTime, float Elapsed, int CurrentCharges = 0,
	int MaxCharges = 0);

/// <summary>
/// MitRhythm's UI basics: sizes (scale, spacing, corner radii), the colour scheme, fonts and colour helpers. The look is
/// the game's: AXIS text, TrumpGothic headings and controls drawn from the game's own UI textures
/// (<see cref="GameParts"/>), over MitRhythm's light / dark palettes (<see cref="Theme"/>).
/// </summary>
internal static class Ui
{
	public readonly struct WindowScaleScope(float previous) : IDisposable
	{
		public void Dispose()
		{
			if (previous > 0f)
			{
				_windowScale = previous;
			}
		}
	}

	// MitRhythm's elements are drawn at three quarters of the global scale: compact, close to the game's own windows.
	private const float ElementBaseline = 0.75f;

	private static float _windowScale = 1f;

	public const float StateHover = 0.08f;
	public const float StatePressed = 0.1f;
	public const float DisabledContent = 0.38f;
	public const float DisabledContainer = 0.12f;

	public static UiScheme Scheme => Theme.Current;

	public static float Scale => ImGuiHelpers.GlobalScale * ElementBaseline * _windowScale;
	public static float PaddingScale => Scale;
	public static float TextScale => _windowScale;

	public static float ShapeExtraSmall => 4f * Scale;
	public static float ShapeSmall => 8f * Scale;
	public static float ShapeMedium => 12f * Scale;
	public static float ShapeLarge => 16f * Scale;
	public static float ShapeExtraLarge => 28f * Scale;
	public static float ShapeFull => 999f;

	public static float Space1 => 4f * PaddingScale;
	public static float Space2 => 8f * PaddingScale;
	public static float Space3 => 12f * PaddingScale;

	/// <summary>Body text: AXIS at Dalamud's font size.</summary>
	public static ImFontPtr Body => UiFonts.Axis(UiFonts.DefaultSizePx * TextScale);

	/// <summary>Small labels (section labels, badges): AXIS, small.</summary>
	public static ImFontPtr LabelSmall => UiFonts.Axis(11f * TextScale);

	/// <summary>Titles of cards and empty states: AXIS, a step up.</summary>
	public static ImFontPtr TitleMedium => UiFonts.Axis(16f * TextScale);

	/// <summary>Headings of page sections: AXIS, larger than the text under them.</summary>
	public static ImFontPtr SectionHeading => UiFonts.Axis(19f * TextScale);

	/// <summary>Headings: TrumpGothic, the game's window-title font.</summary>
	public static ImFontPtr Heading => UiFonts.Trump(21f * TextScale);

	public static void Dispose()
	{
		UiFonts.DisposeAll();
		UiSnackbar.Clear();
		UiCardHost.Reset();
		UiTooltip.Handler = null;
		_windowScale = 1f;
	}

	public static WindowScaleScope PushWindowScale(float scale)
	{
		var previous = _windowScale;
		_windowScale = previous * (float.IsFinite(scale) ? Math.Clamp(scale, 0.1f, 10f) : 1f);
		return new WindowScaleScope(previous);
	}

	/// <summary>A control height: the given height scaled, but never less than the text line plus padding.</summary>
	public static float FitText(float height, float padding)
	{
		return MathF.Max(height * Scale, ImGui.GetTextLineHeight() + (padding * 2f * Scale));
	}

	public static Vector4 Alpha(Vector4 color, float alpha) => color with { W = alpha };

	public static Vector4 StateLayer(Vector4 container, Vector4 content, bool hovered, bool active)
	{
		if (!hovered && !active)
		{
			return container;
		}

		var result = Vector4.Lerp(container, content, active ? StatePressed : StateHover);
		result.W = container.W;
		return result;
	}

	public static uint U32(Vector4 color) => ImGui.GetColorU32(color);

	public static uint U32(Vector4 color, float alpha) => ImGui.GetColorU32(color with { W = alpha });

	public static Vector4 Severity(UiSeverity severity)
	{
		var s = Scheme;
		return severity switch
		{
			UiSeverity.Error => s.Error,
			UiSeverity.Warning => s.Warning,
			UiSeverity.Success => s.Success,
			UiSeverity.Info => s.Info,
			_ => s.Primary,
		};
	}

	public static Vector4 SeverityContainer(UiSeverity severity)
	{
		var s = Scheme;
		return severity switch
		{
			UiSeverity.Error => s.ErrorContainer,
			UiSeverity.Warning => s.WarningContainer,
			UiSeverity.Success => s.SuccessContainer,
			UiSeverity.Info => s.InfoContainer,
			_ => s.PrimaryContainer,
		};
	}

	public static FontAwesomeIcon SeverityIcon(UiSeverity severity)
	{
		return severity switch
		{
			UiSeverity.Error => FontAwesomeIcon.ExclamationCircle,
			UiSeverity.Warning => FontAwesomeIcon.ExclamationTriangle,
			UiSeverity.Success => FontAwesomeIcon.CheckCircle,
			UiSeverity.Info => FontAwesomeIcon.InfoCircle,
			_ => FontAwesomeIcon.None,
		};
	}

	/// <summary>Reads #RGB, #RRGGBB or #RRGGBBAA (the # optional) into a colour.</summary>
	public static bool TryParseHex(ReadOnlySpan<char> text, out Vector4 color)
	{
		color = default;
		text = text.Trim();
		if (text.StartsWith("#"))
		{
			text = text[1..];
		}

		if (text.Length == 3)
		{
			Span<char> six = [text[0], text[0], text[1], text[1], text[2], text[2]];
			return TryParseHex(new string(six), out color);
		}

		if ((text.Length != 6 && text.Length != 8)
			|| !uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
		{
			return false;
		}

		if (text.Length == 6)
		{
			value = (value << 8) | 0xFF;
		}

		color = new Vector4(((value >> 24) & 0xFF) / 255f, ((value >> 16) & 0xFF) / 255f, ((value >> 8) & 0xFF) / 255f,
			(value & 0xFF) / 255f);
		return true;
	}

	/// <summary>A printf-style number format ("%.2f", "%d", with "%%" for %) applied to a value.</summary>
	public static string FormatValue(string format, float value)
	{
		if (!float.IsFinite(value))
		{
			return "-";
		}

		if (string.IsNullOrEmpty(format))
		{
			return value.ToString("0.##", CultureInfo.InvariantCulture);
		}

		var start = -1;
		for (var i = 0; i < format.Length - 1; i++)
		{
			if (format[i] == '%')
			{
				if (format[i + 1] != '%')
				{
					start = i;
					break;
				}

				i++;
			}
		}

		if (start < 0)
		{
			return format.Replace("%%", "%");
		}

		var end = start + 1;
		var decimals = -1;
		while (end < format.Length && "0123456789.+- #".Contains(format[end]))
		{
			if (format[end] == '.')
			{
				var digits = end + 1;
				var n = 0;
				while (digits < format.Length && char.IsDigit(format[digits]))
				{
					n = (n * 10) + (format[digits] - '0');
					digits++;
				}

				decimals = n;
				end = digits;
				continue;
			}

			end++;
		}

		var kind = end < format.Length ? format[end] : 'f';
		var number = kind is 'd' or 'i'
			? ((int)MathF.Round(value)).ToString(CultureInfo.InvariantCulture)
			: value.ToString("F" + (decimals < 0 ? 3 : decimals), CultureInfo.InvariantCulture);

		var before = format[..start].Replace("%%", "%");
		var after = end + 1 <= format.Length ? format[Math.Min(format.Length, end + 1)..].Replace("%%", "%") : string.Empty;
		return before + number + after;
	}
}
