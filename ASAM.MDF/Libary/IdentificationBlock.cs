using System;
using System.Text;
using ASAM.MDF.Libary.IO;
using ASAM.MDF.Libary.Types;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// The IDBLOCK always begins at file position 0 and has a constant length
    /// of 64 Bytes. It contains information to identify the file. This
    /// includes information about the source of the file and general
    /// format specifications.
    /// </summary>
    public class IdentificationBlock
    {
        private static readonly Encoding s_Ascii = Encoding.GetEncoding("iso-8859-1");

        private string m_FileIdentifier;
        private string m_FormatIdentifier;
        private string m_ProgramIdentifier;

        public Mdf Mdf { get; private set; }

        /// <summary>
        /// The file identifier always contains "MDF     " ("MDF" followed by five spaces).
        /// </summary>
        public string FileIdentifier
        {
            get { return m_FileIdentifier; }
            set { SetStringValue(ref m_FileIdentifier, value, 8); }
        }

        /// <summary>
        /// The format identifier is a textual representation of the format
        /// version for display, e.g. "3.30    " for version 3.3 revision 0.
        /// </summary>
        public string FormatIdentifier
        {
            get { return m_FormatIdentifier; }
            set { SetStringValue(ref m_FormatIdentifier, value, 8); }
        }

        /// <summary>
        /// Program identifier, to identify the program which generated the MDF file.
        /// </summary>
        public string ProgramIdentifier
        {
            get { return m_ProgramIdentifier; }
            set { SetStringValue(ref m_ProgramIdentifier, value, 8); }
        }

        /// <summary>
        /// Default byte order used for this file (can be overruled for values of a signal in CNBLOCK).
        /// 0 = Little Endian (Intel order), any other value = Big Endian (Motorola order).
        /// </summary>
        public ByteOrder ByteOrder { get; private set; }

        /// <summary>
        /// Default floating-point format used for this file.
        /// </summary>
        public FloatingPointFormat FloatingPointFormat { get; private set; }

        /// <summary>
        /// Version number of MDF format, e.g. 330 for version 3.30.
        /// </summary>
        public ushort Version { get; private set; }

        /// <summary>
        /// Code page used for all strings in the MDF file except of strings in IDBLOCK and string signals.
        /// 0 = code page is not known. Valid since version 3.30.
        /// </summary>
        [MdfVersion(330, 0)]
        public ushort CodePage { get; private set; }

        /// <summary>Reserved bytes (2).</summary>
        public byte[] Reserved1 { get; private set; }

        /// <summary>Reserved bytes (26).</summary>
        public byte[] Reserved2 { get; private set; }

        /// <summary>Standard flags for unfinalized MDF (valid since 3.31).</summary>
        [MdfVersion(331, 0)]
        public ushort StandardFlags { get; private set; }

        /// <summary>Custom flags for unfinalized MDF (valid since 3.31).</summary>
        [MdfVersion(331, 0)]
        public ushort CustomFlags { get; private set; }

        /// <summary>
        /// Initializes a new instance of the <see cref="IdentificationBlock"/> class
        /// reading 64 bytes from the current stream position.
        /// </summary>
        public IdentificationBlock(Mdf mdf)
        {
            Mdf = mdf ?? throw new ArgumentNullException(nameof(mdf));

            byte[] data = Mdf.ReadBytes(64);

            m_FileIdentifier = EndianReader.DecodeZeroTerminated(data, 0, 8, s_Ascii);
            if (!m_FileIdentifier.StartsWith("MDF", StringComparison.Ordinal))
                throw new FormatException("Not an MDF file: file identifier is '" + m_FileIdentifier + "'.");

            m_FormatIdentifier = EndianReader.DecodeZeroTerminated(data, 8, 8, s_Ascii);
            m_ProgramIdentifier = EndianReader.DecodeZeroTerminated(data, 16, 8, s_Ascii);

            // The byte order field is 0 for little endian; any other value means big endian.
            // This check works regardless of the byte order the field itself is stored in.
            ByteOrder = (data[24] == 0 && data[25] == 0) ? ByteOrder.LittleEndian : ByteOrder.BigEndian;

            var reader = new EndianReader(data, ByteOrder == ByteOrder.LittleEndian);
            FloatingPointFormat = (FloatingPointFormat)reader.UInt16(26);
            Version = reader.UInt16(28);
            CodePage = Version >= 330 ? reader.UInt16(30) : (ushort)0;

            Reserved1 = new byte[2];
            Buffer.BlockCopy(data, 32, Reserved1, 0, 2);
            Reserved2 = new byte[26];
            Buffer.BlockCopy(data, 34, Reserved2, 0, 26);

            if (Version >= 331)
            {
                StandardFlags = reader.UInt16(60);
                CustomFlags = reader.UInt16(62);
            }
        }

        private static void SetStringValue(ref string target, string value, int maxLength)
        {
            if (!string.IsNullOrEmpty(value) && value.Length > maxLength)
                throw new ArgumentOutOfRangeException(nameof(value));

            target = value;
        }
    }
}
