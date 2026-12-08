using System.Collections.Generic;
using System.Linq;
using ASAM.MDF.Libary;
using ASAM.MDF.Libary.V4;
using Xunit;

namespace ASAM.MDF.Tests.RealData
{
    /// <summary>
    /// Validation against real measurement files written by third-party tools
    /// (download with tools/sample-data/fetch.sh). Expected values were computed with the
    /// independent reference decoders in tools/reference.
    /// </summary>
    public class RealDataTests
    {
        // ---------------------------------------------------------------- MDF 3.10 (mdfr test file)

        [SkippableFact]
        public void Mdf3_StructureMatchesReference()
        {
            using var file = (Mdf)MdfFile.Open(SampleData.Require("mdfr/test_mdf3.mdf"));

            Assert.Equal(310, ((IMdfFile)file).Version);
            Assert.Equal(183, file.HDBlock.DataGroups.Count);
            Assert.Equal(36424, file.Channels.Count);
            Assert.All(file.HDBlock.DataGroups, dg => Assert.Single(dg.ChannelGroups));
            Assert.Equal(182, file.HDBlock.DataGroups.Count(dg => dg.ChannelGroups[0].NumRecords == 3276));
            Assert.Equal(336456u, file.HDBlock.DataGroups[182].ChannelGroups[0].NumRecords);
        }

        [SkippableTheory]
        [InlineData(0, "t", 3276, 54800.623856, 0.014792999999999999, 33.546808, 0.014792999999999999, 33.546808)]
        [InlineData(0, "C1", 3276, 931592.0, 0.0, 5200.0, 0.0, 0.0)]
        [InlineData(43, "C94", 3276, 72390378.9212993, 0.0, 30979.999538362033, 22149.999669939283, 22069.999671131376)]
        [InlineData(74, "C89", 3276, 3415683.0, 1040.0, 3921.0, 1040.0, 1040.0)]
        [InlineData(135, "C534", 3276, 3276.0, 1.0, 1.0, 1.0, 1.0)]
        [InlineData(148, "C218", 3276, 419200.0, 0.0, 128.0, 128.0, 128.0)]
        [InlineData(172, "C108", 3276, 0.03, 0.0, 0.03, 0.0, 0.0)]
        [InlineData(182, "C3", 336456, 5120.64453125, -0.205078125, 0.068359375, 0.01953125, 0.009765625)]
        public void Mdf3_ChannelValuesMatchReference(int dataGroup, string name, long count, double sum, double min, double max, double first, double last)
        {
            using var file = (Mdf)MdfFile.Open(SampleData.Require("mdfr/test_mdf3.mdf"));
            var channel = file.HDBlock.DataGroups[dataGroup].ChannelGroups[0].Channels.Single(c => c.Name == name);

            SampleData.AssertStats(((IMdfChannel)channel).ReadPhysical(), count, sum, min, max, first, last, name);
        }

        // ---------------------------------------------------------------- MDF 4.10 (Vector CANape demo, asammdf test resource)

        [SkippableTheory]
        [InlineData("ASAM.M.SCALAR.UBYTE.TAB_INTP_DEFAULT_VALUE", 12402, 1373272.0, 100.0, 111.0, 111.0, 111.0)]
        [InlineData("ASAM.M.SCALAR.UBYTE.TAB_NOINTP_DEFAULT_VALUE", 12402, 1373171.0, 100.0, 111.0, 111.0, 111.0)]
        [InlineData("ASAM.M.SCALAR.UBYTE.RAT_FUNC.DIV_10", 12402, 155213.40000000002, 0.0, 25.5, 14.4, 12.8)]
        [InlineData("ASAM.M.SCALAR.SBYTE.LINEAR_MUL_2", 12402, -15756.0, -256.0, 254.0, -24.0, 0.0)]
        [InlineData("ASAM.M.SCALAR.FLOAT64.IDENTICAL", 12402, 5762678.0, 0.0, 999.0, 200.0, 440.0)]
        [InlineData("ASAM.M.SCALAR.UWORD.IDENTICAL.BITMASK_0FF0", 12402, 419364.0, 0.0, 62.0, 50.0, 2.0)]
        public void CANape_ChannelValuesMatchReference(string name, long count, double sum, double min, double max, double first, double last)
        {
            using var file = MdfFile.Open(SampleData.Require("asammdf/ASAP2_Demo_V171.mf4"));
            Assert.Equal(410, file.Version);
            Assert.Equal(45, file.Channels.Count);

            SampleData.AssertStats(file.Channels.Single(c => c.Name == name).ReadPhysical(), count, sum, min, max, first, last, name);
        }

        [SkippableTheory]
        [InlineData("ASAM.M.SCALAR.UBYTE.VTAB_RANGE_DEFAULT_VALUE", "out of range value", "out of range value", 12)]
        [InlineData("ASAM.M.SCALAR.UBYTE.TAB_VERB_DEFAULT_VALUE", "unknown signal type", "unknown signal type", 4)]
        public void CANape_TextConversionsMatchReference(string name, string first, string last, int distinct)
        {
            using var file = MdfFile.Open(SampleData.Require("asammdf/ASAP2_Demo_V171.mf4"));
            string[] texts = file.Channels.Single(c => c.Name == name).ReadText();

            Assert.Equal(12402, texts.Length);
            Assert.Equal(first, texts[0]);
            Assert.Equal(last, texts[texts.Length - 1]);
            Assert.Equal(distinct, texts.Distinct().Count());
        }

        // ---------------------------------------------------------------- MDF 4.11 (CSS Electronics CANedge bus logging)

        public static IEnumerable<object[]> CanEdgeFiles => new[]
        {
            // file, finalized, record counts of the non-VLSD channel groups that contain data (index: count)
            new object[] { "canedge/fw-01-09_00000001.MF4", false, "0:320 17:1605 19:518" },
            new object[] { "canedge/94C49784_00000002.MF4", false, "0:9600" },
            new object[] { "canedge/17BD1DB7_00000170.MF4", false, "0:2010" },
            new object[] { "canedge/3BA199E2_00000005-60FEB5A8.MF4", true, "0:5477" },
        };

        [SkippableTheory]
        [MemberData(nameof(CanEdgeFiles))]
        public void CanEdge_RecordCountsMatchReference(string path, bool finalized, string expectedCounts)
        {
            using var file = (Mdf4)MdfFile.Open(SampleData.Require(path));
            Assert.Equal(411, file.Version);
            Assert.Equal(finalized, file.IsFinalized);

            var groups = file.Header.DataGroups.SelectMany(dg => dg.ChannelGroups).Where(cg => !cg.IsVlsd).ToList();
            string actual = string.Join(" ", groups
                .Select((cg, i) => (i, n: cg.SampleCount))
                .Where(x => x.n > 0)
                .Select(x => $"{x.i}:{x.n}"));
            Assert.Equal(expectedCounts, actual);

            // Every channel of every group decodes without error and yields one value per record.
            foreach (var cg in groups.Where(g => g.SampleCount > 0))
                foreach (var channel in cg.Channels.SelectMany(Flatten))
                    Assert.Equal(cg.SampleCount, channel.ReadRaw().Length);
        }

        [SkippableFact]
        public void CanEdge_ExtendedFramesDecodeFromRawBytes()
        {
            using var file = (Mdf4)MdfFile.Open(SampleData.Require("canedge/94C49784_00000002.MF4"));
            var frames = file.Channels.Cast<ChannelBlock4>().Where(c => c.ChannelGroup.SampleCount > 0).ToDictionary(c => c.Name);

            // Values checked against the raw record bytes (29 bit identifier at bit 3 of byte 8, ...).
            Assert.Equal(new object[] { 166793763UL, 166793730UL, 418053893UL }, frames["CAN_DataFrame.ID"].ReadRaw().Take(3));
            Assert.Equal(new object[] { 1UL, 1UL, 1UL }, frames["CAN_DataFrame.IDE"].ReadRaw().Take(3));
            Assert.Equal(new object[] { 1UL, 1UL, 1UL }, frames["CAN_DataFrame.BusChannel"].ReadRaw().Take(3));
            Assert.Equal(new object[] { 8UL, 8UL, 3UL }, frames["CAN_DataFrame.DLC"].ReadRaw().Take(3));

            var payload = frames["CAN_DataFrame.DataBytes"].ReadRaw();
            Assert.Equal(new byte[] { 0x14, 0x84, 0x4D, 0x00, 0x00, 0xEF, 0xF9, 0xFD }, (byte[])payload[0]);
            Assert.Equal(new byte[] { 0xFF, 0x46, 0x51, 0xFF, 0x7F, 0xFF, 0x7F, 0xFD }, (byte[])payload[1]);
            Assert.Equal(new byte[] { 0x09, 0xFD, 0x01 }, (byte[])payload[2]);
        }

        private static IEnumerable<ChannelBlock4> Flatten(ChannelBlock4 channel) =>
            new[] { channel }.Concat(channel.Components.SelectMany(Flatten));
    }
}
