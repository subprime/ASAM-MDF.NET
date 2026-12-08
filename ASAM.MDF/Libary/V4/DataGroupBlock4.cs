using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ASAM.MDF.Libary.V4
{
    /// <summary>DGBLOCK of MDF 4.x.</summary>
    public class DataGroupBlock4 : Block4
    {
        internal long NextAddress => Link(0);

        /// <summary>Address of the data block (DT, DZ, DL, HL) or 0.</summary>
        public long DataAddress => Link(2);

        public string Comment { get; private set; }

        /// <summary>Size of the record ID in bytes (0 = sorted data group, 1, 2, 4 or 8).</summary>
        public byte RecordIdSize { get; private set; }

        public ReadOnlyCollection<ChannelGroupBlock4> ChannelGroups { get; private set; }

        private Dictionary<ulong, long> m_RecordCounts;

        /// <summary>Number of records per record ID, counted from the data.</summary>
        internal long CountedRecords(ulong recordId)
        {
            m_RecordCounts ??= Data.RecordReader4.CountRecords(this);
            return m_RecordCounts.TryGetValue(recordId, out long n) ? n : 0;
        }

        public DataGroupBlock4(Mdf4 mdf, long address)
            : base(mdf, address, "DG")
        {
            RecordIdSize = Body.Byte(0);
            Comment = mdf.ReadText(Link(3));
            ChannelGroups = mdf.ReadChain(Link(1), a => new ChannelGroupBlock4(mdf, a, this), b => b.NextAddress).AsReadOnly();
        }
    }
}
