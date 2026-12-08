using System;
using System.Text;

namespace ASAM.MDF.Libary.IO
{
    /// <summary>
    /// Reads primitive values from a byte buffer honoring the byte order of the file.
    /// </summary>
    internal sealed class EndianReader
    {
        private readonly byte[] m_Data;
        private readonly bool m_LittleEndian;

        public EndianReader(byte[] data, bool littleEndian)
        {
            m_Data = data ?? throw new ArgumentNullException(nameof(data));
            m_LittleEndian = littleEndian;
        }

        public byte[] Data => m_Data;
        public int Length => m_Data.Length;
        public bool LittleEndian => m_LittleEndian;

        /// <summary>Returns true when <paramref name="count"/> bytes starting at <paramref name="offset"/> are available.</summary>
        public bool Has(int offset, int count) => offset >= 0 && count >= 0 && offset + count <= m_Data.Length;

        private byte[] Slice(int offset, int count)
        {
            if (!Has(offset, count))
                throw new FormatException($"Block too short: cannot read {count} bytes at offset {offset} (length {m_Data.Length}).");

            var tmp = new byte[count];
            Buffer.BlockCopy(m_Data, offset, tmp, 0, count);
            if (m_LittleEndian != BitConverter.IsLittleEndian)
                Array.Reverse(tmp);
            return tmp;
        }

        public byte Byte(int offset)
        {
            if (!Has(offset, 1))
                throw new FormatException($"Block too short: cannot read 1 byte at offset {offset}.");
            return m_Data[offset];
        }

        public ushort UInt16(int offset) => BitConverter.ToUInt16(Slice(offset, 2), 0);
        public short Int16(int offset) => BitConverter.ToInt16(Slice(offset, 2), 0);
        public uint UInt32(int offset) => BitConverter.ToUInt32(Slice(offset, 4), 0);
        public int Int32(int offset) => BitConverter.ToInt32(Slice(offset, 4), 0);
        public ulong UInt64(int offset) => BitConverter.ToUInt64(Slice(offset, 8), 0);
        public long Int64(int offset) => BitConverter.ToInt64(Slice(offset, 8), 0);
        public float Single(int offset) => BitConverter.ToSingle(Slice(offset, 4), 0);
        public double Double(int offset) => BitConverter.ToDouble(Slice(offset, 8), 0);
        public bool Bool16(int offset) => UInt16(offset) != 0;

        /// <summary>
        /// Reads a fixed length, zero terminated string. Everything after the first NUL is discarded.
        /// </summary>
        public string String(int offset, int length, Encoding encoding)
        {
            if (!Has(offset, length))
                throw new FormatException($"Block too short: cannot read string of {length} bytes at offset {offset}.");
            return DecodeZeroTerminated(m_Data, offset, length, encoding);
        }

        internal static string DecodeZeroTerminated(byte[] data, int offset, int length, Encoding encoding)
        {
            int end = Array.IndexOf(data, (byte)0, offset, length);
            int count = end < 0 ? length : end - offset;
            return encoding.GetString(data, offset, count);
        }
    }
}
