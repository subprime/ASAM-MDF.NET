using System;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// TXBLOCK: a variable length, zero terminated text.
    /// </summary>
    public class TextBlock : Block
    {
        private string m_Text;

        public string Text
        {
            get { return m_Text; }
            set { SetStringValue(ref m_Text, value, ushort.MaxValue - 4); }
        }

        public static implicit operator string(TextBlock textBlock)
        {
            return textBlock?.Text;
        }

        public TextBlock(Mdf mdf)
            : base(mdf, "TX")
        {
            m_Text = ReadString(0, Body.Length);
        }

        public override string ToString()
        {
            return m_Text;
        }
    }
}
