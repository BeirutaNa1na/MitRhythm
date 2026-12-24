using System.Globalization;

namespace MitRhythm.Logs;

internal sealed class LogTimelineRow
{
	public string Phase = string.Empty;
	public string Name = string.Empty;
	public string Watch = string.Empty;
	public long Oid;
	public HashSet<long> Ids = [];
	public double PhaseTime;
}

// A sync row of the timeline firing in the pull: log time, the timeline's phase and phase time, which row, what fired it.
internal readonly record struct LogSyncHit(double T, string Phase, double PhaseTime, int Row, string Kind);

// Fits plan rows made from a pull onto a timeline that already exists for the duty: plays the timeline's sync rows
// against the pull the way the plugin does in game, then moves each row onto the phase clock it would see.
internal static class LogTimelineAlign
{
	/// <summary>The sync rows of a timeline.csv (only the Watch kinds that move the clock), in file order.</summary>
	internal static List<LogTimelineRow> ReadSyncRows(string path)
	{
		List<LogTimelineRow> rows = [];
		foreach (var line in File.ReadLines(path))
		{
			if (line.StartsWith('#'))
			{
				continue;
			}

			var c = line.Split(',', StringSplitOptions.TrimEntries);
			if (c.Length < 8 || c[0] == "Phase" || !LogRules.SyncWatches.Contains(c[2]))
			{
				continue;
			}

			long oid;
			if (c[4].StartsWith("0x", StringComparison.OrdinalIgnoreCase))
			{
				if (!long.TryParse(c[4].AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out oid))
				{
					continue;
				}
			}
			else if (c[4].Length == 0)
			{
				oid = 0;
			}
			else if (!long.TryParse(c[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out oid))
			{
				continue;
			}

			if (!double.TryParse(c[7], NumberStyles.Float, CultureInfo.InvariantCulture, out var pt))
			{
				continue;
			}

			var ids = new HashSet<long>();
			foreach (var part in c[5].Split('|', StringSplitOptions.TrimEntries))
			{
				if (part.Length > 0 && long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
				{
					_ = ids.Add(id);
				}
			}

			rows.Add(new LogTimelineRow { Phase = c[0], Name = c[1], Watch = c[2], Oid = oid, Ids = ids, PhaseTime = pt });
		}

		return rows;
	}

	/// <summary>Plays the timeline's sync rows against the pull like the plugin does.</summary>
	internal static List<LogSyncHit> Replay(List<LogTimelineRow> rows, List<LogReplayEvent> events)
	{
		List<LogSyncHit> syncs = [];
		if (rows.Count == 0)
		{
			return syncs;
		}

		// Like the plugin: the last CombatStart row whose boss is there as the pull starts (a checkpoint pull, e.g. DSR
		// wipes restarting at Thordan, starts at that phase's CombatStart row).
		var early = new HashSet<long>();
		foreach (var e in events)
		{
			if (e.T < LogRules.PullPresentSeconds && e.Kind != "gone")
			{
				_ = early.Add(e.Oid);
			}
		}

		List<int> starts = [];
		for (var i = 0; i < rows.Count; i++)
		{
			if (rows[i].Watch == "CombatStart")
			{
				starts.Add(i);
			}
		}

		var start = starts.Count > 0 ? starts[0] : 0;
		for (var k = starts.Count - 1; k >= 0; k--)
		{
			if (starts[k] != starts[0] && early.Contains(rows[starts[k]].Oid))
			{
				start = starts[k];
				break;
			}
		}

		var last = start;
		var phase = rows[start].Phase;
		syncs.Add(new LogSyncHit(0d, phase, rows[start].PhaseTime, start, "pull"));

		bool PhaseFirst(int i) => i > 0 && rows[i].Phase != rows[i - 1].Phase;

		// An Ability sync's other hits (multi-target / multi-hit) don't fire the next row.
		var firedAbility = (Id: 0L, T: -99d);
		foreach (var e in events)
		{
			if (e.Kind == "ability" && e.Ability == firedAbility.Id && e.T - firedAbility.T < LogRules.AbilityRefireSeconds)
			{
				firedAbility = (e.Ability, e.T); // still the same volley / multi-hit: keep ignoring it
				continue;
			}

			for (var i = last + 1; i < rows.Count; i++)
			{
				var r = rows[i];
				if (i > last + LogRules.SyncLookahead && !(r.Phase != phase && PhaseFirst(i)))
				{
					continue;
				}

				if (!Fires(r, e))
				{
					continue;
				}

				if (e.Kind == "ability")
				{
					firedAbility = (e.Ability, e.T);
				}

				last = i;
				phase = r.Phase;
				syncs.Add(new LogSyncHit(e.T, phase, r.PhaseTime, i, e.Kind));
				break;
			}
		}

		return syncs;
	}

	private static bool Fires(LogTimelineRow r, LogReplayEvent e)
	{
		if (r.Oid != 0 && r.Oid != e.Oid)
		{
			return false; // no OID = any caster, like the plugin
		}

		return r.Watch switch
		{
			"CastStart" => e.Kind == "cast" && r.Ids.Contains(e.Ability),
			"Ability" => e.Kind == "ability" && r.Ids.Contains(e.Ability),
			"Targetable" or "CombatStart" => e.Kind == "targetable",
			"Untargetable" => e.Kind == "untargetable",
			"Gone" => e.Kind is "untargetable" or "death" or "gone",
			_ => false,
		};
	}

	/// <summary>(phase, phase time) the timeline's clock shows at log time t. The time is measured from the nearest sync
	/// of that phase, before or after t (the timeline's own spacing beats a loosely timed sync).</summary>
	internal static (string Phase, double Time) ToTimelineClock(List<LogSyncHit> syncs, double t)
	{
		var i = 0;
		while (i + 1 < syncs.Count && syncs[i + 1].T <= t)
		{
			i++;
		}

		var at = syncs[i];
		if (i + 1 < syncs.Count && syncs[i + 1] is var next && next.Phase == at.Phase && next.T - t < t - at.T)
		{
			return (at.Phase, next.PhaseTime - (next.T - t));
		}

		return (at.Phase, at.PhaseTime + (t - at.T));
	}

	/// <summary>How well the timeline fits this pull: rows that fired, the biggest drift per phase (Warn: more than
	/// 1.5s off), rows that never fired.</summary>
	internal static List<(string Text, bool Warn)> SyncReport(List<LogTimelineRow> rows, List<LogSyncHit> syncs, double warnAt = 1.5)
	{
		List<(string Text, bool Warn)> lines = [($"Sync check: {syncs.Count} of {rows.Count} timeline sync rows fired in this pull.", false)];
		var worst = new Dictionary<string, (double Drift, string Name, bool AfterGuess)>();
		for (var i = 1; i < syncs.Count; i++)
		{
			var (prev, cur) = (syncs[i - 1], syncs[i]);
			if (prev.Phase != cur.Phase)
			{
				continue;
			}

			var drift = (cur.T - prev.T) - (cur.PhaseTime - prev.PhaseTime);
			if (!worst.TryGetValue(cur.Phase, out var w) || Math.Abs(drift) > Math.Abs(w.Drift))
			{
				worst[cur.Phase] = (drift, rows[cur.Row].Name, prev.Kind == "gone");
			}
		}

		var phases = new HashSet<string>();
		foreach (var r in rows)
		{
			if (!phases.Add(r.Phase) || !worst.TryGetValue(r.Phase, out var w))
			{
				continue;
			}

			var warn = Math.Abs(w.Drift) > warnAt && !w.AfterGuess;
			var why = w.AfterGuess ? " (the sync before it was a boss leaving, guessed from its last cast)" : string.Empty;
			lines.Add(($"{r.Phase}: off by up to {w.Drift.ToString("+0.0;-0.0;+0.0", CultureInfo.InvariantCulture)}s at '{w.Name}'{why}", warn));
		}

		var fired = new HashSet<int>();
		foreach (var s in syncs)
		{
			_ = fired.Add(s.Row);
		}

		List<string> missed = [];
		var missedCount = 0;
		for (var i = 0; i < rows.Count; i++)
		{
			if (fired.Contains(i))
			{
				continue;
			}

			missedCount++;
			if (missed.Count < 8)
			{
				missed.Add($"{rows[i].Phase} '{rows[i].Name}'");
			}
		}

		if (missedCount > 0)
		{
			lines.Add(($"Never fired: {string.Join(", ", missed)}{(missedCount > 8 ? " ..." : string.Empty)}", false));
		}

		return lines;
	}

	/// <summary>Moves plan rows from the log's own phases onto an existing timeline's phases.</summary>
	internal static List<LogPlanRow> ConvertRows(List<LogPlanRow> rows, List<LogPhase> origins, List<LogSyncHit> syncs)
	{
		var originOf = new Dictionary<string, double>();
		foreach (var o in origins)
		{
			originOf[o.Label] = o.Origin;
		}

		// Where the timeline's phases change (log time): rows that cover the whole fight (Tank Stance) are split there.
		List<double> changes = [];
		for (var i = 1; i < syncs.Count; i++)
		{
			if (syncs[i - 1].Phase != syncs[i].Phase)
			{
				changes.Add(syncs[i].T);
			}
		}

		List<LogPlanRow> output = [];
		foreach (var r in rows)
		{
			var a0 = originOf[r.Phase] + r.Start;
			var a1 = originOf[r.Phase] + r.End;
			List<double> edges = [a0];
			if (r.Action == "Tank Stance")
			{
				foreach (var c in changes)
				{
					if (a0 < c && c < a1)
					{
						edges.Add(c);
					}
				}
			}

			edges.Add(a1);
			for (var k = 0; k + 1 < edges.Count; k++)
			{
				var (b0, b1) = (edges[k], edges[k + 1]);
				if (b1 - b0 < 1.0)
				{
					continue;
				}

				var (phase, start) = ToTimelineClock(syncs, b0);
				var moved = r.Copy();
				moved.Phase = phase;
				moved.Start = Math.Round(Math.Max(0d, start), 1);
				moved.End = Math.Round(start + (b1 - b0), 1);
				moved.Abs = b0;
				output.Add(moved);
			}
		}

		LogPlanBuilder.StableSort(output, static (a, b) => a.Abs.CompareTo(b.Abs));

		// Tank Stance rows moved onto the timeline's clock can overlap a little: cut each where the next starts, and join
		// neighbours that say the same thing.
		List<LogPlanRow> stance = [];
		LogPlanRow? prev = null;
		foreach (var r in output)
		{
			if (r.Action != "Tank Stance")
			{
				continue;
			}

			if (prev != null && prev.Phase == r.Phase && r.Start <= prev.End + 0.1)
			{
				if (prev.Target == r.Target)
				{
					prev.End = Math.Max(prev.End, r.End);
					if (r.Note != prev.Note && !r.Note.StartsWith("stance", StringComparison.Ordinal) &&
						prev.Note.StartsWith("stance", StringComparison.Ordinal))
					{
						prev.Note = r.Note;
					}

					continue;
				}

				prev.End = r.Start;
			}

			stance.Add(r);
			prev = r;
		}

		List<LogPlanRow> result = [];
		foreach (var r in output)
		{
			if (r.Action != "Tank Stance")
			{
				result.Add(r);
			}
		}

		foreach (var r in stance)
		{
			if (r.End - r.Start >= 1.0)
			{
				result.Add(r);
			}
		}

		LogPlanBuilder.StableSort(result, static (a, b) => a.Abs.CompareTo(b.Abs));
		return result;
	}
}
