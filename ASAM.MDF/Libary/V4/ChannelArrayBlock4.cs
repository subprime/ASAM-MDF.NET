using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ASAM.MDF.Libary.V4
{
    /// <summary>Kind of a channel array (ca_type).</summary>
    public enum ChannelArrayType : byte
    {
        Array = 0,
        ScalingAxis = 1,
        LookUp = 2,
        IntervalAxis = 3,
        ClassificationResult = 4,
    }

    /// <summary>How the elements of a channel array are stored (ca_storage).</summary>
    public enum ChannelArrayStorage : byte
    {
        /// <summary>All elements in the same record, at offsets derived from the template channel.</summary>
        CnTemplate = 0,

        /// <summary>Each element in its own record of the same data group.</summary>
        CgTemplate = 1,

        /// <summary>Each element in its own data block with the record layout of the data group.</summary>
        DgTemplate = 2,
    }

    /// <summary>Reference to a channel given by its data group, channel group and channel block (link triple).</summary>
    public struct ChannelReference4
    {
        public long DataGroupAddress { get; }
        public long ChannelGroupAddress { get; }
        public long ChannelAddress { get; }

        public ChannelReference4(long dataGroup, long channelGroup, long channel)
        {
            DataGroupAddress = dataGroup;
            ChannelGroupAddress = channelGroup;
            ChannelAddress = channel;
        }

        public bool IsNil => ChannelAddress == 0;
    }

    /// <summary>
    /// CABLOCK: describes a channel as an array of values (MDF 4.1+). The channel that references
    /// the block is the template for all elements.
    /// </summary>
    public class ChannelArrayBlock4 : Block4
    {
        public const uint FlagDynamicSize = 1 << 0;
        public const uint FlagInputQuantity = 1 << 1;
        public const uint FlagOutputQuantity = 1 << 2;
        public const uint FlagComparisonQuantity = 1 << 3;
        public const uint FlagAxis = 1 << 4;
        public const uint FlagFixedAxis = 1 << 5;
        public const uint FlagInverseLayout = 1 << 6;
        public const uint FlagLeftOpenInterval = 1 << 7;

        public ChannelArrayType ArrayType { get; private set; }
        public ChannelArrayStorage Storage { get; private set; }
        public uint Flags { get; private set; }

        /// <summary>Byte offset between two consecutive elements (CN template storage).</summary>
        public int ByteOffsetBase { get; private set; }

        /// <summary>Invalidation bit distance between two consecutive elements (CN template storage).</summary>
        public uint InvalidationBitPositionBase { get; private set; }

        /// <summary>Number of elements per dimension.</summary>
        public ReadOnlyCollection<long> DimensionSizes { get; private set; }

        /// <summary>Total number of elements (product of the dimension sizes).</summary>
        public long ElementCount { get; private set; }

        /// <summary>Fixed axis values per dimension (only with <see cref="FlagFixedAxis"/>), otherwise empty.</summary>
        public ReadOnlyCollection<ReadOnlyCollection<double>> AxisValues { get; private set; }

        /// <summary>Conversions of the axis values per dimension (only with <see cref="FlagAxis"/>); null entries for none.</summary>
        public ReadOnlyCollection<ChannelConversionBlock4> AxisConversions { get; private set; }

        /// <summary>Axis channels per dimension (only with <see cref="FlagAxis"/> and without <see cref="FlagFixedAxis"/>).</summary>
        public ReadOnlyCollection<ChannelReference4> Axes { get; private set; }

        /// <summary>Channels holding the current size per dimension (only with <see cref="FlagDynamicSize"/>).</summary>
        public ReadOnlyCollection<ChannelReference4> DynamicSizes { get; private set; }

        /// <summary>Cycle counts per element (CG and DG template storage), otherwise empty.</summary>
        public ReadOnlyCollection<ulong> CycleCounts { get; private set; }

        /// <summary>Data block per element (DG template storage), otherwise empty.</summary>
        public ReadOnlyCollection<long> DataAddresses { get; private set; }

        /// <summary>Nested composition (CA or CN block) or 0.</summary>
        public long CompositionAddress => Link(0);

        /// <summary>True if the first index changes fastest (column oriented), otherwise the last one.</summary>
        public bool InverseLayout => (Flags & FlagInverseLayout) != 0;

        public ChannelArrayBlock4(Mdf4 mdf, long address)
            : base(mdf, address, "CA")
        {
            ArrayType = (ChannelArrayType)Body.Byte(0);
            Storage = (ChannelArrayStorage)Body.Byte(1);
            int dimensions = Body.UInt16(2);
            Flags = Body.UInt32(4);
            ByteOffsetBase = Body.Int32(8);
            InvalidationBitPositionBase = Body.UInt32(12);

            if (dimensions == 0)
                throw new FormatException($"Channel array at 0x{address:X} has no dimensions.");
            if (!Body.Has(16, dimensions * 8))
                throw new FormatException($"Channel array at 0x{address:X} is too short for {dimensions} dimensions.");

            var sizes = new long[dimensions];
            long count = 1;
            for (int i = 0; i < dimensions; i++)
            {
                ulong size = Body.UInt64(16 + i * 8);
                if (size > int.MaxValue)
                    throw new FormatException($"Channel array at 0x{address:X}: dimension {i} is too large ({size}).");
                sizes[i] = (long)size;
                count = checked(count * (long)size);
            }
            if (count > int.MaxValue)
                throw new FormatException($"Channel array at 0x{address:X} has too many elements ({count}).");
            DimensionSizes = Array.AsReadOnly(sizes);
            ElementCount = count;

            int offset = 16 + dimensions * 8;
            var axisValues = new List<ReadOnlyCollection<double>>();
            if ((Flags & FlagFixedAxis) != 0)
            {
                foreach (long size in sizes)
                {
                    var values = new double[size];
                    for (int k = 0; k < size; k++, offset += 8)
                        values[k] = Body.Double(offset);
                    axisValues.Add(Array.AsReadOnly(values));
                }
            }
            AxisValues = axisValues.AsReadOnly();

            bool perElement = Storage == ChannelArrayStorage.CgTemplate || Storage == ChannelArrayStorage.DgTemplate;
            var cycleCounts = new ulong[perElement ? count : 0];
            for (int k = 0; k < cycleCounts.Length; k++, offset += 8)
                cycleCounts[k] = Body.UInt64(offset);
            CycleCounts = Array.AsReadOnly(cycleCounts);

            // Links: composition, data[D], dynamic size[3N], input quantity[3N], output quantity[3],
            // comparison quantity[3], axis conversion[N], axis[3N].
            int link = 1;
            var data = new long[Storage == ChannelArrayStorage.DgTemplate ? count : 0];
            for (int k = 0; k < data.Length; k++)
                data[k] = Link(link++);
            DataAddresses = Array.AsReadOnly(data);

            DynamicSizes = ReadReferences(ref link, (Flags & FlagDynamicSize) != 0 ? dimensions : 0);
            ReadReferences(ref link, (Flags & FlagInputQuantity) != 0 ? dimensions : 0);
            ReadReferences(ref link, (Flags & FlagOutputQuantity) != 0 ? 1 : 0);
            ReadReferences(ref link, (Flags & FlagComparisonQuantity) != 0 ? 1 : 0);

            var conversions = new ChannelConversionBlock4[(Flags & FlagAxis) != 0 ? dimensions : 0];
            for (int i = 0; i < conversions.Length; i++)
            {
                long cc = Link(link++);
                conversions[i] = cc == 0 ? null : new ChannelConversionBlock4(mdf, cc);
            }
            AxisConversions = Array.AsReadOnly(conversions);

            bool axisChannels = (Flags & FlagAxis) != 0 && (Flags & FlagFixedAxis) == 0;
            Axes = ReadReferences(ref link, axisChannels ? dimensions : 0);
        }

        private ReadOnlyCollection<ChannelReference4> ReadReferences(ref int link, int count)
        {
            var result = new ChannelReference4[count];
            for (int i = 0; i < count; i++, link += 3)
                result[i] = new ChannelReference4(Link(link), Link(link + 1), Link(link + 2));
            return Array.AsReadOnly(result);
        }

        /// <summary>Index of an element in storage order (row oriented unless <see cref="InverseLayout"/>).</summary>
        public long LinearIndex(IReadOnlyList<long> index)
        {
            if (index == null || index.Count != DimensionSizes.Count)
                throw new ArgumentException($"Expected {DimensionSizes.Count} indices.", nameof(index));

            long linear = 0;
            for (int n = 0; n < index.Count; n++)
            {
                int d = InverseLayout ? index.Count - 1 - n : n;
                if (index[d] < 0 || index[d] >= DimensionSizes[d])
                    throw new ArgumentOutOfRangeException(nameof(index), $"Index {index[d]} of dimension {d} is outside 0..{DimensionSizes[d] - 1}.");
                linear = linear * DimensionSizes[d] + index[d];
            }
            return linear;
        }

        /// <summary>All element indices in natural order (last index changes fastest).</summary>
        public IEnumerable<long[]> Indices()
        {
            var index = new long[DimensionSizes.Count];
            for (long k = 0; k < ElementCount; k++)
            {
                yield return (long[])index.Clone();
                for (int d = index.Length - 1; d >= 0; d--)
                {
                    if (++index[d] < DimensionSizes[d])
                        break;
                    index[d] = 0;
                }
            }
        }

        internal static string FormatIndex(IEnumerable<long> index) => string.Concat(index.Select(i => $"[{i}]"));
    }
}
