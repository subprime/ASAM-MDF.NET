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
            return new Mdf(stream, leaveOpen);
        }
    }
}
