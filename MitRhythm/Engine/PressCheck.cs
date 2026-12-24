using ECommons.GameHelpers;

namespace MitRhythm.Engine;

public enum Verdict
{
	/// <summary>Gone before the last hit it's for.</summary>
	Early,

	/// <summary>Covers everything it's for.</summary>
	Excellent,

	/// <summary>Not up in time for the first hit it's for, or never used.</summary>
	Late,

	/// <summary>Not counted: the phase ended first, you were dead, or the plan only wants it in some pulls.</summary>
	Skipped,
}

// Checks presses against the plan: does what was pressed cover the hits it's there for? Any press that covers them all is
// as good. Actions with no hit to cover (heals, or nothing in the timeline is near) go by the plan's own window.
internal static class PressCheck
{
	// A press this long after a row's last chance was still for it.
	private const float JustMissed = 5f;

	// How far ahead of an action with no hit to cover a press can still have been for it.
	private const float WellAhead = 10f;

	// No planned recast is longer: older presses don't matter any more.
	private const float KeepSeconds = 300f;

	private readonly record struct Press(uint Action, DateTime At, DateTime Landed, float Recast);

	private static FightPlan? _plan;

	// The ones that weren't on time for any row (yet).
	private static readonly List<Press> Loose = [];

	private static (string Phase, float Time) _cued = (string.Empty, 0f);

	/// <summary>The last action checked, for the word on the lane.</summary>
	public static PlanRow? Last { get; private set; }

	/// <summary>Whether a row counts: not left out on the Plan tab, and of a kind shown on the lane.</summary>
	public static bool Active(PlanRow row) =>
		(row.Gcd ? Plugin.Config.ShowGcds : Plugin.Config.ShowOgcds) && !Plugin.Config.RowsOff.Contains(row.Key);

	/// <summary>One of the actions the bar counts: rows only some pulls need aren't.</summary>
	public static bool Counts(PlanRow row) => row.Info != null && !row.Optional && Active(row);

	public static void Reset(FightPlan? plan)
	{
		_plan = plan;
		Last = null;
		plan?.Rows.ForEach(static r => r.Clear());
	}

	/// <summary>An action of the player went off. A cast was pressed when it started. Recast: 0 when it can be used again at once.</summary>
	public static void Used(uint action, DateTime pressed, DateTime landed, float recast)
	{
		var press = new Press(action, pressed, landed, recast);
		if (FightClock.Phase == null || FightClock.Preview || !Match(press))
		{
			_ = Loose.RemoveAll(p => (landed - p.Landed).TotalSeconds > KeepSeconds);
			Loose.Add(press);
		}
	}

	/// <summary>Whether a press at a time of the phase (going off at landed) does what the row is for.</summary>
	public static bool InTime(PlanRow row, float pressed, float landed) => row.Hits.Count > 0
		? row.Covers(landed) || MathF.Abs(pressed - row.Start) <= PlanRow.Slack
		: pressed >= row.Start - Plugin.Config.Leeway && pressed <= row.End + Plugin.Config.Leeway;

	/// <summary>What a press says about a row; null when it has nothing to do with it.</summary>
	public static Verdict? Of(PlanRow row, float pressed, float landed)
	{
		if (InTime(row, pressed, landed))
		{
			return Verdict.Excellent;
		}

		// Early: off by less than it lasts.
		var reach = row.Hits.Count > 0 ? row.Effect!.Seconds : Plugin.Config.Leeway + WellAhead;
		return pressed > row.Latest ? (pressed <= row.LastChance + JustMissed ? Verdict.Late : null)
			: pressed >= row.Earliest - reach ? Verdict.Early
			: null;
	}

	private static bool Match(Press press)
	{
		if (FightClock.Phase is not { } phase || _plan is not { } plan)
		{
			return false;
		}

		var now = DateTime.Now;
		var pressed = FightClock.Time - (float)(now - press.At).TotalSeconds;
		var landed = FightClock.Time - (float)(now - press.Landed).TotalSeconds;
		PlanRow? late = null, expired = null, early = null;
		foreach (var row in plan.Rows)
		{
			if (row.Phase != phase || row.Info?.Ids.Contains(press.Action) != true || !Active(row))
			{
				continue;
			}

			var verdict = Of(row, pressed, landed);
			if (row.Verdict != null)
			{
				expired = verdict == Verdict.Late && row is { Verdict: Verdict.Late, UsedAt: null } ? row : expired;
				continue;
			}

			switch (verdict)
			{
				case Verdict.Excellent:
					Give(row, Verdict.Excellent, pressed);
					return true;
				case Verdict.Late:
					late ??= row;
					break;
				default:
					// Too early: that's it when it can't be back in time, else the row stays open.
					early ??= pressed < row.Start && pressed + press.Recast > row.Latest ? row : null;
					break;
			}
		}

		if ((late ?? early) is { } found)
		{
			Give(found, late != null ? Verdict.Late : Verdict.Early, pressed);
			return true;
		}

		// Its time had run out a moment ago, and that was said then.
		if (expired != null)
		{
			expired.UsedAt = pressed;
			return true;
		}

		return false;
	}

	public static void Update()
	{
		if (FightClock.Phase is not { } phase || _plan is not { } plan)
		{
			return;
		}

		var time = FightClock.Time;
		Cue(plan, phase, time);
		if (FightClock.Preview)
		{
			return;
		}

		foreach (var row in plan.Rows)
		{
			var limit = row.Hits.Count > 0 ? row.LastChance + PlanRow.Slack : row.End + Plugin.Config.Leeway;
			if (row.Phase == phase && row.Verdict == null && time > limit && Active(row))
			{
				Expire(row);
			}
		}
	}

	// The sound when an action's time comes.
	private static void Cue(FightPlan plan, string phase, float time)
	{
		var (last, from) = _cued;
		_cued = (phase, time);
		if (Plugin.Config.UseSound > 0 && last == phase && time > from && time - from < 1f &&
			plan.Rows.Exists(r => r.Phase == phase && r.Verdict == null && r.Start > from && r.Start <= time && Active(r)))
		{
			Sounds.Play(Plugin.Config.UseSound);
		}
	}

	/// <summary>The next phase began: presses just before it can be for its first rows.</summary>
	public static void PhaseStarted()
	{
		foreach (var press in Loose.ToArray())
		{
			if (Match(press))
			{
				_ = Loose.Remove(press);
			}
		}
	}

	public static void PhaseEnded(string? phase, float time)
	{
		foreach (var row in _plan?.Rows ?? [])
		{
			if (row.Phase != phase || row.Verdict != null || !Active(row))
			{
				continue;
			}

			if (time > row.Latest)
			{
				Expire(row);
			}
			else
			{
				row.Verdict = Verdict.Skipped;
			}
		}
	}

	/// <summary>The pull is over: kept, and shown until the next one.</summary>
	public static void PullEnded()
	{
		Loose.Clear();
		if (_plan is { } plan)
		{
			PullHistory.Add(plan);
		}
	}

	// Its last chance is over. It can have been used too early, else it's too late.
	private static void Expire(PlanRow row)
	{
		if (row.Optional || row.Info == null || Player.Object is not { } self || self.IsDead)
		{
			row.Verdict = Verdict.Skipped;
			return;
		}

		foreach (var press in Loose)
		{
			var ago = (float)(DateTime.Now - press.At).TotalSeconds;
			var pressed = FightClock.Time - ago;
			if (row.Info.Ids.Contains(press.Action) && Of(row, pressed, pressed + (float)(press.Landed - press.At).TotalSeconds) == Verdict.Early)
			{
				_ = Loose.Remove(press);
				Give(row, Verdict.Early, pressed);
				return;
			}
		}

		Give(row, Verdict.Late, null);
	}

	private static void Give(PlanRow row, Verdict verdict, float? at)
	{
		row.Verdict = verdict;
		row.UsedAt = at;
		row.JudgedAt = DateTime.Now;
		Last = row;
		if (verdict != Verdict.Excellent)
		{
			Sounds.Play(Plugin.Config.MissedSound);
		}
	}

	public static string Name(Verdict verdict) => verdict switch
	{
		Verdict.Early => "Too early",
		Verdict.Late => "Too late",
		_ => verdict.ToString(),
	};

	/// <summary>What a verdict is about: "gone before Akh Morn".</summary>
	public static string Why(PlanRow row) => row.Verdict switch
	{
		Verdict.Early => row.Hits.Count > 0 ? $"gone before {row.Hits[^1].Mark.Short}" : $"{row.Start - row.UsedAt:0.0}s before its time",
		Verdict.Late when row.UsedAt == null => row.Hits.Count > 0 ? $"not used for {row.HitNames()}" : "not used",
		Verdict.Late => row.Hits.Count > 0 ? $"not up in time for {row.Hits[0].Mark.Short}" : $"{row.UsedAt - row.End:0.0}s after its time",
		_ => row.HitNames(),
	};
}

// The game's chat sound effects (<se.1> to <se.16>), heard only by the player. 0 = none.
internal static class Sounds
{
	public static void Play(int number)
	{
		if (number > 0)
		{
			FFXIVClientStructs.FFXIV.Client.UI.UIGlobals.PlayChatSoundEffect((uint)Math.Min(number, 16));
		}
	}
}
