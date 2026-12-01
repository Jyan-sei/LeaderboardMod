using HarmonyLib;
using LeaderboardMod.Capture;
using LeaderboardMod.Logging;
using LeaderboardMod.Session;

namespace LeaderboardMod.Tracking.Patches;

[HarmonyPatch(typeof(PreRunScript), nameof(PreRunScript.StartRun))]
internal static class SessionStartRunPatch
{
	[HarmonyPrefix]
	[HarmonyPriority(Priority.First)]
	private static bool Prefix()
	{
		DailyMapCoordinator.AllowFreshSessionStart = true;
		SaveIdTargetSync.MarkFreshRun();
		if (!DailyMapSetting.Enabled)
		{
			DailyMapSetting.ActiveForCurrentRun = false;
			QolSeedMirror.Clear();
			return true;
		}

		if (DailyMapCoordinator.TryApplyForFreshRun(out string error))
		{
			DailyMapSetting.ActiveForCurrentRun = true;
			return true;
		}

		DailyMapSetting.ActiveForCurrentRun = false;
		QolSeedMirror.Clear();
		DailyMapCoordinator.AllowFreshSessionStart = false;
		DailyMapCoordinator.Alert(error);
		return false;
	}

	[HarmonyPostfix]
	private static void Postfix()
	{
		if (!DailyMapCoordinator.AllowFreshSessionStart)
			return;

		if (!RunSessionManager.ShouldCapture())
			return;

		RunSessionManager.EndSession();
		SaveIdTargetSync.MarkFreshRun();
		string runId = LeaderboardSaveId.Generate();
		LeaderboardSaveId.SetActiveRunId(runId);
		RunSessionManager.StartFreshSession(runId);
		QolSeedMirror.Remember(runId);
		LbLog.Step("Patch:Session", $"StartRun - new run id={runId}");
	}
}

[HarmonyPatch(typeof(PreRunScript), nameof(PreRunScript.LoadRun))]
internal static class SessionLoadRunPatch
{
	[HarmonyPostfix]
	private static void Postfix()
	{
		if (!RunSessionManager.ShouldCapture())
			return;

		DailyMapSetting.ActiveForCurrentRun = false;
		RunSessionManager.EndSession();
		SaveIdTargetSync.MarkPendingLoadRun();
		QolSeedMirror.Clear();
		QolSeedMirror.RestoreForLoadedSave(LiveSavePath.GetPathForLoad());
		LbLog.Step("Patch:Session", "LoadRun - awaiting leaderboardSaveId from save.sv (mint if missing)");
	}
}

[HarmonyPatch(typeof(PlayerCamera), "ToMainMenu")]
internal static class SessionToMainMenuPatch
{
	[HarmonyPrefix]
	[HarmonyPriority(Priority.First)]
	private static void Prefix()
	{
		VanillaSaveForcedCapturePatch.CaptureForMainMenu();
	}

	[HarmonyPostfix]
	private static void Postfix()
	{
		RunSessionManager.EndSession();
		QolSeedMirror.Clear();
	}
}
