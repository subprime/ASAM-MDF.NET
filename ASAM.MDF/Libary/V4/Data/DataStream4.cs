using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace ASAM.MDF.Libary.V4.Data
{
    /// <summary>
    /// Resolves a data link (DT, SD, RD, DZ, DL, HL) into the sequence of its payload bytes.
    /// </summary>
    internal static class DataStream4
    {
        private const int ChunkSize = 1024 * 1024;

        /// <summary>Yields the payload of the data structure at <paramref name="address"/> in chunks.</summary>
        public static IEnumerable<byte[]> ReadPayload(Mdf4 mdf, long address)
        {
            return ReadPayload(mdf, address, new HashSet<long>());
        }

        private static IEnumerable<byte[]> ReadPayload(Mdf4 mdf, long address, HashSet<long> visited)
        {
            if (address == 0)
                yield break;
            if (!visited.Add(address))
                throw new FormatException($"Cyclic data block reference at 0x{address:X}.");

            var header = Block4.ReadHeader(mdf, address, out string id);
            long length = (long)header.UInt64(8);
            long linkCount = (long)header.UInt64(16);

            switch (id)
            {
                case "DT":
                case "SD":
                case "RD":
                case "DV":
                case "DI":
                    {
                        long start = address + Block4.HeaderSize + linkCount * 8;
                        long remaining = length - Block4.HeaderSize - linkCount * 8;
                        if (id == "DT" && mdf.LastDtLengthInvalid && address == mdf.LastDataBlockAddress)
                            remaining = mdf.Data.Length - start;
                        else if (!mdf.IsFinalized && start + remaining > mdf.Data.Length && start <= mdf.Data.Length)
                            remaining = mdf.Data.Length - start;
                        if (remaining < 0 || start + remaining > mdf.Data.Length)
                            throw new FormatException($"Invalid length of block '##{id}' at 0x{address:X}.");

                        long position = start;
                        while (remaining > 0)
                        {
                            int count = (int)Math.Min(remaining, ChunkSize);
                            mdf.Data.Position = position;
                            byte[] chunk = mdf.ReadBytes(count);
                            position += count;
                            remaining -= count;
                            yield return chunk;
                        }
                        break;
                    }

                case "DZ":
                    yield return new CompressedBlock4(mdf, address).Decompress();
                    break;

                case "DL":
                    {
                        var dlList = mdf.ReadChain(address, a => new DataListBlock4(mdf, a), b => b.NextAddress);
                        foreach (var dl in dlList)
                            foreach (long dataAddress in dl.DataAddresses)
                                foreach (var chunk in ReadPayload(mdf, dataAddress, visited))
                                    yield return chunk;
                        break;
                    }

                case "HL":
                    {
                        var hl = new HeaderListBlock4(mdf, address);
                        foreach (var chunk in ReadPayload(mdf, hl.FirstDataListAddress, visited))
                            yield return chunk;
                        break;
                    }

                case "LD":
                    {
                        // Column oriented storage (MDF 4.2): the values (DV) of all list blocks.
                        var ldList = mdf.ReadChain(address, a => new ListDataBlock4(mdf, a), b => b.NextAddress);
                        foreach (var ld in ldList)
                            foreach (long dataAddress in ld.DataAddresses)
                                foreach (var chunk in ReadPayload(mdf, dataAddress, visited))
                                    yield return chunk;
                        break;
                    }

                default:
                    throw new NotSupportedException($"Data block type '##{id}' at 0x{address:X} is not supported.");
            }
        }

        /// <summary>
        /// True if the data at <paramref name="address"/> is stored column oriented (MDF 4.2):
        /// DV blocks with the values only, invalidation bytes in separate DI blocks.
        /// </summary>
        public static bool IsColumnOriented(Mdf4 mdf, long address)
        {
            var visited = new HashSet<long>();
            while (address != 0 && visited.Add(address))
            {
                switch (mdf.PeekIdentifier(address))
                {
                    case "DV":
                    case "LD":
                        return true;
                    case "DZ":
                        return new CompressedBlock4(mdf, address).OriginalBlockType == "DV";
                    case "HL":
                        address = new HeaderListBlock4(mdf, address).FirstDataListAddress;
                        break;
                    default:
                        return false;
                }
            }
            return false;
        }

        /// <summary>
        /// Yields the invalidation bytes (DI blocks) of column oriented data. Without DI blocks
        /// (a plain DV block or an LD list without invalidation data) nothing is returned.
        /// </summary>
        public static IEnumerable<byte[]> ReadInvalidationPayload(Mdf4 mdf, long address)
        {
            var visited = new HashSet<long>();
            while (address != 0 && visited.Add(address) && mdf.PeekIdentifier(address) == "HL")
                address = new HeaderListBlock4(mdf, address).FirstDataListAddress;

            if (address == 0 || mdf.PeekIdentifier(address) != "LD")
                yield break;

            var ldList = mdf.ReadChain(address, a => new ListDataBlock4(mdf, a), b => b.NextAddress);
            foreach (var ld in ldList)
                foreach (long invalAddress in ld.InvalidationAddresses)
                    foreach (var chunk in ReadPayload(mdf, invalAddress, visited))
                        yield return chunk;
        }

        /// <summary>Reads the complete payload into one array.</summary>
        public static byte[] ReadAll(Mdf4 mdf, long address)
        {
            var output = new MemoryStream();
            foreach (var chunk in ReadPayload(mdf, address))
                output.Write(chunk, 0, chunk.Length);
            return output.ToArray();
        }

        /// <summary>Inflates zlib (RFC 1950) compressed data.</summary>
        public static byte[] Inflate(byte[] data, long expectedLength)
        {
            if (data.Length < 2)
                throw new FormatException("Compressed data too short.");

            // Skip the 2 byte zlib header; DeflateStream reads raw deflate data.
            using (var input = new MemoryStream(data, 2, data.Length - 2))
            using (var deflate = new DeflateStream(input, CompressionMode.Decompress))
            {
                var result = new byte[expectedLength];
                int offset = 0;
                while (offset < result.Length)
                {
                    int read = deflate.Read(result, offset, result.Length - offset);
                    if (read <= 0)
                        throw new FormatException($"Compressed data is shorter than expected ({offset} of {expectedLength} bytes).");
                    offset += read;
                }
                return result;
            }
        }

        /// <summary>
        /// Reverses the byte transposition of DZ blocks: the data was stored column wise
        /// (<paramref name="columns"/> = record size); remaining bytes are not transposed.
        /// </summary>
        public static byte[] Untranspose(byte[] data, int columns)
        {
            if (columns <= 1)
                return data;

            int rows = data.Length / columns;
            var result = new byte[data.Length];
            for (int c = 0; c < columns; c++)
                for (int r = 0; r < rows; r++)
                    result[r * columns + c] = data[c * rows + r];

            int done = rows * columns;
            Buffer.BlockCopy(data, done, result, done, data.Length - done);
            return result;
        }
    }

    /// <summary>DZBLOCK: compressed data block.</summary>
    public class CompressedBlock4 : Block4
    {
        /// <summary>Type of the original block, e.g. "DT" or "SD".</summary>
        public string OriginalBlockType { get; private set; }

        /// <summary>0 = deflate, 1 = transposition + deflate.</summary>
        public byte ZipType { get; private set; }
        public uint ZipParameter { get; private set; }
        public ulong OriginalLength { get; private set; }
        public ulong CompressedLength { get; private set; }

        public CompressedBlock4(Mdf4 mdf, long address)
            : base(mdf, address, "DZ")
        {
            OriginalBlockType = System.Text.Encoding.ASCII.GetString(Body.Data, 0, 2);
            ZipType = Body.Byte(2);
            ZipParameter = Body.UInt32(4);
            OriginalLength = Body.UInt64(8);
            CompressedLength = Body.UInt64(16);
        }

        public byte[] Decompress()
        {
            if (!Body.Has(24, (int)CompressedLength))
                throw new FormatException($"DZ block at 0x{Address:X} is shorter than its compressed length.");

            var compressed = new byte[CompressedLength];
            Buffer.BlockCopy(Body.Data, 24, compressed, 0, compressed.Length);
            byte[] data = DataStream4.Inflate(compressed, (long)OriginalLength);

            switch (ZipType)
            {
                case 0:
                    return data;
                case 1:
                    return DataStream4.Untranspose(data, (int)ZipParameter);
                default:
                    throw new NotSupportedException($"DZ zip type {ZipType} is not supported.");
            }
        }
    }

    /// <summary>DLBLOCK: list of data blocks.</summary>
    public class DataListBlock4 : Block4
    {
        internal long NextAddress => Link(0);
        public byte Flags { get; private set; }
        public uint Count { get; private set; }

        public IEnumerable<long> DataAddresses
        {
            get
            {
                for (int i = 0; i < Count; i++)
                    yield return Link(1 + i);
            }
        }

        public DataListBlock4(Mdf4 mdf, long address)
            : base(mdf, address, "DL")
        {
            Flags = Body.Byte(0);
            Count = Body.UInt32(4);
            if (Count > Links.Length - 1)
                throw new FormatException($"DL block at 0x{address:X} declares {Count} blocks but has {Links.Length - 1} links.");
        }
    }

    /// <summary>HLBLOCK: header of a list of (compressed) data blocks.</summary>
    public class HeaderListBlock4 : Block4
    {
        public long FirstDataListAddress => Link(0);
        public ushort Flags { get; private set; }
        public byte ZipType { get; private set; }

        public HeaderListBlock4(Mdf4 mdf, long address)
            : base(mdf, address, "HL")
        {
            Flags = Body.UInt16(0);
            ZipType = Body.Byte(2);
        }
    }

    /// <summary>
    /// LDBLOCK (MDF 4.2): list of DV blocks with the values and, optionally, DI blocks with the
    /// invalidation bytes of column oriented data.
    /// </summary>
    public class ListDataBlock4 : Block4
    {
        public const uint FlagEqualSampleCount = 1u << 0;
        public const uint FlagTimeValues = 1u << 1;
        public const uint FlagAngleValues = 1u << 2;
        public const uint FlagDistanceValues = 1u << 3;
        public const uint FlagInvalidationData = 1u << 31;

        internal long NextAddress => Link(0);
        public uint Flags { get; private set; }
        public uint Count { get; private set; }

        /// <summary>Number of samples per data block (with <see cref="FlagEqualSampleCount"/>), otherwise 0.</summary>
        public ulong EqualSampleCount { get; private set; }

        public bool HasInvalidationData => (Flags & FlagInvalidationData) != 0;

        public IEnumerable<long> DataAddresses
        {
            get
            {
                for (int i = 0; i < Count; i++)
                    yield return Link(1 + i);
            }
        }

        /// <summary>DI blocks (one per data block), empty without invalidation data.</summary>
        public IEnumerable<long> InvalidationAddresses
        {
            get
            {
                if (!HasInvalidationData)
                    yield break;
                for (int i = 0; i < Count; i++)
                    yield return Link(1 + (int)Count + i);
            }
        }

        public ListDataBlock4(Mdf4 mdf, long address)
            : base(mdf, address, "LD")
        {
            Flags = Body.UInt32(0);
            Count = Body.UInt32(4);
            long needed = 1 + (long)Count * (HasInvalidationData ? 2 : 1);
            if (needed > Links.Length)
                throw new FormatException($"LD block at 0x{address:X} declares {Count} blocks but has {Links.Length - 1} links.");
            if ((Flags & FlagEqualSampleCount) != 0)
                EqualSampleCount = Body.UInt64(8);
        }
    }
}
