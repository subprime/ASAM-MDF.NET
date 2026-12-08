using System;
using System.IO;
using System.Linq;
using ASAM.MDF.Libary;
using ASAM.MDF.Libary.Types;
using ASAM.MDF.Tests.Builders;
using Xunit;

namespace ASAM.MDF.Tests
{
    public class Mdf3DataTests
    {
        private static IMdfFile Open(byte[] data) => MdfFile.Open(new MemoryStream(data, writable: false));

        /// <summary>
        /// Sorted file with: time (double), speed (uint16 + linear conversion),
        /// temp (int8 at bit 0 of byte 10), flags (3 bits at bit 3 of byte 10 .. spans), gear (text table).
        /// </summary>
        private static byte[] BuildSortedFile(bool littleEndian)
        {
            var b = new Mdf3Builder(littleEndian: littleEndian);
            var records = new System.Collections.Generic.List<byte>();
            for (int i = 0; i < 4; i++)
            {
                var w = b.W().F64(i * 0.1).U16((ushort)(100 * i)).U8(unchecked((byte)(sbyte)(-2 + i)));
                // byte 11: gear in bits 0..2, flag in bit 3..4
                w.U8((byte)((i & 0x7) | ((i % 4) << 3)));
                records.AddRange(w.ToArray());
            }
            uint data = b.AddRaw(records.ToArray());

            uint linear = b.AddConversion((ushort)ConversionType.Linear, "km/h", b.W().F64(1).F64(0.5), 2);
            uint gearTable = b.AddConversion((ushort)ConversionType.AsamMcd2Table, "",
                b.W().F64(0).Str("N", 32).F64(1).Str("First", 32).F64(2).Str("Second", 32), 3);

            uint cnFlag = b.AddChannel("flag", 3, 2, (ushort)SignalType.UInt, additionalByteOffset: 11);
            uint cnGear = b.AddChannel("gear", 88, 3, (ushort)SignalType.UInt, conversion: gearTable, next: cnFlag);
            uint cnTemp = b.AddChannel("temp", 80, 8, (ushort)SignalType.Int, next: cnGear);
            uint cnSpeed = b.AddChannel("speed", 64, 16, (ushort)SignalType.UInt, conversion: linear, next: cnTemp);
            uint cnTime = b.AddChannel("time", 0, 64, (ushort)SignalType.IEEE754Double, channelType: 1, next: cnSpeed);
            uint cg = b.AddChannelGroup(cnTime, 5, 12, 4);
            uint dg = b.AddDataGroup(cg, 1, data);
            return b.Build(dg, 1);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ReadsSortedData(bool littleEndian)
        {
            using var file = Open(BuildSortedFile(littleEndian));
            var ch = file.Channels.ToDictionary(c => c.Name);

            Assert.Equal(new[] { 0, 0.1, 0.2, 0.30000000000000004 }, ch["time"].ReadPhysical());
            Assert.True(ch["time"].IsMaster);

            Assert.Equal(new object[] { 0UL, 100UL, 200UL, 300UL }, ch["speed"].ReadRaw());
            Assert.Equal(new[] { 1.0, 51, 101, 151 }, ch["speed"].ReadPhysical());
            Assert.Equal("km/h", ch["speed"].Unit);
            Assert.Equal(4, ch["speed"].SampleCount);
            Assert.Equal(ch["time"].ReadPhysical(), ch["speed"].ReadTime());

            Assert.Equal(new[] { -2.0, -1, 0, 1 }, ch["temp"].ReadPhysical());
            Assert.Equal(new[] { "N", "First", "Second", null }, ch["gear"].ReadText());
            Assert.Equal(new[] { 0.0, 1, 2, 3 }, ch["flag"].ReadPhysical());
        }

        [Fact]
        public void ReadsUnsortedDataWithRecordIds()
        {
            foreach (ushort idCount in new ushort[] { 1, 2 })
            {
                var b = new Mdf3Builder();
                var w = b.W();
                // Interleaved: group 1 (record size 2), group 2 (record size 4)
                void Rec1(ushort v) { w.U8(1).U16(v); if (idCount == 2) w.U8(1); }
                void Rec2(float v) { w.U8(2).F32(v); if (idCount == 2) w.U8(2); }
                Rec1(10); Rec2(1.5f); Rec2(2.5f); Rec1(20); Rec1(30);
                uint data = b.AddRaw(w.ToArray());

                uint cn2 = b.AddChannel("b", 0, 32, (ushort)SignalType.IEEE754Float);
                uint cg2 = b.AddChannelGroup(cn2, 1, 4, 2, recordId: 2);
                uint cn1 = b.AddChannel("a", 0, 16, (ushort)SignalType.UInt);
                uint cg1 = b.AddChannelGroup(cn1, 1, 2, 3, recordId: 1, next: cg2);
                uint dg = b.AddDataGroup(cg1, 2, data, numRecordIds: idCount);
                using var file = Open(b.Build(dg, 1));

                Assert.Equal(new[] { 10.0, 20, 30 }, file.Channels.Single(c => c.Name == "a").ReadPhysical());
                Assert.Equal(new[] { 1.5, 2.5 }, file.Channels.Single(c => c.Name == "b").ReadPhysical());
                Assert.Null(file.Channels.Single(c => c.Name == "b").ReadTime());
            }
        }

        [Fact]
        public void HonorsExplicitByteOrderOfSignalType()
        {
            var b = new Mdf3Builder(littleEndian: true);
            uint data = b.AddRaw(new byte[] { 0x12, 0x34, 0x12, 0x34, 0xFF, 0xFE });
            uint cn3 = b.AddChannel("be_int", 32, 16, (ushort)SignalType.IntBigEndian);
            uint cn2 = b.AddChannel("le", 16, 16, (ushort)SignalType.UIntLittleEndian, next: cn3);
            uint cn1 = b.AddChannel("be", 0, 16, (ushort)SignalType.UIntBigEndian, next: cn2);
            uint cg = b.AddChannelGroup(cn1, 3, 6, 1);
            uint dg = b.AddDataGroup(cg, 1, data);
            using var file = Open(b.Build(dg, 1));

            Assert.Equal(0x1234UL, file.Channels[0].ReadRaw()[0]);
            Assert.Equal(0x3412UL, file.Channels[1].ReadRaw()[0]);
            Assert.Equal(-2L, file.Channels[2].ReadRaw()[0]);
        }

        [Fact]
        public void Reads64BitValuesWithBitOffset()
        {
            var b = new Mdf3Builder();
            ulong value = 0xF123456789ABCDEFUL;
            // value shifted left by 4 bits over 9 bytes
            var bytes = new byte[9];
            for (int i = 0; i < 8; i++)
            {
                byte part = (byte)(value >> (8 * i));
                bytes[i] |= (byte)(part << 4);
                bytes[i + 1] |= (byte)(part >> 4);
            }
            uint data = b.AddRaw(bytes);
            uint cn = b.AddChannel("wide", 4, 64, (ushort)SignalType.UInt);
            uint cg = b.AddChannelGroup(cn, 1, 9, 1);
            uint dg = b.AddDataGroup(cg, 1, data);
            using var file = Open(b.Build(dg, 1));
            Assert.Equal(value, file.Channels[0].ReadRaw()[0]);
        }

        [Fact]
        public void ReadsStringAndByteArrayChannels()
        {
            var b = new Mdf3Builder();
            var w = b.W().Str("abc", 8).Bytes(new byte[] { 1, 2 }).Str("xyz", 8).Bytes(new byte[] { 3, 4 });
            uint data = b.AddRaw(w.ToArray());
            uint cn2 = b.AddChannel("bytes", 64, 16, (ushort)SignalType.Bytes);
            uint cn1 = b.AddChannel("text", 0, 64, (ushort)SignalType.String, next: cn2);
            uint cg = b.AddChannelGroup(cn1, 2, 10, 2);
            uint dg = b.AddDataGroup(cg, 1, data);
            using var file = Open(b.Build(dg, 1));

            Assert.Equal(new[] { "abc", "xyz" }, file.Channels[0].ReadText());
            Assert.Equal(new byte[] { 3, 4 }, (byte[])file.Channels[1].ReadRaw()[1]);
            Assert.Throws<InvalidOperationException>(() => file.Channels[0].ReadPhysical());
        }

        [Fact]
        public void OpensFromPath()
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".mdf");
            File.WriteAllBytes(path, BuildSortedFile(true));
            try
            {
                using (var file = MdfFile.Open(path))
                {
                    Assert.Equal(330, file.Version);
                    Assert.Equal(5, file.Channels.Count);
                }
                File.Delete(path); // file handle must be released
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }
    }

    public class Mdf3ConversionTests
    {
        private static ChannelConversionBlock Read(Func<Mdf3Builder, uint> add)
        {
            var b = new Mdf3Builder();
            uint cc = add(b);
            uint cn = b.AddChannel("x", 0, 8, 0, conversion: cc);
            uint cg = b.AddChannelGroup(cn, 1, 1, 0);
            uint dg = b.AddDataGroup(cg, 1, 0);
            var mdf = new Mdf(new MemoryStream(b.Build(dg, 1)));
            return mdf.HDBlock.DataGroups[0].ChannelGroups[0].Channels[0].ChannelConversion;
        }

        private static Mdf3Builder.ParamWriter P(Mdf3Builder b, params double[] values) => new Mdf3Builder.ParamWriter(b, values);

        [Fact]
        public void Linear() =>
            Assert.Equal(7, Read(b => b.AddConversion(0, "", P(b, 1, 2).Writer, 2)).Convert(3));

        [Fact]
        public void TabularInterpolatedAndTabular()
        {
            var interp = Read(b => b.AddConversion(1, "", P(b, 0, 0, 10, 100, 20, 0).Writer, 3));
            Assert.Equal(new[] { 0.0, 50, 100, 50, 0, 0 }, new[] { -5.0, 5, 10, 15, 20, 25 }.Select(interp.Convert).ToArray());

            var tab = Read(b => b.AddConversion(2, "", P(b, 0, 0, 10, 100, 20, 0).Writer, 3));
            Assert.Equal(new[] { 0.0, 0, 100, 100, 0 }, new[] { -5.0, 4, 6, 10, 16 }.Select(tab.Convert).ToArray());
        }

        [Fact]
        public void Polynomial()
        {
            // phys = (P2 - P4*d) / (P3*d - P1) with d = X - P5 - P6
            var cc = Read(b => b.AddConversion(6, "", P(b, -1, 4, 0, -2, 1, 0).Writer, 6));
            // d = X - 1; (4 + 2d) / (0 - (-1)) = 4 + 2d
            Assert.Equal(4 + 2 * (5 - 1), cc.Convert(5));
        }

        [Fact]
        public void ExponentialAndLogarithmic()
        {
            // P4 == 0: exp: ln(((X-P7)*P6 - P3)/P1)/P2 ; log: exp(((X-P7)*P6 - P3)/P1)/P2
            var exp = Read(b => b.AddConversion(7, "", P(b, 1, 1, 0, 0, 0, 1, 0).Writer, 7));
            Assert.Equal(Math.Log(5), exp.Convert(5), 12);
            var log = Read(b => b.AddConversion(8, "", P(b, 1, 1, 0, 0, 0, 1, 0).Writer, 7));
            Assert.Equal(Math.Exp(2), log.Convert(2), 12);

            // P1 == 0: exp: ln((P3/(X-P7) - P6)/P4)/P5
            var exp2 = Read(b => b.AddConversion(7, "", P(b, 0, 0, 10, 1, 1, 0, 0).Writer, 7));
            Assert.Equal(Math.Log(10.0 / 2), exp2.Convert(2), 12);
        }

        [Fact]
        public void Rational()
        {
            var cc = Read(b => b.AddConversion(9, "", P(b, 1, 0, 0, 0, 0, 2).Writer, 6));
            Assert.Equal(4.5, cc.Convert(3));
        }

        [Fact]
        public void Formula()
        {
            var cc = Read(b => b.AddConversion(10, "", b.W().Str("X1 * 3 - 1", 256)));
            Assert.Equal("X1 * 3 - 1", cc.Formula);
            Assert.Equal(8, cc.Convert(3));
        }

        [Fact]
        public void TextRangeTable()
        {
            var cc = Read(b =>
            {
                uint def = b.AddText("default");
                uint low = b.AddText("low");
                uint high = b.AddText("high");
                return b.AddConversion(12, "", b.W()
                    .F64(0).F64(0).U32(def)
                    .F64(0).F64(10).U32(low)
                    .F64(10.5).F64(20).U32(high), 3);
            });
            Assert.True(cc.IsTextConversion);
            Assert.Equal("low", cc.ConvertToText(10));
            Assert.Equal("high", cc.ConvertToText(20));
            Assert.Equal("default", cc.ConvertToText(10.2));
            Assert.Equal("default", cc.ConvertToText(20, isInteger: false));
        }

        [Fact]
        public void OneToOneAndPhysicalRange()
        {
            var cc = Read(b => b.AddConversion(65535, "V", null, 0, rangeValid: true, min: -1, max: 1));
            Assert.Equal(42, cc.Convert(42));
            Assert.True(cc.PhysicalValueRangeValid);
            Assert.Equal(-1, cc.MinPhysicalValue);
            Assert.Equal("V", cc.PhysicalUnit);
        }
    }
}
