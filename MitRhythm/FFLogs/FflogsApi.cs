using Newtonsoft.Json.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace MitRhythm.Logs;

// The FFLogs v2 API, logged in with the player's own API client (client credentials). Only what the FFLogs tab needs:
// a report's pulls and actors, and a pull's events.
internal sealed class FflogsApi
{
	private const string ApiUrl = "https://www.fflogs.com/api/v2/client";
	private const string TokenUrl = "https://www.fflogs.com/oauth/token";
	private const string UserAgent = "MitRhythm";

	private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(90) };

	// The last login, kept while the plugin runs: a token lasts for months, so each log doesn't need a new one.
	private static FflogsApi? _cached;
	private static string _cachedKey = string.Empty;

	private readonly string _token;

	private FflogsApi(string token)
	{
		_token = token;
	}

	// Plugin unload.
	internal static void Shutdown()
	{
		_cached = null;
		Http.Dispose();
	}

	internal static async Task<FflogsApi> Login(string clientId, string clientSecret, CancellationToken ct)
	{
		var key = clientId + "\n" + clientSecret;
		if (_cached != null && key == _cachedKey)
		{
			return _cached;
		}

		using var request = new HttpRequestMessage(HttpMethod.Post, TokenUrl)
		{
			Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("grant_type", "client_credentials")]),
		};
		request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
			Convert.ToBase64String(Encoding.UTF8.GetBytes($"{clientId}:{clientSecret}")));
		request.Headers.UserAgent.ParseAdd(UserAgent);

		using var response = await Http.SendAsync(request, ct).ConfigureAwait(false);
		if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
		{
			throw new LogImportException("FFLogs rejected the client ID / secret. Check both; the secret is only shown " +
				"once when the client is made, so make a new client if you no longer have it.");
		}

		if (!response.IsSuccessStatusCode)
		{
			throw new LogImportException($"FFLogs login failed ({(int)response.StatusCode}). Try again in a minute.");
		}

		var json = JObject.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
		var token = LogReport.Str(json["access_token"]);
		if (string.IsNullOrEmpty(token))
		{
			throw new LogImportException("FFLogs login gave no token. Try again in a minute.");
		}

		_cached = new FflogsApi(token);
		_cachedKey = key;
		return _cached;
	}

	internal async Task<LogReport> Report(string code, CancellationToken ct)
	{
		const string query = """
			query($code: String!) { reportData { report(code: $code) {
				title
				zone { name }
				fights { id name encounterID difficulty kill fightPercentage startTime endTime friendlyPlayers gameZone { id }
						 phaseTransitions { id startTime }
						 dungeonPulls { id name startTime endTime kill encounterID } }
				masterData(translate: true) {
					npcs: actors(type: "NPC") { id name type subType gameID petOwner }
					players: actors(type: "Player") { id type subType gameID }
					pets: actors(type: "Pet") { id type subType gameID petOwner }
					abilities { gameID name type }
				}
			} } }
			""";
		var data = await Query(query, new JObject { ["code"] = code }, ct).ConfigureAwait(false);
		return data["reportData"]?["report"] is JObject report
			? LogReport.Parse(report)
			: throw new LogImportException("Report not found (or it is private).");
	}

	// Every event of one kind in the pull, page by page. Resources: with the max HP of whoever it's on.
	internal async Task<List<LogEvent>> Events(string code, LogFight fight, string dataType, string hostility, string? filter,
		CancellationToken ct, bool resources = false)
	{
		var query = "query($code: String!, $fight: Int!, $start: Float!, $end: Float!, $filter: String) { " +
			"reportData { report(code: $code) { " +
			$"events(fightIDs: [$fight], startTime: $start, endTime: $end, dataType: {dataType}, hostilityType: {hostility}, " +
			$"limit: 10000, translate: true, includeResources: {(resources ? "true" : "false")}, " +
			"filterExpression: $filter) { data nextPageTimestamp } } } }";

		List<LogEvent> result = [];
		double? start = fight.StartTime;
		while (start is { } from)
		{
			ct.ThrowIfCancellationRequested();
			var variables = new JObject
			{
				["code"] = code,
				["fight"] = fight.Id,
				["start"] = from,
				["end"] = fight.EndTime,
				["filter"] = filter is null ? JValue.CreateNull() : new JValue(filter),
			};
			var events = (await Query(query, variables, ct).ConfigureAwait(false))["reportData"]?["report"]?["events"];
			if (events?["data"] is JArray items)
			{
				foreach (var item in items)
				{
					if (item is JObject o)
					{
						result.Add(LogEvent.From(o));
					}
				}
			}

			var next = events?["nextPageTimestamp"];
			start = next?.Type is JTokenType.Integer or JTokenType.Float ? (double)next : null;
		}

		return result;
	}

	private async Task<JToken> Query(string query, JObject variables, CancellationToken ct)
	{
		var body = new JObject { ["query"] = query, ["variables"] = variables }.ToString(Formatting.None);
		using var request = new HttpRequestMessage(HttpMethod.Post, ApiUrl)
		{
			Content = new StringContent(body, Encoding.UTF8, "application/json"),
		};
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
		request.Headers.UserAgent.ParseAdd(UserAgent);

		using var response = await Http.SendAsync(request, ct).ConfigureAwait(false);
		var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
		if (response.StatusCode == HttpStatusCode.TooManyRequests)
		{
			throw new LogImportException("FFLogs says this API client has used up its requests for now. Try again in an hour.");
		}

		if (response.StatusCode == HttpStatusCode.Unauthorized)
		{
			_cached = null;
			throw new LogImportException("FFLogs no longer accepts this login. Try again; if it keeps happening, check the client ID / secret.");
		}

		if (!response.IsSuccessStatusCode)
		{
			throw new LogImportException($"FFLogs request failed ({(int)response.StatusCode}): {Shorten(text, 300)}");
		}

		var json = JObject.Parse(text);
		if (json["errors"] is JArray { Count: > 0 } errors)
		{
			var messages = new List<string>(errors.Count);
			foreach (var e in errors)
			{
				messages.Add(LogReport.Str(e["message"]) is { Length: > 0 } m ? m : "?");
			}

			throw new LogImportException("FFLogs error: " + string.Join("; ", messages));
		}

		return json["data"] ?? throw new LogImportException("FFLogs sent an empty answer. Try again in a minute.");
	}

	private static string Shorten(string text, int length) => text.Length <= length ? text : text[..length];
}
