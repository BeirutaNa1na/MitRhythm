using ECommons.DalamudServices;

namespace MitRhythm.Engine;

/// <summary>Whose mitigation sheet the party plays by.</summary>
public enum MitSheet : byte
{
	LPDU,
	NAUR,
	Ikuya,
}

// The mit sheet in use. A sheet's plans have its name in brackets: "Default (NAUR).WHM.plan.csv", "M1 (Ikuya).Feint.plan.csv",
// "R1 (NAUR).PartyMit.plan.csv". The ones without a name are the usual times; "# Mits: LPDU" at the top of a timeline.csv says
// they follow that sheet (Dancing Mad).
internal static class MitSheets
{
	private const uint NorthAmerica = 2;
	private const uint Europe = 3;

	public static readonly MitSheet[] All = [MitSheet.LPDU, MitSheet.NAUR, MitSheet.Ikuya];

	private static uint _region = Europe;

	// The region of the data centre the character is on (visits included), or was on last while none is loaded.
	private static uint Region =>
		_region = Svc.Objects.LocalPlayer?.CurrentWorld.ValueNullable?.DataCenter.ValueNullable?.Region.RowId ?? _region;

	/// <summary>The usual sheet where the character plays: NAUR in North America, LPDU everywhere else.</summary>
	public static MitSheet ByServer => Region == NorthAmerica ? MitSheet.NAUR : MitSheet.LPDU;

	/// <summary>The sheet in use: the player's pick for this region, else the usual one there.</summary>
	public static MitSheet Current => Plugin.Config.MitSheetPicks.TryGetValue(Region, out var picked) ? picked : ByServer;

	/// <summary>Picks a sheet for the region the character is in. The usual one there isn't kept as a pick.</summary>
	public static void Pick(MitSheet sheet)
	{
		if (sheet == ByServer)
		{
			_ = Plugin.Config.MitSheetPicks.Remove(Region);
		}
		else
		{
			Plugin.Config.MitSheetPicks[Region] = sheet;
		}

		Plugin.Config.Save();
		FightClock.Reload();
	}

	/// <summary>
	/// The names a sheet's plans can have, best first. NAUR has no Dancing Mad sheet of its own: its page links Ikuya's.
	/// </summary>
	public static string[] FileNames(MitSheet sheet) =>
		sheet == MitSheet.NAUR ? [nameof(MitSheet.NAUR), nameof(MitSheet.Ikuya)] : [sheet.ToString()];

	/// <summary>Whether a plan's name in brackets is a sheet's.</summary>
	public static bool IsName(string name) => Array.Exists(All, s => name.Equals(s.ToString(), StringComparison.OrdinalIgnoreCase));
}
