using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using ECommons.DalamudServices;
using MitRhythm.Engine;

namespace MitRhythm.UI;

/// <summary>
/// The lane: one track, upright or lying down, in the theme's colours. The plan's actions come toward the bar and reach it
/// when it's time to use them; the strip behind one is how long it can wait and still cover what it's for. Drawn as a
/// rhythm game's, or as a plain timeline (Simple). It only shows in a duty with a timeline and in a preview.
/// </summary>
internal sealed class LaneWindow : Window
{
	private const ImGuiWindowFlags BaseFlags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar
		| ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoFocusOnAppearing
		| ImGuiWindowFlags.NoBackground;

	private const float VerdictSeconds = 1.2f;
	private const float UsedSeconds = 0.45f;

	// Between two side by side, across a track that goes from -1 to 1.
	private const float ColumnGap = 0.07f;

	private static readonly Vector4 White = Vector4.One;
	private static readonly Vector4 Black = new(0f, 0f, 0f, 1f);
	private static readonly Vector4 Yellow = new(1f, 0.92f, 0.45f, 1f);

	/// <summary>
	/// What stands beside the track: an action's name on one side (Mark = null), a mechanic's name or icon on the other. Also =
	/// what else it is: a raidwide that pushes.
	/// </summary>
	private readonly record struct Label(Vector2 At, Mark? Mark, MarkKind? Also, string Text, Vector4 Color, float Alpha);

	private readonly List<Label> _labels = [];
	private readonly List<(Vector2 Min, Vector2 Max)> _placed = [];
	private readonly HashSet<Mark> _named = [];

	// The rows on the track, which of them wait at the bar, and from where to where each goes across the track (-1 to 1).
	private readonly List<PlanRow> _shown = [];
	private readonly List<PlanRow> _waiting = [];
	private readonly Dictionary<PlanRow, Vector2> _places = [];
	private FightPlan? _placesOf;

	// This frame's track.
	private Vector2 _min;
	private Vector2 _max;
	private Vector2 _hit;      // middle of the bar
	private Vector2 _dir;      // from the bar to where actions appear
	private Vector2 _side;
	private float _length;
	private float _half;       // half the track's width at the bar
	private float _scale;
	private bool _vertical;
	private LaneColors _colors = Theme.LaneNow;

	// The player's position (MT, M1 ...), on the orb or on a button behind the bar; clicked, it changes. Null = none to show.
	private PartyPosition? _position;

	// Healers have no position: there it's semi-auto, on or off, and a click changes that, during a pull too.
	private bool _auto;

	// What stands there. Null = nothing.
	private string? _badgeText;
	private (Vector2 Min, Vector2 Max) _badge;
	private bool _badgeHovered;

	// The plan in use, on a small button by the orb or next to the other one; clicked between pulls, the next one is used.
	private const long PicksEvery = 3000;
	private List<PlanPick> _picks = [];
	private PlanPick? _pick;
	private FightPlan? _picksOf;
	private long _picksAt;
	private bool _planShown;
	private (Vector2 Min, Vector2 Max) _planBadge;
	private bool _planHovered;

	private static Config C => Plugin.Config;

	private static LaneLook Look => Plugin.Config.Look;

	private static bool Simple => Plugin.Config.Style == LaneStyle.Simple;

	/// <summary>A pull is going, so what the player presses is checked.</summary>
	private static bool Live => FightClock.Phase != null && !FightClock.Preview;

	public LaneWindow()
		: base("MitRhythm lane###MitRhythmLane", BaseFlags)
	{
		IsOpen = true;
		SizeCondition = ImGuiCond.FirstUseEver;
		Position = new Vector2(300f, 200f);
		PositionCondition = ImGuiCond.FirstUseEver;
		SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(120f, 90f), MaximumSize = new Vector2(3000f, 3000f) };
		RespectCloseHotkey = false;
		DisableWindowSounds = true;
		AllowPinning = false;
		AllowClickthrough = false;
	}

	// Each style keeps its own place and size, upright and lying down.
	public override void PreOpenCheck()
	{
		var upright = Look.Direction == LaneDirection.Vertical;
		WindowName = $"MitRhythm lane###MitRhythmLane{(Simple ? "Simple" : string.Empty)}{(upright ? string.Empty : "Wide")}";
		Size = Simple ? upright ? new Vector2(280f, 440f) : new Vector2(600f, 180f)
			: upright ? new Vector2(360f, 480f) : new Vector2(760f, 240f);
	}

	public override bool DrawConditions()
	{
		if (FightClock.Plan is not { Phases.Count: > 0 } || !Svc.ClientState.IsLoggedIn || Svc.Condition[ConditionFlag.OccupiedInCutSceneEvent])
		{
			return false;
		}

		return FightClock.Preview || (C.LaneOn && (C.LaneBetweenPulls || Live || FightClock.Countdown > 0f));
	}

	public override void PreDraw()
	{
		// Locked, only these buttons take the mouse. The position and plan not during a pull: they don't change then.
		var onBadge = ((_auto || (_position != null && !Live)) && ImGui.IsMouseHoveringRect(_badge.Min, _badge.Max, false))
			|| (_planShown && _picks.Count > 1 && !Live && ImGui.IsMouseHoveringRect(_planBadge.Min, _planBadge.Max, false));
		Flags = BaseFlags | (C.LaneLocked
			? ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | (onBadge ? ImGuiWindowFlags.None : ImGuiWindowFlags.NoInputs)
			: ImGuiWindowFlags.None);
		ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
		ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
	}

	public override void PostDraw() => ImGui.PopStyleVar(2);

	public override void Draw()
	{
		if (FightClock.Plan is not { Phases.Count: > 0 } plan)
		{
			return;
		}

		var dl = ImGui.GetWindowDrawList();
		_scale = ImGuiHelpers.GlobalScale;
		_colors = Theme.LaneNow;
		_labels.Clear();
		_named.Clear();
		_min = ImGui.GetWindowPos();
		_max = _min + ImGui.GetWindowSize();

		// Before the pull it stands at the start of the fight, and comes down with the countdown.
		var phase = FightClock.Phase ?? plan.Phases[0];
		var time = FightClock.Phase != null ? FightClock.Time : -FightClock.Countdown;
		_min.Y += DrawHeader(dl, plan, phase, time);
		_position = Look.Position ? PartyPositions.Get(plan.Job, plan.Folder) : null;
		_auto = Look.Position && SemiAuto.Supports(plan.Job);
		_badgeText = _position is { } position ? PartyPositions.Name(position) : _auto ? C.SemiAuto ? "Auto on" : "Auto off" : null;
		FindPicks(plan);
		SetTrack();
		TakeClick(plan);
		TakePlanClick(plan);
		if (Look.StageLights)
		{
			DrawStageLights(dl);
		}

		DrawTrack(dl, time);
		DrawFight(dl, plan, phase, time);
		DrawBar(dl, Flash(plan, phase, time));

		// What the next phase opens with, dimmed: when it starts is only about known.
		if (plan.NextPhase(phase) is { } next)
		{
			var away = plan.PhaseEnd(phase) + FightClock.PreviewGap - time;
			DrawRows(dl, plan, next, FightClock.Preview ? -away : -MathF.Max(1f, away), 0.4f);
		}

		DrawRows(dl, plan, phase, time, 1f);
		DrawLabels(dl);
		DrawVerdict(dl);
		if (!C.LaneLocked)
		{
			var a = ImGui.GetWindowPos();
			dl.AddRect(a + Vector2.One, _max - Vector2.One, Col(_colors.Edge, 0.8f), 4f * _scale, ImDrawFlags.None, 1.5f * _scale);
			NameCentered(dl, new Vector2((_min.X + _max.X) * 0.5f, _min.Y + (10f * _scale)), 13f, 0.85f, "Drag to move, corner to resize");
		}
	}

	#region Track

	private void SetTrack()
	{
		_vertical = Look.Direction == LaneDirection.Vertical;
		var size = _max - _min;
		var width = _vertical ? size.X : size.Y;
		var bar = MathF.Max(26f, (21f * Look.IconSize) + 5f) * _scale;
		var button = _badgeText is { } text && !HasOrb ? ButtonSize(text) : Vector2.Zero;
		var planButton = _planShown ? ButtonSize(_pick!.Label, PlanFont) : Vector2.Zero;
		var gap = 4f * _scale;
		planButton.X = MathF.Min(planButton.X, MathF.Max(40f * _scale, HasOrb || !_vertical ? 130f * _scale : size.X - button.X - gap));

		// Without an orb the two share the place behind the bar: side by side upright, one over the other lying down.
		var pair = button != Vector2.Zero && _planShown;
		var both = _vertical ? new Vector2(button.X + planButton.X + (pair ? gap : 0f), MathF.Max(button.Y, planButton.Y))
			: new Vector2(MathF.Max(button.X, planButton.X), button.Y + planButton.Y + (pair ? gap : 0f));
		var orb = HasOrb ? _vertical ? 0f : MathF.Max(OrbRadius(width) * 1.4f, _planShown ? planButton.X + (24f * _scale) - bar : 0f)
			: both == Vector2.Zero ? 0f : (_vertical ? both.Y : both.X) + (6f * _scale);
		_half = width * 0.5f * Math.Clamp(Look.Width, 0.2f, 1f);
		_length = MathF.Max(20f, (_vertical ? size.Y : size.X) - bar - orb - (6f * _scale));
		var center = (_min + _max) * 0.5f;
		var back = bar + orb;
		if (_vertical)
		{
			_side = new Vector2(1f, 0f);
			_dir = new Vector2(0f, Look.Reversed ? 1f : -1f);
			_hit = new Vector2(center.X, Look.Reversed ? _min.Y + back : _max.Y - back);
		}
		else
		{
			_side = new Vector2(0f, 1f);
			_dir = new Vector2(Look.Reversed ? -1f : 1f, 0f);
			_hit = new Vector2(Look.Reversed ? _max.X - back : _min.X + back, center.Y);
		}

		if (HasOrb)
		{
			var (c, r) = OrbPlace();
			_badge = (c - new Vector2(r), c + new Vector2(r));

			// Upright, on the orb's side toward where actions appear: behind it the window ends. Lying down, under it.
			var room = _hit.X - _half - _min.X + (14f * _scale);
			planButton.X = _vertical ? MathF.Min(planButton.X, MathF.Max(40f * _scale, room)) : planButton.X;
			var off = r + (planButton.Y * 0.5f) + gap;
			var at = c + (_vertical ? _dir * off : new Vector2(0f, off)) - (planButton * 0.5f);
			at = Vector2.Clamp(at, _min, Vector2.Max(_min, _max - planButton));
			_planBadge = (at, at + planButton);
		}
		else
		{
			var c = _hit - (_dir * (back - ((_vertical ? both.Y : both.X) * 0.5f) - (1f * _scale)));
			var start = c - (both * 0.5f);
			var at = _vertical ? start : start with { X = c.X - (button.X * 0.5f) };
			_badge = (at, at + button);
			at = _vertical ? start with { X = start.X + both.X - planButton.X } : new Vector2(c.X - (planButton.X * 0.5f), start.Y + both.Y - planButton.Y);
			_planBadge = (at, at + planButton);
		}
	}

	private static bool HasOrb => !Simple && Look.Orb;

	private (Vector2 Center, float Radius) OrbPlace()
	{
		var r = OrbRadius(_half * 2f / Math.Clamp(Look.Width, 0.2f, 1f));
		return (_vertical ? _hit - (_side * (_half + (r * 0.85f))) + (_dir * ((r * 0.75f) - (18f * _scale))) : _hit - (_dir * ((18f * _scale) + (r * 0.75f))), r);
	}

	private static float PlanFont => HasOrb ? 14f : 16f;

	private static Vector2 ButtonSize(string text, float font = 16f)
	{
		ImGui.PushFont(UiFonts.Axis(font));
		var size = ImGui.CalcTextSize(text) + (new Vector2(16f, 8f) * ImGuiHelpers.GlobalScale);
		ImGui.PopFont();
		return size;
	}

	// A click on the position goes to the job's other one, and on semi-auto turns it on or off.
	private void TakeClick(FightPlan plan)
	{
		_badgeHovered = false;
		if (_auto)
		{
			ImGui.SetCursorScreenPos(_badge.Min);
			var pressed = ImGui.InvisibleButton("##auto", _badge.Max - _badge.Min);
			if (ImGui.IsItemHovered())
			{
				_badgeHovered = true;
				ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
				UiTooltip.Show(C.SemiAuto ? "Semi-auto is on: planned abilities are pressed for you. Click to turn it off."
					: "Semi-auto is off: you press everything. Click to have planned abilities pressed for you.");
			}

			if (pressed)
			{
				C.SemiAuto = !C.SemiAuto;
				C.Save();
			}

			return;
		}

		if (_position is not { } position || PartyPositions.Next(plan.Job) is not { } next)
		{
			return;
		}

		ImGui.SetCursorScreenPos(_badge.Min);
		var clicked = ImGui.InvisibleButton("##position", _badge.Max - _badge.Min);
		if (!ImGui.IsItemHovered())
		{
			return;
		}

		if (Live)
		{
			UiTooltip.Show($"{plan.Job} {PartyPositions.Name(position)}. You can change it after the pull.");
			return;
		}

		_badgeHovered = true;
		ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
		UiTooltip.Show($"{plan.Job} {PartyPositions.Name(position)}. Click for {PartyPositions.Name(next)}.");
		if (clicked)
		{
			PartyPositions.Set(plan.Job, next);
		}
	}

	// The plans there are to pick from, and which one the lane has. It's looked up in files, so not every frame.
	private void FindPicks(FightPlan plan)
	{
		if (Look.Plan && (_picksOf != plan || (!Live && Environment.TickCount64 - _picksAt >= PicksEvery)))
		{
			_picksAt = Environment.TickCount64;
			try
			{
				_picks = PlanPicks.For(plan.Folder, plan.Job);

				// Not there: another was just picked, and is read next.
				_pick = _picks.Find(p => p.PlanPath == plan.PlanPath && p.SharedPath == plan.SharedPath) ?? (_picksOf == plan ? _pick : null);
				_picksOf = plan;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				// Being written: tried again.
			}
		}

		// The only plan there is, and a usual one: nothing to tell.
		_planShown = Look.Plan && _picksOf == plan && _pick != null && (_picks.Count > 1 || _pick.Label != PlanPicks.Usual);
	}

	// A click on the plan goes to the next one, between pulls.
	private void TakePlanClick(FightPlan plan)
	{
		_planHovered = false;
		if (!_planShown || _pick is not { } pick)
		{
			return;
		}

		ImGui.SetCursorScreenPos(_planBadge.Min);
		var clicked = ImGui.InvisibleButton("##plan", _planBadge.Max - _planBadge.Min);
		if (!ImGui.IsItemHovered())
		{
			return;
		}

		var about = $"{plan.Job} plan: {pick.Label}.{(pick.Detail.Length > 0 ? $" {pick.Detail}" : string.Empty)}";
		if (_picks.Count < 2 || Live)
		{
			UiTooltip.Show(_picks.Count < 2 ? about : $"{about}\nYou can change it after the pull.");
			return;
		}

		var next = _picks[(_picks.IndexOf(pick) + 1) % _picks.Count];
		_planHovered = true;
		ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
		UiTooltip.Show($"{about}\nClick for {next.Label}.{(next.Sheet != MitSheets.Current ? " The mit sheet applies to every fight." : string.Empty)}");
		if (clicked)
		{
			PlanPicks.Use(plan.Folder, plan.Job, next);
		}
	}

	private static float OrbRadius(float width) => MathF.Min(width * 0.17f, 46f * ImGuiHelpers.GlobalScale);

	// Size at a depth: 1 at the bar (0), smaller toward where actions appear (1).
	private static float SizeAt(float depth) => 1f / (1f + (Math.Clamp(Look.Perspective, 0f, 1f) * 2f * MathF.Max(0f, depth)));

	// Screen point at a depth (seconds away / look-ahead) and across the track (-1 to 1).
	private Vector2 At(float depth, float across)
	{
		var far = SizeAt(1f);
		var along = far > 0.99f ? depth : (1f - SizeAt(depth)) / (1f - far);
		return _hit + (_dir * _length * along) + (_side * _half * across * SizeAt(depth));
	}

	private void Strip(ImDrawListPtr dl, float from, float to, float left, float right, Vector4 color, float alphaFrom, float alphaTo)
	{
		// Without edge smoothing: it leaves a seam between the pieces.
		var flags = dl.Flags;
		dl.Flags &= ~ImDrawListFlags.AntiAliasedFill;
		var steps = Math.Clamp((int)((to - from) * 24f), 1, 24);
		for (var i = 0; i < steps; i++)
		{
			var a = from + ((to - from) * i / steps);
			var b = from + ((to - from) * (i + 1) / steps);
			dl.AddQuadFilled(At(a, left), At(a, right), At(b, right), At(b, left),
				Col(color, alphaFrom + ((alphaTo - alphaFrom) * (i + 0.5f) / steps)));
		}

		dl.Flags = flags;
	}

	private void DrawTrack(ImDrawListPtr dl, float time)
	{
		var opacity = Look.Opacity;
		if (Simple)
		{
			// A plain strip that also goes on under what waits at the line.
			var back = _dir * MathF.Max(26f, (21f * Look.IconSize) + 5f) * _scale;
			var (p, q) = (At(0f, -1f) - back, At(1f, 1f));
			var (min, max) = (Vector2.Min(p, q), Vector2.Max(p, q));
			dl.AddRectFilled(min, max, Col(_colors.Track, opacity), 5f * _scale);
			dl.AddRect(min, max, Col(_colors.Edge, opacity * 0.6f), 5f * _scale, ImDrawFlags.None, 1f * _scale);
			return;
		}

		Strip(dl, 0f, 1f, -1f, 1f, _colors.Track, opacity, opacity * 0.55f);
		if (Look.BeatLines)
		{
			const float Beat = 2.5f;
			for (var t = Beat - (((time % Beat) + Beat) % Beat); t < Look.LookAhead; t += Beat)
			{
				var d = t / Look.LookAhead;
				dl.AddLine(At(d, -1f), At(d, 1f), Col(Ui.Scheme.OnSurface, 0.16f * (1f - (d * 0.6f))), 1f * _scale);
			}
		}

		// The edges: a wide soft glow, the colour, and a bright core.
		foreach (var edge in (ReadOnlySpan<float>)[-1f, 1f])
		{
			dl.AddLine(At(0f, edge), At(1f, edge), Col(_colors.Edge, 0.18f), 11f * _scale);
			dl.AddLine(At(0f, edge), At(1f, edge), Col(_colors.Edge, 0.9f), 5f * _scale);
			dl.AddLine(At(0f, edge), At(1f, edge), Col(Vector4.Lerp(_colors.Edge, White, 0.75f), 0.9f), 1.6f * _scale);
		}
	}

	private void DrawStageLights(ImDrawListPtr dl)
	{
		// Out-of-focus lights beside the track, slowly breathing. Fixed places from a small hash.
		var size = _max - _min;
		var now = (float)ImGui.GetTime();
		dl.PushClipRect(_min, _max, true);
		for (var i = 0; i < 26; i++)
		{
			var u = Hash(i * 3);
			var v = Hash((i * 3) + 1);
			var w = Hash((i * 3) + 2);
			var across = u < 0.5f ? u * 0.5f : 0.75f + ((u - 0.5f) * 0.5f);
			var p = _min + (_vertical ? new Vector2(size.X * across, size.Y * v) : new Vector2(size.X * v, size.Y * across));
			var color = Vector4.Lerp(i % 3 == 0 ? _colors.Ability : _colors.Edge, White, 0.35f);
			var glow = 0.5f + (0.5f * MathF.Sin((now * (0.5f + w)) + (i * 1.7f)));
			dl.AddCircleFilled(p, (6f + (10f * w)) * _scale, Col(color, Look.Opacity * (0.05f + (0.13f * glow))), 20);
		}

		dl.PopClipRect();
	}

	private static float Hash(int n)
	{
		var x = MathF.Sin((n * 12.9898f) + 78.233f) * 43758.547f;
		return x - MathF.Floor(x);
	}

	// The theme's button across the track, lit when something is used. Simple: a line.
	private void DrawBar(ImDrawListPtr dl, float flash)
	{
		DrawTrackBar(dl, flash);
		if (_planShown)
		{
			DrawButton(dl, _planBadge, _pick!.Label, PlanFont, _planHovered, 1f);
		}
	}

	private void DrawTrackBar(ImDrawListPtr dl, float flash)
	{
		if (Simple)
		{
			var reach = _side * (_half + (4f * _scale));
			dl.AddLine(_hit - reach, _hit + reach, Col(Ui.Scheme.Primary, 1f), 2.5f * _scale);
			DrawBadge(dl);
			return;
		}

		var thick = 20f * _scale;
		var out1 = _side * (_half + (3f * _scale));
		var (a, b, down) = (_hit - out1, _hit + out1, -_dir * thick);
		if (!DrawButton(dl, a, b, down))
		{
			dl.AddQuadFilled(a, b, b + down, a + down, Col(Ui.Scheme.SurfaceBright, 0.95f));
		}

		if (flash > 0f)
		{
			dl.AddQuadFilled(a, b, b + down, a + down, Col(White, flash * 0.5f));
		}

		(a, b) = (_hit - (_side * _half), _hit + (_side * _half));
		dl.AddLine(a, b, Col(_colors.Edge, 0.4f), 8f * _scale);
		dl.AddLine(a, b, Col(Vector4.Lerp(_colors.Edge, White, 0.8f), 0.95f), 2.2f * _scale);
		if (Look.Orb)
		{
			DrawOrb(dl, flash);
		}
		else
		{
			DrawBadge(dl);
		}
	}

	// Off is dimmed.
	private float BadgeInk => _auto && !C.SemiAuto ? 0.55f : 1f;

	// The position, or semi-auto, without an orb: a small button behind the bar.
	private void DrawBadge(ImDrawListPtr dl)
	{
		if (_badgeText is { } text)
		{
			DrawButton(dl, _badge, text, 16f, _badgeHovered, BadgeInk);
		}
	}

	private void DrawButton(ImDrawListPtr dl, (Vector2 Min, Vector2 Max) at, string text, float font, bool hovered, float ink)
	{
		var (min, max) = at;
		dl.AddRectFilled(min, max, Col(hovered ? Ui.Scheme.SurfaceBright : Ui.Scheme.Surface, MathF.Max(0.75f, Look.Opacity)), 5f * _scale);
		dl.AddRect(min, max, Col(hovered ? Ui.Scheme.Primary : _colors.Edge, 0.9f), 5f * _scale, ImDrawFlags.None, 1.5f * _scale);
		ImGui.PushFont(UiFonts.Axis(font));
		text = UiDraw.Truncate(text, max.X - min.X - (8f * _scale));
		dl.AddText(((min + max) - ImGui.CalcTextSize(text)) * 0.5f, Col(Ui.Scheme.OnSurface, ink), text);
		ImGui.PopFont();
	}

	// The game's button from a to b, whichever way that goes: its two ends as they are, the middle stretched.
	private static bool DrawButton(ImDrawListPtr dl, Vector2 a, Vector2 b, Vector2 down)
	{
		var part = GameParts.Button;
		if (!GameParts.TryGet(part, out var texture))
		{
			return false;
		}

		const float End = 14f;
		var along = b - a;
		var end = Vector2.Normalize(along) * MathF.Min(along.Length() * 0.5f, down.Length() * End / part.H);
		var size = new Vector2(texture.Width, texture.Height) * 0.5f;
		void Piece(Vector2 from, Vector2 to, float u0, float u1) => dl.AddImageQuad(texture.Handle, from, to, to + down, from + down,
			new Vector2(part.U + u0, part.V) / size, new Vector2(part.U + u1, part.V) / size,
			new Vector2(part.U + u1, part.V + part.H) / size, new Vector2(part.U + u0, part.V + part.H) / size);
		Piece(a, a + end, 0f, End);
		Piece(a + end, b - end, End, part.W - End);
		Piece(b - end, b, part.W - End, part.W);
		return true;
	}

	private void DrawOrb(ImDrawListPtr dl, float flash)
	{
		var (c, r) = OrbPlace();
		var faint = _badgeText != null ? 0.3f : 1f; // behind the words
		dl.AddCircleFilled(c, r, Col(_colors.Track, 0.95f), 40);
		for (var k = 5; k >= 1; k--)
		{
			dl.AddCircleFilled(c, r * 0.16f * k, Col(_colors.Edge, 0.12f + (0.1f * flash)), 32);
		}

		// The star in the orb, turning slowly and bursting when something is used.
		var turn = (float)ImGui.GetTime() * 0.4f;
		var star = Vector4.Lerp(_colors.Edge, Theme.Current.IsLight ? Black : White, 0.4f);
		for (var i = 0; i < 8; i++)
		{
			var angle = turn + (i * MathF.PI / 4f);
			var ray = r * (i % 2 == 0 ? 0.62f : 0.38f) * (1f + (0.45f * flash));
			dl.AddLine(c, c + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * ray), Col(star, 0.8f * faint), 1.6f * _scale);
		}

		if (_badgeText is { } text)
		{
			// As big as fits: "MT" on one line, "Fake melee" and "Auto off" on two.
			var words = text.Split(' ');
			var px = r * (words.Length > 1 ? 0.62f : 1.05f);
			for (var i = 0; i < words.Length; i++)
			{
				TextCentered(dl, c + new Vector2(0f, (i - ((words.Length - 1) * 0.5f)) * px * 0.95f), px, White, BadgeInk, words[i]);
			}
		}
		else
		{
			dl.AddCircleFilled(c, r * (0.13f + (0.12f * flash)), Col(Vector4.Lerp(_colors.Edge, White, 0.8f), 0.95f), 20);
		}

		dl.AddCircle(c, r, Col(_badgeHovered ? White : _colors.Edge, 0.95f), 40, (_badgeHovered ? 3.5f : 2.5f) * _scale);
		dl.AddCircle(c, r * 0.93f, Col(White, 0.35f), 40, 1f * _scale);
	}

	// 1 just as an action is used in time, 0 a moment later.
	private static float Flash(FightPlan plan, string phase, float time)
	{
		var age = UsedSeconds;
		if (Live && PressCheck.Last is { Verdict: Verdict.Excellent } last)
		{
			age = (float)(DateTime.Now - last.JudgedAt).TotalSeconds;
		}
		else if (FightClock.Preview)
		{
			foreach (var r in plan.Rows)
			{
				age = r.Phase == phase && r.Start <= time && PressCheck.Active(r) ? MathF.Min(age, time - r.Start) : age;
			}
		}

		return Math.Clamp(1f - (age / UsedSeconds), 0f, 1f);
	}

	#endregion

	#region Fight

	private static bool Shown(MarkKind kind) => !C.MarksOff.Contains(kind);

	/// <summary>A hit's or window's colour, deeper in the light themes.</summary>
	internal static Vector4 ColorOf(MarkKind kind)
	{
		var color = kind switch
		{
			MarkKind.Tankbuster => new Vector4(1f, 0.33f, 0.33f, 1f),
			MarkKind.Heavy => new Vector4(1f, 0.45f, 0.75f, 1f),
			MarkKind.Raidwide => new Vector4(1f, 0.65f, 0.25f, 1f),
			MarkKind.Knockback or MarkKind.Move => new Vector4(0.45f, 0.85f, 1f, 1f),
			MarkKind.Potion => new Vector4(0.45f, 1f, 0.7f, 1f),
			_ => new Vector4(0.75f, 0.75f, 0.8f, 1f),
		};
		return Theme.Current.IsLight ? Vector4.Lerp(color, Black, 0.35f) with { W = 1f } : color;
	}

	private void DrawFight(ImDrawListPtr dl, FightPlan plan, string phase, float time)
	{
		foreach (var m in plan.Marks)
		{
			var (from, to) = (m.Start - time, m.End - time);
			if (Mark.Lands(m.Kind) || m.Phase != phase || to < 0f || from > Look.LookAhead || !Shown(m.Kind))
			{
				continue;
			}

			if (to > from)
			{
				Strip(dl, MathF.Max(0f, from) / Look.LookAhead, MathF.Min(1f, to / Look.LookAhead), -1f, 1f, ColorOf(m.Kind), 0.18f, 0.12f);
			}

			DrawMoment(dl, m, null, from, 2f);
		}

		Hit? before = null;
		foreach (var h in plan.Hits)
		{
			if (h.Mark.Phase != phase || h.Time < time || h.Time - time > Look.LookAhead || !Shown(h.Mark.Kind) ||
				(before != null && before.IsSameMoment(h)))
			{
				continue;
			}

			before = h;
			var also = plan.Hits.Find(o => o.IsSameMoment(h) && o.Mark.Kind != h.Mark.Kind && Shown(o.Mark.Kind))?.Mark.Kind;
			DrawMoment(dl, h.Mark, also, h.Time - time, h.Number == 1 ? 3f : 1.8f);
		}
	}

	// A line across the track, named once however often it lands.
	private void DrawMoment(ImDrawListPtr dl, Mark mark, MarkKind? also, float away, float thick)
	{
		var color = ColorOf(mark.Kind);
		var d = MathF.Max(0f, away) / Look.LookAhead;
		if (away >= 0f)
		{
			dl.AddLine(At(d, -1f), At(d, 1f), Col(color, 0.95f), thick * _scale * MathF.Max(0.5f, SizeAt(d)));
		}

		if (Look.Marks != MarkStyle.None && d < 0.95f && _named.Add(mark))
		{
			AddLabel(new Label(At(d, 1f), mark, also, mark.Short, Vector4.Lerp(color, Theme.Current.IsLight ? Black : White, 0.35f), 1f));
		}
	}

	#endregion

	#region Actions

	private void DrawRows(ImDrawListPtr dl, FightPlan plan, string phase, float time, float alpha)
	{
		_shown.Clear();
		foreach (var r in plan.Rows)
		{
			if (r.Phase == phase && r.Start - time <= Look.LookAhead && PressCheck.Active(r))
			{
				_shown.Add(r);
			}
		}

		Place(plan, time);
		float Alpha(PlanRow r) => alpha * Math.Clamp((Look.LookAhead - r.Start + time) / (Look.LookAhead * 0.12f), 0f, 1f);

		// A preview uses everything as its time comes.
		bool Open(PlanRow r) => Live ? r.Verdict == null : !FightClock.Preview || time < r.Start;
		if (Look.Waits)
		{
			foreach (var r in _shown)
			{
				if (Open(r))
				{
					DrawWait(dl, r, time, Alpha(r));
				}
			}
		}

		// Far ones first, so nearer ones are on top.
		for (var i = _shown.Count - 1; i >= 0; i--)
		{
			var r = _shown[i];
			if (Open(r))
			{
				DrawRow(dl, r, time, Alpha(r));
			}
			else if (Live)
			{
				DrawUsed(dl, r, r.Verdict!.Value, (float)(DateTime.Now - r.JudgedAt).TotalSeconds, MathF.Max(0f, r.Start - r.UsedAt ?? 0f));
			}
			else
			{
				DrawUsed(dl, r, Verdict.Excellent, time - r.Start, 0f);
			}
		}
	}

	// Each has its column of the plan. Ones that wait at the bar and would be on top of each other go side by side.
	private void Place(FightPlan plan, float time)
	{
		if (_placesOf != plan)
		{
			_places.Clear();
			_placesOf = plan;
		}

		_waiting.Clear();
		if (Live)
		{
			_waiting.AddRange(_shown.Where(r => r.Verdict == null && r.Start <= time));
		}

		static bool Overlap(PlanRow a, PlanRow b) => a.Column * b.Columns < (b.Column + 1) * a.Columns && b.Column * a.Columns < (a.Column + 1) * b.Columns;
		var crowded = _waiting.Exists(a => _waiting.Exists(b => a != b && Overlap(a, b)));

		// On a narrow track they go past its edges rather than get too small to read.
		var least = 30f * Look.IconSize * _scale / _half;
		foreach (var r in _shown)
		{
			var (column, columns) = crowded && _waiting.IndexOf(r) is >= 0 and var i ? (i, _waiting.Count) : (r.Column, r.Columns);
			var width = 2f / columns;
			width = r.Start <= time ? MathF.Max(width, least) : width;
			var left = width * (column - (columns * 0.5f));
			var to = new Vector2(left + ColumnGap, left + width - ColumnGap);
			_places[r] = _places.TryGetValue(r, out var at) ? Vector2.Lerp(at, to, MathF.Min(1f, ImGui.GetIO().DeltaTime * 12f)) : to;
		}
	}

	private Vector4 ColorOf(PlanRow r) => r.Who is "Co-tank" or "Tank" or "Low HP" ? _colors.Other : r.Gcd ? _colors.Spell : _colors.Ability;

	// How long it can still wait: as far up the track as its last moment is away.
	private void DrawWait(ImDrawListPtr dl, PlanRow r, float time, float alpha)
	{
		var (from, until) = (MathF.Max(0f, r.Start - time) / Look.LookAhead, MathF.Min(1f, (r.Latest - time) / Look.LookAhead));
		if (until <= from)
		{
			return;
		}

		var place = _places[r];
		var mid = (place.X + place.Y) * 0.5f;
		var tail = Simple ? 3f * _scale / _half : (place.Y - place.X) * 0.24f;
		var near = Simple || r.Start <= time ? 0.65f : 0.42f;
		Strip(dl, from, until, mid - tail, mid + tail, ColorOf(r), alpha * near, alpha * (Simple ? near : 0.14f));
	}

	private void DrawRow(ImDrawListPtr dl, PlanRow r, float time, float alpha)
	{
		var (from, until) = (r.Start - time, r.Latest - time);
		var due = from <= 0f;
		var late = until < 0f;
		var color = late ? Vector4.Lerp(ColorOf(r), new Vector4(0.5f, 0.5f, 0.5f, 1f), 0.7f) : ColorOf(r);
		alpha *= late ? 0.7f : 1f;
		var depth = MathF.Max(0f, from) / Look.LookAhead;
		var size = SizeAt(depth);
		var (a, b) = (At(depth, _places[r].X), At(depth, _places[r].Y));
		var along = Vector2.Abs(_dir);
		var thick = 24f * _scale * Look.IconSize * size;
		var min = Vector2.Min(a, b) - (along * thick * 0.5f);
		var max = Vector2.Max(a, b) + (along * thick * 0.5f);
		var round = MathF.Min(max.X - min.X, max.Y - min.Y) * 0.32f;
		var ready = time >= r.Earliest && !late;
		if (!Simple)
		{
			DrawPill(dl, min, max, round, size, color, alpha, ready, due);
		}

		var room = (_vertical ? max.X - min.X : max.Y - min.Y) * 0.95f;
		var icon = MathF.Min(room, 42f * _scale * Look.IconSize * MathF.Max(0.55f, size));
		var center = (min + max) * 0.5f;
		DrawIcon(dl, r, center, icon, alpha);
		if (Simple && ready)
		{
			var half = new Vector2(icon * 0.5f);
			dl.AddRect(center - half, center + half, Col(due ? Yellow : color, alpha), icon * 0.14f, ImDrawFlags.None, 2f * _scale);
		}

		if (Look.Seconds && late)
		{
			TextCentered(dl, center + new Vector2(0f, icon * 0.1f), icon * 0.42f, new Vector4(1f, 0.6f, 0.35f, 1f), 1f, "late");
		}
		else if (Look.Seconds && from < 10f)
		{
			var text = due ? until < 9.95f ? until.ToString("0.0") : until.ToString("0") : MathF.Ceiling(from).ToString("0");
			TextCentered(dl, center + new Vector2(0f, icon * 0.1f), icon * (due ? 0.5f : 0.55f), due ? Yellow : White, alpha, text);
		}

		var label = Look.Who && r.Who.Length > 0 ? Look.Names ? $"{r.Action} ({r.Who})" : r.Who : Look.Names ? r.Action : string.Empty;
		if (label.Length > 0 && !due && depth < 0.9f)
		{
			AddLabel(new Label(_vertical ? At(depth, -1f) with { Y = center.Y } : At(depth, -1f) with { X = center.X }, null, null, label, Ui.Scheme.OnSurface, alpha));
		}
	}

	// The glossy pill an icon stands on. It glows from when a press already covers everything.
	private void DrawPill(ImDrawListPtr dl, Vector2 min, Vector2 max, float round, float size, Vector4 color, float alpha, bool ready, bool due)
	{
		if (ready)
		{
			var pulse = 0.5f + (0.5f * MathF.Sin((float)ImGui.GetTime() * 9f));
			var grow = new Vector2((due ? 6f : 3.5f) * _scale);
			dl.AddRectFilled(min - grow, max + grow, Col(Vector4.Lerp(color, White, 0.35f), alpha * (due ? 0.25f + (0.25f * pulse) : 0.3f)), round + grow.X);
		}

		dl.AddRectFilled(min + new Vector2(0f, 2f * _scale), max + new Vector2(0f, 4f * _scale * size), Col(Vector4.Lerp(color, Black, 0.6f), alpha), round);
		dl.AddRectFilled(min, max, Col(color, alpha), round);
		var shine = new Vector2(2.5f * _scale * size);
		dl.AddRectFilled(min + shine, new Vector2(max.X - shine.X, (min.Y + max.Y) * 0.5f), Col(White, alpha * 0.38f), round * 0.8f);
		dl.AddRect(min, max, Col(Vector4.Lerp(color, White, 0.65f), alpha), round, ImDrawFlags.None, 1.4f * _scale);
	}

	private static void DrawIcon(ImDrawListPtr dl, PlanRow r, Vector2 center, float size, float alpha)
	{
		var min = center - new Vector2(size * 0.5f);
		var max = center + new Vector2(size * 0.5f);
		if (r.Icon != 0 && Icons.Get(r.Icon) is { } texture)
		{
			_ = UiActionIcon.Image(dl, texture, min, max, size * 0.14f, alpha);
			_ = UiActionIcon.Frame(dl, min, max, alpha);
		}
		else
		{
			dl.AddRectFilled(min, max, Col(Black, alpha * 0.6f), size * 0.14f);
			TextCentered(dl, center, size * 0.6f, White, alpha, r.Action.Length > 0 ? r.Action[..1] : "?");
		}
	}

	// Used in time: the icon grows and fades in a ring where it was (Simple: just fades). Else it drops away.
	private void DrawUsed(ImDrawListPtr dl, PlanRow r, Verdict verdict, float age, float early)
	{
		var t = age / UsedSeconds;
		if (t is < 0f or >= 1f || verdict == Verdict.Skipped)
		{
			return;
		}

		var depth = MathF.Min(1f, early / Look.LookAhead);
		var center = At(depth, (_places[r].X + _places[r].Y) * 0.5f);
		var icon = 42f * _scale * Look.IconSize * SizeAt(depth);
		if (verdict != Verdict.Excellent)
		{
			DrawIcon(dl, r, center - (_dir * t * 26f * _scale), icon * (1f - (0.3f * t)), (1f - t) * 0.6f);
			return;
		}

		if (Look.Effects)
		{
			var color = ColorOf(verdict);
			var ease = 1f - ((1f - t) * (1f - t));
			dl.AddCircle(center, icon * (0.5f + (0.9f * ease)), Col(color, 1f - t), 40, 5f * _scale * (1f - t));
			const int Rays = 10;
			for (var i = 0; i < Rays; i++)
			{
				var angle = (i + 0.5f) * MathF.Tau / Rays;
				var ray = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
				dl.AddLine(center + (ray * icon * (0.55f + (0.5f * ease))), center + (ray * icon * (0.7f + ease)), Col(color, 1f - t), 2.4f * _scale);
			}
		}

		DrawIcon(dl, r, center, icon * (Simple ? 1f : 1f + (0.35f * t)), 1f - t);
	}

	#endregion

	#region Names

	// Between a name and the track, and around it on its backing.
	private const float LabelGap = 5f;
	private const float LabelPad = 3f;

	private void AddLabel(Label label)
	{
		if (!_labels.Exists(l => l.Text == label.Text && Vector2.DistanceSquared(l.At, label.At) < 9f))
		{
			_labels.Add(label);
		}
	}

	// Nearest the bar first, so what comes next always has its place.
	private void DrawLabels(ImDrawListPtr dl)
	{
		_placed.Clear();
		if (_planShown)
		{
			_placed.Add(_planBadge);
		}

		_labels.Sort((a, b) => Vector2.Dot(a.At - _hit, _dir).CompareTo(Vector2.Dot(b.At - _hit, _dir)));
		foreach (var l in _labels)
		{
			ImGui.PushFont(UiFonts.Axis(l.Mark == null ? 16f * Look.NameSize : 18f * Look.MarkSize));
			var icons = l.Mark != null && Look.Marks != MarkStyle.Words;
			if (!DrawLabel(dl, l, icons, l.Mark == null || Look.Marks != MarkStyle.Icons) && icons && Look.Marks == MarkStyle.Both)
			{
				_ = DrawLabel(dl, l, true, false);
			}

			ImGui.PopFont();
		}
	}

	// False when there's no room for it. With an icon, the words have to fit whole.
	private bool DrawLabel(ImDrawListPtr dl, Label l, bool icons, bool words)
	{
		var icon = icons ? 30f * Look.MarkSize * _scale : 0f;
		var gap = LabelGap * _scale;
		var pad = LabelPad * _scale;
		var beside = (l.Also != null ? 2f : 1f) * icon;
		var before = icons && words ? beside + gap : beside;
		var room = _vertical ? (l.Mark != null ? _max.X - l.At.X : l.At.X - _min.X) - gap - (pad * 2f) - before : _length * 0.45f;
		var lines = words ? Wrap(l.Text, room, _vertical ? 2 : 1, !icons) : [];
		if (words && lines.Count == 0)
		{
			return false;
		}

		var line = ImGui.GetTextLineHeight();
		var size = new Vector2((words ? before + lines.Max(static t => ImGui.CalcTextSize(t).X) : beside) + (pad * 2f), MathF.Max(icon, lines.Count * line));

		// Upright, beside the track. Lying down, under or over it, with the icon or the middle of the name at its time.
		var at = _vertical
			? new Vector2(l.Mark != null ? l.At.X + gap : l.At.X - gap - size.X, l.At.Y - (size.Y * 0.5f))
			: new Vector2(l.At.X - (icons ? (beside * 0.5f) + pad : size.X * 0.5f), l.Mark != null ? l.At.Y + gap : l.At.Y - gap - size.Y);
		at.X = Math.Clamp(at.X, _min.X, MathF.Max(_min.X, _max.X - size.X));
		if (!FindRoom(ref at, size, icons, l.Mark != null))
		{
			return false;
		}

		// In the colour of the track, so it reads over any floor.
		dl.AddRectFilled(at, at + size, Col(_colors.Track, l.Alpha * Look.NameBack), 4f * _scale);
		if (icons)
		{
			var middle = at + new Vector2(pad + (icon * 0.5f), size.Y * 0.5f);
			DrawIcon(dl, l.Mark!.Kind, middle, icon, l.Alpha);
			if (l.Also is { } also)
			{
				DrawIcon(dl, also, middle + new Vector2(icon, 0f), icon, l.Alpha);
			}
		}

		var top = at.Y + ((size.Y - (lines.Count * line)) * 0.5f);
		for (var i = 0; i < lines.Count; i++)
		{
			var x = _vertical && l.Mark == null ? at.X + size.X - pad - ImGui.CalcTextSize(lines[i]).X : at.X + pad + before;
			Name(dl, new Vector2(x, top + (i * line)), l.Color, l.Alpha, lines[i]);
		}

		if (l.Mark != null && !C.LaneLocked && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(at, at + size))
		{
			UiTooltip.Show(string.Join("\n", new[] { l.Mark.Kind, l.Also }.OfType<MarkKind>().Select(MarkIcons.Of).Select(static m => $"{m.Name}: {m.Meaning}").Prepend(l.Mark.Name)));
		}

		return true;
	}

	// A light raidwide's is a little smaller.
	private static void DrawIcon(ImDrawListPtr dl, MarkKind kind, Vector2 center, float size, float alpha) =>
		MarkIcons.Draw(dl, kind, center, size * (kind == MarkKind.Raidwide ? 0.86f : 1f), alpha);

	// One in the way of another moves further from the track where there's room, then a little up it.
	private bool FindRoom(ref Vector2 at, Vector2 size, bool icon, bool mark)
	{
		var away = !_vertical ? new Vector2(0f, mark ? size.Y : -size.Y) : icon ? new Vector2(size.X, 0f) : Vector2.Zero;
		var along = _dir * size.Y * 0.4f;
		for (var i = 0; i < 6; i++)
		{
			for (var j = 0; j < 4; j++)
			{
				var min = at + (along * i) + (away * j);
				var max = min + size;
				if (min.X < _min.X - 1f || max.X > _max.X + 1f || min.Y < _min.Y || max.Y > _max.Y)
				{
					break;
				}

				if (!_placed.Exists(p => min.X < p.Max.X && max.X > p.Min.X && min.Y < p.Max.Y && max.Y > p.Min.Y))
				{
					_placed.Add((min, max));
					at = min;
					return true;
				}

				if (away == Vector2.Zero)
				{
					break;
				}
			}
		}

		return false;
	}

	// At most this many lines of this width; what doesn't fit is cut short, if it may be. None when there's no room.
	private static List<string> Wrap(string text, float room, int lines, bool cutShort)
	{
		static bool Fits(string t, float room) => ImGui.CalcTextSize(t).X <= room;
		static int Break(string t, int from) => from <= 0 ? -1 : t.LastIndexOfAny([' ', '-'], from - 1);
		List<string> result = [];
		if (room < ImGui.GetTextLineHeight() * 2f)
		{
			return result;
		}

		var rest = text;
		while (rest.Length > 0)
		{
			if (Fits(rest, room))
			{
				result.Add(rest);
				break;
			}

			var last = result.Count == lines - 1;
			var cut = last ? -1 : Break(rest, rest.Length);
			while (cut > 0 && !Fits(rest[..(cut + 1)].TrimEnd(), room))
			{
				cut = Break(rest, cut);
			}

			if (cut > 0)
			{
				result.Add(rest[..(cut + 1)].TrimEnd());
				rest = rest[(cut + 1)..];
				continue;
			}

			if (!cutShort)
			{
				return [];
			}

			// The last line, or one word that is too long.
			var end = rest.Length;
			while (end > 1 && !Fits(rest[..end] + "...", room))
			{
				end--;
			}

			result.Add(rest[..end].TrimEnd() + "...");
			break;
		}

		return result;
	}

	#endregion

	#region How it's going

	internal static Vector4 ColorOf(Verdict verdict) => verdict switch
	{
		Verdict.Excellent => new Vector4(1f, 0.84f, 0.3f, 1f),
		Verdict.Early => new Vector4(0.45f, 0.8f, 1f, 1f),
		Verdict.Late => new Vector4(1f, 0.42f, 0.4f, 1f),
		_ => new Vector4(0.6f, 0.6f, 0.65f, 1f),
	};

	private void DrawVerdict(ImDrawListPtr dl)
	{
		if (!Live || !Look.Verdicts || PressCheck.Last is not { Verdict: { } verdict and not Verdict.Skipped } row)
		{
			return;
		}

		var age = (float)(DateTime.Now - row.JudgedAt).TotalSeconds;
		if (age >= VerdictSeconds)
		{
			return;
		}

		var alpha = Math.Clamp((VerdictSeconds - age) / 0.3f, 0f, 1f);
		var center = _hit + (_dir * _length * 0.42f);
		TextCentered(dl, center, 26f * _scale, ColorOf(verdict), alpha, PressCheck.Name(verdict));
		if (verdict != Verdict.Excellent)
		{
			NameCentered(dl, center + new Vector2(0f, 23f * _scale), 14f, alpha, row.UsedAt == null ? row.Action : PressCheck.Why(row));
		}
	}

	// On top, in a panel of the theme: where the fight is, and a block for every planned action of it, filled when it was
	// used on time. Returns its height.
	private float DrawHeader(ImDrawListPtr dl, FightPlan plan, string phase, float time)
	{
		if (Look is { Clock: false, Count: false, Bar: false })
		{
			return 0f;
		}

		ImGui.PushFont(UiFonts.Axis(14f));
		var text = Look.Clock || Look.Count ? ImGui.GetTextLineHeight() : 0f;

		// After a pull its result stays until the next countdown. A preview uses everything as its time comes.
		var at = plan.Phases.IndexOf(phase);
		bool Filled(PlanRow r) => FightClock.Preview
			? plan.Phases.IndexOf(r.Phase) is var p && (p < at || (p == at && r.Start <= time))
			: r.Verdict == Verdict.Excellent;
		var rows = plan.Rows.FindAll(PressCheck.Counts);
		var pad = 7f * _scale;
		var gap = 1.5f * _scale;
		var width = _max.X - _min.X - (pad * 2f);

		// As many lines of blocks as it takes to keep them this wide.
		var columns = Math.Clamp((int)((width + gap) / ((5f * _scale) + gap)), 1, Math.Max(1, rows.Count));
		var lines = Look.Bar ? (rows.Count + columns - 1) / columns : 0;
		columns = lines > 1 ? (rows.Count + lines - 1) / lines : columns;
		var block = new Vector2(((width + gap) / columns) - gap, (lines <= 1 ? 9f : lines == 2 ? 7f : 5f) * _scale);
		var height = (pad * 1.5f) + text + (lines * (block.Y + gap)) - (lines > 0 ? 0f : pad * 0.5f);
		var max = new Vector2(_max.X, _min.Y + height);

		var opacity = MathF.Max(0.35f, Look.Opacity);
		var scale = _scale * 0.6f;
		dl.PushClipRect(_min - new Vector2(8f * scale), max + new Vector2(8f * scale, 16f * scale), false);
		if (Simple || !GameParts.DrawPanelFrame(dl, _min, max, scale, GameParts.Fade(opacity)))
		{
			dl.AddRectFilled(_min, max, Col(Ui.Scheme.Surface, opacity), 6f * _scale);
		}

		dl.PopClipRect();
		var ink = Ui.Scheme.OnSurface;
		if (Look.Clock)
		{
			var clock = FightClock.Phase == null && FightClock.Countdown <= 0f ? phase
				: $"{phase}  {(time < 0f ? "-" : string.Empty)}{(int)MathF.Abs(time) / 60}:{(int)MathF.Abs(time) % 60:00}";
			dl.AddText(_min + new Vector2(pad, pad * 0.7f), Col(ink, 1f), FightClock.Preview ? $"Preview  {clock}" : clock);
		}

		if (Look.Count)
		{
			var count = $"{rows.FindAll(Filled).Count}/{rows.Count}";
			dl.AddText(new Vector2(max.X - pad - ImGui.CalcTextSize(count).X, _min.Y + (pad * 0.7f)), Col(ink, 1f), count);
		}

		for (var i = 0; i < rows.Count && lines > 0; i++)
		{
			var a = _min + new Vector2(pad + (i % columns * (block.X + gap)), pad + text + (i / columns * (block.Y + gap)));
			dl.AddRectFilled(a, a + block, Filled(rows[i]) ? Col(Ui.Scheme.Primary, 1f) : Col(ink, 0.18f), 1.5f * _scale);
		}

		ImGui.PopFont();
		return height + (4f * _scale);
	}

	#endregion

	#region Drawing helpers

	private static uint Col(Vector4 color, float alpha) => ImGui.ColorConvertFloat4ToU32(color with { W = color.W * Math.Clamp(alpha, 0f, 1f) });

	// Numbers and results: drawn from one size of the game's title font, so a growing word doesn't build a font per frame.
	private static ImFontPtr Font => UiFonts.Trump(34f);

	private static Vector2 Measure(string text, float px)
	{
		var font = Font;
		ImGui.PushFont(font);
		var size = ImGui.CalcTextSize(text) * (px / ImGui.GetFontSize());
		ImGui.PopFont();
		return size;
	}

	private static void TextCentered(ImDrawListPtr dl, Vector2 center, float px, Vector4 color, float alpha, string text) =>
		Outlined(dl, Font, px, center - (Measure(text, px) * 0.5f), color, Black, alpha, text);

	// Names: in the game's text font at its own size (the one in use), which is the easiest to read.
	private void Name(ImDrawListPtr dl, Vector2 at, Vector4 color, float alpha, string text) =>
		Outlined(dl, ImGui.GetFont(), ImGui.GetFontSize(), at, color, _colors.Track, alpha, text);

	private void NameCentered(ImDrawListPtr dl, Vector2 center, float px, float alpha, string text)
	{
		ImGui.PushFont(UiFonts.Axis(px));
		Name(dl, center - (ImGui.CalcTextSize(text) * 0.5f), Ui.Scheme.OnSurface, alpha, text);
		ImGui.PopFont();
	}

	// So it reads over anything.
	private static void Outlined(ImDrawListPtr dl, ImFontPtr font, float px, Vector2 at, Vector4 color, Vector4 outline, float alpha, string text)
	{
		var edge = MathF.Max(1f, px * 0.055f);
		var shade = Col(outline, alpha * 0.8f);
		for (var i = 0; i < 8; i++)
		{
			var angle = i * MathF.PI / 4f;
			dl.AddText(font, px, at + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * edge), shade, text);
		}

		dl.AddText(font, px, at, Col(color, alpha), text);
	}

	#endregion
}
