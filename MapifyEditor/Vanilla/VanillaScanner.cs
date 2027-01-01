#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Reference = Mapify.Editor.VanillaDataFile.Reference;

namespace Mapify.Editor
{
    /// <summary>
    ///     Finds the scenery objects in the installed game. It only reads the data files and copies nothing out of them.
    /// </summary>
    public class VanillaScanner
    {
        private const string SCENE_LIST_FILE = "globalgamemanagers";
        private const string SCENERY_FOLDER = "/Far_/";
        private const string ASSET_FILE_EXTENSION = ".assets";
        private const string BUILT_IN_MESH_FILE = "unity default resources";

        // Unity's class IDs
        private const int GAME_OBJECT = 1;
        private const int TRANSFORM = 4;
        private const int MATERIAL = 21;
        private const int MESH_RENDERER = 23;
        private const int MESH_FILTER = 33;
        private const int BUILD_SETTINGS = 141;
        private const int LOD_GROUP = 205;
        private static readonly int[] COLLIDERS = { 64, 65, 135, 136 };

        private const int POINTER_SIZE = 12;
        private const int SHADOWS_ONLY = 3;

        // Parts of other objects, and objects that do nothing without the systems of the base game map
        private static readonly Regex SKIPPED_NAMES = new Regex(
            @"^\[|^Far_|^(Collider|Sphere|Cube|Plane|Quad|Reflection)\b|_LOD\d|_ShadowCaster|SubMesh|Clone\)|MarkerTrain|MarkerShop|ItemDumpster|buffer_stop|SignFrame|SignText|REMOVE",
            RegexOptions.IgnoreCase);
        private static readonly Regex COPY_NUMBER = new Regex(@"( ?\(\d+\))+$");

        // The first match counts.
        private static readonly (string category, Regex names)[] CATEGORIES = new[] {
            ("Railway stations", "platform|railwaystation|stationclock|bench|victorian"),
            ("Railway", "railway|rail_|roundhouse|turntable|crossing|trainengine|wheel|axle"),
            ("Roads and ground", "^road|^flat_|sidewalk|parkinglot|helipad|asphalt|guardrail|barrier"),
            ("Harbour", "dock|bollard|ship|boat|portal_crane|gantry|cranerail|harbor|lighthouse"),
            ("Containers", "container"),
            ("Military", "milit|guard|ud|helicopter|tank_"),
            ("Houses", "^house|rus_build|mountainhouse|church|shop|office|community|gasstation|building_|forest"),
            ("Fences and walls", "fence|wall|gate"),
            ("Lamps and poles", "light|lamp|pole|tower|trafo"),
            ("Vehicles", "^car|^bus|truck|trailer|excavator|forklift|tractor|van|loader"),
            ("Industry", "warehouse|silo|crane|tank|pump|cooling|util|factory|oil|conveyor|chimney|pipe|distill|plant|industr|smoke")
        }.Select(c => (c.Item1, new Regex(c.Item2, RegexOptions.IgnoreCase))).ToArray();
        private static readonly Regex INDUSTRY_PARENTS = new Regex("industr|silo|oil|plant|factory|mill", RegexOptions.IgnoreCase);
        private static readonly Regex HOUSE_PARENTS = new Regex("building", RegexOptions.IgnoreCase);

        private class Node
        {
            public string name;
            public bool isActive;
            public long[] components;
            public long parent;
            public long[] children;
            public Quaternion rotation;
            public Vector3 position;
            public Vector3 scale;
        }

        private class FoundPart
        {
            public Reference mesh;
            public Matrix4x4 matrix;
            public Reference[] materials;
        }

        private class FoundObject
        {
            public string name;
            public string parentNames;
            public Vector3 scale;
            public Reference firstMesh;
            public Reference[] firstMaterials;
            public int meshCount;
            public bool isSolid;
            public bool isInStaticBatch;
            public string signature;
            public readonly List<FoundPart> parts = new List<FoundPart>();
        }

        private readonly string dataPath;
        private readonly CancellationToken cancellation;
        private readonly Dictionary<string, VanillaDataFile> assetFiles = new Dictionary<string, VanillaDataFile>();
        private readonly Dictionary<Reference, string> materialNames = new Dictionary<Reference, string>();
        private int scannedScenes;
        private volatile float progress;

        /// <summary>
        ///     From 0 to 1. Can be read from another thread than the one that scans.
        /// </summary>
        public float Progress => progress;

        public VanillaScanner(string dataPath, CancellationToken cancellation)
        {
            this.dataPath = dataPath;
            this.cancellation = cancellation;
        }

        public VanillaCatalogue.Data Scan()
        {
            string[] scenes = GetSceneryFiles();
            if (scenes.Length == 0) throw new InvalidDataException("the game has no scenery scenes");

            // Keeps the order of the scenes, so every scan gives the same list.
            var found = new List<FoundObject>[scenes.Length];
            var options = new ParallelOptions { CancellationToken = cancellation, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) };
            Parallel.For(0, scenes.Length, options, i => {
                using (var file = new VanillaDataFile(Path.Combine(dataPath, scenes[i]), true))
                    found[i] = new SceneScan(file).FindObjects();
                progress = 0.9f * Interlocked.Increment(ref scannedScenes) / scenes.Length;
            });

            try
            {
                return CreateCatalogue(found.SelectMany(objects => objects));
            }
            finally
            {
                foreach (VanillaDataFile file in assetFiles.Values)
                    file.Dispose();
            }
        }

        private string[] GetSceneryFiles()
        {
            using (var file = new VanillaDataFile(Path.Combine(dataPath, SCENE_LIST_FILE), false))
            {
                VanillaDataReader reader = file.Open(file.objects.First(o => o.Value.type == BUILD_SETTINGS).Key);
                var scenes = new string[reader.ReadInt()];
                for (int i = 0; i < scenes.Length; i++)
                    scenes[i] = reader.ReadString();
                return Enumerable.Range(0, scenes.Length).Where(i => scenes[i].Contains(SCENERY_FOLDER)).Select(i => $"level{i}").ToArray();
            }
        }

        private VanillaCatalogue.Data CreateCatalogue(IEnumerable<FoundObject> found)
        {
            var catalogue = new VanillaCatalogue.Data();
            var materials = new SortedSet<string>(StringComparer.Ordinal);

            // Combined meshes can't be placed on their own. Assets that are saved in a scene can't be read by name here.
            List<FoundObject> usable = found
                .Where(o => !o.isInStaticBatch
                            && o.parts.Select(p => p.mesh).Append(o.firstMesh).All(IsInAssetFile)
                            && o.firstMaterials.All(m => m.id == 0 || IsInAssetFile(m)))
                .ToList();
            foreach (FoundObject foundObject in usable)
            {
                cancellation.ThrowIfCancellationRequested();
                foundObject.signature = GetSignature(foundObject);
            }

            foreach (IGrouping<string, FoundObject> sameName in usable.GroupBy(o => o.name).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                int variant = 0;
                foreach (IGrouping<string, FoundObject> copies in sameName
                             .GroupBy(o => o.signature)
                             .OrderByDescending(g => g.Count())
                             .ThenBy(g => g.Key, StringComparer.Ordinal))
                {
                    cancellation.ThrowIfCancellationRequested();
                    variant++;
                    FoundObject example = copies.GroupBy(o => o.scale).OrderByDescending(g => g.Count()).First().First();
                    catalogue.entries.Add(CreateEntry(example, variant == 1 ? example.name : $"{example.name}#{variant}"));
                    materials.UnionWith(example.parts.SelectMany(p => p.materials).Select(GetMaterialName).Where(m => m != ""));
                }
            }

            catalogue.materials.AddRange(materials);
            catalogue.files.AddRange(catalogue.entries
                .SelectMany(e => e.parts)
                .Select(p => p.file)
                .Append(SCENE_LIST_FILE)
                .Distinct()
                .Select(f => new VanillaCatalogue.FileState(dataPath, f)));
            progress = 1;
            return catalogue;
        }

        private VanillaCatalogue.Entry CreateEntry(FoundObject example, string key)
        {
            var entry = new VanillaCatalogue.Entry {
                category = GetCategory(example),
                key = key,
                objectName = example.name,
                signature = example.signature,
                scale = example.scale,
                isSolid = example.isSolid
            };

            Vector3 min = Vector3.positiveInfinity;
            Vector3 max = Vector3.negativeInfinity;
            foreach (FoundPart part in example.parts)
            {
                VanillaDataFile file = GetAssetFile(part.mesh.file);
                Bounds bounds = VanillaMeshReader.ReadBounds(file.Open(part.mesh.id));
                for (int corner = 0; corner < 8; corner++)
                {
                    var side = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1);
                    Vector3 point = part.matrix.MultiplyPoint3x4(bounds.center + Vector3.Scale(bounds.extents, side));
                    min = Vector3.Min(min, point);
                    max = Vector3.Max(max, point);
                }

                VanillaDataFile.ObjectInfo mesh = file.objects[part.mesh.id];
                entry.parts.Add(new VanillaCatalogue.Part { file = part.mesh.file, offset = mesh.offset, size = mesh.size, matrix = part.matrix });
            }

            entry.bounds.SetMinMax(min, max);
            return entry;
        }

        // Has to give the same text as StandInAssets.GetSignature in the mod.
        private string GetSignature(FoundObject foundObject)
        {
            string mesh = GetAssetFile(foundObject.firstMesh.file).Open(foundObject.firstMesh.id).ReadString();
            return $"{mesh}/{string.Join("+", foundObject.firstMaterials.Select(GetMaterialName))}/{foundObject.meshCount}";
        }

        private string GetMaterialName(Reference material)
        {
            if (material.id == 0) return "";
            if (materialNames.TryGetValue(material, out string name)) return name;

            name = "";
            if (IsInAssetFile(material))
            {
                VanillaDataFile file = GetAssetFile(material.file);
                if (file.objects.TryGetValue(material.id, out VanillaDataFile.ObjectInfo info) && info.type == MATERIAL)
                    name = file.Open(material.id).ReadString();
            }

            materialNames.Add(material, name);
            return name;
        }

        private static bool IsInAssetFile(Reference reference)
        {
            return reference.file.EndsWith(ASSET_FILE_EXTENSION);
        }

        private VanillaDataFile GetAssetFile(string name)
        {
            if (!assetFiles.TryGetValue(name, out VanillaDataFile file))
                assetFiles.Add(name, file = new VanillaDataFile(Path.Combine(dataPath, name), false));
            return file;
        }

        private static string GetCategory(FoundObject foundObject)
        {
            foreach ((string category, Regex names) in CATEGORIES)
                if (names.IsMatch(foundObject.name))
                    return category;
            if (INDUSTRY_PARENTS.IsMatch(foundObject.parentNames)) return "Industry";
            return HOUSE_PARENTS.IsMatch(foundObject.parentNames) ? "Houses" : "Props";
        }

        /// <summary>
        ///     Finds the objects in one scene of the game.
        /// </summary>
        private class SceneScan
        {
            private readonly VanillaDataFile file;
            private readonly Dictionary<long, Node> nodes = new Dictionary<long, Node>();

            public SceneScan(VanillaDataFile file)
            {
                this.file = file;
                foreach (KeyValuePair<long, VanillaDataFile.ObjectInfo> info in file.objects)
                    if (info.Value.type == TRANSFORM)
                        nodes.Add(info.Key, ReadNode(info.Key));
            }

            public List<FoundObject> FindObjects()
            {
                var foundObjects = new List<FoundObject>();
                foreach (Node node in nodes.Values)
                {
                    if (!IsModel(node) || GetParents(node).Any(IsModel)) continue;
                    string name = COPY_NUMBER.Replace(node.name, "").Trim();
                    if (SKIPPED_NAMES.IsMatch(name)) continue;

                    FoundObject foundObject = ReadObject(node, name);
                    if (foundObject.parts.Count > 0)
                        foundObjects.Add(foundObject);
                }

                return foundObjects;
            }

            private Node ReadNode(long id)
            {
                var node = new Node();
                VanillaDataReader reader = file.Open(id);
                reader.position += 4;
                long gameObject = reader.ReadLong();
                node.rotation = new Quaternion(reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat());
                node.position = reader.ReadVector();
                node.scale = reader.ReadVector();
                node.children = ReadLocalPointers(reader);
                reader.position += 4;
                node.parent = reader.ReadLong();

                reader = file.Open(gameObject);
                node.components = ReadLocalPointers(reader);
                reader.position += 4; // layer
                node.name = reader.ReadString();
                reader.position += 2; // tag
                node.isActive = reader.ReadByte() != 0;
                return node;
            }

            private static long[] ReadLocalPointers(VanillaDataReader reader)
            {
                var ids = new long[reader.ReadInt()];
                for (int i = 0; i < ids.Length; i++)
                {
                    reader.position += 4;
                    ids[i] = reader.ReadLong();
                }

                return ids;
            }

            private int GetComponentType(long component)
            {
                return file.objects.TryGetValue(component, out VanillaDataFile.ObjectInfo info) ? info.type : 0;
            }

            private bool IsModel(Node node)
            {
                return node.components.Any(c => GetComponentType(c) == LOD_GROUP || GetComponentType(c) == MESH_FILTER);
            }

            private IEnumerable<Node> GetParents(Node node)
            {
                while (nodes.TryGetValue(node.parent, out node))
                    yield return node;
            }

            private IEnumerable<Node> GetChildren(Node node)
            {
                foreach (long child in node.children)
                    if (nodes.TryGetValue(child, out Node childNode))
                        yield return childNode;
            }

            private FoundObject ReadObject(Node root, string name)
            {
                Vector3 scale = GetParents(root).Aggregate(root.scale, (total, parent) => Vector3.Scale(total, parent.scale));
                var foundObject = new FoundObject {
                    name = name,
                    parentNames = string.Join(" ", GetParents(root).Select(p => p.name)),
                    scale = new Vector3(Round(scale.x), Round(scale.y), Round(scale.z))
                };

                var nearRenderers = new HashSet<long>();
                var farRenderers = new HashSet<long>();
                ReadLods(root, nearRenderers, farRenderers);
                farRenderers.ExceptWith(nearRenderers);
                ReadParts(root, Matrix4x4.Scale(scale), true, farRenderers, foundObject);
                return foundObject;
            }

            private static float Round(float value)
            {
                return (float)Math.Round(value, 3);
            }

            private void ReadLods(Node node, HashSet<long> nearRenderers, HashSet<long> farRenderers)
            {
                foreach (long component in node.components.Where(c => GetComponentType(c) == LOD_GROUP))
                {
                    VanillaDataReader reader = file.Open(component);
                    reader.position += POINTER_SIZE + 12 + 4 + 4 + 2; // reference point, size, fade mode and flags
                    reader.Align();
                    int lodCount = reader.ReadInt();
                    for (int lod = 0; lod < lodCount; lod++)
                    {
                        reader.position += 8; // height and fade width
                        (lod == 0 ? nearRenderers : farRenderers).UnionWith(ReadLocalPointers(reader));
                    }
                }

                foreach (Node child in GetChildren(node))
                    ReadLods(child, nearRenderers, farRenderers);
            }

            private void ReadParts(Node node, Matrix4x4 matrix, bool isActive, HashSet<long> farRenderers, FoundObject foundObject)
            {
                isActive &= node.isActive;
                var mesh = new Reference();
                long renderer = 0;
                foreach (long component in node.components)
                {
                    int type = GetComponentType(component);
                    if (type == MESH_RENDERER)
                        renderer = component;
                    else if (type == MESH_FILTER)
                    {
                        VanillaDataReader reader = file.Open(component);
                        reader.position += POINTER_SIZE;
                        mesh = file.ReadReference(reader);
                    }
                    else if (COLLIDERS.Contains(type))
                        foundObject.isSolid = true;
                }

                if (mesh.id != 0 && renderer != 0)
                {
                    VanillaDataReader reader = file.Open(renderer);
                    reader.position += POINTER_SIZE;
                    bool isEnabled = reader.ReadByte() != 0;
                    bool isShadow = reader.ReadByte() == SHADOWS_ONLY;
                    reader.position += 6 + 4 + 4 + 4 + 32; // other flags, layer mask, priority and light maps
                    var materials = new Reference[reader.ReadInt()];
                    for (int i = 0; i < materials.Length; i++)
                        materials[i] = file.ReadReference(reader);
                    reader.position += 2;
                    foundObject.isInStaticBatch |= reader.ReadUShort() != 0;

                    if (foundObject.meshCount++ == 0)
                    {
                        foundObject.firstMesh = mesh;
                        foundObject.firstMaterials = materials;
                    }

                    // Small labels use the meshes that are built into Unity. The preview leaves them out.
                    if (isActive && isEnabled && !isShadow && !farRenderers.Contains(renderer) && !mesh.file.EndsWith(BUILT_IN_MESH_FILE))
                        foundObject.parts.Add(new FoundPart { mesh = mesh, matrix = matrix, materials = materials });
                }

                foreach (Node child in GetChildren(node))
                    ReadParts(child, matrix * Matrix4x4.TRS(child.position, child.rotation, child.scale), isActive, farRenderers, foundObject);
            }
        }
    }
}
#endif
