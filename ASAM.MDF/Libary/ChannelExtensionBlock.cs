using System;
using ASAM.MDF.Libary.IO;
using ASAM.MDF.Libary.Types;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// CEBLOCK: additional information about the data source of a channel.
    /// </summary>
    public class ChannelExtensionBlock : Block
    {
        public ExtensionType Type { get; private set; }
        public DimBlockSupplement DimBlockSupplement { get; private set; }
        public VectorCanBlockSupplement VectorCanBlockSupplement { get; private set; }

        public ChannelExtensionBlock(Mdf mdf)
          : base(mdf, "CE")
        {
            Type = (ExtensionType)Body.UInt16(0);

            if (Type == ExtensionType.DIM)
                DimBlockSupplement = new DimBlockSupplement(this);
            else if (Type == ExtensionType.VectorCAN)
                VectorCanBlockSupplement = new VectorCanBlockSupplement(this);
        }
    }
}
