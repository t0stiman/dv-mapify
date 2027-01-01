using DV.TerrainSystem;
using DV.WorldTools;
using HarmonyLib;
using Mapify.Map;
using UnityEngine;

namespace Mapify.Patches;

/// <summary>
/// HeightMapProvider reads the heightmap file of the vanilla map, so on custom maps it returns heights that have nothing to do with the actual terrain. These patches sample the loaded terrain instead.
/// </summary>
[HarmonyPatch(typeof(HeightMapProvider))]
class HeightMapProvider_Patches
{
    [HarmonyPrefix, HarmonyPatch(nameof(HeightMapProvider.GetInterpolated))]
    static bool GetInterpolated_Prefix(Vector3 position, bool usingWorldShift, ref float __result)
    {
        if (Maps.IsDefaultMap) return true;

        __result = GetHeight(position, usingWorldShift);
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(nameof(HeightMapProvider.GetPointSample))]
    static bool GetPointSample_Prefix(Vector3 position, bool usingWorldShift, ref float __result)
    {
        if (Maps.IsDefaultMap) return true;

        __result = GetHeight(position, usingWorldShift);
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(nameof(HeightMapProvider.GetNormalInterpolated))]
    static bool GetNormalInterpolated_Prefix(Vector3 position, bool usingWorldShift, ref Vector3 __result)
    {
        if (Maps.IsDefaultMap) return true;

        __result = GetNormal(position, usingWorldShift);
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(nameof(HeightMapProvider.GetNormalPointSampled))]
    static bool GetNormalPointSampled_Prefix(Vector3 position, bool usingWorldShift, ref Vector3 __result)
    {
        if (Maps.IsDefaultMap) return true;

        __result = GetNormal(position, usingWorldShift);
        return false;
    }


    /// <param name="usingWorldShift">True if the position is relative to the shifted origin, false if it is an absolute map position</param>
    static bool TryGetTerrain(Vector3 position, bool usingWorldShift, out Terrain terrain, out Vector3 scenePosition)
    {
        terrain = null;
        scenePosition = usingWorldShift ? position : position + WorldMover.currentMove;

        TerrainGrid grid = TerrainGrid.Instance;
        if (grid == null || !grid.IsInitialized || !grid.IsInLoadedCell(scenePosition)) { return false; }

        terrain = grid.GetLoadedTerrainAt(scenePosition);
        return terrain != null && terrain.terrainData != null;
    }

    public static float GetHeight(Vector3 position, bool usingWorldShift)
    {
        if (!TryGetTerrain(position, usingWorldShift, out Terrain terrain, out Vector3 scenePosition))
        {
            return LevelInfo.WaterLevel;
        }

        // SampleHeight is relative to the terrain object
        return terrain.SampleHeight(scenePosition) + terrain.transform.position.y - WorldMover.currentMove.y;
    }

    public static Vector3 GetNormal(Vector3 position, bool usingWorldShift)
    {
        if (!TryGetTerrain(position, usingWorldShift, out Terrain terrain, out Vector3 scenePosition))
        {
            return Vector3.up;
        }

        Vector3 terrainPosition = scenePosition - terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        return terrain.terrainData.GetInterpolatedNormal(terrainPosition.x / size.x, terrainPosition.z / size.z);
    }
}

