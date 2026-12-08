using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Xml.Linq;

namespace ASAM.MDF.Libary.V4
{
    /// <summary>HDBLOCK of MDF 4.x (always at file position 64).</summary>
    public class HeaderBlock4 : Block4
    {
        public ReadOnlyCollection<DataGroupBlock4> DataGroups { get; private set; }
        public ReadOnlyCollection<FileHistoryBlock4> FileHistory { get; private set; }
        public ReadOnlyCollection<AttachmentBlock4> Attachments { get; private set; }
        public ReadOnlyCollection<EventBlock4> Events { get; private set; }

        /// <summary>Raw XML of the HD comment (may be null).</summary>
        public string CommentXml { get; private set; }

        /// <summary>Comment text (&lt;TX&gt; element of the HD comment).</summary>
        public string Comment { get; private set; }

        /// <summary>Author from the &lt;common_properties&gt; of the comment, if present.</summary>
        public string Author { get; private set; }

        /// <summary>Start time in nanoseconds since 01.01.1970 (UTC unless <see cref="IsLocalTime"/>).</summary>
        public ulong StartTimeNs { get; private set; }
        public short TimeZoneOffsetMinutes { get; private set; }
        public short DstOffsetMinutes { get; private set; }
        public byte TimeFlags { get; private set; }
        public byte TimeClass { get; private set; }
        public byte Flags { get; private set; }
        public double StartAngle { get; private set; }
        public double StartDistance { get; private set; }

        /// <summary>True if the start time is local time (time flags bit 0).</summary>
        public bool IsLocalTime => (TimeFlags & 1) != 0;

        /// <summary>Start of the recording (UTC unless <see cref="IsLocalTime"/>).</summary>
        public DateTime StartTime => new DateTime(1970, 1, 1, 0, 0, 0, IsLocalTime ? DateTimeKind.Unspecified : DateTimeKind.Utc)
            .AddTicks((long)(StartTimeNs / 100));

        public HeaderBlock4(Mdf4 mdf, long address)
            : base(mdf, address, "HD")
        {
            StartTimeNs = Body.UInt64(0);
            TimeZoneOffsetMinutes = Body.Int16(8);
            DstOffsetMinutes = Body.Int16(10);
            TimeFlags = Body.Byte(12);
            TimeClass = Body.Byte(13);
            Flags = Body.Byte(14);
            if (Body.Has(16, 16))
            {
                StartAngle = Body.Double(16);
                StartDistance = Body.Double(24);
            }

            long comment = Link(5);
            if (comment != 0)
            {
                var block = new TextBlock4(mdf, comment);
                CommentXml = block.IsMetadata ? block.Text : null;
                Comment = block.IsMetadata ? Mdf4.ExtractTx(block.Text) : block.Text;
                Author = block.IsMetadata ? ReadCommonProperty(block.Text, "author") : null;
            }

            DataGroups = mdf.ReadChain(Link(0), a => new DataGroupBlock4(mdf, a), b => b.NextAddress).AsReadOnly();
            FileHistory = mdf.ReadChain(Link(1), a => new FileHistoryBlock4(mdf, a), b => b.NextAddress).AsReadOnly();
            Attachments = mdf.ReadChain(Link(3), a => new AttachmentBlock4(mdf, a), b => b.NextAddress).AsReadOnly();
            Events = mdf.ReadChain(Link(4), a => new EventBlock4(mdf, a), b => b.NextAddress).AsReadOnly();
        }

        private static string ReadCommonProperty(string xml, string name)
        {
            try
            {
                return XDocument.Parse(xml).Descendants()
                    .FirstOrDefault(e => e.Name.LocalName == "e" && (string)e.Attribute("name") == name)?.Value;
            }
            catch (System.Xml.XmlException)
            {
                return null;
            }
        }
    }
}
