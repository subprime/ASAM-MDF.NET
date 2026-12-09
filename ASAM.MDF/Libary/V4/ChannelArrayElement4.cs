using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ASAM.MDF.Libary.V4.Data;

namespace ASAM.MDF.Libary.V4
{
    /// <summary>
    /// One element of a channel array, e.g. "Map[2][3]". Decoded with the data type, bit layout and
    /// conversion of the array's template channel.
    /// </summary>
    public sealed class ChannelArrayElement4 : IMdfChannel
    {
        public ChannelBlock4 Channel { get; }
        public ChannelArrayBlock4 Array => Channel.Array;

        /// <summary>Index per dimension.</summary>
        public ReadOnlyCollection<long> Index { get; }

        /// <summary>Position of the element in storage order.</summary>
        public long LinearIndex { get; }

        public string Name { get; }
        public string Unit => Channel.Unit;
        public string Comment => Channel.Comment;
        public bool IsMaster => false;

        internal ChannelArrayElement4(ChannelBlock4 channel, long[] index)
        {
            Channel = channel;
            Index = System.Array.AsReadOnly(index);
            LinearIndex = channel.Array.LinearIndex(index);
            Name = channel.Name + ChannelArrayBlock4.FormatIndex(index);
        }

        public long SampleCount
        {
            get
            {
                switch (Array.Storage)
                {
                    case ChannelArrayStorage.CnTemplate:
                        return Channel.SampleCount;
                    case ChannelArrayStorage.DgTemplate:
                        return (long)Array.CycleCounts[(int)LinearIndex];
                    default:
                        throw NotSupported();
                }
            }
        }

        private Exception NotSupported() =>
            new NotSupportedException($"Channel array storage '{Array.Storage}' of channel '{Channel.Name}' is not supported.");

        private Func<IEnumerable<byte[]>> Records()
        {
            var cg = Channel.ChannelGroup;
            switch (Array.Storage)
            {
                case ChannelArrayStorage.CnTemplate:
                    return cg.ReadRecords;
                case ChannelArrayStorage.DgTemplate:
                    long data = Array.DataAddresses[(int)LinearIndex];
                    ulong cycles = Array.CycleCounts[(int)LinearIndex];
                    return () => RecordReader4.ReadRecords(cg, data, cycles);
                default:
                    throw NotSupported();
            }
        }

        internal ChannelDecoder4 CreateDecoder()
        {
            long byteOffset = Channel.ByteOffset;
            long invalBit = Channel.InvalidationBitPosition;
            if (Array.Storage == ChannelArrayStorage.CnTemplate)
            {
                byteOffset += Array.ByteOffsetBase * LinearIndex;
                invalBit += Array.InvalidationBitPositionBase * LinearIndex;
            }
            return new ChannelDecoder4(Channel, byteOffset, invalBit, Records());
        }

        public object[] ReadRaw() => Channel.ReadRaw(CreateDecoder());

        public double[] ReadPhysical() => Channel.ReadPhysical(CreateDecoder());

        public string[] ReadText() => Channel.ReadText(CreateDecoder(), SampleCount);

        public double[] ReadTime()
        {
            var master = Channel.ChannelGroup.MasterChannel;
            if (master == null)
                return null;
            if (Array.Storage == ChannelArrayStorage.CnTemplate)
                return master.ReadPhysical();

            // DG template: the master values are part of the element's own records.
            return master.ReadPhysical(new ChannelDecoder4(master, master.ByteOffset, master.InvalidationBitPosition, Records()));
        }

        public override string ToString() => Name;
    }
}
