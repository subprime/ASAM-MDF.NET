using System;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// CGBLOCK: describes one record type of the data block of the parent data group.
    /// </summary>
    public class ChannelGroupBlock : Block, INext<ChannelGroupBlock>
    {
        private ChannelGroupBlock m_Next;
        private readonly uint m_ptrNextChannelGroup;

        public ChannelGroupBlock Next
        {
            get
            {
                if (m_Next == null && m_ptrNextChannelGroup != 0)
                    m_Next = Mdf.ReadLink(m_ptrNextChannelGroup, m => new ChannelGroupBlock(m, DataGroup));

                return m_Next;
            }
        }

        /// <summary>The parent data group (null if the block was read standalone).</summary>
        public DataGroupBlock DataGroup { get; private set; }

        public ChannelCollection Channels { get; private set; }
        public TextBlock Comment { get; private set; }
        public ushort RecordID { get; private set; }
        public ushort NumChannels { get; private set; }

        /// <summary>Size of a data record in bytes, without record ID.</summary>
        public ushort RecordSize { get; private set; }
        public uint NumRecords { get; private set; }
        public SampleReductionCollection SampleReductions { get; private set; }

        public ChannelGroupBlock(Mdf mdf)
            : this(mdf, null)
        {
        }

        internal ChannelGroupBlock(Mdf mdf, DataGroupBlock dataGroup)
          : base(mdf, "CG")
        {
            DataGroup = dataGroup;

            m_ptrNextChannelGroup = Body.UInt32(0);
            uint ptrFirstChannelBlock = Body.UInt32(4);
            uint ptrTextBlock = Body.UInt32(8);
            RecordID = Body.UInt16(12);
            NumChannels = Body.UInt16(14);
            RecordSize = Body.UInt16(16);
            NumRecords = Body.UInt32(18);

            uint ptrFirstSampleReductionBlock = Body.Has(22, 4) ? Body.UInt32(22) : 0;

            Comment = Mdf.ReadLink(ptrTextBlock, m => new TextBlock(m));
            Channels = new ChannelCollection(Mdf, Mdf.ReadLink(ptrFirstChannelBlock, m => new ChannelBlock(m, this)));
            SampleReductions = new SampleReductionCollection(Mdf, Mdf.ReadLink(ptrFirstSampleReductionBlock, m => new SampleReductionBlock(m)));
        }
    }
}
