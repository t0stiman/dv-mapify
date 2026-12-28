#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Mapify.Editor
{
    /// <summary>
    ///     A data file of the game, such as level5 or resources.assets.
    /// </summary>
    public sealed class VanillaDataFile : IDisposable
    {
        public struct ObjectInfo
        {
            public int type;
            public long offset;
            public int size;
        }

        /// <summary>
        ///     Points to an object, which can be in another file.
        /// </summary>
        public struct Reference
        {
            public string file;
            public long id;
        }

        private const int HEADER_SIZE = 20;
        // The file format of Unity 2019.4
        private const int SUPPORTED_VERSION = 21;
        private const int SCRIPT_TYPE = 114;

        public readonly Dictionary<long, ObjectInfo> objects = new Dictionary<long, ObjectInfo>();
        private readonly string name;
        private readonly List<string> otherFiles = new List<string>();
        private readonly Stream stream;

        /// <param name="inMemory">Faster when most objects of the file are needed</param>
        public VanillaDataFile(string path, bool inMemory)
        {
            name = Path.GetFileName(path);
            stream = inMemory ? (Stream)new MemoryStream(File.ReadAllBytes(path)) : File.OpenRead(path);
            try
            {
                ReadObjectList();
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            stream.Dispose();
        }

        public VanillaDataReader Open(long id)
        {
            ObjectInfo info = objects[id];
            return new VanillaDataReader(ReadBytes(stream, info.offset, info.size));
        }

        public Reference ReadReference(VanillaDataReader reader)
        {
            int file = reader.ReadInt();
            return new Reference { file = file == 0 ? name : otherFiles[file - 1], id = reader.ReadLong() };
        }

        public static byte[] ReadBytes(Stream stream, long offset, int size)
        {
            stream.Position = offset;
            var data = new byte[size];
            int read = 0;
            while (read < size)
            {
                int count = stream.Read(data, read, size - read);
                if (count == 0) throw new EndOfStreamException();
                read += count;
            }

            return data;
        }

        private void ReadObjectList()
        {
            // Only the header is big endian.
            byte[] header = ReadBytes(stream, 0, HEADER_SIZE);
            int metadataSize = ReadBigEndian(header, 0);
            int version = ReadBigEndian(header, 8);
            int dataOffset = ReadBigEndian(header, 12);
            if (version != SUPPORTED_VERSION)
                throw new NotSupportedException($"{name} has file format {version}, but Mapify can only read {SUPPORTED_VERSION}");

            var reader = new VanillaDataReader(ReadBytes(stream, 0, HEADER_SIZE + metadataSize), HEADER_SIZE);
            reader.ReadZeroTerminatedString(); // Unity version
            reader.position += 4; // platform
            if (reader.ReadByte() != 0)
                throw new NotSupportedException($"{name} contains type trees, which Mapify can't read");

            var types = new int[reader.ReadInt()];
            for (int i = 0; i < types.Length; i++)
            {
                types[i] = reader.ReadInt();
                reader.position += 3; // stripped flag and script index
                reader.position += types[i] == SCRIPT_TYPE ? 32 : 16; // hashes
            }

            int objectCount = reader.ReadInt();
            for (int i = 0; i < objectCount; i++)
            {
                reader.Align();
                long id = reader.ReadLong();
                long offset = dataOffset + (long)(uint)reader.ReadInt();
                int size = reader.ReadInt();
                objects.Add(id, new ObjectInfo { type = types[reader.ReadInt()], offset = offset, size = size });
            }

            int scriptCount = reader.ReadInt();
            for (int i = 0; i < scriptCount; i++)
            {
                reader.position += 4;
                reader.Align();
                reader.position += 8;
            }

            int otherFileCount = reader.ReadInt();
            for (int i = 0; i < otherFileCount; i++)
            {
                reader.ReadZeroTerminatedString();
                reader.position += 20; // GUID and type
                otherFiles.Add(reader.ReadZeroTerminatedString().Split('/').Last());
            }
        }

        private static int ReadBigEndian(byte[] data, int start)
        {
            return data[start] << 24 | data[start + 1] << 16 | data[start + 2] << 8 | data[start + 3];
        }
    }
}
#endif
