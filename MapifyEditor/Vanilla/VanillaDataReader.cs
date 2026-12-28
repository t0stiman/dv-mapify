#if UNITY_EDITOR
using System;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Mapify.Editor
{
    /// <summary>
    ///     Reads the fields of an object in the data files of the game, one after the other.
    /// </summary>
    public class VanillaDataReader
    {
        public readonly byte[] data;
        public int position;

        public VanillaDataReader(byte[] data, int position = 0)
        {
            this.data = data;
            this.position = position;
        }

        public byte ReadByte()
        {
            return data[position++];
        }

        public ushort ReadUShort()
        {
            position += 2;
            return BitConverter.ToUInt16(data, position - 2);
        }

        public int ReadInt()
        {
            position += 4;
            return BitConverter.ToInt32(data, position - 4);
        }

        public long ReadLong()
        {
            position += 8;
            return BitConverter.ToInt64(data, position - 8);
        }

        public float ReadFloat()
        {
            position += 4;
            return BitConverter.ToSingle(data, position - 4);
        }

        public Vector3 ReadVector()
        {
            return new Vector3(ReadFloat(), ReadFloat(), ReadFloat());
        }

        public string ReadString()
        {
            int length = ReadInt();
            string text = Encoding.UTF8.GetString(data, position, length);
            position += length;
            Align();
            return text;
        }

        public string ReadZeroTerminatedString()
        {
            int start = position;
            while (data[position] != 0) position++;
            return Encoding.UTF8.GetString(data, start, position++ - start);
        }

        /// <returns>The position of the first element</returns>
        public int SkipArray(int elementSize)
        {
            int count = ReadInt();
            int start = position;
            position += count * elementSize;
            return start;
        }

        public void Align()
        {
            position = (position + 3) & ~3;
        }

        public float[] ReadPackedFloats()
        {
            int count = ReadInt();
            float range = ReadFloat();
            float start = ReadFloat();
            uint[] values = ReadPackedValues(count, out int bitSize);
            float max = bitSize == 0 ? 1 : (1L << bitSize) - 1;
            return values.Select(v => start + range * v / max).ToArray();
        }

        public int[] ReadPackedInts()
        {
            int count = ReadInt();
            return ReadPackedValues(count, out int _).Select(v => (int)v).ToArray();
        }

        // The values are stored back to back, lowest bit first.
        private uint[] ReadPackedValues(int count, out int bitSize)
        {
            int start = SkipArray(1);
            Align();
            bitSize = data[position++];
            Align();

            var values = new uint[count];
            long bit = 0;
            for (int i = 0; i < count; i++)
                for (int b = 0; b < bitSize; b++, bit++)
                    values[i] |= (uint)((data[start + (int)(bit >> 3)] >> (int)(bit & 7)) & 1) << b;
            return values;
        }
    }
}
#endif
