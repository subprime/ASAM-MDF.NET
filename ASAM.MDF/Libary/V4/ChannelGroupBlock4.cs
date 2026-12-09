using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ASAM.MDF.Libary.V4
{
    /// <summary>CGBLOCK of MDF 4.x.</summary>
    public class ChannelGroupBlock4 : Block4
    {
        internal long NextAddress => Link(0);

        public DataGroupBlock4 DataGroup { get; private set; }
        public ReadOnlyCollection<ChannelBlock4> Channels { get; private set; }
        public string AcquisitionName { get; private set; }
        public SourceInformationBlock4 AcquisitionSource { get; private set; }
        public string Comment { get; private set; }

        public ulong RecordId { get; private set; }
        /// <summary>Cycle count as stored in the block (may be 0 in unfinalized files, see <see cref="SampleCount"/>).</summary>
        public ulong CycleCount { get; private set; }

        /// <summary>
        /// Number of records. Equals <see cref="CycleCount"/> unless the file is unfinalized and its
        /// cycle counters are marked invalid; the records are then counted.
        /// </summary>
        public long SampleCount => Mdf.CycleCountsInvalid ? DataGroup.CountedRecords(RecordId) : (long)CycleCount;
        public ushort Flags { get; private set; }
        public char PathSeparator { get; private set; }

        /// <summary>Number of data bytes of a record (without record ID and invalidation bytes).</summary>
        public uint DataBytes { get; private set; }
        public uint InvalidationBytes { get; private set; }

        /// <summary>True for a variable length signal data (VLSD) channel group (flags bit 0).</summary>
        public bool IsVlsd => (Flags & 1) != 0;

        /// <summary>Total size of a record without record ID.</summary>
        public int RecordSize => (int)(DataBytes + InvalidationBytes);

        /// <summary>True if the master channel is in another channel group (MDF 4.2, flags bit 3).</summary>
        public bool HasRemoteMaster => (Flags & 0x08) != 0 && Link(6) != 0;

        /// <summary>The channel group holding the master channel of this group (MDF 4.2 remote master), or null.</summary>
        public ChannelGroupBlock4 RemoteMasterGroup
        {
            get
            {
                if (!HasRemoteMaster)
                    return null;
                long address = Link(6);
                return Mdf.Header.DataGroups.SelectMany(dg => dg.ChannelGroups).FirstOrDefault(cg => cg.Address == address)
                    ?? throw new System.FormatException($"Remote master channel group 0x{address:X} of channel group 0x{Address:X} not found.");
            }
        }

        /// <summary>The master channel of this group (or of its remote master group), or null.</summary>
        public ChannelBlock4 MasterChannel => Channels.FirstOrDefault(c => c.IsMaster) ?? RemoteMasterGroup?.Channels.FirstOrDefault(c => c.IsMaster);

        public ChannelGroupBlock4(Mdf4 mdf, long address, DataGroupBlock4 dataGroup)
            : base(mdf, address, "CG")
        {
            DataGroup = dataGroup;
            RecordId = Body.UInt64(0);
            CycleCount = Body.UInt64(8);
            Flags = Body.UInt16(16);
            PathSeparator = (char)Body.UInt16(18);
            DataBytes = Body.UInt32(24);
            InvalidationBytes = Body.UInt32(28);

            AcquisitionName = mdf.ReadText(Link(2));
            if (Link(3) != 0)
                AcquisitionSource = new SourceInformationBlock4(mdf, Link(3));
            Comment = mdf.ReadText(Link(5));

            Channels = mdf.ReadChain(Link(1), a => new ChannelBlock4(mdf, a, this, null), b => b.NextAddress).AsReadOnly();
        }

        /// <summary>
        /// Reads all records of this group. For normal groups each record contains data and
        /// invalidation bytes (without record ID); for VLSD groups the variable length values.
        /// </summary>
        public IEnumerable<byte[]> ReadRecords()
        {
            return Data.RecordReader4.ReadRecords(this);
        }
    }
}
