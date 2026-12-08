using System;
using System.Linq;
using ASAM.MDF.Libary.Data;
using ASAM.MDF.Libary.Types;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// CNBLOCK: describes one signal stored in the records of the parent channel group.
    /// </summary>
    public class ChannelBlock : Block, INext<ChannelBlock>, IMdfChannel
    {
        private ChannelBlock m_Next;
        private readonly uint m_ptrNextChannelBlock;

        public ChannelBlock Next
        {
            get
            {
                if (m_Next == null && m_ptrNextChannelBlock != 0)
                    m_Next = Mdf.ReadLink(m_ptrNextChannelBlock, m => new ChannelBlock(m, ChannelGroup));

                return m_Next;
            }
        }

        /// <summary>The parent channel group (null if the block was read standalone).</summary>
        public ChannelGroupBlock ChannelGroup { get; private set; }

        public ChannelConversionBlock ChannelConversion { get; private set; }
        public ChannelExtensionBlock SourceDepending { get; private set; }
        public ChannelDependencyBlock Dependency { get; private set; }
        public TextBlock Comment { get; private set; }
        public ChannelType Type { get; private set; }

        /// <summary>Short signal name (max. 31 characters). See <see cref="Name"/>.</summary>
        public string SignalName { get; private set; }
        public string SignalDescription { get; private set; }

        /// <summary>Start offset in bits of the signal value within the record (0-65535).</summary>
        public ushort BitOffset { get; private set; }
        public ushort NumberOfBits { get; private set; }
        public SignalType SignalType { get; private set; }
        public bool ValueRange { get; private set; }
        public double MinValue { get; private set; }
        public double MaxValue { get; private set; }
        public double SampleRate { get; private set; }

        [MdfVersion(212, null)]
        public TextBlock LongSignalName { get; private set; }

        [MdfVersion(300, null)]
        public TextBlock DisplayName { get; private set; }

        /// <summary>Additional byte offset of the signal value within the record (valid since 3.00).</summary>
        [MdfVersion(300, 0)]
        public ushort AdditionalByteOffset { get; private set; }

        /// <summary>The long signal name if present, otherwise the short signal name.</summary>
        public string Name
        {
            get
            {
                string longName = LongSignalName;
                return string.IsNullOrEmpty(longName) ? SignalName : longName;
            }
        }

        /// <summary>Total offset of the signal in bits from the start of the record (without record ID).</summary>
        public long TotalBitOffset
        {
            get { return (long)AdditionalByteOffset * 8 + BitOffset; }
        }

        public ChannelBlock(Mdf mdf)
            : this(mdf, null)
        {
        }

        internal ChannelBlock(Mdf mdf, ChannelGroupBlock channelGroup)
          : base(mdf, "CN")
        {
            ChannelGroup = channelGroup;

            m_ptrNextChannelBlock = Body.UInt32(0);
            uint ptrChannelConversionBlock = Body.UInt32(4);
            uint ptrChannelExtensionBlock = Body.UInt32(8);
            uint ptrChannelDependencyBlock = Body.UInt32(12);
            uint ptrChannelComment = Body.UInt32(16);
            Type = (ChannelType)Body.UInt16(20);
            SignalName = ReadString(22, 32);
            SignalDescription = ReadString(54, 128);
            BitOffset = Body.UInt16(182);
            NumberOfBits = Body.UInt16(184);
            SignalType = (SignalType)Body.UInt16(186);
            ValueRange = Body.Bool16(188);
            MinValue = Body.Double(190);
            MaxValue = Body.Double(198);
            SampleRate = Body.Double(206);

            // The following fields do not exist in older versions; the block is then shorter.
            uint ptrLongSignalName = Body.Has(214, 4) ? Body.UInt32(214) : 0;
            uint ptrDisplayName = Body.Has(218, 4) ? Body.UInt32(218) : 0;
            AdditionalByteOffset = Body.Has(222, 2) ? Body.UInt16(222) : (ushort)0;

            Comment = Mdf.ReadLink(ptrChannelComment, m => new TextBlock(m));
            LongSignalName = Mdf.ReadLink(ptrLongSignalName, m => new TextBlock(m));
            DisplayName = Mdf.ReadLink(ptrDisplayName, m => new TextBlock(m));
            ChannelConversion = Mdf.ReadLink(ptrChannelConversionBlock, m => new ChannelConversionBlock(m));
            SourceDepending = Mdf.ReadLink(ptrChannelExtensionBlock, m => new ChannelExtensionBlock(m));
            Dependency = Mdf.ReadLink(ptrChannelDependencyBlock, m => new ChannelDependencyBlock(m));
        }

        public string Unit
        {
            get { return ChannelConversion?.PhysicalUnit ?? string.Empty; }
        }

        string IMdfChannel.Comment
        {
            get
            {
                string comment = Comment;
                return string.IsNullOrEmpty(comment) ? SignalDescription : comment;
            }
        }

        public bool IsMaster
        {
            get { return Type == ChannelType.Time; }
        }

        public long SampleCount
        {
            get { return ChannelGroup?.NumRecords ?? 0; }
        }

        private ChannelGroupBlock RequireGroup()
        {
            return ChannelGroup ?? throw new InvalidOperationException("The channel is not attached to a channel group.");
        }

        /// <summary>Raw values (ulong, long, double, string or byte[]).</summary>
        public object[] ReadRaw()
        {
            var decoder = new ValueDecoder(this);
            return RequireGroup().ReadRecords().Select(decoder.Decode).ToArray();
        }

        /// <summary>Raw numeric values as double.</summary>
        public double[] ReadRawDoubles()
        {
            var decoder = new ValueDecoder(this);
            if (!decoder.IsNumeric)
                throw new InvalidOperationException($"Channel '{Name}' of type {SignalType} is not numeric.");
            return RequireGroup().ReadRecords().Select(decoder.DecodeDouble).ToArray();
        }

        /// <summary>Physical values (raw values converted with the channel conversion).</summary>
        public double[] ReadPhysical()
        {
            double[] values = ReadRawDoubles();
            var conversion = ChannelConversion;
            if (conversion != null && !conversion.IsTextConversion)
            {
                for (int i = 0; i < values.Length; i++)
                    values[i] = conversion.Convert(values[i]);
            }
            return values;
        }

        public string[] ReadText()
        {
            var decoder = new ValueDecoder(this);
            var records = RequireGroup().ReadRecords();

            if (SignalType == SignalType.String)
                return records.Select(r => (string)decoder.Decode(r)).ToArray();

            var conversion = ChannelConversion;
            if (conversion == null || !conversion.IsTextConversion || !decoder.IsNumeric)
                return new string[SampleCount];

            bool isInteger = decoder.IsInteger;
            return records.Select(r => conversion.ConvertToText(decoder.DecodeDouble(r), isInteger)).ToArray();
        }

        public double[] ReadTime()
        {
            var master = RequireGroup().MasterChannel;
            return master?.ReadPhysical();
        }

        public override string ToString()
        {
            return Name;
        }
    }
}
