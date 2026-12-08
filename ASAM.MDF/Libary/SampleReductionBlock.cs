namespace ASAM.MDF.Libary
{
    /// <summary>
    /// SRBLOCK: reduced (min/mean/max) samples of a channel group.
    /// </summary>
    public class SampleReductionBlock : Block, INext<SampleReductionBlock>
    {
        private SampleReductionBlock m_Next;
        private readonly uint m_ptrNext;

        public SampleReductionBlock Next
        {
            get
            {
                if (m_Next == null && m_ptrNext != 0)
                    m_Next = Mdf.ReadLink(m_ptrNext, m => new SampleReductionBlock(m));
                return m_Next;
            }
        }

        public uint DataBlockAddress { get; private set; }
        public uint NumberOfReducedSamples { get; private set; }

        /// <summary>Length of the time interval used to calculate the reduction, in seconds.</summary>
        public double TimeInterval { get; private set; }

        public SampleReductionBlock(Mdf mdf)
            : base(mdf, "SR")
        {
            m_ptrNext = Body.UInt32(0);
            DataBlockAddress = Body.UInt32(4);
            NumberOfReducedSamples = Body.UInt32(8);
            TimeInterval = Body.Double(12);
        }
    }
}
