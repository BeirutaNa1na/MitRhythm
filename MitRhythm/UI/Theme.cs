namespace MitRhythm.UI;

/// <summary>The game's own UI themes, in the order of its Theme Settings.</summary>
public enum GameTheme
{
	Dark,
	Light,
	ClassicFF,
	ClearBlue,
	ClearWhite,
	ClearGreen,
	ClearGrey,
	ClearPink,
}

/// <summary>The lane in a theme: the track, its edges, and what lies on it.</summary>
internal sealed record LaneColors(Vector4 Track, Vector4 Edge, Vector4 Ability, Vector4 Spell, Vector4 Other);

/// <summary>
/// The colours of each game theme, read from its window and button textures, for the parts drawn flat; the controls
/// themselves are the theme's own textures (<see cref="GameParts"/>).
/// </summary>
internal static class Theme
{
	// The logo's violet.
	private static readonly Vector4 Violet = Hex(0x9B6BFF);

	public static readonly string[] Names =
		["Dark", "Light", "Classic FF", "Clear Blue", "Clear White", "Clear Green", "Clear Grey", "Clear Pink"];

	//                                            light  page      header    text      muted     accent    outline
	private static readonly UiScheme[] Schemes =
	[
		Build(false, 0x302F30, 0x4C4C4C, 0xEEEEEE, 0xA9A399, 0xF0D9A0, 0x6E6450),
		Build(true, 0xF7DAB6, 0xF9E6CB, 0x3A2A1C, 0x7A6048, 0x8A4B14, 0xC58C61),
		Build(false, 0x21009C, 0x2920BD, 0xFFFFFF, 0xBFC4F2, 0xFFE27A, 0xC6C3C6),
		Build(false, 0x181C31, 0x1D3A78, 0xEAF1FF, 0x9FB2D8, 0x7DB4FF, 0x4279FF),
		Build(true, 0xB5B6BD, 0xCED0D3, 0x202124, 0x4B4E55, 0x7A4A10, 0x858890),
		Build(false, 0x214918, 0x3F6E21, 0xF0FAE8, 0xB4D0A4, 0xB9F27A, 0x6BDB52),
		Build(false, 0x293039, 0x4A5056, 0xF0F2F4, 0xAAB2BA, 0xE6D3A0, 0x8A9094),
		Build(true, 0xFFB2E7, 0xFFDBF7, 0x4A1238, 0x86406E, 0xA8207E, 0xE775D6),
	];

	//                 track     edge      ability   spell     for someone else
	private static readonly LaneColors[] Lanes =
	[
		LaneOf(0x1E1D20, 0xE3C27A, 0xD9A441, 0x5FA8D8, 0x6FCB8B),
		LaneOf(0xF3E2C6, 0xB5763C, 0xD07A2A, 0x3C7FB0, 0x5B8E3E),
		LaneOf(0x14006E, 0xC6C3C6, 0x6E8BFF, 0x4FD0E8, 0xFFE27A),
		LaneOf(0x10162B, 0x4279FF, 0x5C9BFF, 0x37D3E0, 0xFFC766),
		LaneOf(0xC9CBD1, 0x858890, 0x5F6F8C, 0x2F8FB0, 0xB07A2A),
		LaneOf(0x16330F, 0x6BDB52, 0x8FE35A, 0x4FC8C0, 0xF2D060),
		LaneOf(0x20262D, 0xAEB6BC, 0xC3CDD4, 0x6FA9D6, 0xE6C376),
		LaneOf(0xFFD3EF, 0xE775D6, 0xE0529F, 0x8A63D2, 0xE08A3C),
	];

	/// <summary>The theme's lane.</summary>
	public static LaneColors Lane => Lanes[(int)Id];

	/// <summary>The theme's lane, with the player's own colours for those that have one.</summary>
	public static LaneColors LaneNow
	{
		get
		{
			var (c, own) = (Lane, Plugin.Config);
			return new LaneColors(c.Track, own.EdgeColor ?? c.Edge, own.AbilityColor ?? c.Ability, own.SpellColor ?? c.Spell, own.OtherColor ?? c.Other);
		}
	}

	public static GameTheme Id => (int)Plugin.Config.Theme is >= 0 and < 8 ? Plugin.Config.Theme : GameTheme.Dark;

	public static UiScheme Current => Schemes[(int)Id];

	public static UiScheme Of(GameTheme theme) => Schemes[(int)theme];

	/// <summary>Where the theme's textures are under ui/uld/: "" for Dark, img01 to img07 for the others.</summary>
	public static string Folder => Id == GameTheme.Dark ? string.Empty : $"img0{(int)Id}/";

	/// <summary>The see-through themes, whose focused frame is a glow laid over the plain one.</summary>
	public static bool Clear => Id >= GameTheme.ClearBlue;

	/// <summary>Text on the theme's text fields, which are dark in some light themes and the other way round.</summary>
	public static Vector4 TextFieldInk => Id switch
	{
		GameTheme.Light or GameTheme.ClearWhite or GameTheme.ClearPink => Current.OnSurface,
		_ => Hex(0xF2F2F2),
	};

	private static LaneColors LaneOf(uint track, uint edge, uint ability, uint spell, uint other) =>
		new(Hex(track), Hex(edge), Hex(ability), Hex(spell), Hex(other));

	private static UiScheme Build(bool light, uint page, uint header, uint text, uint muted, uint accent, uint outline)
	{
		var (p, h, t, a, o) = (Hex(page), Hex(header), Hex(text), Hex(accent), Hex(outline));

		// Raised surfaces go toward white in light themes and in dark ones, sunken ones toward black (dark) or white (light).
		var up = Hex(0xFFFFFF);
		var away = light ? Hex(0x000000) : up;
		return new UiScheme
		{
			IsLight = light,
			Primary = a,
			OnPrimary = light ? up : p,
			PrimaryContainer = Mix(p, a, 0.25f),
			OnPrimaryContainer = t,
			PrimaryFixedDim = Mix(a, p, 0.2f),
			InversePrimary = Mix(p, a, 0.25f),

			Secondary = Violet,
			OnSecondary = up,
			SecondaryContainer = Mix(p, Violet, 0.35f),
			OnSecondaryContainer = t,
			Tertiary = light ? Mix(Violet, t, 0.45f) : Mix(Violet, up, 0.35f),
			OnTertiary = light ? up : p,
			TertiaryContainer = Mix(p, Violet, 0.25f),
			OnTertiaryContainer = t,

			Surface = p,
			SurfaceDim = Mix(p, Hex(0x000000), 0.15f),
			SurfaceBright = h,
			OnSurface = t,
			SurfaceContainerLowest = light ? Mix(p, up, 0.55f) : Mix(p, Hex(0x000000), 0.2f),
			SurfaceContainerLow = light ? Mix(p, up, 0.35f) : Mix(p, up, 0.04f),
			SurfaceContainer = Mix(p, away, 0.05f),
			SurfaceContainerHigh = Mix(p, away, 0.09f),
			SurfaceContainerHighest = Mix(p, away, 0.14f),
			OnSurfaceVariant = Hex(muted),
			InverseSurface = t,
			InverseOnSurface = p,
			Outline = o,
			OutlineVariant = Mix(p, o, 0.5f),
			Scrim = Hex(0x000000),
			Shadow = Hex(0x000000),

			Error = Hex(light ? 0xB3261Eu : 0xFFB4AB),
			OnError = Hex(light ? 0xFFFFFFu : 0x690005),
			ErrorContainer = Hex(light ? 0xF9C9BCu : 0x7A1C17),
			OnErrorContainer = Hex(light ? 0x410002u : 0xFFDAD6),
			Warning = Hex(light ? 0x8A5300u : 0xFFD240),
			OnWarning = Hex(light ? 0xFFFFFFu : 0x3D2E00),
			WarningContainer = Hex(light ? 0xFFD59Au : 0x5C4A12),
			OnWarningContainer = Hex(light ? 0x2B1700u : 0xFFE9A8),
			Success = Hex(light ? 0x2F6420u : 0x9BD07A),
			OnSuccess = Hex(light ? 0xFFFFFFu : 0x13300A),
			SuccessContainer = Hex(light ? 0xCDE6A8u : 0x2F4A22),
			OnSuccessContainer = Hex(light ? 0x0F2400u : 0xD3EFC2),
			Info = Hex(light ? 0x2F5F8Au : 0x9ECAFF),
			OnInfo = Hex(light ? 0xFFFFFFu : 0x003258),
			InfoContainer = Hex(light ? 0xCFDDEAu : 0x23415E),
			OnInfoContainer = Hex(light ? 0x0C2236u : 0xD1E4FF),
		};
	}

	public static Vector4 Hex(uint rgb) => new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

	private static Vector4 Mix(Vector4 from, Vector4 to, float amount) => Vector4.Lerp(from, to, amount) with { W = 1f };
}
