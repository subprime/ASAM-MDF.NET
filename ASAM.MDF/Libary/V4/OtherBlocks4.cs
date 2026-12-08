using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ASAM.MDF.Libary.V4
{
    /// <summary>FHBLOCK: file history entry.</summary>
    public class FileHistoryBlock4 : Block4
    {
        internal long NextAddress => Link(0);
        public string Comment { get; private set; }
        public ulong TimeNs { get; private set; }
        public short TimeZoneOffsetMinutes { get; private set; }
        public short DstOffsetMinutes { get; private set; }
        public byte TimeFlags { get; private set; }

        public FileHistoryBlock4(Mdf4 mdf, long address)
            : base(mdf, address, "FH")
        {
            TimeNs = Body.UInt64(0);
            TimeZoneOffsetMinutes = Body.Int16(8);
            DstOffsetMinutes = Body.Int16(10);
            TimeFlags = Body.Byte(12);
            Comment = mdf.ReadText(Link(1));
        }
    }

    /// <summary>SIBLOCK: source information (ECU, bus, tool...).</summary>
    public class SourceInformationBlock4 : Block4
    {
        public string Name { get; private set; }
        public string Path { get; private set; }
        public string Comment { get; private set; }
        public byte SourceType { get; private set; }
        public byte BusType { get; private set; }
        public byte Flags { get; private set; }

        public SourceInformationBlock4(Mdf4 mdf, long address)
            : base(mdf, address, "SI")
        {
            SourceType = Body.Byte(0);
            BusType = Body.Byte(1);
            Flags = Body.Byte(2);
            Name = mdf.ReadText(Link(0));
            Path = mdf.ReadText(Link(1));
            Comment = mdf.ReadText(Link(2));
        }
    }

    /// <summary>ATBLOCK: attachment (embedded or external file).</summary>
    public class AttachmentBlock4 : Block4
    {
        internal long NextAddress => Link(0);
        public string FileName { get; private set; }
        public string MimeType { get; private set; }
        public string Comment { get; private set; }
        public ushort Flags { get; private set; }
        public ushort CreatorIndex { get; private set; }
        public byte[] Md5 { get; private set; }
        public ulong OriginalSize { get; private set; }
        public ulong EmbeddedSize { get; private set; }

        public bool IsEmbedded => (Flags & 1) != 0;
        public bool IsCompressed => (Flags & 2) != 0;

        public AttachmentBlock4(Mdf4 mdf, long address)
            : base(mdf, address, "AT")
        {
            Flags = Body.UInt16(0);
            CreatorIndex = Body.UInt16(2);
            Md5 = new byte[16];
            Buffer.BlockCopy(Body.Data, 8, Md5, 0, 16);
            OriginalSize = Body.UInt64(24);
            EmbeddedSize = Body.UInt64(32);
            FileName = mdf.ReadText(Link(1));
            MimeType = mdf.ReadText(Link(2));
            Comment = mdf.ReadText(Link(3));
        }

        /// <summary>Returns the (decompressed) embedded data, or null for external attachments.</summary>
        public byte[] GetEmbeddedData()
        {
            if (!IsEmbedded)
                return null;

            var data = new byte[(int)EmbeddedSize];
            Buffer.BlockCopy(Body.Data, 40, data, 0, data.Length);
            return IsCompressed ? Data.DataStream4.Inflate(data, (long)OriginalSize) : data;
        }
    }

    /// <summary>EVBLOCK: event (trigger, marker, recording start/stop...).</summary>
    public class EventBlock4 : Block4
    {
        internal long NextAddress => Link(0);
        public string Name { get; private set; }
        public string Comment { get; private set; }
        public byte EventType { get; private set; }
        public byte SyncType { get; private set; }
        public byte RangeType { get; private set; }
        public byte Cause { get; private set; }
        public byte Flags { get; private set; }
        public long SyncBaseValue { get; private set; }
        public double SyncFactor { get; private set; }

        /// <summary>Synchronization value (e.g. time in seconds) = base value * factor.</summary>
        public double SyncValue => SyncBaseValue * SyncFactor;

        public EventBlock4(Mdf4 mdf, long address)
            : base(mdf, address, "EV")
        {
            EventType = Body.Byte(0);
            SyncType = Body.Byte(1);
            RangeType = Body.Byte(2);
            Cause = Body.Byte(3);
            Flags = Body.Byte(4);
            SyncBaseValue = Body.Int64(16);
            SyncFactor = Body.Double(24);
            Name = mdf.ReadText(Link(3));
            Comment = mdf.ReadText(Link(4));
        }
    }
}
