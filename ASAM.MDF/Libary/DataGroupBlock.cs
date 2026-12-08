using System;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// DGBLOCK: groups channel groups that share one data block.
    /// </summary>
    public class DataGroupBlock : Block, INext<DataGroupBlock>
    {
        private DataGroupBlock m_Next;
        private readonly uint m_ptrNextDataGroup;

        public DataGroupBlock Next
        {
            get
            {
                if (m_Next == null && m_ptrNextDataGroup != 0)
                    m_Next = Mdf.ReadLink(m_ptrNextDataGroup, m => new DataGroupBlock(m));

                return m_Next;
            }
        }

        /// <summary>Channel groups of this data group (empty if none).</summary>
        public ChannelGroupCollection ChannelGroups { get; private set; }

        /// <summary>Trigger block (may be null).</summary>
        public TriggerBlock Trigger { get; private set; }

        public ushort NumChannelGroups { get; private set; }

        /// <summary>Number of record IDs in the data block: 0 = sorted (no record ID), 1 = before each record, 2 = before and after each record.</summary>
        public ushort NumRecordIds { get; private set; }

        public uint Reserved { get; private set; }

        /// <summary>File address of the data block (0 if there is no data).</summary>
        public uint DataBlockAddress { get; private set; }

        public DataGroupBlock(Mdf mdf)
          : base(mdf, "DG")
        {
            m_ptrNextDataGroup = Body.UInt32(0);
            uint ptrFirstChannelGroupBlock = Body.UInt32(4);
            uint ptrTriggerBlock = Body.UInt32(8);
            DataBlockAddress = Body.UInt32(12);
            NumChannelGroups = Body.UInt16(16);
            NumRecordIds = Body.UInt16(18);

            if (Body.Has(20, 4))
                Reserved = Body.UInt32(20);

            ChannelGroups = new ChannelGroupCollection(Mdf, Mdf.ReadLink(ptrFirstChannelGroupBlock, m => new ChannelGroupBlock(m, this)));
            Trigger = Mdf.ReadLink(ptrTriggerBlock, m => new TriggerBlock(m));
        }
    }
}
