using System;
using System.Text;
using ASAM.MDF.Libary.IO;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// Base class of all MDF 3.x blocks that start with a two character identifier and a block size.
    /// The constructor reads the complete block body from the current stream position.
    /// </summary>
    public abstract class Block
    {
        public Mdf Mdf { get; private set; }

        /// <summary>Block size in bytes including the 4 byte header.</summary>
        public ushort Size { get; private set; }
        public uint BlockAddress { get; private set; }
        public string Identifier { get; protected set; }

        /// <summary>Block content after the 4 byte header.</summary>
        internal EndianReader Body { get; private set; }

        protected Block(Mdf mdf)
            : this(mdf, null)
        {
        }

        protected Block(Mdf mdf, string expectedIdentifier)
        {
            if (mdf == null)
                throw new ArgumentNullException(nameof(mdf));

            Mdf = mdf;
            BlockAddress = (uint)Mdf.Data.Position;

            var header = new EndianReader(Mdf.ReadBytes(4), Mdf.LittleEndian);
            Identifier = Encoding.ASCII.GetString(header.Data, 0, 2);
            Size = header.UInt16(2);

            if (expectedIdentifier != null && Identifier != expectedIdentifier)
                throw new FormatException($"Expected block '{expectedIdentifier}' at 0x{BlockAddress:X} but found '{Identifier}'.");

            if (Size <= 4)
                throw new FormatException($"Invalid size {Size} of block '{Identifier}' at 0x{BlockAddress:X}.");

            Body = new EndianReader(Mdf.ReadBytes(Size - 4), Mdf.LittleEndian);
        }

        /// <summary>Reads a zero terminated string from the block body using the file's code page.</summary>
        internal string ReadString(int offset, int length)
        {
            return Body.String(offset, length, Mdf.Encoding);
        }

        /// <summary>
        /// Sets the string value.
        /// </summary>
        /// <exception cref="System.ArgumentOutOfRangeException">value</exception>
        protected void SetStringValue(ref string target, string value, int maxLength)
        {
            if (!string.IsNullOrEmpty(value) && value.Length > maxLength)
                throw new ArgumentOutOfRangeException(nameof(value));

            target = value;
        }
    }
}
