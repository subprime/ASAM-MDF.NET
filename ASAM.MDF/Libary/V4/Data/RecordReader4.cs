using System;
using System.Collections.Generic;

namespace ASAM.MDF.Libary.V4.Data
{
    /// <summary>
    /// Reads the records of an MDF 4 channel group from the data of its data group.
    /// </summary>
    internal static class RecordReader4
    {
        public static IEnumerable<byte[]> ReadRecords(ChannelGroupBlock4 cg)
        {
            return ReadRecords(cg, cg.DataGroup.DataAddress, cg.CycleCount);
        }

        /// <summary>
        /// Reads the records of <paramref name="cg"/> from the data at <paramref name="dataAddress"/>
        /// (the data group's data, or the data block of a "DG template" channel array element).
        /// </summary>
        public static IEnumerable<byte[]> ReadRecords(ChannelGroupBlock4 cg, long dataAddress, ulong cycleCount)
        {
            var dg = cg.DataGroup;
            var mdf = cg.Mdf;
            if (dataAddress == 0)
                yield break;

            if (dg.RecordIdSize == 0 && DataStream4.IsColumnOriented(mdf, dataAddress))
            {
                foreach (var record in ReadColumnOriented(cg, dataAddress, cycleCount))
                    yield return record;
                yield break;
            }

            var reader = new PayloadReader(DataStream4.ReadPayload(mdf, dataAddress));
            // Cycle counters of unfinalized files may be wrong: read until the end of data instead.
            // Unfinalized files may also end with a partially written record or padding.
            bool limitCount = !mdf.CycleCountsInvalid;
            bool tolerant = !mdf.IsFinalized;
            ulong found = 0;

            if (dg.RecordIdSize == 0 && cg.RecordSize == 0 && !cg.IsVlsd)
            {
                for (ulong i = 0; i < cycleCount; i++)
                    yield return new byte[0];
                yield break;
            }

            if (dg.RecordIdSize == 0)
            {
                if (dg.ChannelGroups.Count > 1)
                    throw new FormatException("Sorted data group with multiple channel groups.");

                while (!limitCount || found < cycleCount)
                {
                    byte[] record;
                    if (cg.IsVlsd)
                    {
                        if (!reader.TryRead(4, out byte[] len, tolerant))
                            yield break;
                        record = reader.Read(BitConverter.ToInt32(len, 0), tolerant, tolerant);
                    }
                    else
                    {
                        record = reader.Read(cg.RecordSize, allowEnd: true, allowPartial: tolerant);
                    }

                    if (record == null)
                        yield break;
                    found++;
                    yield return record;
                }
                yield break;
            }

            var groups = new Dictionary<ulong, ChannelGroupBlock4>();
            foreach (var group in dg.ChannelGroups)
                groups[group.RecordId] = group;

            while (!limitCount || found < cycleCount)
            {
                if (!reader.TryRead(dg.RecordIdSize, out byte[] idBytes, tolerant))
                    yield break;

                ulong id = ReadId(idBytes);
                if (!groups.TryGetValue(id, out var group))
                {
                    if (tolerant)
                        yield break; // unwritten (zero filled) area at the end of an unfinalized file
                    throw new FormatException($"Unknown record ID {id} in data group at 0x{dg.Address:X}.");
                }

                byte[] record;
                if (group.IsVlsd)
                {
                    byte[] len = reader.Read(4, tolerant, tolerant);
                    if (len == null)
                        yield break;
                    record = reader.Read((int)BitConverter.ToUInt32(len, 0), tolerant, tolerant);
                }
                else
                {
                    record = reader.Read(group.RecordSize, tolerant, tolerant);
                }
                if (record == null)
                    yield break;

                if (group.Address == cg.Address)
                {
                    found++;
                    yield return record;
                }
            }
        }

        /// <summary>
        /// Column oriented storage (MDF 4.2): values from DV blocks (data bytes only) combined with the
        /// invalidation bytes from the DI blocks into records of the usual layout.
        /// </summary>
        private static IEnumerable<byte[]> ReadColumnOriented(ChannelGroupBlock4 cg, long address, ulong cycleCount)
        {
            var mdf = cg.Mdf;
            var values = new PayloadReader(DataStream4.ReadPayload(mdf, address));
            var inval = cg.InvalidationBytes > 0 ? new PayloadReader(DataStream4.ReadInvalidationPayload(mdf, address)) : null;
            bool limitCount = !mdf.CycleCountsInvalid;
            bool tolerant = !mdf.IsFinalized;
            int dataBytes = (int)cg.DataBytes;
            int invalBytes = (int)cg.InvalidationBytes;
            bool haveInval = true;

            for (ulong n = 0; !limitCount || n < cycleCount; n++)
            {
                byte[] data = values.Read(dataBytes, allowEnd: true, allowPartial: tolerant);
                if (data == null)
                    yield break;

                var record = new byte[dataBytes + invalBytes];
                Buffer.BlockCopy(data, 0, record, 0, dataBytes);
                if (inval != null && haveInval)
                {
                    byte[] bits = inval.Read(invalBytes, allowEnd: true);
                    if (bits == null)
                        haveInval = false; // no (more) DI data: samples are valid
                    else
                        Buffer.BlockCopy(bits, 0, record, dataBytes, invalBytes);
                }
                yield return record;
            }
        }

        /// <summary>Counts the records of all channel groups of a data group in one pass (key: record ID).</summary>
        public static Dictionary<ulong, long> CountRecords(DataGroupBlock4 dg)
        {
            var counts = new Dictionary<ulong, long>();
            foreach (var group in dg.ChannelGroups)
                counts[group.RecordId] = 0;
            if (dg.ChannelGroups.Count == 0)
                return counts;

            if (dg.RecordIdSize == 0)
            {
                var cg = dg.ChannelGroups[0];
                long n = 0;
                foreach (var _ in ReadRecords(cg))
                    n++;
                counts[cg.RecordId] = n;
                return counts;
            }

            var mdf = dg.Mdf;
            bool tolerant = !mdf.IsFinalized;
            var groups = new Dictionary<ulong, ChannelGroupBlock4>();
            foreach (var group in dg.ChannelGroups)
                groups[group.RecordId] = group;

            var reader = new PayloadReader(DataStream4.ReadPayload(mdf, dg.DataAddress));
            while (reader.TryRead(dg.RecordIdSize, out byte[] idBytes, tolerant))
            {
                ulong id = ReadId(idBytes);
                if (!groups.TryGetValue(id, out var group))
                {
                    if (tolerant)
                        break;
                    throw new FormatException($"Unknown record ID {id} in data group at 0x{dg.Address:X}.");
                }

                long size = group.RecordSize;
                if (group.IsVlsd)
                {
                    byte[] len = reader.Read(4, tolerant, tolerant);
                    if (len == null)
                        break;
                    size = BitConverter.ToUInt32(len, 0);
                }
                if (!reader.Skip(size))
                {
                    if (tolerant)
                        break;
                    throw new FormatException("Unexpected end of record data.");
                }
                counts[id]++;
            }
            return counts;
        }

        private static ulong ReadId(byte[] bytes)
        {
            ulong id = 0;
            for (int i = 0; i < bytes.Length; i++)
                id |= (ulong)bytes[i] << (8 * i);
            return id;
        }

        /// <summary>Sequential reader over a sequence of payload chunks.</summary>
        internal sealed class PayloadReader
        {
            private readonly IEnumerator<byte[]> m_Chunks;
            private byte[] m_Current = new byte[0];
            private int m_Index;

            public PayloadReader(IEnumerable<byte[]> chunks)
            {
                m_Chunks = chunks.GetEnumerator();
            }

            public bool TryRead(int count, out byte[] result, bool allowPartial = false)
            {
                result = Read(count, allowEnd: true, allowPartial: allowPartial);
                return result != null;
            }

            /// <summary>Skips <paramref name="count"/> bytes; false if the data ends before.</summary>
            public bool Skip(long count)
            {
                while (count > 0)
                {
                    if (m_Index >= m_Current.Length)
                    {
                        if (!m_Chunks.MoveNext())
                            return false;
                        m_Current = m_Chunks.Current;
                        m_Index = 0;
                        continue;
                    }
                    int n = (int)Math.Min(count, m_Current.Length - m_Index);
                    m_Index += n;
                    count -= n;
                }
                return true;
            }

            /// <summary>
            /// Reads <paramref name="count"/> bytes. At the end of data returns null if
            /// <paramref name="allowEnd"/> and nothing was read (or <paramref name="allowPartial"/>
            /// and the data ends within the value), otherwise throws.
            /// </summary>
            public byte[] Read(int count, bool allowEnd = false, bool allowPartial = false)
            {
                if (count < 0)
                    throw new FormatException("Negative record length.");

                var result = new byte[count];
                int offset = 0;
                while (offset < count)
                {
                    if (m_Index >= m_Current.Length)
                    {
                        if (!m_Chunks.MoveNext())
                        {
                            if (allowEnd && (offset == 0 || allowPartial))
                                return null;
                            throw new FormatException("Unexpected end of record data.");
                        }
                        m_Current = m_Chunks.Current;
                        m_Index = 0;
                        continue;
                    }

                    int n = Math.Min(count - offset, m_Current.Length - m_Index);
                    Buffer.BlockCopy(m_Current, m_Index, result, offset, n);
                    m_Index += n;
                    offset += n;
                }

                return result;
            }
        }
    }
}
