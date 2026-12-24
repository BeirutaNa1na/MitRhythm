using ECommons.DalamudServices;
using ECommons.Logging;
using Newtonsoft.Json.Linq;

namespace MitRhythm.Logs;

// The player's own FFLogs API client, for the FFLogs tab. Kept in fflogs.json in MitRhythm's config folder rather than in
// the plugin settings, so the secret doesn't travel with a shared MitRhythm.json.
internal static class FflogsCredentials
{
	private static bool _loaded;
	private static string _clientId = string.Empty;
	private static string _clientSecret = string.Empty;

	internal static string FilePath => Path.Combine(Svc.PluginInterface.ConfigDirectory.FullName, "fflogs.json");

	internal static string ClientId
	{
		get
		{
			Load();
			return _clientId;
		}
	}

	internal static string ClientSecret
	{
		get
		{
			Load();
			return _clientSecret;
		}
	}

	internal static bool IsSet => ClientId.Length > 0 && ClientSecret.Length > 0;

	internal static void Set(string clientId, string clientSecret)
	{
		Load();
		clientId = clientId.Trim();
		clientSecret = clientSecret.Trim();
		if (clientId == _clientId && clientSecret == _clientSecret)
		{
			return;
		}

		_clientId = clientId;
		_clientSecret = clientSecret;
		try
		{
			if (clientId.Length == 0 && clientSecret.Length == 0)
			{
				File.Delete(FilePath);
				return;
			}

			_ = Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
			var json = new JObject { ["client_id"] = clientId, ["client_secret"] = clientSecret };
			File.WriteAllText(FilePath, json.ToString(Formatting.Indented));
		}
		catch (Exception ex)
		{
			PluginLog.Warning($"[FFLogs] couldn't save the API client: {ex.Message}");
		}
	}

	private static void Load()
	{
		if (_loaded)
		{
			return;
		}

		_loaded = true;
		try
		{
			if (File.Exists(FilePath))
			{
				var json = JObject.Parse(File.ReadAllText(FilePath));
				_clientId = LogReport.Str(json["client_id"]).Trim();
				_clientSecret = LogReport.Str(json["client_secret"]).Trim();
			}
		}
		catch (Exception ex)
		{
			PluginLog.Warning($"[FFLogs] couldn't read {FilePath}: {ex.Message}");
		}
	}
}
