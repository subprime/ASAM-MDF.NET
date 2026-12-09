using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ASAM.MDF.Libary.V4
{
    /// <summary>Channel types of MDF 4.x.</summary>
    public enum ChannelType4 : byte
    {
        FixedLength = 0,
        VariableLength = 1,
        Master = 2,
        VirtualMaster = 3,
        Synchronization = 4,
        MaximumLength = 5,
        VirtualData = 6,
    }

    /// <summary>Data types of MDF 4.x.</summary>
    public enum DataType4 : byte
    {
        UIntLE = 0,
        UIntBE = 1,
        IntLE = 2,
        IntBE = 3,
        FloatLE = 4,
        FloatBE = 5,
        StringLatin1 = 6,
        StringUtf8 = 7,
        StringUtf16LE = 8,
        StringUtf16BE = 9,
        ByteArray = 10,
        MimeSample = 11,
        MimeStream = 12,
        CANopenDate = 13,
        CANopenTime = 14,
        ComplexLE = 15,
        ComplexBE = 16,
    }

    /// <summary>CNBLOCK of MDF 4.x.</summary>
    public class ChannelBlock4 : Block4, IMdfChannel
    {
        internal long NextAddress => Link(0);

        public ChannelGroupBlock4 ChannelGroup { get; private set; }

        /// <summary>The structure channel this channel is a member of, or null.</summary>
        public ChannelBlock4 Parent { get; private set; }

        /// <summary>Members of a structure channel (CN composition), e.g. "CAN_DataFrame.ID".</summary>
        public ReadOnlyCollection<ChannelBlock4> Components { get; private set; }

        /// <summary>Address of a CABLOCK (channel array) composition, or 0.</summary>
        public long ArrayAddress { get; private set; }

        /// <summary>Channel array description if this channel is the template of an array, otherwise null.</summary>
        public ChannelArrayBlock4 Array { get; private set; }

        private IReadOnlyList<ChannelArrayElement4> m_ArrayElements;

        /// <summary>
        /// The elements of a channel array ("Name[i][j]") in natural index order (last index changes
        /// fastest); empty for channels without array.
        /// </summary>
        public IReadOnlyList<ChannelArrayElement4> ArrayElements
        {
            get
            {
                if (m_ArrayElements == null)
                {
                    m_ArrayElements = Array == null
                        ? new List<ChannelArrayElement4>().AsReadOnly()
                        : Array.Indices().Select(i => new ChannelArrayElement4(this, i)).ToList().AsReadOnly();
                }
                return m_ArrayElements;
            }
        }

        /// <summary>Returns the array element with the given index per dimension.</summary>
        public ChannelArrayElement4 GetArrayElement(params long[] index)
        {
            if (Array == null)
                throw new InvalidOperationException($"Channel '{Name}' is not an array.");
            return new ChannelArrayElement4(this, (long[])index.Clone());
        }
        public string Name { get; private set; }
        public SourceInformationBlock4 Source { get; private set; }
        public ChannelConversionBlock4 Conversion { get; private set; }
        public string Comment { get; private set; }

        /// <summary>
        /// Address of the signal data (SD, DZ, DL, HL or VLSD CG) for VLSD channels, or of the size
        /// channel (CN) for maximum length (MLSD) channels.
        /// </summary>
        public long SignalDataAddress => Link(5);

        public ChannelType4 ChannelType { get; private set; }

        /// <summary>Synchronization type: 0 none, 1 time, 2 angle, 3 distance, 4 index.</summary>
        public byte SyncType { get; private set; }
        public DataType4 DataType { get; private set; }
        public byte BitOffset { get; private set; }
        public uint ByteOffset { get; private set; }
        public uint BitCount { get; private set; }
        public uint Flags { get; private set; }
        public uint InvalidationBitPosition { get; private set; }
        public byte Precision { get; private set; }
        public double ValueRangeMin { get; private set; }
        public double ValueRangeMax { get; private set; }
        public double LimitMin { get; private set; }
        public double LimitMax { get; private set; }

        public bool AllValuesInvalid => (Flags & 1) != 0;
        public bool HasInvalidationBit => (Flags & 2) != 0;

        public bool IsMaster => ChannelType == ChannelType4.Master || ChannelType == ChannelType4.VirtualMaster;

        private readonly string m_Unit;

        public string Unit => m_Unit ?? Conversion?.Unit ?? string.Empty;

        public long SampleCount => ChannelGroup.SampleCount;

        public ChannelBlock4(Mdf4 mdf, long address, ChannelGroupBlock4 channelGroup, ChannelBlock4 parent = null)
            : base(mdf, address, "CN")
        {
            ChannelGroup = channelGroup;
            Parent = parent;

            ChannelType = (ChannelType4)Body.Byte(0);
            SyncType = Body.Byte(1);
            DataType = (DataType4)Body.Byte(2);
            BitOffset = Body.Byte(3);
            ByteOffset = Body.UInt32(4);
            BitCount = Body.UInt32(8);
            Flags = Body.UInt32(12);
            InvalidationBitPosition = Body.UInt32(16);
            Precision = Body.Byte(20);
            if (Body.Has(24, 32))
            {
                ValueRangeMin = Body.Double(24);
                ValueRangeMax = Body.Double(32);
                LimitMin = Body.Double(40);
                LimitMax = Body.Double(48);
            }

            Name = mdf.ReadText(Link(2)) ?? string.Empty;
            if (Link(3) != 0)
                Source = new SourceInformationBlock4(mdf, Link(3));
            if (Link(4) != 0)
                Conversion = new ChannelConversionBlock4(mdf, Link(4));
            m_Unit = mdf.ReadText(Link(6));
            Comment = mdf.ReadText(Link(7));

            Components = new ReadOnlyCollection<ChannelBlock4>(new List<ChannelBlock4>());
            long composition = Link(1);
            if (composition != 0)
            {
                if (mdf.PeekIdentifier(composition) == "CN")
                    Components = mdf.ReadChain(composition, a => new ChannelBlock4(mdf, a, channelGroup, this), b => b.NextAddress).AsReadOnly();
                else
                {
                    ArrayAddress = composition;
                    if (mdf.PeekIdentifier(composition) == "CA")
                        Array = new ChannelArrayBlock4(mdf, composition);
                }
            }
        }

        private Data.ChannelDecoder4 CreateDecoder() => new Data.ChannelDecoder4(this);

        /// <summary>Raw values: ulong, long, double, Complex, string or byte[]; null for invalid samples.</summary>
        public object[] ReadRaw() => ReadRaw(CreateDecoder());

        /// <summary>Physical values; NaN for invalid samples. Text conversions return the raw value.</summary>
        public double[] ReadPhysical() => ReadPhysical(CreateDecoder());

        public string[] ReadText() => ReadText(CreateDecoder(), SampleCount);

        internal object[] ReadRaw(Data.ChannelDecoder4 decoder)
        {
            return decoder.ReadRaw().ToArray();
        }

        internal double[] ReadPhysical(Data.ChannelDecoder4 decoder)
        {
            if (!decoder.IsNumeric)
                throw new InvalidOperationException(decoder.IsComplex
                    ? $"Channel '{Name}' is complex; use ReadComplex()."
                    : $"Channel '{Name}' of type {DataType} is not numeric.");

            var conversion = Conversion;
            bool convert = conversion != null && !conversion.IsTextConversion;
            return decoder.ReadRaw()
                .Select(v => v == null ? double.NaN : convert ? conversion.Convert(ToDouble(v)) : ToDouble(v))
                .ToArray();
        }

        /// <summary>
        /// Values of a complex channel (data types 15/16); invalid samples are NaN. A numeric
        /// conversion is applied to the real and the imaginary part separately.
        /// </summary>
        public System.Numerics.Complex[] ReadComplex() => ReadComplex(CreateDecoder());

        internal System.Numerics.Complex[] ReadComplex(Data.ChannelDecoder4 decoder)
        {
            if (!decoder.IsComplex)
                throw new InvalidOperationException($"Channel '{Name}' of type {DataType} is not complex.");

            var conversion = Conversion;
            bool convert = conversion != null && !conversion.IsTextConversion;
            return decoder.ReadRaw()
                .Select(v =>
                {
                    if (v == null)
                        return new System.Numerics.Complex(double.NaN, double.NaN);
                    var c = (System.Numerics.Complex)v;
                    return convert ? new System.Numerics.Complex(conversion.Convert(c.Real), conversion.Convert(c.Imaginary)) : c;
                })
                .ToArray();
        }

        internal string[] ReadText(Data.ChannelDecoder4 decoder, long sampleCount)
        {
            var conversion = Conversion;

            if (decoder.IsString)
            {
                IEnumerable<string> strings = decoder.ReadRaw().Select(v => (string)v);
                if (conversion != null && conversion.IsTextInput)
                    strings = strings.Select(s => s == null ? null : conversion.ConvertTextToText(s));
                return strings.ToArray();
            }

            if (conversion == null || !conversion.IsTextConversion || !decoder.IsNumeric)
                return new string[sampleCount];

            bool isInteger = decoder.IsInteger;
            return decoder.ReadRaw().Select(v => v == null ? null : conversion.ConvertToText(ToDouble(v), isInteger)).ToArray();
        }

        public double[] ReadTime()
        {
            return ChannelGroup.MasterChannel?.ReadPhysical();
        }

        private static double ToDouble(object value)
        {
            switch (value)
            {
                case ulong u: return u;
                case long l: return l;
                case double d: return d;
                default: return double.NaN;
            }
        }

        public override string ToString() => Name;
    }
}
