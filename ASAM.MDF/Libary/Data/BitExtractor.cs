using System;

namespace ASAM.MDF.Libary.Data
{
    /// <summary>
    /// Extracts integer values from arbitrary bit positions of a record.
    /// </summary>
    internal static class BitExtractor
    {
        /// <summary>Number of bytes covering <paramref name="bits"/> bits starting at <paramref name="bitShift"/>.</summary>
        public static int ByteCount(int bitShift, int bits) => (bitShift + bits + 7) / 8;

        public static ulong Unsigned(byte[] record, int byteOffset, int bitShift, int bits, bool littleEndian)
        {
            int byteCount = ByteCount(bitShift, bits);
            if (byteOffset < 0 || byteOffset + byteCount > record.Length)
                throw new FormatException($"Signal (byte offset {byteOffset}, length {byteCount}) exceeds record size {record.Length}.");

            // Up to 9 bytes (bit shift + 64 bits) are assembled into a 128 bit value held by two ulongs.
            ulong low = 0, high = 0;
            for (int i = 0; i < byteCount; i++)
            {
                byte b = littleEndian ? record[byteOffset + i] : record[byteOffset + byteCount - 1 - i];
                if (i < 8)
                    low |= (ulong)b << (8 * i);
                else
                    high |= (ulong)b << (8 * (i - 8));
            }

            ulong value = bitShift == 0 ? low : (low >> bitShift) | (high << (64 - bitShift));
            if (bits < 64)
                value &= (1UL << bits) - 1;
            return value;
        }

        public static long Signed(byte[] record, int byteOffset, int bitShift, int bits, bool littleEndian)
        {
            ulong value = Unsigned(record, byteOffset, bitShift, bits, littleEndian);
            if (bits < 64 && (value & (1UL << (bits - 1))) != 0)
                value |= ulong.MaxValue << bits;
            return (long)value;
        }

        /// <summary>Reads a byte aligned IEEE 754 float (32 bit) or double (64 bit).</summary>
        public static double Float(byte[] record, int byteOffset, int bitShift, int bits, bool littleEndian)
        {
            if (bitShift != 0)
                throw new NotSupportedException("Floating point values must be byte aligned.");

            int length = bits / 8;
            if (byteOffset < 0 || byteOffset + length > record.Length)
                throw new FormatException($"Signal (byte offset {byteOffset}, length {length}) exceeds record size {record.Length}.");

            var bytes = new byte[length];
            Buffer.BlockCopy(record, byteOffset, bytes, 0, length);
            if (littleEndian != BitConverter.IsLittleEndian)
                Array.Reverse(bytes);

            if (bits == 32)
                return BitConverter.ToSingle(bytes, 0);
            if (bits == 64)
                return BitConverter.ToDouble(bytes, 0);
            throw new NotSupportedException($"Floating point values with {bits} bits are not supported.");
        }
    }
}
