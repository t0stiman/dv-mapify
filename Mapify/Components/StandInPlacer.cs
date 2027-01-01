using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using DV.VFX;
using Mapify.Editor;
using UnityEngine;

namespace Mapify.Components
{
    /// <summary>
    ///     Puts base game objects at the stand-ins of a streaming chunk. They are unloaded together with the chunk.
    /// </summary>
    public class StandInPlacer : MonoBehaviour
    {
        private const long MAX_MILLISECONDS_PER_FRAME = 4;

        // The chunks take turns, so that the time limit applies to all of them together.
        private static readonly List<StandInPlacer> unfinishedPlacers = new List<StandInPlacer>();

        private VanillaStandIn[] standIns;
        private readonly List<GameObject> placed = new List<GameObject>();
        private int nextStandIn;
        private int chunkSize;
        private Vector2Int chunk;

        /// <summary>
        ///     Must run before the streamer moves the chunk to its place in the shifted world.
        /// </summary>
        public static void Create(GameObject chunkRoot, int chunkSize)
        {
            VanillaStandIn[] standIns = chunkRoot.GetComponentsInChildren<VanillaStandIn>();
            if (standIns.Length == 0) return;

            GameObject placerObject = new GameObject("[Mapify stand-in placer]");
            placerObject.transform.SetParent(chunkRoot.transform, false);
            StandInPlacer placer = placerObject.AddComponent<StandInPlacer>();
            placer.standIns = standIns;
            placer.chunkSize = chunkSize;
            placer.chunk = placer.GetChunk(standIns[0].transform.position);
            unfinishedPlacers.Add(placer);
        }

        /// <summary>
        ///     Returns true if all base game objects around this position are in place.
        /// </summary>
        public static bool IsPlaced(Vector3 worldPosition)
        {
            return unfinishedPlacers.All(placer => placer.chunk != placer.GetChunk(worldPosition - WorldMover.currentMove));
        }

        private Vector2Int GetChunk(Vector3 position)
        {
            return new Vector2Int(Mathf.FloorToInt(position.x / chunkSize), Mathf.FloorToInt(position.z / chunkSize));
        }

        private void OnDestroy()
        {
            unfinishedPlacers.Remove(this);
        }

        private void Update()
        {
            // During the loading screen everything has to be placed at once, or the player could fall through a platform.
            if (!WorldStreamingInit.IsLoaded)
                Place(long.MaxValue);
            else if (unfinishedPlacers[0] == this)
                Place(MAX_MILLISECONDS_PER_FRAME);
        }

        private void Place(long maxMilliseconds)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            while (nextStandIn < standIns.Length)
            {
                if (stopwatch.ElapsedMilliseconds >= maxMilliseconds) return;

                VanillaStandIn standIn = standIns[nextStandIn++];
                if (standIn == null) continue;
                GameObject placedObject = StandInAssets.Place(standIn);
                if (placedObject != null)
                    placed.Add(placedObject);
            }

            Finish();
        }

        private void Finish()
        {
            enabled = false;
            unfinishedPlacers.Remove(this);
            Mapify.LogDebug($"Placed {placed.Count} base game objects in {gameObject.scene.name}");

            try
            {
                ConnectLights();
            }
            catch (Exception e)
            {
                Mapify.LogException($"Failed to connect the lights in {gameObject.scene.name}", e);
            }

            WorldStreamingInit.Instance.OnTerrainOrLoadedScenesChanged();
        }

        /// <summary>
        ///     The game switches lamps by time of day through a controller that knows all lamps of an area.
        /// </summary>
        private void ConnectLights()
        {
            GeneratedLightsController.LightPair[] lightPairs = placed
                .SelectMany(placedObject => placedObject.GetComponentsInChildren<SpriteLight>())
                // The museum has its own controller, which belongs to a light switch.
                .Where(spriteLight => spriteLight.GetComponentInParent<GeneratedLightsController>() == null)
                .Select(spriteLight => new GeneratedLightsController.LightPair(
                    spriteLight,
                    spriteLight.TryGetComponent(out Light realLight) ? realLight : spriteLight.GenerateRealLight()
                ))
                .ToArray();
            if (lightPairs.Length == 0) return;

            GameObject controllerObject = new GameObject("Lights");
            // The controller reads the lamps when it wakes up.
            controllerObject.SetActive(false);
            controllerObject.transform.SetParent(transform);
            controllerObject.AddComponent<GeneratedLightsController>().lightPairs = lightPairs;
            controllerObject.SetActive(true);
        }
    }
}
