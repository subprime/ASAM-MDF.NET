using System;
using System.IO;
using System.Linq;
using System.Numerics;
using ASAM.MDF.Libary;
using ASAM.MDF.Libary.Data;
using ASAM.MDF.Libary.V4;
using ASAM.MDF.Tests.Builders;
using Xunit;

namespace ASAM.MDF.Tests
{
    public class Mdf4ComplexTests
    {
        private static Mdf4 Open(byte[] data) => (Mdf4)MdfFile.Open(new MemoryStream(data, writable: false));
        private static BlockWriter W() => Mdf4Builder.W();
        private static BlockWriter BE() => new BlockWriter(false);

        /// <summary>
        /// Records: [c128 LE: 2 x f64][c64 BE: 2 x f32][c32 LE: 2 x f16][h f16 LE][inval u8] = 16 + 8 + 4 + 2 + 1 bytes.
        /// </summary>
        private static Mdf4 Build()
        {
            var b = new Mdf4Builder(420);
            var w = W();
            w.F64(1.5).F64(-2).Bytes(BE().F32(3).F32(4).ToArray()).U16(0x3C00).U16(0xC000).U16(0x7BFF).U8(0);
            w.F64(0).F64(0.25).Bytes(BE().F32(-1).F32(0).ToArray()).U16(0x3800).U16(0x0001).U16(0x7C00).U8(1);
            long dt = b.AddDT(w.ToArray());

            long half = b.AddChannel("h", 4, 28, 16);
            long c32 = b.AddChannel("c32", 15, 24, 32, next: half);
            long c64 = b.AddChannel("c64", 16, 16, 64, next: c32, conversion: b.AddConversion(1, new double[] { 1, 2 }));
            long c128 = b.AddChannel("c128", 15, 0, 128, next: c64, flags: 2, invalBitPos: 0);
            long cg = b.AddChannelGroup(c128, 2, 30, 1);
            long dg = b.AddDataGroup(cg, dt);
            return Open(b.Build(dg));
        }

        [Fact]
        public void ReadsComplexChannelsOfAllSizesAndByteOrders()
        {
            using var file = Build();
            var ch = file.Channels.Cast<ChannelBlock4>().ToDictionary(c => c.Name);

            var c128 = ch["c128"].ReadComplex();
            Assert.Equal(new Complex(1.5, -2), c128[0]);
            Assert.True(double.IsNaN(c128[1].Real) && double.IsNaN(c128[1].Imaginary)); // invalidation bit set
            Assert.Equal(new object[] { new Complex(1.5, -2), null }, ch["c128"].ReadRaw());

            // Linear conversion 1 + 2x applied to both parts.
            Assert.Equal(new[] { new Complex(7, 9), new Complex(-1, 1) }, ch["c64"].ReadComplex());
            Assert.Equal(new object[] { new Complex(3, 4), new Complex(-1, 0) }, ch["c64"].ReadRaw());

            Assert.Equal(new[] { new Complex(1, -2), new Complex(0.5, Math.Pow(2, -24)) }, ch["c32"].ReadComplex());
        }

        [Fact]
        public void ComplexChannelsAreNotReadAsRealValues()
        {
            using var file = Build();
            var c = file.Channels.Cast<ChannelBlock4>().Single(x => x.Name == "c64");
            var ex = Assert.Throws<InvalidOperationException>(() => c.ReadPhysical());
            Assert.Contains("ReadComplex", ex.Message);

            var real = file.Channels.Cast<ChannelBlock4>().Single(x => x.Name == "h");
            Assert.Throws<InvalidOperationException>(() => real.ReadComplex());
        }

        [Fact]
        public void ReadsHalfPrecisionFloats()
        {
            using var file = Build();
            Assert.Equal(new[] { 65504, double.PositiveInfinity }, file.Channels.Single(c => c.Name == "h").ReadPhysical());
        }

        [Theory]
        [InlineData(0x0000, 0.0)]
        [InlineData(0x3C00, 1.0)]
        [InlineData(0xC000, -2.0)]
        [InlineData(0x3555, 0.333251953125)]
        [InlineData(0x7BFF, 65504.0)]
        [InlineData(0x0001, 5.9604644775390625E-08)]
        [InlineData(0x0400, 6.103515625E-05)]
        [InlineData(0xFC00, double.NegativeInfinity)]
        [InlineData(0x7E00, double.NaN)]
        public void ConvertsHalfPrecisionBitPatterns(int bits, double expected)
        {
            Assert.Equal(expected, BitExtractor.HalfToDouble((ushort)bits));
        }

        [Fact]
        public void RejectsUnsupportedComplexSize()
        {
            var b = new Mdf4Builder(420);
            long cn = b.AddChannel("c", 15, 0, 48);
            long cg = b.AddChannelGroup(cn, 1, 6);
            long dg = b.AddDataGroup(cg, b.AddDT(new byte[6]));
            using var file = Open(b.Build(dg));
            Assert.Throws<NotSupportedException>(() => file.Channels[0].ReadRaw());
        }
    }
}
