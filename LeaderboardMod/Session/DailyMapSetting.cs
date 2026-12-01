using BepInEx.Configuration;

namespace LeaderboardMod.Session;

internal static class DailyMapSetting
{
	internal const string Key = "dailymap";

	internal static ConfigEntry<bool> ConfigEntry { get; private set; }

	internal static bool ActiveForCurrentRun { get; set; }

	internal static bool Enabled
	{
		get => ConfigEntry != null && ConfigEntry.Value;
		set
		{
			if (ConfigEntry != null)
				ConfigEntry.Value = value;
		}
	}

	internal static void Bind(ConfigFile config)
	{
		ConfigEntry = config.Bind(
			"Gameplay",
			"DailyRun",
			false,
			"Use the leaderboard daily seed for brand-new runs.");
	}

	internal static bool IsDailyMapKey(string name)
	{
		return string.Equals(name, Key, System.StringComparison.Ordinal);
	}
}
