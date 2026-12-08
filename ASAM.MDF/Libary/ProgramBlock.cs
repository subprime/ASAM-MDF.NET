using System;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// PRBLOCK: program specific data.
    /// </summary>
    public class ProgramBlock : Block
    {
        private byte[] m_Data;

        public byte[] Data
        {
            get { return m_Data; }
            set { m_Data = value ?? throw new ArgumentNullException(nameof(value)); }
        }

        public ProgramBlock(Mdf mdf)
            : base(mdf, "PR")
        {
            m_Data = Body.Data;
        }
    }
}
