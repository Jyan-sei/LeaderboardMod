using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using LeaderboardMod.Logging;
using Newtonsoft.Json.Linq;

namespace LeaderboardMod.Sync;

internal sealed class DailySeedResult
{
	internal int Seed;
	internal string DateKey;
	internal DateTime ExpiresAtUtc;
	internal string Error;
	internal bool Ok => string.IsNullOrEmpty(Error) && Seed != 0;
}

internal static class DailySeedClient
{
	private const int FetchTimeoutMs = 10000;
	private static readonly object Gate = new object();

	private static string _url;
	private static DailySeedResult _cache;
	private static int _prefetchStarted;

	internal static void Configure(string uploadUrl)
	{
		lock (Gate)
		{
			_url = DeriveDailySeedUrl(uploadUrl);
			_cache = null;
			_prefetchStarted = 0;
		}

		LbLog.Step("DailyMap:Init", $"url={_url ?? "(none)"}");
	}

	internal static string DeriveDailySeedUrl(string uploadUrl)
	{
		if (string.IsNullOrWhiteSpace(uploadUrl))
			return null;

		string url = uploadUrl.Trim().TrimEnd('/');
		const string sqliteSuffix = "/sqlite";
		if (url.EndsWith(sqliteSuffix, StringComparison.OrdinalIgnoreCase))
			return url.Substring(0, url.Length - sqliteSuffix.Length) + "/daily-seed";
		return url + "/daily-seed";
	}

	internal static void PrefetchAsync()
	{
		if (string.IsNullOrEmpty(_url))
			return;
		if (Interlocked.CompareExchange(ref _prefetchStarted, 1, 0) != 0)
			return;

		ThreadPool.QueueUserWorkItem(_ =>
		{
			try
			{
				FetchBlocking();
			}
			catch (Exception ex)
			{
				LbLog.Warn("DailyMap:Prefetch", ex.Message);
			}
			finally
			{
				Interlocked.Exchange(ref _prefetchStarted, 0);
			}
		});
	}

	internal static DailySeedResult FetchBlocking()
	{
		lock (Gate)
		{
			if (_cache != null && _cache.Ok && _cache.ExpiresAtUtc > DateTime.UtcNow.AddSeconds(5))
				return _cache;
		}

		DailySeedResult fetched = GetFromServer();
		if (fetched.Ok)
		{
			lock (Gate)
				_cache = fetched;
		}

		return fetched;
	}

	private static DailySeedResult GetFromServer()
	{
		if (string.IsNullOrEmpty(_url))
			return Fail("Daily map server URL is not configured");

		try
		{
			var request = (HttpWebRequest)WebRequest.Create(_url);
			request.Method = "GET";
			request.Timeout = FetchTimeoutMs;
			request.ReadWriteTimeout = FetchTimeoutMs;
			request.Accept = "application/json";

			using var response = (HttpWebResponse)request.GetResponse();
			using var reader = new StreamReader(response.GetResponseStream() ?? Stream.Null, Encoding.UTF8);
			return Parse(reader.ReadToEnd());
		}
		catch (WebException ex) when (ex.Response is HttpWebResponse errorResponse)
		{
			using (errorResponse)
			using (var reader = new StreamReader(errorResponse.GetResponseStream() ?? Stream.Null, Encoding.UTF8))
			{
				string body = reader.ReadToEnd();
				if (!string.IsNullOrWhiteSpace(body))
				{
					DailySeedResult parsed = Parse(body);
					if (!string.IsNullOrEmpty(parsed.Error))
						return parsed;
				}
			}

			return Fail(ex.Message);
		}
		catch (Exception ex)
		{
			return Fail(ex.Message);
		}
	}

	internal static DailySeedResult Parse(string json)
	{
		if (string.IsNullOrWhiteSpace(json))
			return Fail("Empty daily seed response");

		try
		{
			var jo = JObject.Parse(json);
			if (jo.Value<bool?>("ok") != true)
				return Fail(jo.Value<string>("error") ?? "Daily seed request failed");

			int seed = jo.Value<int?>("seed") ?? 0;
			if (seed == 0)
				return Fail("Daily seed response missing seed");

			string dateKey = jo.Value<string>("dateKey");
			DateTime expires = DateTime.UtcNow.AddDays(1);
			string expiresRaw = jo.Value<string>("expiresAt");
			if (!string.IsNullOrWhiteSpace(expiresRaw)
				&& DateTime.TryParse(expiresRaw, CultureInfo.InvariantCulture,
					DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime parsedExpires))
			{
				expires = parsedExpires.ToUniversalTime();
			}

			LbLog.Step("DailyMap:Fetch", $"seed={seed} dateKey={dateKey ?? "?"}");
			return new DailySeedResult
			{
				Seed = seed,
				DateKey = dateKey,
				ExpiresAtUtc = expires
			};
		}
		catch (Exception ex)
		{
			return Fail(ex.Message);
		}
	}

	private static DailySeedResult Fail(string error)
	{
		LbLog.Warn("DailyMap:Fetch", error);
		return new DailySeedResult { Error = error };
	}
}
