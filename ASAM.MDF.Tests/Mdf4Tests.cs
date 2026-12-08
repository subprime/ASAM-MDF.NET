using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using ASAM.MDF.Libary;
using ASAM.MDF.Libary.V4;
using ASAM.MDF.Tests.Builders;
using Xunit;

namespace ASAM.MDF.Tests
{
    public class Mdf4Tests
    {
        private static Mdf4 Open(byte[] data) => (Mdf4)MdfFile.Open(new MemoryStream(data, writable: false));
        private static BlockWriter W() => Mdf4Builder.W();

        /// <summary>Records: [time f64][speed i16][bits u8: gear 0..2, flag 3][inval u8]</summary>
        private static byte[] Records(int count)
        {
            var w = W();
            for (int i = 0; i < count; i++)
                w.F64(i * 0.5).I16((short)(i * 10 - 20)).U8((byte)((i % 8) | ((i & 1) << 3))).U8((byte)(i == 2 ? 1 : 0));
            return w.ToArray();
        }

        private static long AddStandardGroup(Mdf4Builder b, long data, ulong cycles)
        {
            long unit = b.AddText("km/h");
            long linear = b.AddConversion(1, new double[] { 1, 0.5 });
            long flag = b.AddChannel("flag", 0, 10, 1, bitOffset: 3);
            long gear = b.AddChannel("gear", 0, 10, 3, next: flag);
            long speed = b.AddChannel("speed", 2, 8, 16, next: gear, conversion: linear, unit: unit, flags: 2, invalBitPos: 0);
            long time = b.AddChannel("time", 4, 0, 64, channelType: 2, syncType: 1, next: speed, unit: b.AddText("s"));
            long cg = b.AddChannelGroup(time, cycles, 11, 1, acqName: b.AddText("acq"));
            return b.AddDataGroup(cg, data);
        }

        private static void AssertStandardValues(IMdfFile file, int count)
        {
            var ch = file.Channels.ToDictionary(c => c.Name);
            Assert.Equal(Enumerable.Range(0, count).Select(i => i * 0.5).ToArray(), ch["time"].ReadPhysical());
            Assert.True(ch["time"].IsMaster);
            Assert.Equal("s", ch["time"].Unit);

            var expectedSpeed = Enumerable.Range(0, count).Select(i => i == 2 ? double.NaN : 1 + 0.5 * (i * 10 - 20)).ToArray();
            Assert.Equal(expectedSpeed, ch["speed"].ReadPhysical());
            Assert.Null(ch["speed"].ReadRaw()[2]);
            Assert.Equal(-20L, ch["speed"].ReadRaw()[0]);
            Assert.Equal("km/h", ch["speed"].Unit);
            Assert.Equal(ch["time"].ReadPhysical(), ch["speed"].ReadTime());

            Assert.Equal(Enumerable.Range(0, count).Select(i => (double)(i % 8)).ToArray(), ch["gear"].ReadPhysical());
            Assert.Equal(Enumerable.Range(0, count).Select(i => (double)(i & 1)).ToArray(), ch["flag"].ReadPhysical());
        }

        [Fact]
        public void ReadsSortedDataBlock()
        {
            var b = new Mdf4Builder();
            long dt = b.AddDT(Records(5));
            long dg = AddStandardGroup(b, dt, 5);
            using var file = Open(b.Build(dg));

            Assert.Equal(410, ((IMdfFile)file).Version);
            Assert.True(file.IsFinalized);
            AssertStandardValues(file, 5);
            Assert.Equal("acq", file.Header.DataGroups[0].ChannelGroups[0].AcquisitionName);
        }

        [Fact]
        public void ReadsDataListWithRecordsSpanningBlocks()
        {
            var b = new Mdf4Builder();
            byte[] data = Records(7);
            long dt1 = b.AddDT(data.Take(17).ToArray());
            long dt2 = b.AddDT(data.Skip(17).Take(30).ToArray());
            long dt3 = b.AddDT(data.Skip(47).ToArray());
            long dl2 = b.AddDL(new[] { dt3 });
            long dl1 = b.AddDL(new[] { dt1, dt2 }, next: dl2);
            long dg = AddStandardGroup(b, dl1, 7);
            using var file = Open(b.Build(dg));
            AssertStandardValues(file, 7);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(12)]
        public void ReadsCompressedBlocksInHeaderList(int transposeColumns)
        {
            var b = new Mdf4Builder();
            byte[] data = Records(9);
            long dz1 = b.AddDZ(data.Take(60).ToArray(), transposeColumns: transposeColumns);
            long dz2 = b.AddDZ(data.Skip(60).ToArray(), transposeColumns: transposeColumns);
            long dl = b.AddDL(new[] { dz1, dz2 });
            long hl = b.AddHL(dl);
            long dg = AddStandardGroup(b, hl, 9);
            using var file = Open(b.Build(dg));
            AssertStandardValues(file, 9);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(8)]
        public void ReadsUnsortedDataWithVlsdChannelGroup(byte idSize)
        {
            var b = new Mdf4Builder();
            var w = W();
            void Id(ulong id) { for (int i = 0; i < idSize; i++) w.U8((byte)(id >> (8 * i))); }
            void Fixed(ushort v) { Id(1); w.U16(v).U64(0); }
            void Vlsd(string s) { var bytes = Encoding.UTF8.GetBytes(s); Id(2); w.U32((uint)bytes.Length).Bytes(bytes); }
            Fixed(7); Vlsd("hello"); Fixed(8); Vlsd("wörld"); Fixed(9); Vlsd("");
            long dt = b.AddDT(w.ToArray());

            long vlsdCg = b.AddVlsdChannelGroup(3, 11, recordId: 2);
            long text = b.AddChannel("text", 7, 2, 64, channelType: 1, signalData: vlsdCg);
            long counter = b.AddChannel("counter", 0, 0, 16, next: text);
            long cg = b.AddChannelGroup(counter, 3, 10, recordId: 1, next: vlsdCg);
            long dg = b.AddDataGroup(cg, dt, recordIdSize: idSize);
            using var file = Open(b.Build(dg));

            Assert.Equal(2, file.Channels.Count);
            Assert.Equal(new[] { 7.0, 8, 9 }, file.Channels[0].ReadPhysical());
            Assert.Equal(new[] { "hello", "wörld", "" }, file.Channels[1].ReadText());
            Assert.Null(file.Channels[1].ReadTime());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReadsVlsdSignalData(bool compressed)
        {
            var b = new Mdf4Builder();
            var values = new[] { "abc", "Grüße", "x" }.Select(s => Encoding.Unicode.GetBytes(s)).ToArray();
            var sd = W();
            var offsets = new ulong[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                offsets[i] = (ulong)sd.Length;
                sd.U32((uint)values[i].Length).Bytes(values[i]);
            }
            long sdBlock = compressed ? b.AddDZ(sd.ToArray(), "SD") : b.AddBlock("SD", null, sd.ToArray());

            var rec = W();
            foreach (var o in offsets)
                rec.U64(o);
            long dt = b.AddDT(rec.ToArray());
            long cn = b.AddChannel("name", 8, 0, 64, channelType: 1, signalData: sdBlock);
            long cg = b.AddChannelGroup(cn, 3, 8);
            long dg = b.AddDataGroup(cg, dt);
            using var file = Open(b.Build(dg));

            Assert.Equal(new[] { "abc", "Grüße", "x" }, file.Channels[0].ReadText());
        }

        [Fact]
        public void ReadsVirtualMasterAndFixedStrings()
        {
            var b = new Mdf4Builder();
            long dt = b.AddDT(W().Str("ab", 4).Str("cdef", 4).Str("g", 4).ToArray());
            long conv = b.AddConversion(1, new double[] { 0, 0.01 });
            long str = b.AddChannel("str", 6, 0, 32);
            long master = b.AddChannel("t", 0, 0, 0, channelType: 3, syncType: 1, conversion: conv, next: str);
            long cg = b.AddChannelGroup(master, 3, 4);
            long dg = b.AddDataGroup(cg, dt);
            using var file = Open(b.Build(dg));

            Assert.Equal(new[] { 0, 0.01, 0.02 }, file.Channels[0].ReadPhysical());
            Assert.Equal(new[] { "ab", "cdef", "g" }, file.Channels[1].ReadText());
            Assert.Equal(new[] { 0, 0.01, 0.02 }, file.Channels[1].ReadTime());
        }

        [Fact]
        public void UnfinalizedFileReadsUntilEndOfData()
        {
            var b = new Mdf4Builder(finalized: false);
            long dt = b.AddDT(W().U16(1).U16(2).U16(3).ToArray());
            long cn = b.AddChannel("x", 0, 0, 16);
            long cg = b.AddChannelGroup(cn, 0, 2);
            long dg = b.AddDataGroup(cg, dt);
            using var file = Open(b.Build(dg));

            Assert.False(file.IsFinalized);
            Assert.Equal(new[] { 1.0, 2, 3 }, file.Channels[0].ReadPhysical());
        }

        /// <summary>
        /// Layout of a CAN bus logger (e.g. CANedge): unfinalized file with invalid cycle counters
        /// (flag bit 0) and an open last DT block (flag bit 2), unsorted data with a structure channel
        /// "CAN_DataFrame" whose members address bits of the record, payload in a VLSD channel group,
        /// and a partially written record at the end of the file.
        /// </summary>
        [Fact]
        public void ReadsUnfinalizedBusLoggingFileWithStructureChannels()
        {
            var b = new Mdf4Builder(411, finalized: false, unfinalizedFlags: 0x25);

            long vlsdGroup = b.AddVlsdChannelGroup(0, 0, recordId: 2);
            long dataBytes = b.AddChannel("CAN_DataFrame.DataBytes", 10, 12, 64, channelType: 1, signalData: vlsdGroup);
            long dlc = b.AddChannel("CAN_DataFrame.DLC", 0, 12, 4, bitOffset: 4, next: dataBytes);
            long ide = b.AddChannel("CAN_DataFrame.IDE", 0, 8, 1, next: dlc);
            long id = b.AddChannel("CAN_DataFrame.ID", 0, 8, 29, bitOffset: 3, next: ide);
            long bus = b.AddChannel("CAN_DataFrame.BusChannel", 0, 0, 0, channelType: 6, next: id,
                conversion: b.AddConversion(1, new double[] { 2, 0 }));
            long frame = b.AddChannel("CAN_DataFrame", 10, 8, 64, composition: bus);
            long time = b.AddChannel("Timestamp", 4, 0, 64, channelType: 2, syncType: 1, next: frame);
            long cg = b.AddChannelGroup(time, 0, 20, recordId: 1, next: vlsdGroup, flags: 6);
            long dg = b.AddDataGroup(cg, 0, recordIdSize: 1);

            var data = W();
            void Frame(double t, uint canId, bool ide, byte[] payload)
            {
                uint word = (canId << 3) | (ide ? 1u : 0u);
                data.U8(1).F64(t).U32(word).U8((byte)(payload.Length << 4)).Zeros(7);
                data.U8(2).U32((uint)payload.Length).Bytes(payload);
            }
            Frame(0.5, 0x18FEF100, true, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
            Frame(1.25, 0x123, false, new byte[] { 0xAA, 0xBB });
            data.U8(1).F64(2.0).U8(0xFF); // truncated record: logger stopped while writing

            byte[] bytes = b.Build(dg);
            // Patch the DG data link to the open DT block appended at the end.
            var builder = new MemoryStream();
            builder.Write(bytes, 0, bytes.Length);
            long dt = builder.Length;
            byte[] header = W().Str("##DT", 4).Zeros(4).U64(24).U64(0).ToArray();
            builder.Write(header, 0, header.Length);
            byte[] payloadBytes = data.ToArray();
            builder.Write(payloadBytes, 0, payloadBytes.Length);
            byte[] file = builder.ToArray();
            BitConverter.GetBytes(dt).CopyTo(file, dg + 24 + 2 * 8);

            using var mdf = Open(file);
            Assert.False(mdf.IsFinalized);

            var names = mdf.Channels.Select(c => c.Name).ToArray();
            Assert.Equal(new[] { "Timestamp", "CAN_DataFrame", "CAN_DataFrame.BusChannel", "CAN_DataFrame.ID",
                "CAN_DataFrame.IDE", "CAN_DataFrame.DLC", "CAN_DataFrame.DataBytes" }, names);

            var ch = mdf.Channels.Cast<ChannelBlock4>().ToDictionary(c => c.Name);
            Assert.Equal(5, ch["CAN_DataFrame"].Components.Count);
            Assert.Same(ch["CAN_DataFrame"], ch["CAN_DataFrame.ID"].Parent);

            Assert.Equal(2, ch["Timestamp"].SampleCount);
            Assert.Equal(2, ch["CAN_DataFrame.ID"].SampleCount);
            Assert.Equal(new[] { 0.5, 1.25 }, ch["Timestamp"].ReadPhysical());
            Assert.Equal(new[] { 0.5, 1.25 }, ch["CAN_DataFrame.ID"].ReadTime());
            Assert.Equal(new[] { (double)0x18FEF100, 0x123 }, ch["CAN_DataFrame.ID"].ReadPhysical());
            Assert.Equal(new[] { 1.0, 0 }, ch["CAN_DataFrame.IDE"].ReadPhysical());
            Assert.Equal(new[] { 8.0, 2 }, ch["CAN_DataFrame.DLC"].ReadPhysical());
            Assert.Equal(new[] { 2.0, 2 }, ch["CAN_DataFrame.BusChannel"].ReadPhysical());

            var payloads = ch["CAN_DataFrame.DataBytes"].ReadRaw();
            Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, (byte[])payloads[0]);
            Assert.Equal(new byte[] { 0xAA, 0xBB }, (byte[])payloads[1]);
        }

        [Fact]
        public void OpenLastDataBlockOfSortedUnfinalizedFileRunsToEndOfFile()
        {
            var b = new Mdf4Builder(finalized: false, unfinalizedFlags: 0x05);
            long cn = b.AddChannel("x", 0, 0, 16);
            long cg = b.AddChannelGroup(cn, 0, 2);
            long dg = b.AddDataGroup(cg, 0);
            byte[] bytes = b.Build(dg);

            var file = new MemoryStream();
            file.Write(bytes, 0, bytes.Length);
            long dt = file.Length;
            byte[] block = W().Str("##DT", 4).Zeros(4).U64(24).U64(0).U16(7).U16(8).U16(9).U8(1).ToArray();
            file.Write(block, 0, block.Length);
            byte[] data = file.ToArray();
            BitConverter.GetBytes(dt).CopyTo(data, dg + 24 + 2 * 8);

            using var mdf = Open(data);
            Assert.Equal(3, mdf.Channels[0].SampleCount);
            Assert.Equal(new[] { 7.0, 8, 9 }, mdf.Channels[0].ReadPhysical());
        }

        [Fact]
        public void FinalizedFileStillRejectsUnknownRecordIds()
        {
            var b = new Mdf4Builder();
            long dt = b.AddDT(W().U8(1).U16(5).U8(9).U16(6).ToArray());
            long cn = b.AddChannel("x", 0, 0, 16);
            long cg = b.AddChannelGroup(cn, 2, 2, recordId: 1);
            long dg = b.AddDataGroup(cg, dt, recordIdSize: 1);
            using var mdf = Open(b.Build(dg));
            Assert.Throws<FormatException>(() => mdf.Channels[0].ReadPhysical());
        }

        [Fact]
        public void ReadsHeaderMetadataHistoryAttachmentsAndEvents()
        {
            var b = new Mdf4Builder();
            long hdComment = b.AddMetadata(
                "<HDcomment><TX>Test drive</TX><common_properties><e name=\"author\">Jane</e></common_properties></HDcomment>");
            long fh = b.AddBlock("FH", new[] { 0L, b.AddMetadata("<FHcomment><TX>created</TX></FHcomment>") },
                W().U64(123).I16(60).I16(0).U8(0).Zeros(3).ToArray());

            byte[] payload = Encoding.ASCII.GetBytes("attachment payload");
            byte[] zipped;
            using (var ms = new MemoryStream())
            {
                using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true))
                    z.Write(payload, 0, payload.Length);
                zipped = ms.ToArray();
            }
            long at = b.AddBlock("AT", new[] { 0L, b.AddText("file.txt"), b.AddText("text/plain"), 0 },
                W().U16(3).U16(0).Zeros(4).Zeros(16).U64((ulong)payload.Length).U64((ulong)zipped.Length).Bytes(zipped).ToArray());

            long ev = b.AddBlock("EV", new[] { 0L, 0, 0, b.AddText("marker"), 0 },
                W().U8(2).U8(1).U8(0).U8(1).U8(0).Zeros(3).U32(0).U16(0).U16(0).I64(150).F64(0.01).ToArray());

            using var file = Open(b.Build(comment: hdComment, fileHistory: fh, attachment: at, events: ev,
                startTimeNs: 1_600_000_000_000_000_000UL));

            IMdfFile generic = file;
            Assert.Equal("Test drive", generic.Comment);
            Assert.Equal("Jane", generic.Author);
            Assert.Equal(new DateTime(2020, 9, 13, 12, 26, 40, DateTimeKind.Utc), generic.StartTime);
            Assert.Empty(generic.Channels);

            var history = Assert.Single(file.Header.FileHistory);
            Assert.Equal("created", history.Comment);
            Assert.Equal(123UL, history.TimeNs);

            var attachment = Assert.Single(file.Header.Attachments);
            Assert.Equal("file.txt", attachment.FileName);
            Assert.Equal("text/plain", attachment.MimeType);
            Assert.Equal(payload, attachment.GetEmbeddedData());

            var evt = Assert.Single(file.Header.Events);
            Assert.Equal("marker", evt.Name);
            Assert.Equal(1.5, evt.SyncValue, 9);
        }

        [Fact]
        public void DetectsVersionsAndRejectsGarbage()
        {
            var v3 = new Mdf3Builder(littleEndian: false).Build();
            Assert.Equal(330, MdfFile.GetVersion(new MemoryStream(v3)));
            Assert.IsType<Mdf>(MdfFile.Open(new MemoryStream(v3)));

            var v4 = new Mdf4Builder(420).Build();
            Assert.Equal(420, MdfFile.GetVersion(new MemoryStream(v4)));
            Assert.IsType<Mdf4>(MdfFile.Open(new MemoryStream(v4)));
            Assert.Throws<NotSupportedException>(() => new Mdf(new MemoryStream(v4)));

            Assert.Throws<FormatException>(() => MdfFile.Open(new MemoryStream(new byte[100])));
        }

        [Fact]
        public void RejectsWrongBlockType()
        {
            var b = new Mdf4Builder();
            long tx = b.AddText("not a DG");
            Assert.Throws<FormatException>(() => Open(b.Build(tx)));
        }
    }

    public class Mdf4ConversionTests
    {
        private static ChannelConversionBlock4 Read(Func<Mdf4Builder, long> add)
        {
            var b = new Mdf4Builder();
            long cc = add(b);
            long cn = b.AddChannel("x", 0, 0, 8, conversion: cc);
            long cg = b.AddChannelGroup(cn, 0, 1);
            long dg = b.AddDataGroup(cg, 0);
            var file = new Mdf4(new MemoryStream(b.Build(dg)));
            return file.Header.DataGroups[0].ChannelGroups[0].Channels[0].Conversion;
        }

        [Fact]
        public void Rational() =>
            Assert.Equal(4.5, Read(b => b.AddConversion(2, new double[] { 1, 0, 0, 0, 0, 2 })).Convert(3));

        [Fact]
        public void Algebraic()
        {
            var cc = Read(b => b.AddConversion(3, null, new[] { b.AddText("X * 2 + 1") }, unit: b.AddText("V")));
            Assert.Equal("X * 2 + 1", cc.Formula);
            Assert.Equal("V", cc.Unit);
            Assert.Equal(7, cc.Convert(3));
        }

        [Fact]
        public void ValueToValueTables()
        {
            var interp = Read(b => b.AddConversion(4, new double[] { 0, 0, 10, 100 }));
            Assert.Equal(50, interp.Convert(5));
            Assert.Equal(100, interp.Convert(20));
            var nearest = Read(b => b.AddConversion(5, new double[] { 0, 0, 10, 100 }));
            Assert.Equal(0, nearest.Convert(4));
            Assert.Equal(100, nearest.Convert(6));
        }

        [Fact]
        public void ValueRangeToValue()
        {
            var cc = Read(b => b.AddConversion(6, new double[] { 0, 9, 1, 10, 19, 2, -1 }));
            Assert.Equal(1, cc.Convert(5));
            Assert.Equal(2, cc.Convert(10));
            Assert.Equal(-1, cc.Convert(30));
        }

        [Fact]
        public void ValueToTextWithNestedConversionAndDefault()
        {
            var cc = Read(b =>
            {
                long nested = b.AddConversion(1, new double[] { 0, 2 });
                return b.AddConversion(7, new double[] { 1, 2 }, new[] { b.AddText("one"), nested, b.AddText("other") });
            });
            Assert.True(cc.IsTextConversion);
            Assert.Equal("one", cc.ConvertToText(1));
            Assert.Equal("4", cc.ConvertToText(2));
            Assert.Equal("other", cc.ConvertToText(3));
        }

        [Fact]
        public void ValueRangeToText()
        {
            var cc = Read(b => b.AddConversion(8, new double[] { 0, 10, 20, 30 },
                new[] { b.AddText("low"), b.AddText("high"), 0 }));
            Assert.Equal("low", cc.ConvertToText(10));
            Assert.Equal("high", cc.ConvertToText(25));
            Assert.Null(cc.ConvertToText(15));
            Assert.Null(cc.ConvertToText(10, isInteger: false));
        }

        [Fact]
        public void TextToValueAndTextToText()
        {
            var t2v = Read(b => b.AddConversion(9, new double[] { 1, 2, -1 }, new[] { b.AddText("on"), b.AddText("off") }));
            Assert.Equal(1, t2v.ConvertText("on"));
            Assert.Equal(-1, t2v.ConvertText("unknown"));

            var t2t = Read(b => b.AddConversion(10, null, new[] { b.AddText("a"), b.AddText("A"), b.AddText("b"), b.AddText("B"), 0 }));
            Assert.Equal("B", t2t.ConvertTextToText("b"));
            Assert.Equal("z", t2t.ConvertTextToText("z"));
        }

        [Fact]
        public void BitfieldTextTable()
        {
            var cc = Read(b =>
            {
                long low = b.AddConversion(7, new double[] { 0, 1 }, new[] { b.AddText("off"), b.AddText("on"), 0 }, name: b.AddText("LowBit"));
                long high = b.AddConversion(7, new double[] { 2 }, new[] { b.AddText("set"), 0 }, name: b.AddText("HighBit"));
                return b.AddConversion(11,
                    new[] { BitConverter.Int64BitsToDouble(1), BitConverter.Int64BitsToDouble(2) }, new[] { low, high });
            });
            Assert.Equal("LowBit = on|HighBit = set", cc.ConvertToText(3));
            Assert.Equal("LowBit = off", cc.ConvertToText(0));
        }
    }
}
