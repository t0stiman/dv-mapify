#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Mapify.Editor
{
    /// <summary>
    ///     Preview meshes of base game objects, read from the installed game.
    ///     They only exist in memory, so no game model ends up in the project or in an exported map.
    /// </summary>
    public static class VanillaPreviews
    {
        // The value is null if the mesh couldn't be read.
        private static readonly Dictionary<VanillaCatalogue.Entry, Mesh> meshes = new Dictionary<VanillaCatalogue.Entry, Mesh>();

        [InitializeOnLoadMethod]
        private static void Initialize()
        {
            // Hidden meshes outlive a script reload, the dictionary doesn't.
            AssemblyReloadEvents.beforeAssemblyReload += Clear;
        }

        public static void Clear()
        {
            foreach (Mesh mesh in meshes.Values)
                Object.DestroyImmediate(mesh);
            meshes.Clear();
        }

        public static Mesh Get(VanillaCatalogue.Entry entry)
        {
            if (VanillaCatalogue.Problem != null) return null;
            if (meshes.TryGetValue(entry, out Mesh mesh)) return mesh;

            try
            {
                mesh = Create(entry);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Failed to read the preview of {entry.key}: {e.Message}");
            }

            meshes[entry] = mesh;
            return mesh;
        }

        private static Mesh Create(VanillaCatalogue.Entry entry)
        {
            string dataPath = VanillaCatalogue.DataPath;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (VanillaCatalogue.Part part in entry.parts)
            {
                (Vector3[] partVertices, List<int> partTriangles) = VanillaMeshReader.Read(dataPath, part.file, part.offset, part.size);
                int firstVertex = vertices.Count;
                foreach (Vector3 vertex in partVertices)
                    vertices.Add(part.matrix.MultiplyPoint3x4(vertex));

                // A mirrored part has to be wound the other way around to face outwards.
                bool isMirrored = part.matrix.determinant < 0;
                for (int i = 0; i < partTriangles.Count; i += 3)
                {
                    triangles.Add(firstVertex + partTriangles[i]);
                    triangles.Add(firstVertex + partTriangles[isMirrored ? i + 2 : i + 1]);
                    triangles.Add(firstVertex + partTriangles[isMirrored ? i + 1 : i + 2]);
                }
            }

            var mesh = new Mesh {
                name = entry.key,
                hideFlags = HideFlags.HideAndDontSave,
                indexFormat = IndexFormat.UInt32
            };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
#endif
