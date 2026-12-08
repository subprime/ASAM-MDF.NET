using System;
using ASAM.MDF.Libary.Types;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// CCBLOCK: describes how raw values are converted into physical values.
    /// </summary>
    public class ChannelConversionBlock : Block
    {
        /// <summary>Offset of the conversion specific data within the block body.</summary>
        internal const int ParameterOffset = 42;

        public bool PhysicalValueRangeValid { get; private set; }
        public double MinPhysicalValue { get; private set; }
        public double MaxPhysicalValue { get; private set; }
        public string PhysicalUnit { get; private set; }
        public ConversionType ConversionType { get; private set; }

        /// <summary>
        /// Size information about the additional conversion data (number of parameters or table entries).
        /// </summary>
        public ushort AdditionalConversionDataSizeInfo { get; private set; }

        public ChannelConversionBlock(Mdf mdf)
            : base(mdf, "CC")
        {
            PhysicalValueRangeValid = Body.Bool16(0);
            MinPhysicalValue = Body.Double(2);
            MaxPhysicalValue = Body.Double(10);
            PhysicalUnit = ReadString(18, 20);
            ConversionType = (ConversionType)Body.UInt16(38);
            AdditionalConversionDataSizeInfo = Body.Has(40, 2) ? Body.UInt16(40) : (ushort)0;
        }
    }
}
