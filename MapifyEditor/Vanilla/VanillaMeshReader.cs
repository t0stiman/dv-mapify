#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Mapify.Editor
{
    /// <summary>
    ///     Reads the vertices and triangles of a mesh from the data files of the game.
    ///     The order of the fields is the one Unity 2019.4 writes.
    /// </summary>
    public static class VanillaMeshReader
    {
        private const int SUB_MESH_SIZE = 48;
        private const int SUB_MESH_BOUNDS_SIZE = 24;
        private const int CHANNEL_SIZE = 4;

        // Bytes per value, by Unity's VertexAttributeFormat
        private static readonly int[] VERTEX_FORMAT_SIZES = { 4, 2, 1, 1, 2, 2, 1, 1, 2, 2, 4, 4 };

        public static (Vector3[] vertices, List<int> triangles) Read(string dataPath, string file, long offset, int size)
        {
            return ReadMesh(dataPath, new VanillaDataReader(ReadBytes(Path.Combine(dataPath, file), offset, size)));
        }

        /// <summary>
        ///     Reads only the size of a mesh, which is a lot faster than reading all of it.
        /// </summary>
        public static Bounds ReadBounds(VanillaDataReader reader)
        {
            reader.ReadString(); // name
            int subMeshCount = reader.ReadInt();
            var bounds = new Bounds();
            for (int i = 0; i < subMeshCount; i++)
            {
                reader.position += SUB_MESH_SIZE - SUB_MESH_BOUNDS_SIZE;
                var subMeshBounds = new Bounds { center = reader.ReadVector(), extents = reader.ReadVector() };
                if (i == 0)
                    bounds = subMeshBounds;
                else
                    bounds.Encapsulate(subMeshBounds);
            }

            return bounds;
        }

        private static byte[] ReadBytes(string path, long offset, int size)
        {
            using (FileStream file = File.OpenRead(path))
                return VanillaDataFile.ReadBytes(file, offset, size);
        }

        private static (Vector3[], List<int>) ReadMesh(string dataPath, VanillaDataReader reader)
        {
            reader.ReadString(); // name
            int subMeshCount = reader.ReadInt();
            int subMeshStart = reader.position;
            reader.position += subMeshCount * SUB_MESH_SIZE;
            SkipBlendShapesAndBones(reader);
            reader.position += 4; // compression and flags
            int indexSize = reader.ReadInt() == 0 ? 2 : 4;
            int indexStart = reader.SkipArray(1);
            reader.Align();

            int vertexCount = reader.ReadInt();
            int channelCount = reader.ReadInt();
            int channelStart = reader.position;
            reader.position += channelCount * CHANNEL_SIZE;
            int vertexStart = reader.SkipArray(1);
            reader.Align();

            // Compressed meshes keep their data in these arrays instead.
            float[] packedVertices = reader.ReadPackedFloats();
            for (int i = 0; i < 3; i++) reader.ReadPackedFloats(); // UVs, normals and tangents
            for (int i = 0; i < 3; i++) reader.ReadPackedInts(); // weights, normal signs and tangent signs
            reader.ReadPackedFloats(); // colors
            reader.ReadPackedInts(); // bone indices
            int[] packedTriangles = reader.ReadPackedInts();

            Vector3[] vertices = packedVertices.Length > 0
                ? ToVectors(packedVertices)
                : ReadVertices(dataPath, reader, vertexCount, channelStart, channelCount, vertexStart);

            var triangles = new List<int>();
            for (int subMesh = 0; subMesh < subMeshCount; subMesh++)
            {
                int start = subMeshStart + subMesh * SUB_MESH_SIZE;
                int firstByte = BitConverter.ToInt32(reader.data, start);
                int indexCount = BitConverter.ToInt32(reader.data, start + 4);
                var topology = (MeshTopology)BitConverter.ToInt32(reader.data, start + 8);
                int baseVertex = BitConverter.ToInt32(reader.data, start + 12);
                if (topology != MeshTopology.Triangles) continue;

                for (int i = 0; i < indexCount; i++)
                {
                    int index;
                    if (packedTriangles.Length > 0)
                        index = packedTriangles[firstByte / 2 + i];
                    else if (indexSize == 2)
                        index = BitConverter.ToUInt16(reader.data, indexStart + firstByte + 2 * i);
                    else
                        index = BitConverter.ToInt32(reader.data, indexStart + firstByte + 4 * i);
                    triangles.Add(baseVertex + index);
                }
            }

            return (vertices, triangles);
        }

        private static void SkipBlendShapesAndBones(VanillaDataReader reader)
        {
            // Blend shape vertices, shapes, channels and weights, then bind poses and bone names
            foreach (int elementSize in new[] { 40, 16, 12, 4, 64, 4 })
                reader.SkipArray(elementSize);
            reader.position += 4; // root bone name
            reader.SkipArray(24); // bone bounds
            reader.SkipArray(4); // bone counts
        }

        private static Vector3[] ReadVertices(string dataPath, VanillaDataReader reader, int vertexCount, int channelStart, int channelCount, int vertexStart)
        {
            reader.position += 4 + 24 + 4; // UV info, bounds and usage flags
            reader.SkipArray(1); // convex collision mesh
            reader.Align();
            reader.SkipArray(1); // collision mesh
            reader.Align();
            reader.position += 8; // mesh metrics
            long streamOffset = (uint)reader.ReadInt();
            int streamSize = reader.ReadInt();
            string streamFile = reader.ReadString();

            byte[] data = reader.data;
            if (streamFile != "")
            {
                data = ReadBytes(Path.Combine(dataPath, Path.GetFileName(streamFile)), streamOffset, streamSize);
                vertexStart = 0;
            }

            // The first channel holds the positions. Each channel has a stream, an offset, a format and a dimension.
            if (reader.data[channelStart + 2] != 0) throw new NotSupportedException("the positions aren't stored as floats");
            int positionStart = vertexStart + reader.data[channelStart + 1];
            int stride = GetStride(reader.data, channelStart, channelCount);

            var vertices = new Vector3[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                int start = positionStart + i * stride;
                vertices[i] = new Vector3(BitConverter.ToSingle(data, start), BitConverter.ToSingle(data, start + 4), BitConverter.ToSingle(data, start + 8));
            }

            return vertices;
        }

        private static int GetStride(byte[] data, int channelStart, int channelCount)
        {
            int stride = 0;
            for (int i = 0; i < channelCount; i++)
            {
                int channel = channelStart + i * CHANNEL_SIZE;
                if (data[channel] != 0) continue;
                stride += VERTEX_FORMAT_SIZES[data[channel + 2]] * (data[channel + 3] & 15);
            }

            return (stride + 3) & ~3;
        }

        private static Vector3[] ToVectors(float[] values)
        {
            var vectors = new Vector3[values.Length / 3];
            for (int i = 0; i < vectors.Length; i++)
                vectors[i] = new Vector3(values[3 * i], values[3 * i + 1], values[3 * i + 2]);
            return vectors;
        }
    }
}
#endif
