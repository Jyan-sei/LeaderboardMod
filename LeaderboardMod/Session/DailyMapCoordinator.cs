using System;
using LeaderboardMod.Capture;
using LeaderboardMod.Logging;
using LeaderboardMod.Sync;
using LeaderboardMod.Tracking.Patches;

namespace LeaderboardMod.Session;

internal static class DailyMapCoordinator
{
	internal static bool AllowFreshSessionStart = true;

	internal static bool TryApplyForFreshRun(out string error)
	{
		error = null;

		DailySeedResult result = DailySeedClient.FetchBlocking();
		if (result == null || !result.Ok)
		{
			QolSeedMirror.Clear();
			error = string.IsNullOrEmpty(result?.Error)
				? "Could not fetch today's daily map seed from the leaderboard server."
				: "Could not fetch today's daily map seed: " + result.Error;
			return false;
		}

		if (WorldSeedCapture.IsSeedManagerAvailable())
		{
			// QoL reshuffles from SeedManager. A second copy would step the noise seeds twice.
			QolSeedMirror.Clear();
			if (!WorldSeedCapture.TrySetSeed(result.Seed))
			{
				error = "Daily map could not apply the server seed.";
				return false;
			}
		}
		else
		{
			QolSeedMirror.Apply(result.Seed);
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
