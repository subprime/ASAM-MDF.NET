using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// Entry point for reading an ASAM MDF 3.x file.
    /// </summary>
    public class Mdf : IMdfFile
    {
        private readonly bool m_LeaveOpen;
        private IReadOnlyList<IMdfChannel> m_Channels;

        /// <summary>Default code page (Windows-1252) used when the file does not declare one.</summary>
        public const int DefaultCodePage = 1252;

        static Mdf()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }

        internal Stream Data { get; private set; }

        /// <summary>True when the underlying stream cannot be written.</summary>
        public bool ReadOnly { get { return !Data.CanWrite; } }

        public IdentificationBlock IDBlock { get; private set; }
        public HeaderBlock HDBlock { get; private set; }

        /// <summary>Encoding used for strings in blocks (derived from <see cref="IdentificationBlock.CodePage"/>).</summary>
        public Encoding Encoding { get; private set; }

        /// <summary>True when values in this file are stored in little endian (Intel) order.</summary>
        internal bool LittleEndian { get { return IDBlock.ByteOrder == ByteOrder.LittleEndian; } }

        public Mdf(Stream stream)
            : this(stream, true)
        {
        }

        /// <param name="stream">Readable and seekable stream.</param>
        /// <param name="leaveOpen">If false, the stream is disposed with this instance.</param>
        public Mdf(Stream stream, bool leaveOpen)
        {
            if (stream == null)
                throw new ArgumentNullException(nameof(stream));
            if (!stream.CanSeek)
                throw new ArgumentException("The stream must be seekable.", nameof(stream));
            if (!stream.CanRead)
                throw new ArgumentException("The stream must be readable.", nameof(stream));

            m_LeaveOpen = leaveOpen;
            Data = stream;
            Data.Position = 0;
            IDBlock = new IdentificationBlock(this);

            if (IDBlock.Version >= 400)
                throw new NotSupportedException($"MDF version {IDBlock.Version} is not supported by this reader. Use MdfFile.Open or V4.Mdf4 for MDF 4 files.");

            Encoding = GetEncoding(IDBlock.CodePage);

            Seek(64);
            HDBlock = new HeaderBlock(this);
        }

        ushort IMdfFile.Version => IDBlock.Version;
        DateTime? IMdfFile.StartTime => HDBlock.StartTime;
        string IMdfFile.Author => HDBlock.Author;
        string IMdfFile.Comment => HDBlock.FileComment;

        /// <summary>All channels of all channel groups of all data groups.</summary>
        public IReadOnlyList<IMdfChannel> Channels
        {
            get
            {
                if (m_Channels == null)
                {
                    m_Channels = HDBlock.DataGroups
                        .SelectMany(dg => dg.ChannelGroups)
                        .SelectMany(cg => cg.Channels)
                        .Cast<IMdfChannel>()
                        .ToList()
                        .AsReadOnly();
                }
                return m_Channels;
            }
        }

        public void Dispose()
        {
            if (!m_LeaveOpen)
                Data.Dispose();
        }

        internal static Encoding GetEncoding(int codePage)
        {
            if (codePage == 0)
                codePage = DefaultCodePage;

            try
            {
                return Encoding.GetEncoding(codePage);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException)
            {
                return Encoding.GetEncoding(DefaultCodePage);
            }
        }

        /// <summary>
        /// Positions the stream at an absolute file address, validating it.
        /// </summary>
        internal void Seek(long address)
        {
            if (address < 0 || address >= Data.Length)
                throw new FormatException($"Invalid block address 0x{address:X} (file length {Data.Length}).");
            Data.Position = address;
        }

        /// <summary>
        /// Reads exactly <paramref name="count"/> bytes from the current position.
        /// </summary>
        internal byte[] ReadBytes(int count)
        {
            var buffer = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int read = Data.Read(buffer, offset, count - offset);
                if (read <= 0)
                    throw new FormatException($"Unexpected end of file: expected {count} bytes, got {offset}.");
                offset += read;
            }
            return buffer;
        }

        /// <summary>
        /// Reads a block at the given link address; returns default for a NIL link (0).
        /// </summary>
        internal T ReadLink<T>(uint address, Func<Mdf, T> factory) where T : class
        {
            if (address == 0)
                return null;

            Seek(address);
            return factory(this);
        }
    }
}
