using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DV;
using Mapify.Editor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Mapify
{
    /// <summary>
    ///     Keeps the base game objects and materials that the map has stand-ins for.
    ///     <see cref="AssetCopier" /> only handles the fixed list in <see cref="VanillaAsset" />.
    /// </summary>
    public static class StandInAssets
    {
        // The "(1)" and "(Clone)" that Unity adds to the names of copies
        private static readonly Regex COPY_SUFFIX = new Regex(@"(\s*\((\d+|Clone)\))+$");

        // Other scripts belong to systems that expect the default map.
        private static readonly HashSet<string> KEPT_SCRIPTS = new HashSet<string> {
            "StreetSpriteLight",
            "WhiteSpriteLight",
            "WindowSpriteLight",
            "YellowSpriteLight",
            "BlinkingRedLight",
            "UniqueSpriteLight",
            "DeferredDecal",
            "WetDecal",
            "AnalogClock",
            // The switch for the lights of the museum
            "GenericSwitch",
            "ToggleSwitch",
            "StaticInteractionArea",
            "IndicatorEmission",
            "GeneratedLightsController",
            "EmissionToggler",
            "SpriteLightRenderer",
            "CookeryLightVolumeRenderer"
        };

        // Values are null until the asset is found.
        private static readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>();
        private static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        private static readonly HashSet<string> objectNames = new HashSet<string>();
        private static Transform templateParent;

        public static void Setup(MapInfo mapInfo)
        {
            Cleanup();

            // Both are null in maps that were exported with an older version of Mapify.
            foreach (string id in mapInfo.borrowedObjects ?? Array.Empty<string>())
            {
                templates[id] = null;
                objectNames.Add(VanillaStandIn.NameFromId(id));
            }

            foreach (string name in mapInfo.borrowedMaterials ?? Array.Empty<string>())
                materials[name] = null;
        }

        public static void Cleanup()
        {
            if (templateParent != null)
                Object.Destroy(templateParent.gameObject);
            templateParent = null;
            templates.Clear();
            materials.Clear();
            objectNames.Clear();
        }

        /// <summary>
        ///     Copies the wanted assets out of a vanilla scene. Must run before the scene is taken apart.
        /// </summary>
        public static void Capture(Scene scene)
        {
            // An exception here would keep the scene from being counted, and the loading screen would never end.
            try
            {
                GameObject[] rootObjects = scene.GetRootGameObjects();
                if (templates.Values.Any(t => t == null))
                    CaptureObjects(rootObjects);
                if (materials.Values.Any(m => m == null))
                    CaptureMaterials(rootObjects);
            }
            catch (Exception e)
            {
                Mapify.LogException($"Failed to copy the assets for stand-ins from {scene.name}", e);
            }
        }

        private static void CaptureObjects(GameObject[] rootObjects)
        {
            foreach (Transform transform in rootObjects.SelectMany(r => r.GetComponentsInChildren<Transform>(true)))
            {
                string objectName = COPY_SUFFIX.Replace(transform.name, "").Trim();
                if (!objectNames.Contains(objectName)) continue;

                GameObject source = transform.gameObject;
                string id = VanillaStandIn.MakeId(objectName, GetSignature(source));
                if (!templates.TryGetValue(id, out GameObject template) || template != null) continue;

                // The mesh of a static batch contains the surrounding objects too.
                if (source.GetComponentsInChildren<Renderer>(true).Any(r => r.isPartOfStaticBatch)) continue;

                templates[id] = CreateTemplate(source, objectName);
            }
        }

        private static void CaptureMaterials(GameObject[] rootObjects)
        {
            foreach (Material material in rootObjects
                         .SelectMany(r => r.GetComponentsInChildren<Renderer>(true))
                         .SelectMany(r => r.sharedMaterials))
            {
                if (material == null) continue;
                if (materials.TryGetValue(material.name, out Material known) && known == null)
                    materials[material.name] = material;
            }
        }

        /// <summary>
        ///     Tells objects with the same name apart by their first mesh, its materials and the number of meshes.
        ///     VanillaScanner.GetSignature in the editor has to give the same text.
        /// </summary>
        public static string GetSignature(GameObject gameObject)
        {
            string first = "";
            int count = 0;
            foreach (MeshFilter filter in GetMeshFilters(gameObject.transform))
            {
                MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
                if (filter.sharedMesh == null || renderer == null) continue;
                if (count == 0)
                    first = $"{filter.sharedMesh.name}/{string.Join("+", renderer.sharedMaterials.Select(m => m == null ? "" : m.name))}";
                count++;
            }

            return $"{first}/{count}";
        }

        // The text on signs has a RectTransform. Its mesh isn't in the files of the game, because it is made when the scene loads.
        private static IEnumerable<MeshFilter> GetMeshFilters(Transform transform)
        {
            return transform.GetComponents<MeshFilter>()
                .Concat(transform.Cast<Transform>().Where(child => !(child is RectTransform)).SelectMany(GetMeshFilters));
        }

        private static GameObject CreateTemplate(GameObject source, string objectName)
        {
            if (templateParent == null)
            {
                // Scripts below an inactive parent don't wake up.
                templateParent = new GameObject("[Mapify stand-in templates]").transform;
                templateParent.gameObject.SetActive(false);
            }

            GameObject template = Object.Instantiate(source, templateParent);
            template.name = objectName;

            // The script that hides this until someone points at it gets removed below.
            foreach (TeleportHoverGlow glow in template.GetComponentsInChildren<TeleportHoverGlow>(true))
                if (glow.highlight != null)
                    Object.DestroyImmediate(glow.highlight);

            // Unity refuses to remove a script that a later one requires, so start with the last.
            foreach (MonoBehaviour script in template.GetComponentsInChildren<MonoBehaviour>(true).Reverse())
                if (script != null && !ShouldKeep(script.GetType()))
                    Object.DestroyImmediate(script);

            foreach (Renderer renderer in template.GetComponentsInChildren<Renderer>(true))
                renderer.lightmapIndex = -1;

            template.SetActive(true);
            return template;
        }

        private static bool ShouldKeep(Type type)
        {
            string typeNamespace = type.Namespace ?? "";
            return KEPT_SCRIPTS.Contains(type.Name) || typeNamespace.StartsWith("TMPro") || typeNamespace.StartsWith("UnityEngine");
        }

        public static void ReplaceMaterials(Scene scene)
        {
            if (materials.Count == 0) return;

            foreach (Renderer renderer in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Renderer>(true)))
            {
                Material[] sharedMaterials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < sharedMaterials.Length; i++)
                {
                    Material material = sharedMaterials[i];
                    if (material == null || !material.name.StartsWith(VanillaStandIn.MATERIAL_PREFIX)) continue;
                    string vanillaName = material.name.Substring(VanillaStandIn.MATERIAL_PREFIX.Length);
                    if (!materials.TryGetValue(vanillaName, out Material vanillaMaterial) || vanillaMaterial == null) continue;
                    sharedMaterials[i] = vanillaMaterial;
                    changed = true;
                }

                if (changed)
                    renderer.sharedMaterials = sharedMaterials;
            }
        }

        /// <returns>The new object, or null if the game doesn't have it</returns>
        public static GameObject Place(VanillaStandIn standIn)
        {
            if (!templates.TryGetValue(standIn.AssetId, out GameObject template) || template == null)
                return null;

            GameObject placed = Object.Instantiate(template, standIn.transform, false);
            placed.transform.localPosition = Vector3.zero;
            placed.transform.localRotation = Quaternion.identity;
            placed.transform.localScale = standIn.objectScale;
            return placed;
        }

        public static void LogMissing()
        {
            if (templates.Count + materials.Count == 0) return;

            string[] missing = templates.Where(t => t.Value == null).Select(t => t.Key.Replace('\t', ' '))
                .Concat(materials.Where(m => m.Value == null).Select(m => $"material {m.Key}"))
                .ToArray();
            Mapify.LogInfo($"Found {templates.Count + materials.Count - missing.Length} of {templates.Count + materials.Count} base game assets for stand-ins");
            if (missing.Length > 0)
                Mapify.LogError($"The game doesn't have these assets, so their stand-ins stay as they are: {string.Join(", ", missing)}");
        }
    }
}
