using System;
using System.Collections.Generic;
using System.Linq;

namespace ASAM.MDF.Libary.Data
{
    /// <summary>
    /// Reads the records of a channel group from the data block of its data group. Handles sorted
    /// data blocks (one channel group, no record ID) and unsorted data blocks (record IDs of
    /// one byte before and optionally after each record).
    /// </summary>
    internal static class RecordReader
    {
        private const int ChunkSize = 64 * 1024;

        public static IEnumerable<byte[]> ReadRecords(ChannelGroupBlock channelGroup)
        {
            if (channelGroup == null)
                throw new ArgumentNullException(nameof(channelGroup));

            var dataGroup = channelGroup.DataGroup
                ?? throw new InvalidOperationException("The channel group is not attached to a data group.");

            if (dataGroup.DataBlockAddress == 0 || channelGroup.NumRecords == 0)
                return Enumerable.Empty<byte[]>();

            if (dataGroup.NumRecordIds == 0)
            {
                if (dataGroup.ChannelGroups.Count > 1)
                    throw new FormatException("Data group with multiple channel groups must use record IDs.");
                return ReadSorted(channelGroup, dataGroup);
            }

            return ReadUnsorted(channelGroup, dataGroup);
        }

        private static IEnumerable<byte[]> ReadSorted(ChannelGroupBlock cg, DataGroupBlock dg)
        {
            var mdf = cg.Mdf;
            int recordSize = cg.RecordSize;
            long remaining = Math.Min(cg.NumRecords, (mdf.Data.Length - dg.DataBlockAddress) / Math.Max(1, recordSize));
            long position = dg.DataBlockAddress;

            if (recordSize == 0)
            {
                for (long i = 0; i < cg.NumRecords; i++)
                    yield return new byte[0];
                yield break;
            }

            int recordsPerChunk = Math.Max(1, ChunkSize / recordSize);
            while (remaining > 0)
            {
                int count = (int)Math.Min(remaining, recordsPerChunk);
                mdf.Data.Position = position;
                byte[] chunk = mdf.ReadBytes(count * recordSize);
                position += chunk.Length;
                remaining -= count;

                for (int i = 0; i < count; i++)
                {
                    var record = new byte[recordSize];
                    Buffer.BlockCopy(chunk, i * recordSize, record, 0, recordSize);
                    yield return record;
                }
            }
        }

        private static IEnumerable<byte[]> ReadUnsorted(ChannelGroupBlock cg, DataGroupBlock dg)
        {
            var mdf = cg.Mdf;
            int idCount = dg.NumRecordIds;
            var sizes = new Dictionary<int, int>();
            long totalRecords = 0;
            foreach (var group in dg.ChannelGroups)
            {
                sizes[group.RecordID] = group.RecordSize;
                totalRecords += group.NumRecords;
            }

            var stream = new SequentialReader(mdf, dg.DataBlockAddress);
            uint found = 0;
            for (long i = 0; i < totalRecords && found < cg.NumRecords; i++)
            {
                if (!stream.TryReadByte(out byte id))
                    yield break;

                if (!sizes.TryGetValue(id, out int size))
                    throw new FormatException($"Unknown record ID {id} in data block at 0x{dg.DataBlockAddress:X}.");

                byte[] record = stream.Read(size);
                if (record == null)
                    yield break;

                if (idCount == 2 && !stream.TryReadByte(out _))
                    yield break;

                if (id == cg.RecordID)
                {
                    found++;
                    yield return record;
                }
            }
        }

        /// <summary>Buffered sequential reader that tolerates other users seeking the stream.</summary>
        private sealed class SequentialReader
        {
            private readonly Mdf m_Mdf;
            private long m_Position;
            private byte[] m_Buffer = new byte[0];
            private int m_Index;

            public SequentialReader(Mdf mdf, long position)
            {
                m_Mdf = mdf;
                m_Position = position;
            }

            private bool Fill(int needed)
            {
                int available = m_Buffer.Length - m_Index;
                if (available >= needed)
                    return true;

                long fileRemaining = m_Mdf.Data.Length - m_Position;
                int toRead = (int)Math.Min(Math.Max(ChunkSize, needed - available), fileRemaining);
                if (available + toRead < needed)
                    return false;

                var buffer = new byte[available + toRead];
                Buffer.BlockCopy(m_Buffer, m_Index, buffer, 0, available);
                m_Mdf.Data.Position = m_Position;
                byte[] read = m_Mdf.ReadBytes(toRead);
                Buffer.BlockCopy(read, 0, buffer, available, toRead);
                m_Position += toRead;
                m_Buffer = buffer;
                m_Index = 0;
                return true;
            }

            public bool TryReadByte(out byte value)
            {
                value = 0;
                if (!Fill(1))
                    return false;
                value = m_Buffer[m_Index++];
                return true;
            }

            public byte[] Read(int count)
            {
                if (!Fill(count))
                    return null;
                var result = new byte[count];
                Buffer.BlockCopy(m_Buffer, m_Index, result, 0, count);
                m_Index += count;
                return result;
            }
        }
    }
}
