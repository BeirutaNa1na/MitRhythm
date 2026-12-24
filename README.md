<p align="center"><img src="MitRhythm/images/icon.png" width="128" alt="MitRhythm icon"></p>

# MitRhythm

A Dalamud plugin for FFXIV that shows when to use your mitigation and healing cooldowns in a raid, and which hits each one covers.

Your plan's actions come down a lane in time with the fight, and each one reaches the bar when it's time to use it. MitRhythm only shows and checks: it never presses anything for you.

## Install

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, paste this link, press **+**, then save:
   ```
   https://raw.githubusercontent.com/BeirutaNa1na/MitRhythm/main/repo.json
   ```
3. Type `/xlplugins`, search for **MitRhythm** and install it.
4. Type `/mitrhythm` to open it.

It's an early version: most of the newer plans haven't been tried in a real pull yet.

## What it does

- **Fights**: every fight it has a timeline for, and which jobs have a plan there. Jobs that only have Feint or Addle planned share one melee or caster icon. Search the list, filter it by kind, expansion or your job, and sort it. Pick a job to see its plan, or press play to preview it.
- **Lane**: one track, vertical or horizontal, that follows the fight. It shows your next actions, how long each can wait, and the raidwides, tankbusters, downtime and potion windows around them. You only see it in a duty that has a timeline, or in a preview.
- **Two styles**: Music game, or Simple, a plain timeline without the effects. Both follow your theme.
- **Mechanics as words or icons**: show them on the lane as words, icons, both or only a line, in any size. The Lane tab lists what each icon means, and you can leave out the ones you don't need.
- **Preview timeline**: look through any plan, in any phase, without being in the fight.
- **What covers what**: the Plan tab shows every hit, when to use each action, and which hits it's for.
- **Progress bar**: one block for each planned action of the fight. A block fills when you used that action on time and stays empty if you didn't.
- **Results**: what was too early or too late in each pull, and which hit it missed.
- **Built-in timelines and plans**, though not for every job in every fight:
  - **Ultimate**: Dancing Mad, Futures Rewritten, The Omega Protocol, Dragonsong's Reprise, The Epic of Alexander, The Weapon's Refrain and The Unending Coil of Bahamut
  - **Savage**: AAC Heavyweight M1 (M9S) and the first boss of AAC Heavyweight M4 (M12S P1)
  - **Extreme**: The Unmaking
  - **Unreal**: Shinryu's Domain
- **Plans from logs**: paste an FFLogs link on the FFLogs tab to get a timeline, its hits and plans from that pull. You need your own free FFLogs API client; the tab explains how to make one.
- **Themes**: the game's own eight UI themes.

## Too early, Excellent, Too late

What counts is what an action covers, not how close you were to a moment. An icon glows from the earliest moment that still covers the last hit it's for, and reaches the bar at its time in the plan. Any press that covers all its hits is Excellent.

| Result | What it means |
| --- | --- |
| Too early | It ran out before the last hit it's for |
| Excellent | It covered every hit it's for |
| Too late | It wasn't up in time for the first of those hits, or you didn't use it |

Actions with no hit to cover, such as heals, go by the times in the plan, with 3 seconds of leeway before and after (you can change this).

## Positions

You only pick a position if it changes your plan:

| Role | Positions | What it changes |
| --- | --- | --- |
| Tank | MT, OT | The whole plan |
| Melee | M1, M2 | Which Feints are yours |
| Caster | R2, Fake melee | Which Addles are yours |

Healers and physical ranged don't have one.

## Commands

| Command | What it does |
| --- | --- |
| `/mitrhythm` | Opens the window |
| `/mitrhythm lane` | Turns the lane on or off |
| `/mitrhythm lock` | Locks or unlocks the lane |
| `/mitrhythm stop` | Ends the preview |

## Your own plans

Plans are CSV files. **Plan > Open my folder** opens the duty's folder. **Copy this plan to edit** puts a copy of a built-in plan there, which is then used instead.

```
# Default SCH
Phase,Start,End,Action,Target
P1,16.7,19.7,Recitation,
```

Times are seconds from the start of the phase, and actions have their English names. `Start` is when the icon reaches the bar.

## Building

`dotnet build MitRhythm.sln`, with XIVLauncher and Dalamud installed. Then add `bin/MitRhythm/Debug/MitRhythm.dll` under **Dalamud Settings > Experimental > Dev Plugin Locations**.

`python Tools/publish.py 0.1.1.0` builds a release with that version and updates `repo.json` and `dist/MitRhythm.zip`, which players download once pushed.
