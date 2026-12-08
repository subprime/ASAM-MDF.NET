using System.Text;

namespace ASAM.MDF.Libary.V4
{
    /// <summary>TX (plain UTF-8 text) or MD (XML meta data) block.</summary>
    public class TextBlock4 : Block4
    {
        public string Text { get; private set; }
        public bool IsMetadata => Identifier == "MD";

        public TextBlock4(Mdf4 mdf, long address)
            : base(mdf, address, "TX", "MD")
        {
            Text = Body.String(0, Body.Length, Encoding.UTF8);
        }

        public override string ToString() => Text;
    }
}
