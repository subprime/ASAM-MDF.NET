using System;
using System.Collections.Generic;
using System.Text;

namespace ASAM.MDF.Tests.Builders
{
    /// <summary>
    /// Writes primitive values into a byte list in a configurable byte order.
    /// </summary>
    public sealed class BlockWriter
    {
        private readonly List<byte> m_Bytes = new List<byte>();
        private readonly bool m_LittleEndian;

        public BlockWriter(bool littleEndian = true)
        {
            m_LittleEndian = littleEndian;
        }

        public int Length => m_Bytes.Count;
        public byte[] ToArray() => m_Bytes.ToArray();

        private BlockWriter Raw(byte[] bytes)
        {
            if (m_LittleEndian != BitConverter.IsLittleEndian)
                Array.Reverse(bytes);
            m_Bytes.AddRange(bytes);
            return this;
        }

        public BlockWriter U8(byte v) { m_Bytes.Add(v); return this; }
        public BlockWriter U16(ushort v) => Raw(BitConverter.GetBytes(v));
        public BlockWriter I16(short v) => Raw(BitConverter.GetBytes(v));
        public BlockWriter U32(uint v) => Raw(BitConverter.GetBytes(v));
        public BlockWriter I32(int v) => Raw(BitConverter.GetBytes(v));
        public BlockWriter U64(ulong v) => Raw(BitConverter.GetBytes(v));
        public BlockWriter I64(long v) => Raw(BitConverter.GetBytes(v));
        public BlockWriter F32(float v) => Raw(BitConverter.GetBytes(v));
        public BlockWriter F64(double v) => Raw(BitConverter.GetBytes(v));
        public BlockWriter Bytes(byte[] v) { m_Bytes.AddRange(v); return this; }
        public BlockWriter Zeros(int count) { m_Bytes.AddRange(new byte[count]); return this; }

        /// <summary>Writes a fixed length, zero padded string.</summary>
        public BlockWriter Str(string value, int length, Encoding encoding = null)
        {
            var bytes = (encoding ?? Encoding.Latin1).GetBytes(value ?? string.Empty);
            if (bytes.Length > length)
                throw new ArgumentException("string too long");
            m_Bytes.AddRange(bytes);
            m_Bytes.AddRange(new byte[length - bytes.Length]);
            return this;
        }
    }
}
