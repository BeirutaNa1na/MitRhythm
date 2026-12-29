using Dalamud.Configuration;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using MitRhythm.Engine;
using MitRhythm.UI;
using Newtonsoft.Json.Converters;

namespace MitRhythm;

public enum LaneDirection
{
	Vertical,
	Horizontal,
}

public enum LaneStyle
{
	/// <summary>A rhythm-game track.</summary>
	Music,

	/// <summary>Just the timeline.</summary>
	Simple,
}

/// <summary>The order of the Fights tab.</summary>
public enum FightSort
{
	Newest,
	Oldest,
	Kind,
	Name,
}

/// <summary>What the lane has beside the line of a mechanic.</summary>
public enum MarkStyle
{
	Words,
	Icons,
	Both,

	/// <summary>Only the line.</summary>
	None,
}

/// <summary>How the lane looks in one of its styles.</summary>
public sealed class LaneLook
{
	public LaneDirection Direction;
	public bool Reversed;
	public float LookAhead = 8f;
	public float Width = 0.6f;
	public float Opacity = 0.8f;
	public float NameBack = 0.75f;
	public float IconSize = 1f;

	// Actions
	public bool Names = true;
	public float NameSize = 1f;
	public bool Who = true;
	public bool Seconds = true;
	public bool Waits = true;

	// Mechanics
	public MarkStyle Marks = MarkStyle.Words;
	public float MarkSize = 1f;

	public bool Bar = true;
	public bool Count = true;
	public bool Clock = true;
	public bool Verdicts = true;
	public bool Position = true;
	public bool Plan = true;

	// Music only
	public float Perspective = 0.6f;
	public bool StageLights = true;
	public bool Orb = true;
	public bool BeatLines = true;
	public bool Effects = true;
}

public sealed class Config : IPluginConfiguration
{
	public int Version { get; set; } = 1;

	// Look
	public GameTheme Theme = GameTheme.Dark;

	// Fights
	public FightSort Sort = FightSort.Newest;

	// Plan
	public Dictionary<string, string> PlanChoice = [];
	public Dictionary<Job, PartyPosition> Positions = [];
	public HashSet<string> RowsOff = [];

	/// <summary>The mit sheet picked in each server region; missing = the usual one there (MitSheets.ByServer).</summary>
	public Dictionary<uint, MitSheet> MitSheetPicks = [];

	// Lane: window. It only ever shows in a duty with a timeline and in a preview.
	public bool LaneOn = true;
	public bool LaneLocked;
	public bool LaneBetweenPulls = true;

	// Lane: look
	public LaneStyle Style = LaneStyle.Music;
	public LaneLook MusicLook = new();
	public LaneLook SimpleLook = new()
	{
		Direction = LaneDirection.Horizontal,
		LookAhead = 15f,
		Width = 0.45f,
		Opacity = 0.6f,
		Bar = false,
		Count = false,
		Clock = false,
		Verdicts = false,
		Perspective = 0f,
		StageLights = false,
		Orb = false,
		BeatLines = false,
		Effects = false,
	};

	// Lane: what is on it
	public bool ShowGcds = true;
	public bool ShowOgcds = true;

	/// <summary>The mechanics left off it.</summary>
	[JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace, ItemConverterType = typeof(StringEnumConverter))]
	public HashSet<MarkKind> MarksOff = [MarkKind.BossCast];

	// Lane: own colours; none = the theme's
	public Vector4? AbilityColor;
	public Vector4? SpellColor;
	public Vector4? OtherColor;
	public Vector4? EdgeColor;

	/// <summary>How far outside the plan's own times an action with no hit to cover can be used.</summary>
	public float Leeway = 3f;

	/// <summary>Healers: the plan's abilities are used at their time (SemiAuto). The only setting that makes the plugin use actions.</summary>
	public bool SemiAuto;

	/// <summary>With semi-auto: Aetherflow and Addersgall the plan needs aren't spent by a single press (StackGuard).</summary>
	public bool KeepStacks = true;

	/// <summary>The hotbar buttons of planned actions get the game's highlight when it's time to press them (HotbarHighlight).</summary>
	public bool Highlight = true;

	// Sounds: 1-16 as <se.1> to <se.16>, 0 = none
	public int UseSound;
	public int MissedSound;
	public bool ChatSummary = true;

	/// <summary>The look of the style in use.</summary>
	[JsonIgnore]
	public LaneLook Look => Style == LaneStyle.Simple ? SimpleLook : MusicLook;

	public void Save() => Svc.PluginInterface.SavePluginConfig(this);
}
