using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using ASAM.MDF.Libary.IO;

namespace ASAM.MDF.Libary.V4
{
    /// <summary>
    /// Reader for ASAM MDF 4.x files.
    /// </summary>
    public class Mdf4 : IMdfFile
    {
        private readonly bool m_LeaveOpen;
        private IReadOnlyList<IMdfChannel> m_Channels;

        internal Stream Data { get; private set; }

        public string FileIdentifier { get; private set; }
        public string FormatIdentifier { get; private set; }
        public string ProgramIdentifier { get; private set; }
        public ushort Version { get; private set; }

        /// <summary>False for unfinalized files ("UnFinMF"); cycle counts and lengths may then be wrong.</summary>
        public bool IsFinalized { get; private set; }
        public ushort StandardFlags { get; private set; }
        public ushort CustomFlags { get; private set; }

        public HeaderBlock4 Header { get; private set; }

        public Mdf4(Stream stream, bool leaveOpen = true)
        {
            if (stream == null)
                throw new ArgumentNullException(nameof(stream));
            if (!stream.CanSeek || !stream.CanRead)
                throw new ArgumentException("The stream must be readable and seekable.", nameof(stream));

            Data = stream;
            m_LeaveOpen = leaveOpen;

            Seek(0);
            var id = new EndianReader(ReadBytes(64), true);
            FileIdentifier = id.String(0, 8, Encoding.ASCII);
            FormatIdentifier = id.String(8, 8, Encoding.ASCII);
            ProgramIdentifier = id.String(16, 8, Encoding.ASCII);
            Version = id.UInt16(28);
            StandardFlags = id.UInt16(60);
            CustomFlags = id.UInt16(62);

            if (FileIdentifier.StartsWith("MDF", StringComparison.Ordinal))
                IsFinalized = true;
            else if (FileIdentifier.StartsWith("UnFinMF", StringComparison.Ordinal))
                IsFinalized = false;
            else
                throw new FormatException("Not an MDF file: file identifier is '" + FileIdentifier + "'.");

            if (Version < 400 || Version >= 500)
                throw new NotSupportedException($"MDF version {Version} is not an MDF 4 version.");

            Header = new HeaderBlock4(this, 64);
        }

        /// <summary>All channels of all channel groups (including the channels of VLSD-only groups' parents).</summary>
        public IReadOnlyList<IMdfChannel> Channels
        {
            get
            {
                if (m_Channels == null)
                {
                    m_Channels = Header.DataGroups
                        .SelectMany(dg => dg.ChannelGroups)
                        .Where(cg => !cg.IsVlsd)
                        .SelectMany(cg => cg.Channels)
                        .Cast<IMdfChannel>()
                        .ToList()
                        .AsReadOnly();
                }
                return m_Channels;
            }
        }

        DateTime? IMdfFile.StartTime => Header.StartTime;
        string IMdfFile.Author => Header.Author;
        string IMdfFile.Comment => Header.Comment;

        public void Dispose()
        {
            if (!m_LeaveOpen)
                Data.Dispose();
        }

        internal void Seek(long address)
        {
            if (address < 0 || address >= Data.Length)
                throw new FormatException($"Invalid block address 0x{address:X} (file length {Data.Length}).");
            Data.Position = address;
        }

        internal byte[] ReadBytes(long count)
        {
            if (count < 0 || count > int.MaxValue)
                throw new FormatException($"Invalid read length {count}.");

            var buffer = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int read = Data.Read(buffer, offset, (int)count - offset);
                if (read <= 0)
                    throw new FormatException($"Unexpected end of file: expected {count} bytes, got {offset}.");
                offset += read;
            }
            return buffer;
        }

        /// <summary>Returns the block type ("TX", "MD", "CG", ...) at the given address.</summary>
        internal string PeekIdentifier(long address)
        {
            Block4.ReadHeader(this, address, out string id);
            return id;
        }

        /// <summary>
        /// Reads a TX or MD block. For MD blocks the content of the first &lt;TX&gt; element is returned
        /// (or the plain XML if there is none). Returns null for a NIL link.
        /// </summary>
        internal string ReadText(long address)
        {
            if (address == 0)
                return null;

            var block = new TextBlock4(this, address);
            return block.IsMetadata ? ExtractTx(block.Text) : block.Text;
        }

        internal static string ExtractTx(string xml)
        {
            if (string.IsNullOrEmpty(xml))
                return xml;
            try
            {
                var doc = XDocument.Parse(xml);
                var tx = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "TX");
                return tx != null ? tx.Value : xml;
            }
            catch (System.Xml.XmlException)
            {
                return xml;
            }
        }

        internal List<T> ReadChain<T>(long first, Func<long, T> factory, Func<T, long> next) where T : Block4
        {
            var list = new List<T>();
            var visited = new HashSet<long>();
            long address = first;
            while (address != 0)
            {
                if (!visited.Add(address))
                    throw new FormatException($"Cyclic block chain detected at 0x{address:X}.");
                var block = factory(address);
                list.Add(block);
                address = next(block);
            }
            return list;
        }
    }
}
