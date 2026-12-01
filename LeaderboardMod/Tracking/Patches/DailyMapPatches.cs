using HarmonyLib;
using LeaderboardMod.Session;
using LeaderboardMod.Sync;

namespace LeaderboardMod.Tracking.Patches;

[HarmonyPatch(typeof(PreRunScript), "Start")]
internal static class DailyMapPreRunStartPatch
{
	[HarmonyPostfix]
	private static void Postfix()
	{
		if (DailyMapSetting.Enabled)
			DailySeedClient.PrefetchAsync();
	}
}
