using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using LeaderboardMod.Capture;
using LeaderboardMod.Identity;
using LeaderboardMod.Logging;
using LeaderboardMod.Session;
using UnityEngine;

namespace LeaderboardMod.Tracking.Patches;

/// <summary>
/// QoL's seeded worldgen, used only when that mod is not loaded.
/// Same phase offsets and the same noise-seed sequence, so a daily seed
/// builds the same layer either way. When QoL is present it already does this.
/// </summary>
internal static class QolSeedMirror
{
	private const int LayerStride = 265443576;

	private static readonly string[] TrapIds =
	{
		"antirad", "barbedwirefence", "beartrap", "caveticks", "coil", "drillpod", "grabberplant", "grabbershroom", "gunmine", "jumppad",
		"landmine", "overgrowntick", "radbarrel", "shadecrawler", "sidestabber", "sidestabberflip", "snowstrider", "soundcannon", "spentfuel", "spikestabber",
		"thornbackyoung", "wallbiter"
	};

	private static readonly AccessTools.FieldRef<WorldGeneration, ushort[,]> WorldBlocks =
		AccessTools.FieldRefAccess<WorldGeneration, ushort[,]>("worldBlocks");

	private static int _seed;
	private static int _noiseStep;
	private static int _entityCall;
	private static System.Random _rng;
	private static bool _restoreTrader;
	private static bool _restoreCrate;

	internal static bool Driving =>
		_seed != 0 && !WorldSeedCapture.IsSeedManagerAvailable();

	internal static void Apply(int seed)
	{
		_seed = seed;
		_noiseStep = 0;
		_entityCall = 0;
		_rng = new System.Random(seed);
		LbLog.Step("DailyMap:Mirror", "seed=" + seed + " (QoL not loaded, matching its worldgen recipe)");
	}

	internal static void Clear()
	{
		_seed = 0;
		_noiseStep = 0;
		_entityCall = 0;
		_rng = null;
	}

	internal static void Remember(string runId)
	{
		if (!Driving || !LeaderboardSaveId.IsValid(runId))
			return;
		try
		{
			string path = SeedPath(runId);
			Directory.CreateDirectory(Path.GetDirectoryName(path) ?? "");
			File.WriteAllText(path, _seed.ToString(System.Globalization.CultureInfo.InvariantCulture));
		}
		catch (Exception ex)
		{
			LbLog.Warn("DailyMap:Mirror", "could not remember seed: " + ex.Message);
		}
	}

	internal static void RestoreForLoadedSave(string savePath)
	{
		if (WorldSeedCapture.IsSeedManagerAvailable() || !SaveIdTargetSync.IsPendingLoadRun)
			return;
		string id = LeaderboardSaveId.TryReadFromSavePath(savePath);
		if (!LeaderboardSaveId.IsValid(id))
			return;
		try
		{
			string path = SeedPath(id);
			if (!File.Exists(path))
				return;
			string text = File.ReadAllText(path).Trim();
			if (!int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int seed) || seed == 0)
				return;
			Apply(seed);
			LbLog.Step("DailyMap:Mirror", "restored seed " + seed + " for " + id);
		}
		catch (Exception ex)
		{
			LbLog.Warn("DailyMap:Mirror", "could not restore seed: " + ex.Message);
		}
	}

	internal static void PatchExtras(Harmony harmony)
	{
		try
		{
			System.Type type = AccessTools.TypeByName("More_Structures.WorldGenerationPatcher");
			System.Reflection.MethodInfo method = AccessTools.Method(type, "GenerateStructures_Postfix");
			if (method == null)
				return;
			harmony.Patch(method, prefix: new HarmonyMethod(typeof(QolSeedMirror), nameof(CustomStructures)));
		}
		catch (Exception ex)
		{
			LbLog.Warn("DailyMap:Mirror", "custom structures patch skipped: " + ex.Message);
		}
	}

	private static string SeedPath(string runId)
	{
		string save = PlayerIdentity.SanitizePathSegment(runId);
		return Path.Combine(LeaderboardPaths.GetPluginDirectory(), "daily-seeds", save + ".txt");
	}

	private static int LayerSeed()
	{
		WorldGeneration world = WorldGeneration.world;
		int traveled = world != null ? world.totalTraveled : 0;
		unchecked
		{
			return _seed + traveled * LayerStride;
		}
	}

	private static void Reshuffle(int extra)
	{
		if (!Driving)
			return;
		int state = LayerSeed() + extra;
		UnityEngine.Random.InitState(state);
		_rng = new System.Random(state);
	}

	private static void ReshuffleAbsolute(int state)
	{
		if (!Driving)
			return;
		UnityEngine.Random.InitState(state);
		_rng = new System.Random(state);
	}

	[HarmonyPatch(typeof(WorldGeneration), "Start")]
	[HarmonyPrefix]
	private static void WorldStart()
	{
		Reshuffle(0);
	}

	[HarmonyPatch(typeof(WorldGeneration), "GenerateWorld")]
	[HarmonyPrefix]
	private static void GenerateWorld()
	{
		if (!Driving)
			return;
		_noiseStep = 0;
		_entityCall = 0;
		Reshuffle(1000);
	}

	[HarmonyPatch(typeof(WorldGeneration), "InstantiateWorld")]
	[HarmonyPrefix]
	private static void InstantiateWorld() => Reshuffle(500);

	[HarmonyPatch(typeof(WorldGeneration), "WorldPreprocess")]
	[HarmonyPrefix]
	private static void Preprocess() => Reshuffle(2000);

	[HarmonyPatch(typeof(WorldGeneration), "WorldCreateBackground")]
	[HarmonyPrefix]
	private static void Background() => Reshuffle(3000);

	[HarmonyPatch(typeof(WorldGeneration), "WorldGenerateTerrain")]
	[HarmonyPrefix]
	private static void Terrain()
	{
		if (!Driving)
			return;
		_noiseStep = 0;
		Reshuffle(4000);
	}

	[HarmonyPatch(typeof(WorldGeneration), "WorldGenerateWorldBorders")]
	[HarmonyPrefix]
	private static void Borders() => Reshuffle(4500);

	[HarmonyPatch(typeof(WorldGeneration), "WorldGenerateStructures")]
	[HarmonyPrefix]
	private static void Structures() => Reshuffle(5000);

	[HarmonyPatch(typeof(WorldGeneration), "WorldPlacePlayer")]
	[HarmonyPrefix]
	private static void PlacePlayer() => Reshuffle(6000);

	[HarmonyPatch(typeof(WorldGeneration), "WorldPlaceEntities")]
	[HarmonyPrefix]
	private static void PlaceEntities() => Reshuffle(7000);

	[HarmonyPatch(typeof(WorldGeneration), "FinishWorldGeneration")]
	[HarmonyPrefix]
	private static void Finish() => Reshuffle(8000);

	[HarmonyPatch(typeof(WorldGeneration), "FinishWorldGeneration")]
	[HarmonyPostfix]
	private static void FinishCleanup()
	{
		if (!Driving)
			return;
		if (WorldGeneration.world == null || PlayerCamera.main == null || PlayerCamera.main.body == null)
			return;
		if (SkipSpawnSafety())
			return;
		Vector2 spawn = PlayerCamera.main.body.transform.position;
		KeepEldersAway(spawn, 45f);
		EnsurePlayerOnGround();
		ClearLiquidsNearSpawn();
		RemoveNearbyTraps();
	}

	[HarmonyPatch(typeof(WorldGeneration), "GenerateLifePods")]
	[HarmonyPrefix]
	private static void LifePods(float amt) => Reshuffle(5100 + (int)(amt * 1000f));

	[HarmonyPatch(typeof(WorldGeneration), "GenerateDropCapsules")]
	[HarmonyPrefix]
	private static void DropCapsules(float amt) => Reshuffle(5200 + (int)(amt * 1000f));

	[HarmonyPatch(typeof(WorldGeneration), "GenerateCollapsedPods")]
	[HarmonyPrefix]
	private static void CollapsedPods(float amt) => Reshuffle(5300 + (int)(amt * 1000f));

	[HarmonyPatch(typeof(WorldGeneration), "GenerateOres")]
	[HarmonyPrefix]
	private static void Ores() => Reshuffle(5400);

	[HarmonyPatch(typeof(WorldGeneration), "GenerateTree")]
	[HarmonyPrefix]
	private static void Tree(Vector2Int pos) =>
		Reshuffle(5500 + pos.x * 31 + pos.y * 17);

	[HarmonyPatch(typeof(WorldGeneration), "GenerateBigMushroom")]
	[HarmonyPrefix]
	private static void Mushroom(Vector2Int pos) =>
		Reshuffle(5600 + pos.x * 31 + pos.y * 17);

	[HarmonyPatch(typeof(WorldGeneration), "ApplyLayerModifiers")]
	[HarmonyPrefix]
	private static void Modifiers() => Reshuffle(10000);

	[HarmonyPatch(typeof(WorldGeneration), "PlaceLiquids")]
	[HarmonyPrefix]
	private static void Liquids(float perChunk, byte type, int maxFill) =>
		Reshuffle(9000 + type * 100 + maxFill);

	[HarmonyPatch(typeof(WorldGeneration), "PlaceCrystals")]
	[HarmonyPrefix]
	private static void Crystals() => Reshuffle(9100);

	[HarmonyPatch(typeof(WorldGeneration), "DistributeMiniBarrels")]
	[HarmonyPrefix]
	private static void Barrels() => Reshuffle(9200);

	[HarmonyPatch(typeof(WorldGeneration), "DistributeEntities")]
	[HarmonyPrefix]
	private static void Entities(GameObject basObj, float minPerChunk, float maxPerChunk)
	{
		if (!Driving || basObj == null)
			return;
		int hash = StableHash(basObj.name);
		int seed = LayerSeed() + hash + (int)(minPerChunk * 1000f) + (int)(maxPerChunk * 100f) + _entityCall * 486187739;
		_entityCall++;
		ReshuffleAbsolute(seed);
	}

	[HarmonyPatch(typeof(WorldGeneration), "ContinueRun")]
	[HarmonyPrefix]
	private static void Continue()
	{
		if (!Driving)
			return;
		_entityCall = 0;
		Reshuffle(0);
	}

	[HarmonyPatch(typeof(WorldGeneration), "RegenerateWorld")]
	[HarmonyPrefix]
	private static void Regenerate()
	{
		if (!Driving)
			return;
		_noiseStep = 0;
		_entityCall = 0;
		_rng = null;
	}

	[HarmonyPatch(typeof(WorldGeneration), "Clear")]
	[HarmonyPostfix]
	private static void Cleared()
	{
		if (!Driving)
			return;
		_noiseStep = 0;
		_entityCall = 0;
	}

	[HarmonyPatch(typeof(FastNoiseLite), MethodType.Constructor, typeof(int))]
	[HarmonyPrefix]
	private static void NoiseSeed(ref int seed)
	{
		if (!Driving)
			return;
		WorldGeneration world = WorldGeneration.world;
		if (world == null || !world.generatingWorld)
			return;
		seed = LayerSeed() + _noiseStep * 8121;
		_noiseStep++;
	}

	[HarmonyPatch(typeof(TraderScript), "GenerateInventory")]
	[HarmonyPrefix]
	private static void TraderBefore(TraderScript __instance, ref UnityEngine.Random.State __state)
	{
		_restoreTrader = false;
		if (!Driving || __instance == null)
			return;
		__state = UnityEngine.Random.state;
		_restoreTrader = true;
		Vector3 pos = __instance.transform.position;
		int seed = LayerSeed() + __instance.character * 1000 + (int)(pos.x * 10f) + (int)(pos.y * 10f);
		ReshuffleAbsolute(seed);
	}

	[HarmonyPatch(typeof(TraderScript), "GenerateInventory")]
	[HarmonyPostfix]
	private static void TraderAfter(UnityEngine.Random.State __state)
	{
		if (!_restoreTrader)
			return;
		_restoreTrader = false;
		UnityEngine.Random.state = __state;
	}

	[HarmonyPatch(typeof(Openable), "OnUse")]
	[HarmonyPrefix]
	private static void CrateBefore(Openable __instance, ref UnityEngine.Random.State __state)
	{
		_restoreCrate = false;
		if (!Driving || __instance == null)
			return;
		__state = UnityEngine.Random.state;
		_restoreCrate = true;
		Vector3 pos = __instance.transform.position;
		int mixed = (int)(pos.x * 100f) ^ (int)(pos.y * 100f);
		ReshuffleAbsolute(LayerSeed() ^ mixed);
	}

	[HarmonyPatch(typeof(Openable), "OnUse")]
	[HarmonyPostfix]
	private static void CrateAfter(UnityEngine.Random.State __state)
	{
		if (!_restoreCrate)
			return;
		_restoreCrate = false;
		UnityEngine.Random.state = __state;
	}

	private static void CustomStructures() => Reshuffle(99999);

	private static int StableHash(string str)
	{
		if (string.IsNullOrEmpty(str))
			return 0;
		int hash = 23;
		for (int i = 0; i < str.Length; i++)
			hash = hash * 31 + str[i];
		return hash;
	}

	private static bool SkipSpawnSafety()
	{
		if (SaveSystem.loadedRun)
			return false;
		WorldGeneration world = WorldGeneration.world;
		if (world == null)
			return false;
		return world.totalTraveled < 50;
	}

	private static float NextFloat(float min, float max)
	{
		if (_rng == null)
			return UnityEngine.Random.Range(min, max);
		return min + (float)_rng.NextDouble() * (max - min);
	}

	private static void KeepEldersAway(Vector2 spawn, float minRadius)
	{
		Transform[] all = UnityEngine.Object.FindObjectsOfType<Transform>();
		for (int i = 0; i < all.Length; i++)
		{
			Transform t = all[i];
			if (t == null)
				continue;
			string name = t.gameObject.name;
			if (name.IndexOf("thornbackelder", System.StringComparison.Ordinal) < 0)
				continue;
			if (((Vector2)t.position - spawn).sqrMagnitude >= minRadius * minRadius)
				continue;
			if (TryElderSpot(spawn, minRadius, out Vector2 pos))
				t.position = new Vector3(pos.x, pos.y, t.position.z);
		}
	}

	private static bool TryElderSpot(Vector2 spawn, float minRadius, out Vector2 pos)
	{
		pos = spawn;
		WorldGeneration world = WorldGeneration.world;
		if (world == null)
			return false;
		int halfW = (int)world.width / 2;
		int halfH = (int)world.height / 2;
		float reach = Mathf.Min((int)world.width, (int)world.height) * 0.45f;
		for (int i = 0; i < 96; i++)
		{
			float angle = NextFloat(0f, 360f) * ((float)Math.PI / 180f);
			float dist = NextFloat(minRadius + 10f, reach);
			int x = Mathf.RoundToInt(spawn.x + Mathf.Cos(angle) * dist);
			int y = Mathf.RoundToInt(spawn.y + Mathf.Sin(angle) * dist);
			if (x < -halfW + 2 || x > halfW - 2 || y < -halfH + 2 || y > halfH - 2)
				continue;
			if (IsAir(x, y) && !IsAir(x, y - 1))
			{
				pos = new Vector2(x, y);
				return true;
			}
		}
		return false;
	}

	private static void EnsurePlayerOnGround()
	{
		Vector3 position = PlayerCamera.main.body.transform.position;
		int x = Mathf.RoundToInt(position.x);
		int y = Mathf.RoundToInt(position.y);
		if (StandValid(x, y))
			return;
		PlayerCamera.main.body.PlaceBody();
		position = PlayerCamera.main.body.transform.position;
		x = Mathf.RoundToInt(position.x);
		y = Mathf.RoundToInt(position.y);
		if (!StandValid(x, y))
			MovePlayerToLand();
	}

	private static void MovePlayerToLand()
	{
		Vector3 position = PlayerCamera.main.body.transform.position;
		var start = new Vector2Int(Mathf.RoundToInt(position.x), Mathf.RoundToInt(position.y));
		if (!TryNearestLand(start, 80, out Vector2Int found))
			return;
		var landed = new Vector3(found.x, found.y, position.z);
		PlayerCamera.main.body.transform.position = landed;
		PlayerCamera.main.transform.position = new Vector3(landed.x, landed.y, -10f);
		if (PlayerCamera.main.body.rb != null)
			PlayerCamera.main.body.rb.velocity = Vector2.zero;
	}

	private static bool TryNearestLand(Vector2Int start, int maxRadius, out Vector2Int found)
	{
		found = start;
		var seen = new HashSet<Vector2Int>();
		var queue = new Queue<Vector2Int>();
		queue.Enqueue(start);
		seen.Add(start);
		var step = new[]
		{
			new Vector2Int(-1, 0), new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1)
		};
		while (queue.Count > 0)
		{
			Vector2Int cell = queue.Dequeue();
			if (Mathf.Abs(cell.x - start.x) + Mathf.Abs(cell.y - start.y) > maxRadius)
				continue;
			if (StandValid(cell.x, cell.y))
			{
				found = cell;
				return true;
			}
			for (int i = 0; i < step.Length; i++)
			{
				Vector2Int next = cell + step[i];
				if (seen.Contains(next) || !Inside(next.x, next.y))
					continue;
				seen.Add(next);
				queue.Enqueue(next);
			}
		}
		return false;
	}

	private static void RemoveNearbyTraps()
	{
		Vector2 spawn = PlayerCamera.main.body.transform.position;
		Transform[] all = UnityEngine.Object.FindObjectsOfType<Transform>();
		for (int i = 0; i < all.Length; i++)
		{
			Transform t = all[i];
			if (t == null || !IsTrap(t.gameObject))
				continue;
			Vector2 delta = (Vector2)t.position - spawn;
			if (delta.sqrMagnitude <= 144f || t.position.y > spawn.y - 5f)
				UnityEngine.Object.Destroy(t.gameObject);
		}
	}

	private static void ClearLiquidsNearSpawn()
	{
		if (FluidManager.main == null || WorldGeneration.world == null)
			return;
		Vector2 spawn = PlayerCamera.main.body.transform.position;
		Vector2Int block = WorldGeneration.world.WorldToBlockPos(spawn);
		int radius = Mathf.CeilToInt(10f);
		for (int x = block.x - radius; x <= block.x + radius; x++)
		{
			for (int y = block.y - radius; y <= block.y + radius; y++)
			{
				var cell = new Vector2Int(x, y);
				Vector2 delta = (Vector2)WorldGeneration.world.BlockToWorldPos(cell) - spawn;
				if (delta.sqrMagnitude > 100f)
					continue;
				if (FluidManager.main.HasLiquid(cell))
					FluidManager.main.SetLiquid(x, y, 0);
			}
		}
	}

	private static bool IsTrap(GameObject obj)
	{
		if (obj == null)
			return false;
		if (IsTrapId(Normalize(obj.name)))
			return true;
		BuildingEntity building = obj.GetComponent<BuildingEntity>();
		return building != null && !string.IsNullOrEmpty(building.id) && IsTrapId(Normalize(building.id));
	}

	private static bool IsTrapId(string id)
	{
		for (int i = 0; i < TrapIds.Length; i++)
		{
			if (string.Equals(TrapIds[i], id, System.StringComparison.OrdinalIgnoreCase))
				return true;
		}
		return false;
	}

	private static string Normalize(string value)
	{
		if (string.IsNullOrEmpty(value))
			return "";
		string text = value.Replace("(Clone)", "").Trim();
		int slash = text.LastIndexOf('/');
		if (slash >= 0 && slash < text.Length - 1)
			text = text.Substring(slash + 1);
		return text;
	}

	private static bool StandValid(int x, int y)
	{
		return Inside(x, y) && Inside(x, y + 1) && Inside(x, y - 1)
			&& IsAir(x, y) && IsAir(x, y + 1) && !IsAir(x, y - 1);
	}

	private static bool IsAir(int x, int y)
	{
		return BlockAt(x, y) == 0;
	}

	private static ushort BlockAt(int x, int y)
	{
		WorldGeneration world = WorldGeneration.world;
		if (world == null || !Inside(x, y))
			return 0;
		int col = x + (int)world.width / 2;
		int row = y + (int)world.height / 2;
		if (col < 0 || row < 0 || col >= (int)world.width || row >= (int)world.height)
			return 0;
		ushort[,] blocks = WorldBlocks(world);
		if (blocks == null)
			return 0;
		return blocks[col, row];
	}

	private static bool Inside(int x, int y)
	{
		WorldGeneration world = WorldGeneration.world;
		if (world == null)
			return false;
		int halfW = (int)world.width / 2;
		int halfH = (int)world.height / 2;
		return x >= -halfW && x < halfW && y >= -halfH && y < halfH;
	}
}
