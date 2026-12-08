namespace ASAM.MDF.Libary
{
    /// <summary>
    /// Supplement of a <see cref="ChannelExtensionBlock"/> for Vector CAN sources.
    /// </summary>
    public class VectorCanBlockSupplement
    {
        public uint IdentifierOfCanMessage { get; private set; }
        public uint IndexOfCanChannel { get; private set; }
        public string NameOfMessage { get; private set; }
        public string NameOfSender { get; private set; }

        internal VectorCanBlockSupplement(ChannelExtensionBlock block)
        {
            IdentifierOfCanMessage = block.Body.UInt32(2);
            IndexOfCanChannel = block.Body.UInt32(6);
            NameOfMessage = block.ReadString(10, 36);
            NameOfSender = block.ReadString(46, 36);
        }
    }
}
