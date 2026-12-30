using System.Collections.Generic;
using DV;
using HarmonyLib;
using Mapify.Map;
using MeshXtensions;
using Unity.Jobs;
using UnityEngine;

namespace Mapify.Patches;

[HarmonyPatch(typeof(RailwayMeshGenerator))]
class RailwayMeshGenerator_Patches
{
    /// <summary>
    /// if Track.generateBallast is false, skip generating ballast mesh
    /// use materials according to track age
    /// </summary>
    [HarmonyPrefix, HarmonyPatch(nameof(RailwayMeshGenerator.ScheduleGenerateBaseAndRail))]
    static bool ScheduleGenerateBaseAndRail_Prefix(RailwayMeshGenerator __instance, TrackChunk chunk, List<(MeshSweeperJob, JobHandle, Mesh)> ___activeJobs, Vector2[] ___gravelShapePoints, Vector2[] ___leftRailShapePoints,
        Vector2[] ___rightRailShapePoints)
    {
        if (Maps.IsDefaultMap)
        {
            return true;
        }

        Vector3 position = chunk.track.transform.position;
        Vector3 globalOffset = -position;

        TrackChunkPoolObject ballastPoolObject = null;
        Editor.Track editorTrack = chunk.track.GetComponent<Editor.Track>();
        if (editorTrack.generateBallast)
        {
            ballastPoolObject = TrackChunkPoolObject.TakeFromPool(__instance.parent, position);

            // gravel
            ballastPoolObject.SetMaterial(chunk.track.baseType.baseMaterial);

            BaseType baseType = chunk.track.baseType;
            UVType basePathUv = baseType.basePathUV;
            float basePathUvScale = baseType.basePathUVScale;
            UVType baseShapeUv = baseType.baseShapeUV;
            float baseShapeUvScale = baseType.baseShapeUVScale;
            MeshSweeperJob ballastMeshSweeper = new MeshSweeperJob(chunk.pointSet, chunk.minIndex, chunk.maxIndex, globalOffset, ___gravelShapePoints, basePathUv, basePathUvScale, baseShapeUv, baseShapeUvScale);
            ___activeJobs.Add((ballastMeshSweeper, ballastMeshSweeper.ScheduleSelf(), ballastPoolObject.mesh));
        }

        TrackChunkPoolObject leftRailPoolObject = TrackChunkPoolObject.TakeFromPool(__instance.parent, position);
        TrackChunkPoolObject rightRailPoolObject = TrackChunkPoolObject.TakeFromPool(__instance.parent, position);
        chunk.AssignPoolObjects(ballastPoolObject, leftRailPoolObject, rightRailPoolObject);

        // rail
        var railMaterial = chunk.track.railType.railMaterial;
        leftRailPoolObject.SetMaterial(railMaterial);
        rightRailPoolObject.SetMaterial(railMaterial);

        // capEnd: true adds a mesh the to end of rails, makes dead end tracks look better
        MeshSweeperJob leftRailMeshSweeper = new MeshSweeperJob(chunk.pointSet, chunk.minIndex, chunk.maxIndex, globalOffset, ___leftRailShapePoints, capEnd: true);
        MeshSweeperJob rightRailMeshSweeper = new MeshSweeperJob(chunk.pointSet, chunk.minIndex, chunk.maxIndex, globalOffset, ___rightRailShapePoints, capEnd: true);
        ___activeJobs.Add((leftRailMeshSweeper, leftRailMeshSweeper.ScheduleSelf(), leftRailPoolObject.mesh));
        ___activeJobs.Add((rightRailMeshSweeper, rightRailMeshSweeper.ScheduleSelf(), rightRailPoolObject.mesh));
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(nameof(RailwayMeshGenerator.UpdateSleepersData))]
    private static bool UpdateSleepersData_Prefix(TrackChunk chunk)
    {
        if (Maps.IsDefaultMap) return true;

        var track = chunk.track.GetComponent<Editor.Track>();
        return track.generateSleepers;
    }
}
