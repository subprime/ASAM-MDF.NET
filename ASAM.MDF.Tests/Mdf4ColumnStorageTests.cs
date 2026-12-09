using System.IO;
using System.Linq;
using ASAM.MDF.Libary;
using ASAM.MDF.Libary.V4;
using ASAM.MDF.Libary.V4.Data;
using ASAM.MDF.Tests.Builders;
using Xunit;

namespace ASAM.MDF.Tests
{
    /// <summary>MDF 4.2 column oriented storage: DV/DI blocks, LD lists and remote master channel groups.</summary>
    public class Mdf4ColumnStorageTests
    {
        private static Mdf4 Open(byte[] data) => (Mdf4)MdfFile.Open(new MemoryStream(data, writable: false));
        private static BlockWriter W() => Mdf4Builder.W();

        private static byte[] Values(params ushort[] values)
        {
            var w = W();
            foreach (var v in values)
                w.U16(v);
            return w.ToArray();
        }

        /// <summary>One channel "x" (u16) with one invalidation byte per sample.</summary>
        private static Mdf4 SingleColumn(System.Func<Mdf4Builder, long> data, ulong cycles, uint invalBytes = 1)
        {
            var b = new Mdf4Builder(420);
            long cn = b.AddChannel("x", 0, 0, 16, flags: invalBytes > 0 ? 2u : 0, invalBitPos: 1);
            long cg = b.AddChannelGroup(cn, cycles, 2, invalBytes);
            long dg = b.AddDataGroup(cg, data(b));
            return Open(b.Build(dg));
        }

        [Fact]
        public void ReadsPlainDataValueBlock()
        {
            using var file = SingleColumn(b => b.AddDV(Values(1, 2, 3)), 3, invalBytes: 0);
            Assert.Equal(new[] { 1.0, 2, 3 }, file.Channels[0].ReadPhysical());
        }

        [Fact]
        public void DataValueBlockWithoutInvalidationDataMeansAllValid()
        {
            using var file = SingleColumn(b => b.AddDV(Values(1, 2)), 2);
            Assert.Equal(new[] { 1.0, 2 }, file.Channels[0].ReadPhysical());
        }

        [Fact]
        public void CombinesValueAndInvalidationBlocksOfListData()
        {
            using var file = SingleColumn(b =>
            {
                long dv1 = b.AddDV(Values(10, 11));
                long dv2 = b.AddDV(Values(12, 13, 14));
                long di1 = b.AddDI(new byte[] { 0, 0b10 });
                long di2 = b.AddDI(new byte[] { 0, 0, 0b10 });
                long ld2 = b.AddLD(new[] { dv2 }, new[] { di2 });
                return b.AddLD(new[] { dv1 }, new[] { di1 }, next: ld2);
            }, 5);

            Assert.Equal(new[] { 10, double.NaN, 12, 13, double.NaN }, file.Channels[0].ReadPhysical());
            Assert.Equal(5, file.Channels[0].SampleCount);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReadsCompressedValueAndInvalidationBlocksBehindHeaderList(bool transpose)
        {
            ushort[] raw = Enumerable.Range(0, 50).Select(i => (ushort)(i * 3)).ToArray();
            byte[] inval = Enumerable.Range(0, 50).Select(i => (byte)(i % 7 == 0 ? 0b10 : 0)).ToArray();
            using var file = SingleColumn(b =>
            {
                long dz = b.AddDZ(Values(raw), "DV", transpose ? 2 : 0);
                long di = b.AddDZ(inval, "DI");
                long ld = b.AddLD(new[] { dz }, new[] { di }, equalSampleCount: 50);
                return b.AddHL(ld);
            }, 50);

            var expected = raw.Select((v, i) => i % 7 == 0 ? double.NaN : v).ToArray();
            Assert.Equal(expected, file.Channels[0].ReadPhysical());
            var hl = new HeaderListBlock4(file, file.Header.DataGroups[0].DataAddress);
            var ld = new ListDataBlock4(file, hl.FirstDataListAddress);
            Assert.True(ld.HasInvalidationData);
            Assert.Equal(50ul, ld.EqualSampleCount);
        }

        [Fact]
        public void UsesMasterChannelOfRemoteChannelGroup()
        {
            var b = new Mdf4Builder(420);
            var times = W().F64(0).F64(0.5).F64(1).ToArray();
            long time = b.AddChannel("t", 4, 0, 64, channelType: 2, syncType: 1);
            long masterCg = b.AddChannelGroup(time, 3, 8);
            long value = b.AddChannel("v", 0, 0, 16);
            long valueCg = b.AddChannelGroup(value, 3, 2, flags: 0x08, remoteMaster: masterCg);
            long dg2 = b.AddDataGroup(valueCg, b.AddDV(Values(7, 8, 9)));
            long dg1 = b.AddDataGroup(masterCg, b.AddDV(times), next: dg2);
            using var file = Open(b.Build(dg1));

            var v = (ChannelBlock4)file.Channels.Single(c => c.Name == "v");
            Assert.True(v.ChannelGroup.HasRemoteMaster);
            Assert.Same(file.Header.DataGroups[0].ChannelGroups[0], v.ChannelGroup.RemoteMasterGroup);
            Assert.False(v.IsMaster);
            Assert.Equal("t", v.ChannelGroup.MasterChannel.Name);
            Assert.Equal(new[] { 7.0, 8, 9 }, v.ReadPhysical());
            Assert.Equal(new[] { 0, 0.5, 1 }, v.ReadTime());
        }

        [Fact]
        public void RowOrientedDataIsUnchanged()
        {
            using var file = SingleColumn(b => b.AddDT(new byte[] { 5, 0, 0, 6, 0, 0b10 }), 2);
            Assert.Equal(new[] { 5.0, double.NaN }, file.Channels[0].ReadPhysical());
        }
    }
}
