using System;
using LeaderboardMod.Capture;
using LeaderboardMod.Logging;
using LeaderboardMod.Sync;

namespace LeaderboardMod.Session;

internal static class DailyMapCoordinator
{
	internal static bool AllowFreshSessionStart = true;

	internal static bool TryApplyForFreshRun(out string error)
	{
		error = null;

		if (!WorldSeedCapture.IsSeedManagerAvailable())
		{
			error = "Daily map requires QoL Unknown (seeded worldgen).";
			return false;
		}

		DailySeedResult result = DailySeedClient.FetchBlocking();
		if (result == null || !result.Ok)
		{
			error = string.IsNullOrEmpty(result?.Error)
				? "Could not fetch today's daily map seed from the leaderboard server."
				: "Could not fetch today's daily map seed: " + result.Error;
			return false;
		}

		if (!WorldSeedCapture.TrySetSeed(result.Seed))
		{
			error = "Daily map could not apply the server seed.";
			return false;
		}

		LbLog.Step("DailyMap:Apply",
			$"seed={result.Seed} dateKey={result.DateKey ?? "?"} expires={result.ExpiresAtUtc:o}");
		return true;
	}

	internal static void Alert(string message)
	{
		LbLog.Warn("DailyMap", message);
		// Do not force the console open via Alert() - it toggles active.
		// The error is already in BepInEx log and will block the run start.
	}
}
