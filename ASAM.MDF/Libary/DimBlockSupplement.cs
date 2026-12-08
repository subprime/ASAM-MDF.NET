namespace ASAM.MDF.Libary
{
    /// <summary>
    /// Supplement of a <see cref="ChannelExtensionBlock"/> for DIM (external ECU) sources.
    /// </summary>
    public class DimBlockSupplement
    {
        public ushort NumberOfModule { get; private set; }
        public uint Address { get; private set; }
        public string Description { get; private set; }
        public string IdentificationOfEcu { get; private set; }

        internal DimBlockSupplement(ChannelExtensionBlock block)
        {
            NumberOfModule = block.Body.UInt16(2);
            Address = block.Body.UInt32(4);
            Description = block.ReadString(8, 80);
            IdentificationOfEcu = block.ReadString(88, 32);
        }
    }
}
