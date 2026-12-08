using System;
using System.IO;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// Opens MDF files of any supported version.
    /// </summary>
    public static class MdfFile
    {
        /// <summary>Opens the file at <paramref name="path"/>. Dispose the result to close the file.</summary>
        public static IMdfFile Open(string path)
        {
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                return Open(stream, leaveOpen: false);
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        /// <summary>Opens an MDF file from a readable, seekable stream.</summary>
        public static IMdfFile Open(Stream stream, bool leaveOpen = true)
        {
            if (stream == null)
                throw new ArgumentNullException(nameof(stream));

            if (GetVersion(stream) >= 400)
                return new V4.Mdf4(stream, leaveOpen);
            return new Mdf(stream, leaveOpen);
        }

        /// <summary>
        /// Reads the format version from the identification block (e.g. 330 or 410).
        /// </summary>
        public static ushort GetVersion(Stream stream)
        {
            if (stream == null)
                throw new ArgumentNullException(nameof(stream));
            if (!stream.CanSeek || !stream.CanRead)
                throw new ArgumentException("The stream must be readable and seekable.", nameof(stream));

            var id = new byte[64];
            stream.Position = 0;
            int offset = 0;
            while (offset < id.Length)
            {
                int read = stream.Read(id, offset, id.Length - offset);
                if (read <= 0)
                    throw new FormatException("File too short for an MDF identification block.");
                offset += read;
            }
            stream.Position = 0;

            string fileId = System.Text.Encoding.ASCII.GetString(id, 0, 8);
            if (!fileId.StartsWith("MDF", StringComparison.Ordinal) && !fileId.StartsWith("UnFinMF", StringComparison.Ordinal))
                throw new FormatException("Not an MDF file: file identifier is '" + fileId.TrimEnd('\0') + "'.");

            // Byte order field: 0 = little endian (always the case for MDF 4).
            bool littleEndian = id[24] == 0 && id[25] == 0;
            return littleEndian ? (ushort)(id[28] | id[29] << 8) : (ushort)(id[28] << 8 | id[29]);
        }
    }
}
