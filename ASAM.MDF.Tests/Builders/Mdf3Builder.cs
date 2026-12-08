using System;
using System.IO;
using System.Text;

namespace ASAM.MDF.Tests.Builders
{
    /// <summary>
    /// Builds synthetic MDF 3.x files for tests. Blocks are appended bottom-up (children first)
    /// so links are known when a parent is written. The HDBLOCK is written last into the
    /// reserved space at file position 64.
    /// </summary>
    public sealed class Mdf3Builder
    {
        static Mdf3Builder()
        {
            System.Text.Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }

        private readonly MemoryStream m_Stream = new MemoryStream();

        public bool LittleEndian { get; }
        public ushort Version { get; }
        public ushort CodePage { get; }
        public ushort HeaderBodySize { get; }

        public Mdf3Builder(ushort version = 330, bool littleEndian = true, ushort codePage = 1252)
        {
            Version = version;
            LittleEndian = littleEndian;
            CodePage = codePage;
            HeaderBodySize = version >= 320 ? (ushort)204 : (ushort)160;

            var id = W()
                .Str("MDF     ", 8)
                .Str($"{version / 100}.{version % 100:00}    ", 8)
                .Str("UnitTest", 8)
                .U16(littleEndian ? (ushort)0 : (ushort)1)
                .U16(0)
                .U16(version)
                .U16(codePage)
                .Zeros(32);
            Append(id.ToArray());
            Append(new byte[4 + HeaderBodySize]); // reserved for HD
        }

        public Encoding Encoding => System.Text.Encoding.GetEncoding(CodePage == 0 ? 1252 : CodePage);

        public BlockWriter W() => new BlockWriter(LittleEndian);

        public uint Position => (uint)m_Stream.Length;

        private uint Append(byte[] data)
        {
            uint address = Position;
            m_Stream.Position = m_Stream.Length;
            m_Stream.Write(data, 0, data.Length);
            return address;
        }

        /// <summary>Appends a block with header (identifier + size) and returns its address.</summary>
        public uint AddBlock(string identifier, BlockWriter body)
        {
            var data = body.ToArray();
            var block = W().Str(identifier, 2).U16((ushort)(data.Length + 4)).Bytes(data);
            return Append(block.ToArray());
        }

        /// <summary>Appends raw bytes (e.g. a data block) and returns their address.</summary>
        public uint AddRaw(byte[] data) => Append(data);

        public uint AddText(string text)
        {
            var bytes = Encoding.GetBytes(text);
            return AddBlock("TX", W().Bytes(bytes).U8(0));
        }

        public uint AddChannel(string name, ushort bitOffset, ushort bits, ushort signalType,
            uint next = 0, uint conversion = 0, ushort channelType = 0, uint comment = 0,
            uint longName = 0, uint displayName = 0, ushort additionalByteOffset = 0,
            uint extension = 0, uint dependency = 0, string description = "", int? bodySize = null,
            bool valueRange = false, double min = 0, double max = 0, double sampleRate = 0)
        {
            var w = W()
                .U32(next).U32(conversion).U32(extension).U32(dependency).U32(comment)
                .U16(channelType)
                .Str(name, 32, Encoding)
                .Str(description, 128, Encoding)
                .U16(bitOffset).U16(bits).U16(signalType)
                .U16(valueRange ? (ushort)1 : (ushort)0).F64(min).F64(max)
                .F64(sampleRate)
                .U32(longName).U32(displayName).U16(additionalByteOffset);

            var bytes = w.ToArray();
            int size = bodySize ?? bytes.Length;
            var trimmed = new byte[size];
            Array.Copy(bytes, trimmed, Math.Min(size, bytes.Length));
            return AddBlock("CN", W().Bytes(trimmed));
        }

        public uint AddChannelGroup(uint firstChannel, ushort numChannels, ushort recordSize, uint numRecords,
            ushort recordId = 0, uint next = 0, uint comment = 0, uint sampleReduction = 0)
        {
            return AddBlock("CG", W()
                .U32(next).U32(firstChannel).U32(comment)
                .U16(recordId).U16(numChannels).U16(recordSize).U32(numRecords).U32(sampleReduction));
        }

        public uint AddDataGroup(uint firstChannelGroup, ushort numChannelGroups, uint data,
            ushort numRecordIds = 0, uint next = 0, uint trigger = 0)
        {
            return AddBlock("DG", W()
                .U32(next).U32(firstChannelGroup).U32(trigger).U32(data)
                .U16(numChannelGroups).U16(numRecordIds).U32(0));
        }

        public uint AddConversion(ushort type, string unit, BlockWriter parameters = null, ushort sizeInfo = 0,
            bool rangeValid = false, double min = 0, double max = 0)
        {
            var w = W().U16(rangeValid ? (ushort)1 : (ushort)0).F64(min).F64(max)
                .Str(unit, 20, Encoding).U16(type).U16(sizeInfo);
            if (parameters != null)
                w.Bytes(parameters.ToArray());
            return AddBlock("CC", w);
        }

        /// <summary>Helper to write a list of doubles as conversion parameters.</summary>
        public sealed class ParamWriter
        {
            public BlockWriter Writer { get; }

            public ParamWriter(Mdf3Builder builder, double[] values)
            {
                Writer = builder.W();
                foreach (var v in values)
                    Writer.F64(v);
            }
        }

        /// <summary>Writes the HD block and returns the complete file.</summary>
        public byte[] Build(uint firstDataGroup = 0, ushort numDataGroups = 0, uint fileComment = 0, uint program = 0,
            string date = "24:12:2020", string time = "13:14:15", string author = "Author",
            string organization = "Org", string project = "Project", string subject = "Subject",
            ulong timeStamp = 0, short utcOffset = 0, ushort timeQuality = 0, string timer = "Local PC Reference Time")
        {
            var w = W()
                .U32(firstDataGroup).U32(fileComment).U32(program).U16(numDataGroups)
                .Str(date, 10).Str(time, 8)
                .Str(author, 32, Encoding).Str(organization, 32, Encoding)
                .Str(project, 32, Encoding).Str(subject, 32, Encoding);
            if (Version >= 320)
                w.U64(timeStamp).I16(utcOffset).U16(timeQuality).Str(timer, 32, Encoding);

            var hd = W().Str("HD", 2).U16((ushort)(w.Length + 4)).Bytes(w.ToArray()).ToArray();
            m_Stream.Position = 64;
            m_Stream.Write(hd, 0, hd.Length);
            return m_Stream.ToArray();
        }
    }
}
