using System.Collections.Generic;
using System.Linq;
using I2.Loc;
using Mapify.Editor;
using Mapify.Editor.Utils;
using Mapify.Map;
using Mapify.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mapify.SceneInitializers.GameContent
{
    [SceneSetupPriority(int.MaxValue)]
    public class WorldMapSetup : SceneSetup
    {
        private static bool modifiedMaterial;
        private static Texture defaultTexture;
        public static bool ShowStationNamesOnMap;
        private static Material mapMaterial;

        private const float MapHalfSize = 0.175f;
        // A bit larger than the visible marker because the game positions markers on a slightly smaller area than the names
        private const float MarkerRadius = 0.004f;
        private const float NameOffset = 0.006f;
        private static readonly Vector2[] nameSides =
        {
            Vector2.right, Vector2.left, Vector2.up, Vector2.down,
            new Vector2(1, 1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(-1, -1)
        };

        public override void Run()
        {
            Transform originShiftParent = WorldMover.OriginShiftParent;
            foreach (Transform transform in originShiftParent.FindChildrenByName("MapPaperOffice"))
                UpdateMap(transform);
            foreach (Transform transform in originShiftParent.FindChildrenByName("MapLocationOverview"))
                UpdateMapOverview(transform);
        }

        public static void Cleanup()
        {
            modifiedMaterial = false;
            if (defaultTexture != null)
            {
                // restore base map texture on exiting a custom map
                mapMaterial.mainTexture = defaultTexture;
            }
        }

        private static void UpdateMapOverview(Transform transform)
        {
            GameObject listItemPrefab = transform.gameObject.FindChildByName("MapLocationOverviewListItem");
            if (listItemPrefab == null)
            {
                Mapify.LogError($"Failed to find 'MapLocationOverviewListItem' under '{transform.name}'!");
                return;
            }

            Transform container = listItemPrefab.transform.parent;

            foreach (Transform child in container.GetChildren())
            {
                if (child == listItemPrefab.transform || !child.name.StartsWith(listItemPrefab.name))
                    continue;
                Object.Destroy(child.gameObject);
            }

            foreach (Station station in Object.FindObjectsOfType<Station>())
            {
                GameObject name = Object.Instantiate(listItemPrefab, container);
                name.FindChildByName("Color").GetComponent<Image>().color = station.color;
                name.FindChildByName("IndustryCode").GetComponent<TMP_Text>().text = station.stationID;
                name.FindChildByName("OriginalName").GetComponent<TMP_Text>().text = station.stationName;
                GameObject localizedNameObject = name.FindChildByName("LocalizedName");
                localizedNameObject.GetComponent<TMP_Text>().text = station.GetLocalizedStationName();

                foreach (Localize i2Localize in localizedNameObject.GetComponents<Localize>())
                    Object.DestroyImmediate(i2Localize);
                Object.DestroyImmediate(localizedNameObject.GetComponent<DV.Localization.Localize>());
            }

            Object.Destroy(listItemPrefab.gameObject);
        }

        public static void UpdateMap(Transform mapTransform)
        {
            if (!modifiedMaterial)
            {
                Transform mapObject = mapTransform.FindChildByName("Map_LOD0");
                if (mapObject == null)
                {
                    Mapify.LogError($"Failed to find 'Map_LOD0' under '{mapTransform.name}'!");
                    return;
                }

                mapMaterial = mapObject.GetComponent<Renderer>().sharedMaterial;
                if (defaultTexture == null)
                    defaultTexture = mapMaterial.mainTexture;

                mapMaterial.mainTexture = DrawTracksOnMap();
                modifiedMaterial = true;
            }

            ShowNamesOnMap(mapTransform);
        }

        private static void ShowNamesOnMap(Transform mapTransform)
        {
            const string namesString = "Names";
            Transform namesTransform = mapTransform.FindChildByName(namesString);
            if (namesTransform == null)
            {
                Mapify.LogError($"Failed to find '{namesString}' under '{mapTransform.name}'!");
                return;
            }

            Transform[] children = namesTransform.GetChildren();
            if (children.Length == 0)
            {
                Mapify.LogError($"Map '{namesString}' under '{mapTransform.name}' has no children!");
                return;
            }

            GameObject namePrefab = children[0].gameObject;

            if (children.Length > 1)
            {
                for (int i = 1; i < children.Length; i++)
                {
                    if (children[i].name == "Legend") continue;
                    Object.Destroy(children[i].gameObject);
                }
            }

            // Sorted so that names are placed the same way every time
            Station[] stations = Object.FindObjectsOfType<Station>().OrderBy(station => station.stationID).ToArray();
            TMP_Text[] names = new TMP_Text[stations.Length];
            Vector2[] markers = new Vector2[stations.Length];

            for (int i = 0; i < stations.Length; i++)
            {
                names[i] = Object.Instantiate(namePrefab, namesTransform).GetComponent<TMP_Text>();
                names[i].text = ShowStationNamesOnMap ? stations[i].GetLocalizedStationName() : stations[i].stationID;
                markers[i] = (stations[i].teleportLocation.position - WorldMover.currentMove).ToXZ().Scale(0, Maps.LoadedMap.worldSize, -MapHalfSize, MapHalfSize);
            }

            PlaceNames(names, markers);

            Object.Destroy(namePrefab);
        }

        /// <summary>
        /// Puts each name on the side of its marker where it covers the least of the other names and markers.
        /// </summary>
        private static void PlaceNames(TMP_Text[] names, Vector2[] markers)
        {
            const int maxPasses = 5;
            Vector2[] sizes = names.Select(GetTextSize).ToArray();
            Vector2[] sides = new Vector2[names.Length];
            Rect[] nameRects = new Rect[names.Length];
            Rect[] markerRects = markers.Select(marker => CenteredRect(marker, Vector2.one * (2 * MarkerRadius))).ToArray();

            // Names placed later can make a different side better for earlier ones
            bool changed = true;
            for (int pass = 0; pass < maxPasses && changed; pass++)
            {
                changed = false;
                for (int i = 0; i < names.Length; i++)
                {
                    // Ignore the old position of the name that is being placed
                    nameRects[i] = Rect.zero;
                    Vector2 bestSide = nameSides
                        .OrderBy(side => GetPlacementCost(GetNameRect(markers[i], sizes[i], side), nameRects, markerRects))
                        .First();
                    nameRects[i] = GetNameRect(markers[i], sizes[i], bestSide);
                    changed |= sides[i] != bestSide;
                    sides[i] = bestSide;
                }
            }

            for (int i = 0; i < names.Length; i++)
            {
                float side = sides[i].x;
                names[i].horizontalAlignment = side > 0 ? HorizontalAlignmentOptions.Left : side < 0 ? HorizontalAlignmentOptions.Right : HorizontalAlignmentOptions.Center;
                names[i].rectTransform.pivot = new Vector2(0.5f - side / 2, 0.5f);
                names[i].rectTransform.localPosition = nameRects[i].center - new Vector2(side * sizes[i].x / 2, 0);
            }
        }

        private static Vector2 GetTextSize(TMP_Text name)
        {
            name.ForceMeshUpdate();
            TMP_CharacterInfo[] characters = name.textInfo.characterInfo.Take(name.textInfo.characterCount).Where(character => character.isVisible).ToArray();
            if (characters.Length == 0)
                return new Vector2(name.rectTransform.rect.width, 0);

            return new Vector2(
                characters.Max(character => character.topRight.x) - characters.Min(character => character.bottomLeft.x),
                characters.Max(character => character.topRight.y) - characters.Min(character => character.bottomLeft.y)
            );
        }

        private static Rect GetNameRect(Vector2 marker, Vector2 size, Vector2 side)
        {
            return CenteredRect(marker + side * NameOffset + Vector2.Scale(side, size / 2), size);
        }

        private static Rect CenteredRect(Vector2 center, Vector2 size)
        {
            return new Rect(center - size / 2, size);
        }

        private static float GetPlacementCost(Rect name, Rect[] nameRects, Rect[] markerRects)
        {
            bool onMap = name.xMin >= -MapHalfSize && name.xMax <= MapHalfSize && name.yMin >= -MapHalfSize && name.yMax <= MapHalfSize;
            // Larger than any possible overlap on the map
            float offMapCost = onMap ? 0 : 1;
            return offMapCost + nameRects.Concat(markerRects).Sum(other => GetOverlapArea(name, other));
        }

        private static float GetOverlapArea(Rect a, Rect b)
        {
            float width = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
            float height = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            return Mathf.Max(0, width) * Mathf.Max(0, height);
        }

        private static Texture2D DrawTracksOnMap()
        {
            int[] textureSize = Maps.LoadedMap.mapTextureSize;
            Texture2D texture = new Texture2D(textureSize[0], textureSize[1]);
            texture.LoadImage(Maps.LoadedMap.mapTextureSerialized);

            TextureDrawer drawer = new TextureDrawer(texture);

            float worldSize = Maps.LoadedMap.worldSize;

            IEnumerable<Vector2[]> points = RailTrackRegistry.Instance.AllTracks.Select(rt => rt.GetCurvePositions(rt.curve.resolution).ToArray());
            (Vector2, Vector2)[] pairs = points.SelectMany(trackPoints =>
                Enumerable.Range(1, trackPoints.Length - 1)
                    .Select(i => (
                        trackPoints[i - 1].Scale(0, worldSize, 0, textureSize[0]),
                        trackPoints[i].Scale(0, worldSize, 0, textureSize[1]))
                    )
            ).ToArray();

            // The borders must be drawn first, otherwise you'll see it dividing each segment of the rail
            if (Maps.LoadedMap.trackBackgroundWidth > 0)
                foreach ((Vector2 startPoint, Vector2 endPoint) in pairs)
                    drawer.DrawLineOnTexture(
                        startPoint + Maps.LoadedMap.trackBackgroundOffset,
                        endPoint + Maps.LoadedMap.trackBackgroundOffset,
                        Maps.LoadedMap.trackWidth + Maps.LoadedMap.trackBackgroundWidth,
                        Maps.LoadedMap.trackBackgroundColor
                    );

            foreach ((Vector2 startPoint, Vector2 endPoint) in pairs)
                drawer.DrawLineOnTexture(startPoint, endPoint, Maps.LoadedMap.trackWidth, Maps.LoadedMap.trackColor);

            drawer.Apply();

            return drawer.texture;
        }
    }
}
