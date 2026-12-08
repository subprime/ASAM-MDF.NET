using System;
using System.Text;
using ASAM.MDF.Libary.IO;

namespace ASAM.MDF.Libary.V4
{
    /// <summary>
    /// Base of all MDF 4.x blocks: 24 byte header ("##XX", reserved, length, link count),
    /// followed by the link section and the data section.
    /// </summary>
    public abstract class Block4
    {
        internal const int HeaderSize = 24;

        public Mdf4 Mdf { get; private set; }
        public long Address { get; private set; }

        /// <summary>Two character block type, e.g. "HD" for "##HD".</summary>
        public string Identifier { get; private set; }

        /// <summary>Block length including header.</summary>
        public long Length { get; private set; }

        internal long[] Links { get; private set; }
        internal EndianReader Body { get; private set; }

        protected Block4(Mdf4 mdf, long address, params string[] expectedIdentifiers)
        {
            Mdf = mdf ?? throw new ArgumentNullException(nameof(mdf));
            Address = address;

            var header = ReadHeader(mdf, address, out string id);
            Identifier = id;
            if (expectedIdentifiers.Length > 0 && Array.IndexOf(expectedIdentifiers, id) < 0)
                throw new FormatException($"Expected block '##{string.Join("/##", expectedIdentifiers)}' at 0x{address:X} but found '##{id}'.");

            Length = (long)header.UInt64(8);
            long linkCount = (long)header.UInt64(16);
            if (Length < HeaderSize || linkCount < 0 || HeaderSize + linkCount * 8 > Length || address + Length > mdf.Data.Length)
                throw new FormatException($"Invalid length of block '##{id}' at 0x{address:X}.");

            byte[] rest = mdf.ReadBytes(Length - HeaderSize);
            Links = new long[linkCount];
            var reader = new EndianReader(rest, true);
            for (int i = 0; i < linkCount; i++)
                Links[i] = (long)reader.UInt64(i * 8);

            int dataOffset = (int)(linkCount * 8);
            var data = new byte[rest.Length - dataOffset];
            Buffer.BlockCopy(rest, dataOffset, data, 0, data.Length);
            Body = new EndianReader(data, true);
        }

        /// <summary>Reads the 24 byte block header at <paramref name="address"/> and positions the stream after it.</summary>
        internal static EndianReader ReadHeader(Mdf4 mdf, long address, out string identifier)
        {
            mdf.Seek(address);
            var header = new EndianReader(mdf.ReadBytes(HeaderSize), true);
            if (header.Data[0] != (byte)'#' || header.Data[1] != (byte)'#')
                throw new FormatException($"No MDF 4 block at 0x{address:X}.");
            identifier = Encoding.ASCII.GetString(header.Data, 2, 2);
            return header;
        }

        /// <summary>Returns the link with the given index, or 0 if the block has fewer links.</summary>
        internal long Link(int index) => index < Links.Length ? Links[index] : 0;
    }
}
