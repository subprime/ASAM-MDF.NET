using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ASAM.MDF.Libary.Data;
using ASAM.MDF.Libary.IO;

namespace ASAM.MDF.Libary.V4.Data
{
    /// <summary>
    /// Decodes the values of an MDF 4 channel from the records of its channel group.
    /// </summary>
    internal sealed class ChannelDecoder4
    {
        private readonly ChannelBlock4 m_Channel;
        private readonly DataType4 m_Type;
        private readonly int m_Bits;
        private readonly ChannelDecoder4 m_SizeDecoder;
        private readonly long m_ByteOffset;
        private readonly long m_InvalidationBitPosition;
        private readonly Func<IEnumerable<byte[]>> m_Records;

        public ChannelDecoder4(ChannelBlock4 channel)
            : this(channel, channel.ByteOffset, channel.InvalidationBitPosition, channel.ChannelGroup.ReadRecords)
        {
        }

        /// <summary>
        /// Decoder with explicit byte offset, invalidation bit position and record source
        /// (used for the elements of channel arrays).
        /// </summary>
        public ChannelDecoder4(ChannelBlock4 channel, long byteOffset, long invalidationBitPosition, Func<IEnumerable<byte[]>> records)
        {
            if (byteOffset < 0 || byteOffset > int.MaxValue)
                throw new FormatException($"Invalid byte offset {byteOffset} of channel '{channel.Name}'.");
            if (invalidationBitPosition < 0)
                throw new FormatException($"Invalid invalidation bit position {invalidationBitPosition} of channel '{channel.Name}'.");

            m_Channel = channel;
            m_ByteOffset = byteOffset;
            m_InvalidationBitPosition = invalidationBitPosition;
            m_Records = records;
            m_Type = channel.DataType;
            m_Bits = (int)channel.BitCount;

            if (channel.ChannelType == ChannelType4.MaximumLength)
                m_SizeDecoder = CreateSizeDecoder(channel);
            if (IsComplex && !IsVirtual && m_Bits != 32 && m_Bits != 64 && m_Bits != 128)
                throw new NotSupportedException($"Complex channel '{channel.Name}' with {m_Bits} bits is not supported.");
            if (IsFloat && !IsVirtual && m_Bits != 16 && m_Bits != 32 && m_Bits != 64)
                throw new NotSupportedException($"Floating point channel '{channel.Name}' with {m_Bits} bits is not supported.");
            if (IsInteger && !IsVirtual && !IsVlsd && (m_Bits < 1 || m_Bits > 64))
                throw new NotSupportedException($"Integer channel '{channel.Name}' with {m_Bits} bits is not supported.");
        }

        private bool IsVirtual => m_Channel.ChannelType == ChannelType4.VirtualMaster || m_Channel.ChannelType == ChannelType4.VirtualData;
        private bool IsVlsd => m_Channel.ChannelType == ChannelType4.VariableLength;
        private bool IsMlsd => m_Channel.ChannelType == ChannelType4.MaximumLength;

        /// <summary>
        /// Maximum length signal data (MLSD): the value occupies up to cn_bit_count bits of the record;
        /// its actual length in bytes is the value of the size channel referenced by cn_data.
        /// </summary>
        private static ChannelDecoder4 CreateSizeDecoder(ChannelBlock4 channel)
        {
            long address = channel.SignalDataAddress;
            if (address == 0)
                throw new FormatException($"Maximum length channel '{channel.Name}' has no size channel.");

            var cg = channel.ChannelGroup;
            var size = cg.Channels.FirstOrDefault(c => c.Address == address)
                ?? new ChannelBlock4(channel.Mdf, address, cg);
            var decoder = new ChannelDecoder4(size);
            if (!decoder.IsInteger)
                throw new FormatException($"Size channel '{size.Name}' of maximum length channel '{channel.Name}' is not an integer channel.");
            return decoder;
        }

        public bool IsFloat => m_Type == DataType4.FloatLE || m_Type == DataType4.FloatBE;
        public bool IsSigned => m_Type == DataType4.IntLE || m_Type == DataType4.IntBE;
        public bool IsInteger => IsSigned || m_Type == DataType4.UIntLE || m_Type == DataType4.UIntBE;
        public bool IsNumeric => IsVirtual || IsInteger || IsFloat;

        /// <summary>Complex number: real part followed by imaginary part, each a float of half the bit count.</summary>
        public bool IsComplex => m_Type == DataType4.ComplexLE || m_Type == DataType4.ComplexBE;
        public bool IsString => m_Type >= DataType4.StringLatin1 && m_Type <= DataType4.StringUtf16BE;

        private bool LittleEndian =>
            m_Type == DataType4.UIntLE || m_Type == DataType4.IntLE || m_Type == DataType4.FloatLE ||
            m_Type == DataType4.StringUtf16LE || m_Type == DataType4.ComplexLE;

        /// <summary>Reads all values; invalid samples are null.</summary>
        public IEnumerable<object> ReadRaw()
        {
            var cg = m_Channel.ChannelGroup;
            long invalBytePos = cg.DataBytes + (m_InvalidationBitPosition >> 3);
            int invalBit = (int)(m_InvalidationBitPosition & 7);

            IEnumerator<byte[]> vlsdValues = null;
            byte[] signalData = null;
            if (IsVlsd)
                PrepareVlsd(out vlsdValues, out signalData);

            ulong index = 0;
            foreach (var record in m_Records())
            {
                object value;
                if (IsVirtual)
                    value = index;
                else if (IsVlsd)
                    value = DecodeBytes(NextVlsdValue(record, vlsdValues, signalData));
                else if (IsMlsd)
                    value = DecodeBytes(MlsdValue(record));
                else
                    value = Decode(record);

                bool invalid = m_Channel.AllValuesInvalid ||
                    (m_Channel.HasInvalidationBit && invalBytePos < record.Length && (record[invalBytePos] & (1 << invalBit)) != 0);

                index++;
                yield return invalid ? null : value;
            }
        }

        private void PrepareVlsd(out IEnumerator<byte[]> vlsdValues, out byte[] signalData)
        {
            vlsdValues = null;
            signalData = null;
            long address = m_Channel.SignalDataAddress;
            if (address == 0)
                return;

            if (m_Channel.Mdf.PeekIdentifier(address) == "CG")
            {
                // Values are stored as records of a VLSD channel group of the same data group.
                var dataGroup = m_Channel.ChannelGroup.DataGroup;
                var group = dataGroup.ChannelGroups.FirstOrDefault(g => g.Address == address)
                    ?? new ChannelGroupBlock4(m_Channel.Mdf, address, dataGroup);
                vlsdValues = group.ReadRecords().GetEnumerator();
            }
            else
            {
                signalData = DataStream4.ReadAll(m_Channel.Mdf, address);
            }
        }

        private byte[] NextVlsdValue(byte[] record, IEnumerator<byte[]> vlsdValues, byte[] signalData)
        {
            if (vlsdValues != null)
                return vlsdValues.MoveNext() ? vlsdValues.Current : null;
            if (signalData == null)
                return null;

            ulong offset = BitExtractor.Unsigned(record, (int)m_ByteOffset, m_Channel.BitOffset,
                Math.Min(64, Math.Max(1, m_Bits)), true);
            if (offset + 4 > (ulong)signalData.Length)
                throw new FormatException($"VLSD offset {offset} of channel '{m_Channel.Name}' outside signal data.");

            int length = BitConverter.ToInt32(signalData, (int)offset);
            if (length < 0 || (long)offset + 4 + length > signalData.Length)
                throw new FormatException($"Invalid VLSD value length {length} of channel '{m_Channel.Name}'.");

            var value = new byte[length];
            Buffer.BlockCopy(signalData, (int)offset + 4, value, 0, length);
            return value;
        }

        private byte[] MlsdValue(byte[] record)
        {
            object size = m_SizeDecoder.Decode(record);
            long length = size is long l ? l : (long)Math.Min((ulong)size, int.MaxValue);
            long max = m_Bits / 8;
            if (length < 0 || length > max)
                throw new FormatException($"Size {length} of maximum length channel '{m_Channel.Name}' exceeds its maximum of {max} bytes.");
            if (m_ByteOffset + length > record.Length)
                throw new FormatException($"Signal '{m_Channel.Name}' exceeds record size {record.Length}.");

            var bytes = new byte[length];
            Buffer.BlockCopy(record, (int)m_ByteOffset, bytes, 0, (int)length);
            return bytes;
        }

        internal object Decode(byte[] record)
        {
            int byteOffset = (int)m_ByteOffset;
            int bitShift = m_Channel.BitOffset;

            if (IsFloat)
                return BitExtractor.Float(record, byteOffset, bitShift, m_Bits, LittleEndian);
            if (IsComplex)
            {
                int half = m_Bits / 2;
                return new System.Numerics.Complex(
                    BitExtractor.Float(record, byteOffset, bitShift, half, LittleEndian),
                    BitExtractor.Float(record, byteOffset + half / 8, bitShift, half, LittleEndian));
            }
            if (IsSigned)
                return BitExtractor.Signed(record, byteOffset, bitShift, m_Bits, LittleEndian);
            if (IsInteger)
                return BitExtractor.Unsigned(record, byteOffset, bitShift, m_Bits, LittleEndian);

            int length = m_Bits / 8;
            if (byteOffset + length > record.Length)
                throw new FormatException($"Signal '{m_Channel.Name}' exceeds record size {record.Length}.");
            var bytes = new byte[length];
            Buffer.BlockCopy(record, byteOffset, bytes, 0, length);
            return DecodeBytes(bytes);
        }

        /// <summary>Interprets a byte sequence according to the data type (strings or byte arrays).</summary>
        private object DecodeBytes(byte[] bytes)
        {
            if (bytes == null)
                return null;

            switch (m_Type)
            {
                case DataType4.StringLatin1:
                    return EndianReader.DecodeZeroTerminated(bytes, 0, bytes.Length, Encoding.GetEncoding("iso-8859-1"));
                case DataType4.StringUtf8:
                    return EndianReader.DecodeZeroTerminated(bytes, 0, bytes.Length, Encoding.UTF8);
                case DataType4.StringUtf16LE:
                case DataType4.StringUtf16BE:
                    {
                        var encoding = m_Type == DataType4.StringUtf16LE ? Encoding.Unicode : Encoding.BigEndianUnicode;
                        int length = bytes.Length & ~1;
                        for (int i = 0; i + 1 < length; i += 2)
                        {
                            if (bytes[i] == 0 && bytes[i + 1] == 0)
                            {
                                length = i;
                                break;
                            }
                        }
                        return encoding.GetString(bytes, 0, length);
                    }
                case DataType4.UIntLE:
                case DataType4.UIntBE:
                case DataType4.IntLE:
                case DataType4.IntBE:
                case DataType4.FloatLE:
                case DataType4.FloatBE:
                    // Numeric VLSD values (rare): decode from the start of the value.
                    int bits = bytes.Length * 8;
                    if (bits == 0) return null;
                    if (IsFloat) return BitExtractor.Float(bytes, 0, 0, bits, LittleEndian);
                    bits = Math.Min(64, bits);
                    if (IsSigned) return BitExtractor.Signed(bytes, 0, 0, bits, LittleEndian);
                    return BitExtractor.Unsigned(bytes, 0, 0, bits, LittleEndian);
                default:
                    return bytes;
            }
        }
    }
}
