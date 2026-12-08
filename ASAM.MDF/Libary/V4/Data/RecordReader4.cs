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
            var dg = cg.DataGroup;
            var mdf = cg.Mdf;
            if (dg.DataAddress == 0)
                yield break;

            var reader = new PayloadReader(DataStream4.ReadPayload(mdf, dg.DataAddress));
            bool limitCount = mdf.IsFinalized;
            ulong found = 0;

            if (dg.RecordIdSize == 0 && cg.RecordSize == 0 && !cg.IsVlsd)
            {
                for (ulong i = 0; i < cg.CycleCount; i++)
                    yield return new byte[0];
                yield break;
            }

            if (dg.RecordIdSize == 0)
            {
                if (dg.ChannelGroups.Count > 1)
                    throw new FormatException("Sorted data group with multiple channel groups.");

                while (!limitCount || found < cg.CycleCount)
                {
                    byte[] record;
                    if (cg.IsVlsd)
                    {
                        if (!reader.TryRead(4, out byte[] len))
                            yield break;
                        record = reader.Read(BitConverter.ToInt32(len, 0));
                    }
                    else
                    {
                        record = reader.Read(cg.RecordSize, allowEnd: true);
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

            while (!limitCount || found < cg.CycleCount)
            {
                if (!reader.TryRead(dg.RecordIdSize, out byte[] idBytes))
                    yield break;

                ulong id = ReadId(idBytes);
                if (!groups.TryGetValue(id, out var group))
                    throw new FormatException($"Unknown record ID {id} in data group at 0x{dg.Address:X}.");

                byte[] record;
                if (group.IsVlsd)
                {
                    byte[] len = reader.Read(4);
                    record = reader.Read((int)BitConverter.ToUInt32(len, 0));
                }
                else
                {
                    record = reader.Read(group.RecordSize);
                }

                if (group.Address == cg.Address)
                {
                    found++;
                    yield return record;
                }
            }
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

            public bool TryRead(int count, out byte[] result)
            {
                result = Read(count, allowEnd: true);
                return result != null;
            }

            /// <summary>
            /// Reads <paramref name="count"/> bytes. At the end of data returns null if
            /// <paramref name="allowEnd"/> and nothing was read, otherwise throws.
            /// </summary>
            public byte[] Read(int count, bool allowEnd = false)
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
                            if (allowEnd && offset == 0)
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
