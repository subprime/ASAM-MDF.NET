using System.Collections.Generic;
using System.Collections.ObjectModel;
using ASAM.MDF.Libary.Types;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// CDBLOCK: specifies the signals a channel depends on (e.g. elements of a map or curve).
    /// </summary>
    public class ChannelDependencyBlock : Block
    {
        /// <summary>Raw dependency type: 0 = none, 1 = vector, 2 = matrix, 256 + N = N-dimensional.</summary>
        public ushort RawDependencyType { get; private set; }

        public DependencyType DependencyType
        {
            get { return RawDependencyType >= 256 ? DependencyType.NDimensionalDependency : (DependencyType)RawDependencyType; }
        }

        public ReadOnlyCollection<ChannelDependencyReference> References { get; private set; }

        /// <summary>Size of each dimension for N-dimensional dependencies (empty otherwise).</summary>
        public ReadOnlyCollection<ushort> DimensionSizes { get; private set; }

        public ChannelDependencyBlock(Mdf mdf)
            : base(mdf, "CD")
        {
            RawDependencyType = Body.UInt16(0);
            ushort count = Body.UInt16(2);

            var refs = new List<ChannelDependencyReference>(count);
            for (int i = 0; i < count; i++)
            {
                int offset = 4 + i * 12;
                refs.Add(new ChannelDependencyReference(mdf, Body.UInt32(offset), Body.UInt32(offset + 4), Body.UInt32(offset + 8)));
            }
            References = refs.AsReadOnly();

            var dims = new List<ushort>();
            int dimOffset = 4 + count * 12;
            if (RawDependencyType >= 256)
            {
                int numDims = RawDependencyType - 256;
                for (int i = 0; i < numDims && Body.Has(dimOffset + i * 2, 2); i++)
                    dims.Add(Body.UInt16(dimOffset + i * 2));
            }
            DimensionSizes = dims.AsReadOnly();
        }
    }

    /// <summary>
    /// Reference from a <see cref="ChannelDependencyBlock"/> to a signal.
    /// </summary>
    public class ChannelDependencyReference
    {
        private readonly Mdf m_Mdf;

        public uint DataGroupAddress { get; private set; }
        public uint ChannelGroupAddress { get; private set; }
        public uint ChannelAddress { get; private set; }

        internal ChannelDependencyReference(Mdf mdf, uint dg, uint cg, uint cn)
        {
            m_Mdf = mdf;
            DataGroupAddress = dg;
            ChannelGroupAddress = cg;
            ChannelAddress = cn;
        }

        /// <summary>Reads the referenced channel block (a new, unattached instance).</summary>
        public ChannelBlock ReadChannel()
        {
            return m_Mdf.ReadLink(ChannelAddress, m => new ChannelBlock(m));
        }
    }
}
