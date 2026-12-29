using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.DalamudServices;
using MitRhythm.Engine;
using MitRhythm.Logs;
using MitRhythm.UI;

namespace MitRhythm;

public sealed class Plugin : IDalamudPlugin
{
	private const string Command = "/mitrhythm";
	private const string ShortCommand = "/mrhythm";

	private readonly WindowSystem _windows = new("MitRhythm");
	private readonly MainWindow _main;
	private readonly LaneWindow _lane;
	private DateTime _nextError;

	internal static Config Config { get; private set; } = new();

	public Plugin(IDalamudPluginInterface pluginInterface)
	{
		ECommonsMain.Init(pluginInterface, this);
		Config = pluginInterface.GetPluginConfig() as Config ?? new Config();

		// Read ahead, so that opening the window or entering a duty doesn't stutter.
		PlanFiles.Prepare();
		ActionLookup.Prepare();

		_main = new MainWindow();
		_lane = new LaneWindow();
		_windows.AddWindow(_main);
		_windows.AddWindow(_lane);

		Svc.Commands.AddHandler(Command, new CommandInfo(OnCommand)
		{
			HelpMessage = "Opens MitRhythm. Also: lane (show / hide the lane), lock (lock / unlock it), stop (end the preview).",
		});
		Svc.Commands.AddHandler(ShortCommand, new CommandInfo(OnCommand) { ShowInHelp = false });

		Svc.PluginInterface.UiBuilder.Draw += _windows.Draw;
		Svc.PluginInterface.UiBuilder.Draw += HotbarCrosses.Draw;
		Svc.PluginInterface.UiBuilder.OpenConfigUi += OpenMain;
		Svc.PluginInterface.UiBuilder.OpenMainUi += OpenMain;
		Svc.Framework.Update += OnUpdate;
		PressWatcher.Enable();
		HotbarHighlight.Enable();
		StackGuard.Enable();
	}

	public void Dispose()
	{
		StackGuard.Disable();
		HotbarHighlight.Disable();
		PressWatcher.Disable();
		Svc.Framework.Update -= OnUpdate;
		Svc.PluginInterface.UiBuilder.Draw -= _windows.Draw;
		Svc.PluginInterface.UiBuilder.Draw -= HotbarCrosses.Draw;
		Svc.PluginInterface.UiBuilder.OpenConfigUi -= OpenMain;
		Svc.PluginInterface.UiBuilder.OpenMainUi -= OpenMain;
		_ = Svc.Commands.RemoveHandler(Command);
		_ = Svc.Commands.RemoveHandler(ShortCommand);
		_windows.RemoveAllWindows();
		Config.Save();
		LogImport.Dispose();
		FightClock.Dispose();
		Ui.Dispose();
		ECommonsMain.Dispose();
	}

	private void OpenMain() => _main.IsOpen = true;

	private void OnUpdate(IFramework framework)
	{
		try
		{
			PressWatcher.Update();
			FightClock.Update();
			PressCheck.Update();
			SemiAuto.Update();
			HotbarHighlight.Update();
			StackGuard.Update();
		}
		catch (Exception ex)
		{
			if (DateTime.Now >= _nextError)
			{
				_nextError = DateTime.Now.AddSeconds(10);
				Svc.Log.Error($"Following the fight failed: {ex}");
			}
		}
	}

	private void OnCommand(string command, string args)
	{
		switch (args.Trim().ToLowerInvariant())
		{
			case "lane":
				Config.LaneOn = !Config.LaneOn;
				Config.Save();
				break;
			case "lock":
				Config.LaneLocked = !Config.LaneLocked;
				Config.Save();
				break;
			case "stop":
				FightClock.StopPreview();
				break;
			default:
				_main.Toggle();
				break;
		}
	}
}
