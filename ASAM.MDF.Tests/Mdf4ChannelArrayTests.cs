using System;
using System.IO;
using System.Linq;
using ASAM.MDF.Libary;
using ASAM.MDF.Libary.V4;
using ASAM.MDF.Tests.Builders;
using Xunit;

namespace ASAM.MDF.Tests
{
    public class Mdf4ChannelArrayTests
    {
        private static Mdf4 Open(byte[] data) => (Mdf4)MdfFile.Open(new MemoryStream(data, writable: false));
        private static BlockWriter W() => Mdf4Builder.W();

        /// <summary>
        /// 3 records: [time f64][map: 2 x 3 int16 at byte 8][inval byte]. Element (i, j) holds
        /// r * 100 + i * 10 + j in storage order given by <paramref name="inverse"/>.
        /// </summary>
        private static Mdf4 BuildCnTemplate(bool inverse, out ChannelBlock4 map)
        {
            var b = new Mdf4Builder(410);
            var w = W();
            for (int r = 0; r < 3; r++)
            {
                w.F64(r * 0.1);
                for (int k = 0; k < 6; k++)
                {
                    int i = inverse ? k % 2 : k / 3;
                    int j = inverse ? k / 2 : k % 3;
                    w.I16((short)(r * 100 + i * 10 + j));
                }
                w.U8((byte)(r == 1 ? 1 << 4 : 0)); // record 1: element with linear index 4 invalid
            }
            long dt = b.AddDT(w.ToArray());

            long ca = b.AddChannelArray(new long[] { 2, 3 }, flags: inverse ? ChannelArrayBlock4.FlagInverseLayout : 0,
                byteOffsetBase: 2, invalBitBase: 1);
            long cc = b.AddConversion(1, new double[] { 0, 2 });
            long cn = b.AddChannel("map", 2, 8, 16, conversion: cc, flags: 2, unit: b.AddText("Nm"));
            long time = b.AddChannel("t", 4, 0, 64, channelType: 2, syncType: 1, next: cn);
            long cg = b.AddChannelGroup(time, 3, 20, 1);
            long dg = b.AddDataGroup(cg, dt);

            // Patch the composition link of "map" to the CA block.
            var bytes = b.Build(dg);
            BitConverter.GetBytes(ca).CopyTo(bytes, cn + 24 + 8);
            var file = Open(bytes);
            map = file.Channels.OfType<ChannelBlock4>().Single(c => c.Name == "map");
            return file;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReadsCnTemplateArrayElements(bool inverse)
        {
            using var file = BuildCnTemplate(inverse, out var map);

            Assert.NotNull(map.Array);
            Assert.Equal(ChannelArrayStorage.CnTemplate, map.Array.Storage);
            Assert.Equal(new long[] { 2, 3 }, map.Array.DimensionSizes);
            Assert.Equal(6, map.Array.ElementCount);

            Assert.Equal(new[] { "t", "map", "map[0][0]", "map[0][1]", "map[0][2]", "map[1][0]", "map[1][1]", "map[1][2]" },
                file.Channels.Select(c => c.Name));

            foreach (var element in map.ArrayElements)
            {
                long i = element.Index[0], j = element.Index[1];
                double[] values = element.ReadPhysical();
                Assert.Equal(3, element.SampleCount);
                Assert.Equal("Nm", element.Unit);
                for (int r = 0; r < 3; r++)
                {
                    bool invalid = r == 1 && element.LinearIndex == 4;
                    double expected = invalid ? double.NaN : 2 * (r * 100 + i * 10 + j);
                    Assert.Equal(expected, values[r]);
                }
                Assert.Equal(new[] { 0, 0.1, 0.2 }, element.ReadTime());
            }

            var e12 = map.GetArrayElement(1, 2);
            Assert.Equal("map[1][2]", e12.Name);
            Assert.Equal(5, e12.LinearIndex); // row oriented: 1 * 3 + 2, column oriented: 2 * 2 + 1
            Assert.Equal(new object[] { 12L, 112L, 212L }, e12.ReadRaw());
            Assert.Equal(inverse ? 1 : 3, map.GetArrayElement(1, 0).LinearIndex);
            Assert.Throws<ArgumentOutOfRangeException>(() => map.GetArrayElement(2, 0));
        }

        [Fact]
        public void ParsesFixedAxesAndAxisConversions()
        {
            var b = new Mdf4Builder(410);
            long axisCc = b.AddConversion(1, new double[] { 0, 10 });
            long ca = b.AddChannelArray(new long[] { 2, 3 }, type: 2,
                flags: ChannelArrayBlock4.FlagAxis | ChannelArrayBlock4.FlagFixedAxis,
                byteOffsetBase: 1, axisValues: new double[] { 1, 2, 5, 6, 7 }, links: new[] { axisCc, 0L });
            long cn = b.AddChannel("lut", 0, 0, 8, composition: ca);
            long cg = b.AddChannelGroup(cn, 1, 6);
            long dg = b.AddDataGroup(cg, b.AddDT(new byte[] { 1, 2, 3, 4, 5, 6 }));
            using var file = Open(b.Build(dg));

            var lut = (ChannelBlock4)file.Channels[0];
            Assert.Equal(ChannelArrayType.LookUp, lut.Array.ArrayType);
            Assert.Equal(new[] { 1.0, 2 }, lut.Array.AxisValues[0]);
            Assert.Equal(new[] { 5.0, 6, 7 }, lut.Array.AxisValues[1]);
            Assert.Equal(10, lut.Array.AxisConversions[0].Convert(1));
            Assert.Null(lut.Array.AxisConversions[1]);
            Assert.Empty(lut.Array.Axes);
            Assert.Equal(new[] { 1.0, 2, 3, 4, 5, 6 }, lut.ArrayElements.Select(e => e.ReadPhysical()[0]));
        }

        [Fact]
        public void ReadsDgTemplateElementsFromTheirOwnDataBlocks()
        {
            var b = new Mdf4Builder(410);
            long dt0 = b.AddDT(W().F64(0).U16(10).F64(1).U16(11).ToArray());
            long dt1 = b.AddDT(W().F64(5).U16(20).F64(6).U16(21).F64(7).U16(22).ToArray());
            long ca = b.AddChannelArray(new long[] { 2 }, storage: 2, cycleCounts: new ulong[] { 2, 3 }, links: new[] { dt0, dt1 });
            long value = b.AddChannel("v", 0, 8, 16, composition: ca);
            long time = b.AddChannel("t", 4, 0, 64, channelType: 2, syncType: 1, next: value);
            long cg = b.AddChannelGroup(time, 2, 10);
            long dg = b.AddDataGroup(cg, dt0);
            using var file = Open(b.Build(dg));

            var v = (ChannelBlock4)file.Channels.Single(c => c.Name == "v");
            var e0 = v.ArrayElements[0];
            var e1 = v.ArrayElements[1];
            Assert.Equal(2, e0.SampleCount);
            Assert.Equal(3, e1.SampleCount);
            Assert.Equal(new[] { 10.0, 11 }, e0.ReadPhysical());
            Assert.Equal(new[] { 20.0, 21, 22 }, e1.ReadPhysical());
            Assert.Equal(new[] { 0.0, 1 }, e0.ReadTime());
            Assert.Equal(new[] { 5.0, 6, 7 }, e1.ReadTime());
            Assert.Contains(file.Channels, c => c.Name == "v[1]");
        }

        [Fact]
        public void CgTemplateIsReportedAsNotSupported()
        {
            var b = new Mdf4Builder(410);
            long ca = b.AddChannelArray(new long[] { 2 }, storage: 1, cycleCounts: new ulong[] { 1, 1 });
            long cn = b.AddChannel("v", 0, 0, 8, composition: ca);
            long cg = b.AddChannelGroup(cn, 1, 1);
            long dg = b.AddDataGroup(cg, b.AddDT(new byte[] { 1 }));
            using var file = Open(b.Build(dg));

            var v = (ChannelBlock4)Assert.Single(file.Channels);
            Assert.Equal(ChannelArrayStorage.CgTemplate, v.Array.Storage);
            Assert.Equal(new ulong[] { 1, 1 }, v.Array.CycleCounts);
            Assert.Throws<NotSupportedException>(() => v.ArrayElements[0].ReadPhysical());
        }

        [Fact]
        public void RejectsArrayWithoutDimensions()
        {
            var b = new Mdf4Builder(410);
            long ca = b.AddChannelArray(new long[0]);
            long cn = b.AddChannel("v", 0, 0, 8, composition: ca);
            long cg = b.AddChannelGroup(cn, 0, 1);
            long dg = b.AddDataGroup(cg, 0);
            Assert.Throws<FormatException>(() => Open(b.Build(dg)).Channels.Count);
        }
    }
}
