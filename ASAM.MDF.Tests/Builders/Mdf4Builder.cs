using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ASAM.MDF.Tests.Builders
{
    /// <summary>
    /// Builds synthetic MDF 4.x files for tests. Blocks are appended (8 byte aligned) bottom-up;
    /// the HDBLOCK is written last into reserved space at file position 64.
    /// </summary>
    public sealed class Mdf4Builder
    {
        private const int HdSize = 24 + 6 * 8 + 32;
        private readonly MemoryStream m_Stream = new MemoryStream();

        public Mdf4Builder(ushort version = 410, bool finalized = true, ushort unfinalizedFlags = 1)
        {
            var id = W()
                .Str(finalized ? "MDF     " : "UnFinMF ", 8)
                .Str($"{version / 100}.{version % 100:00}    ", 8)
                .Str("UnitTest", 8)
                .Zeros(4)
                .U16(version)
                .Zeros(30)
                .U16(finalized ? (ushort)0 : unfinalizedFlags)
                .U16(0);
            Append(id.ToArray());
            Append(new byte[HdSize]);
        }

        public static BlockWriter W() => new BlockWriter(true);

        private long Append(byte[] data)
        {
            m_Stream.Position = m_Stream.Length;
            long address = m_Stream.Position;
            m_Stream.Write(data, 0, data.Length);
            int pad = (int)((8 - m_Stream.Length % 8) % 8);
            m_Stream.Write(new byte[pad], 0, pad);
            return address;
        }

        public static byte[] Block(string id, long[] links, byte[] data)
        {
            links ??= new long[0];
            data ??= new byte[0];
            var w = W().Str("##" + id, 4).Zeros(4).U64((ulong)(24 + links.Length * 8 + data.Length)).U64((ulong)links.Length);
            foreach (var link in links)
                w.I64(link);
            return w.Bytes(data).ToArray();
        }

        public long AddBlock(string id, long[] links, byte[] data) => Append(Block(id, links, data));

        public long AddText(string text) => AddBlock("TX", null, W().Bytes(Encoding.UTF8.GetBytes(text)).U8(0).ToArray());

        public long AddMetadata(string xml) => AddBlock("MD", null, W().Bytes(Encoding.UTF8.GetBytes(xml)).U8(0).ToArray());

        public long AddChannel(string name, byte dataType, uint byteOffset, uint bitCount, byte bitOffset = 0,
            byte channelType = 0, byte syncType = 0, long next = 0, long conversion = 0, long unit = 0,
            long comment = 0, long signalData = 0, uint flags = 0, uint invalBitPos = 0, long source = 0,
            long composition = 0)
        {
            long nameLink = AddText(name);
            var data = W()
                .U8(channelType).U8(syncType).U8(dataType).U8(bitOffset)
                .U32(byteOffset).U32(bitCount).U32(flags).U32(invalBitPos)
                .U8(0).U8(0).U16(0)
                .F64(0).F64(0).F64(0).F64(0).F64(0).F64(0);
            return AddBlock("CN", new[] { next, composition, nameLink, source, conversion, signalData, unit, comment }, data.ToArray());
        }

        /// <summary>CABLOCK; <paramref name="links"/> are all links after the composition link.</summary>
        public long AddChannelArray(long[] dims, byte storage = 0, uint flags = 0, int byteOffsetBase = 0,
            uint invalBitBase = 0, double[] axisValues = null, ulong[] cycleCounts = null, long[] links = null, byte type = 0)
        {
            var data = W().U8(type).U8(storage).U16((ushort)dims.Length).U32(flags).I32(byteOffsetBase).U32(invalBitBase);
            foreach (var d in dims)
                data.U64((ulong)d);
            foreach (var v in axisValues ?? new double[0])
                data.F64(v);
            foreach (var c in cycleCounts ?? new ulong[0])
                data.U64(c);
            var all = new long[1 + (links?.Length ?? 0)];
            if (links != null)
                Array.Copy(links, 0, all, 1, links.Length);
            return AddBlock("CA", all, data.ToArray());
        }

        public long AddChannelGroup(long firstChannel, ulong cycles, uint dataBytes, uint invalBytes = 0,
            ulong recordId = 0, long next = 0, ushort flags = 0, long acqName = 0, long comment = 0, long remoteMaster = 0)
        {
            var data = W().U64(recordId).U64(cycles).U16(flags).U16(0).Zeros(4).U32(dataBytes).U32(invalBytes);
            var links = remoteMaster != 0
                ? new[] { next, firstChannel, acqName, 0, 0, comment, remoteMaster }
                : new[] { next, firstChannel, acqName, 0, 0, comment };
            return AddBlock("CG", links, data.ToArray());
        }

        /// <summary>VLSD channel group: data bytes + inval bytes form the 64 bit total length.</summary>
        public long AddVlsdChannelGroup(ulong cycles, ulong totalBytes, ulong recordId, long next = 0)
        {
            var data = W().U64(recordId).U64(cycles).U16(1).U16(0).Zeros(4).U64(totalBytes);
            return AddBlock("CG", new[] { next, 0L, 0, 0, 0, 0 }, data.ToArray());
        }

        public long AddDataGroup(long firstChannelGroup, long data, byte recordIdSize = 0, long next = 0, long comment = 0)
        {
            return AddBlock("DG", new[] { next, firstChannelGroup, data, comment }, W().U8(recordIdSize).Zeros(7).ToArray());
        }

        public long AddConversion(byte type, double[] values = null, long[] refs = null, long unit = 0, long name = 0)
        {
            values ??= new double[0];
            refs ??= new long[0];
            var data = W().U8(type).U8(0).U16(0).U16((ushort)refs.Length).U16((ushort)values.Length).F64(0).F64(0);
            foreach (var v in values)
                data.F64(v);
            var links = new long[4 + refs.Length];
            links[0] = name;
            links[1] = unit;
            Array.Copy(refs, 0, links, 4, refs.Length);
            return AddBlock("CC", links, data.ToArray());
        }

        public long AddDT(byte[] data) => AddBlock("DT", null, data);

        public long AddDV(byte[] data) => AddBlock("DV", null, data);

        public long AddDI(byte[] data) => AddBlock("DI", null, data);

        /// <summary>LDBLOCK with values (DV) and optional invalidation (DI) blocks.</summary>
        public long AddLD(long[] values, long[] inval = null, ulong equalSampleCount = 0, long next = 0)
        {
            uint flags = (inval != null ? 1u << 31 : 0) | (equalSampleCount > 0 ? 1u : 0);
            var links = new long[1 + values.Length + (inval?.Length ?? 0)];
            links[0] = next;
            Array.Copy(values, 0, links, 1, values.Length);
            if (inval != null)
                Array.Copy(inval, 0, links, 1 + values.Length, inval.Length);
            var data = W().U32(flags).U32((uint)values.Length);
            if (equalSampleCount > 0)
                data.U64(equalSampleCount);
            else
                foreach (var _ in values)
                    data.U64(0); // sample offsets (not used by the reader)
            return AddBlock("LD", links, data.ToArray());
        }

        public long AddSD(params byte[][] values)
        {
            var w = W();
            foreach (var v in values)
                w.U32((uint)v.Length).Bytes(v);
            return AddBlock("SD", null, w.ToArray());
        }

        public long AddDZ(byte[] data, string originalType = "DT", int transposeColumns = 0)
        {
            byte[] input = data;
            if (transposeColumns > 1)
            {
                int rows = data.Length / transposeColumns;
                input = new byte[data.Length];
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < transposeColumns; c++)
                        input[c * rows + r] = data[r * transposeColumns + c];
                Array.Copy(data, rows * transposeColumns, input, rows * transposeColumns, data.Length - rows * transposeColumns);
            }

            byte[] compressed;
            using (var ms = new MemoryStream())
            {
                using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                    z.Write(input, 0, input.Length);
                compressed = ms.ToArray();
            }

            var w = W().Str(originalType, 2).U8(transposeColumns > 1 ? (byte)1 : (byte)0).U8(0)
                .U32((uint)Math.Max(0, transposeColumns)).U64((ulong)data.Length).U64((ulong)compressed.Length).Bytes(compressed);
            return AddBlock("DZ", null, w.ToArray());
        }

        public long AddDL(long[] blocks, long next = 0)
        {
            var links = new long[1 + blocks.Length];
            links[0] = next;
            Array.Copy(blocks, 0, links, 1, blocks.Length);
            var data = W().U8(0).Zeros(3).U32((uint)blocks.Length);
            foreach (var _ in blocks)
                data.U64(0); // offsets (not used by the reader)
            return AddBlock("DL", links, data.ToArray());
        }

        public long AddHL(long firstDl) => AddBlock("HL", new[] { firstDl }, W().U16(0).U8(0).Zeros(5).ToArray());

        public byte[] Build(long firstDataGroup = 0, long comment = 0, long fileHistory = 0, long attachment = 0,
            long events = 0, ulong startTimeNs = 0, short tzMinutes = 0, short dstMinutes = 0, byte timeFlags = 0)
        {
            var data = W().U64(startTimeNs).I16(tzMinutes).I16(dstMinutes).U8(timeFlags).U8(0).U8(0).U8(0).F64(0).F64(0);
            var hd = Block("HD", new[] { firstDataGroup, fileHistory, 0, attachment, events, comment }, data.ToArray());
            if (hd.Length != HdSize)
                throw new InvalidOperationException("unexpected HD size");
            m_Stream.Position = 64;
            m_Stream.Write(hd, 0, hd.Length);
            return m_Stream.ToArray();
        }
    }
}
