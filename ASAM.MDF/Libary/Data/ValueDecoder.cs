using System;
using System.Text;
using ASAM.MDF.Libary.Types;

namespace ASAM.MDF.Libary.Data
{
    /// <summary>
    /// Decodes the raw value of a channel from a data record.
    /// </summary>
    internal sealed class ValueDecoder
    {
        private readonly int m_ByteOffset;
        private readonly int m_BitShift;
        private readonly int m_Bits;
        private readonly bool m_LittleEndian;
        private readonly SignalType m_Type;
        private readonly Encoding m_Encoding;

        public ValueDecoder(ChannelBlock channel)
        {
            long bitOffset = channel.TotalBitOffset;
            m_ByteOffset = (int)(bitOffset / 8);
            m_BitShift = (int)(bitOffset % 8);
            m_Bits = channel.NumberOfBits;
            m_Type = channel.SignalType;
            m_Encoding = channel.Mdf.Encoding;

            switch (m_Type)
            {
                case SignalType.UIntBigEndian:
                case SignalType.IntBigEndian:
                case SignalType.IEEE754FloatBigEndian:
                case SignalType.IEEE754DoubleBigEndian:
                    m_LittleEndian = false;
                    break;
                case SignalType.UIntLittleEndian:
                case SignalType.IntLittleEndian:
                case SignalType.IEEE754FloatLittleEndian:
                case SignalType.IEEE754DoubleLittleEndian:
                    m_LittleEndian = true;
                    break;
                default:
                    m_LittleEndian = channel.Mdf.LittleEndian;
                    break;
            }

            switch (m_Type)
            {
                case SignalType.FFloat:
                case SignalType.GFloat:
                case SignalType.DFloat:
                    throw new NotSupportedException($"VAX floating point format {m_Type} of channel '{channel.Name}' is not supported.");
            }

            if (IsFloat && m_Bits != 32 && m_Bits != 64)
                throw new NotSupportedException($"Floating point channel '{channel.Name}' with {m_Bits} bits is not supported.");
            if (IsInteger && (m_Bits < 1 || m_Bits > 64))
                throw new NotSupportedException($"Integer channel '{channel.Name}' with {m_Bits} bits is not supported.");
        }

        public bool IsFloat
        {
            get
            {
                return m_Type == SignalType.IEEE754Float || m_Type == SignalType.IEEE754Double
                    || m_Type == SignalType.IEEE754FloatBigEndian || m_Type == SignalType.IEEE754DoubleBigEndian
                    || m_Type == SignalType.IEEE754FloatLittleEndian || m_Type == SignalType.IEEE754DoubleLittleEndian;
            }
        }

        public bool IsSigned
        {
            get { return m_Type == SignalType.Int || m_Type == SignalType.IntBigEndian || m_Type == SignalType.IntLittleEndian; }
        }

        public bool IsInteger
        {
            get
            {
                return IsSigned || m_Type == SignalType.UInt || m_Type == SignalType.UIntBigEndian || m_Type == SignalType.UIntLittleEndian;
            }
        }

        public bool IsNumeric => IsInteger || IsFloat;

        /// <summary>Decodes the value as double (numeric channels only).</summary>
        public double DecodeDouble(byte[] record)
        {
            if (IsFloat)
                return BitExtractor.Float(record, m_ByteOffset, m_BitShift, m_Bits, m_LittleEndian);
            if (IsSigned)
                return DecodeSigned(record);
            if (IsInteger)
                return DecodeUnsigned(record);

            throw new InvalidOperationException($"Signal type {m_Type} is not numeric.");
        }

        /// <summary>Decodes the value as boxed native value (ulong, long, double, string or byte[]).</summary>
        public object Decode(byte[] record)
        {
            if (IsFloat)
                return DecodeDouble(record);
            if (IsSigned)
                return DecodeSigned(record);
            if (IsInteger)
                return DecodeUnsigned(record);

            int length = m_Bits / 8;
            CheckRange(record, m_ByteOffset, length);
            if (m_Type == SignalType.String)
                return IO.EndianReader.DecodeZeroTerminated(record, m_ByteOffset, length, m_Encoding);

            var data = new byte[length];
            Buffer.BlockCopy(record, m_ByteOffset, data, 0, length);
            return data;
        }

        public ulong DecodeUnsigned(byte[] record)
        {
            return BitExtractor.Unsigned(record, m_ByteOffset, m_BitShift, m_Bits, m_LittleEndian);
        }

        public long DecodeSigned(byte[] record)
        {
            return BitExtractor.Signed(record, m_ByteOffset, m_BitShift, m_Bits, m_LittleEndian);
        }

        private static void CheckRange(byte[] record, int offset, int length)
        {
            if (offset + length > record.Length)
                throw new FormatException($"Signal (byte offset {offset}, length {length}) exceeds record size {record.Length}.");
        }
    }
}
