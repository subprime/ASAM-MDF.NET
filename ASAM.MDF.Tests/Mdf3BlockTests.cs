using System;
using System.IO;
using System.Linq;
using ASAM.MDF.Libary;
using ASAM.MDF.Libary.Types;
using ASAM.MDF.Tests.Builders;
using Xunit;

namespace ASAM.MDF.Tests
{
    public class Mdf3BlockTests
    {
        private static Mdf Open(byte[] data) => new Mdf(new MemoryStream(data, writable: false));

        private static byte[] BuildSimpleFile(bool littleEndian = true, ushort version = 330)
        {
            var b = new Mdf3Builder(version, littleEndian);
            uint unit = b.AddConversion((ushort)ConversionType.Linear, "km/h", b.W().F64(0).F64(1), 2);
            uint longName = b.AddText("Vehicle.Speed.LongName");
            uint cnComment = b.AddText("speed comment");
            uint cn2 = b.AddChannel("speed", 64, 16, (ushort)SignalType.UInt, conversion: unit,
                longName: longName, comment: cnComment, additionalByteOffset: 1);
            uint cn1 = b.AddChannel("time", 0, 64, (ushort)SignalType.IEEE754Double, next: cn2, channelType: 1);
            uint cgComment = b.AddText("group comment");
            uint cg = b.AddChannelGroup(cn1, 2, 11, 0, comment: cgComment);
            uint dg = b.AddDataGroup(cg, 1, 0);
            uint fileComment = b.AddText("file comment äöü");
            uint pr = b.AddBlock("PR", b.W().Bytes(new byte[] { 1, 2, 3 }));
            return b.Build(dg, 1, fileComment, pr, timeStamp: 1_600_000_000_000_000_000UL, utcOffset: 1, timeQuality: 10);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ParsesIdentificationAndHeader(bool littleEndian)
        {
            var mdf = Open(BuildSimpleFile(littleEndian));

            Assert.Equal("MDF     ", mdf.IDBlock.FileIdentifier);
            Assert.Equal("UnitTest", mdf.IDBlock.ProgramIdentifier);
            Assert.Equal(330, mdf.IDBlock.Version);
            Assert.Equal(1252, mdf.IDBlock.CodePage);
            Assert.Equal(littleEndian ? ByteOrder.LittleEndian : ByteOrder.BigEndian, mdf.IDBlock.ByteOrder);

            var hd = mdf.HDBlock;
            Assert.Equal("HD", hd.Identifier);
            Assert.Equal(64u, hd.BlockAddress);
            Assert.Equal("24:12:2020", hd.Date);
            Assert.Equal("13:14:15", hd.Time);
            Assert.Equal("Author", hd.Author);
            Assert.Equal("Org", hd.Organization);
            Assert.Equal("Project", hd.Project);
            Assert.Equal("Subject", hd.Subject);
            Assert.Equal(1_600_000_000_000_000_000UL, hd.TimeStamp);
            Assert.Equal(1, hd.UTCTimeOffset);
            Assert.Equal(TimeQuality.External, hd.TimeQuality);
            Assert.Equal("Local PC Reference Time", hd.TimerIdentification);
            Assert.Equal("file comment äöü", hd.FileComment.Text);
            Assert.Equal(new byte[] { 1, 2, 3 }, hd.ProgramBlock.Data);
            Assert.Equal(1, hd.DataGroupsCount);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ParsesDataGroupsChannelGroupsAndChannels(bool littleEndian)
        {
            var mdf = Open(BuildSimpleFile(littleEndian));

            var dg = Assert.Single(mdf.HDBlock.DataGroups);
            var cg = Assert.Single(dg.ChannelGroups);
            Assert.Same(dg, cg.DataGroup);
            Assert.Equal("group comment", cg.Comment.Text);
            Assert.Equal(11, cg.RecordSize);
            Assert.Empty(cg.SampleReductions);

            Assert.Equal(2, cg.Channels.Count);
            Assert.Equal(new[] { "time", "Vehicle.Speed.LongName" }, cg.Channels.Select(c => c.Name).ToArray());

            var time = cg.Channels[0];
            Assert.Equal(ChannelType.Time, time.Type);
            Assert.Equal(SignalType.IEEE754Double, time.SignalType);
            Assert.Equal(64, time.NumberOfBits);
            Assert.Null(time.ChannelConversion);

            var speed = cg.Channels[1];
            Assert.Same(cg, speed.ChannelGroup);
            Assert.Equal("speed", speed.SignalName);
            Assert.Equal("speed comment", speed.Comment.Text);
            Assert.Equal(1, speed.AdditionalByteOffset);
            Assert.Equal(72, speed.TotalBitOffset);
            Assert.Equal("km/h", speed.ChannelConversion.PhysicalUnit);
            Assert.Equal(ConversionType.Linear, speed.ChannelConversion.ConversionType);
            Assert.Equal(2, speed.ChannelConversion.AdditionalConversionDataSizeInfo);
        }

        [Fact]
        public void CollectionsSupportLinqAndNonGenericEnumeration()
        {
            var mdf = Open(BuildSimpleFile());
            var channels = mdf.HDBlock.DataGroups[0].ChannelGroups[0].Channels;

            Assert.Equal(2, channels.ToList().Count);
            Assert.True(((System.Collections.Generic.ICollection<ChannelBlock>)channels).IsReadOnly);

            int count = 0;
            foreach (object _ in (System.Collections.IEnumerable)channels)
                count++;
            Assert.Equal(2, count);
        }

        [Fact]
        public void ReadOnlyReflectsWritableStream()
        {
            Assert.True(Open(BuildSimpleFile()).ReadOnly);
            Assert.False(new Mdf(new MemoryStream(BuildSimpleFile(), writable: true)).ReadOnly);
        }

        [Fact]
        public void FileWithoutDataGroupsHasEmptyCollection()
        {
            var b = new Mdf3Builder();
            var mdf = Open(b.Build());
            Assert.Empty(mdf.HDBlock.DataGroups);
            Assert.Null(mdf.HDBlock.FileComment);
        }

        [Fact]
        public void DataGroupWithoutChannelGroupDoesNotParseIdBlock()
        {
            var b = new Mdf3Builder();
            uint dg = b.AddDataGroup(0, 0, 0);
            var mdf = Open(b.Build(dg, 1));
            Assert.Empty(mdf.HDBlock.DataGroups[0].ChannelGroups);
        }

        [Fact]
        public void ParsesShortChannelBlockOfOldVersions()
        {
            // MDF 2.x channel block without long name / display name / additional byte offset.
            var b = new Mdf3Builder(version: 300);
            uint cn = b.AddChannel("old", 0, 8, 0, bodySize: 214);
            uint cg = b.AddChannelGroup(cn, 1, 1, 0);
            uint dg = b.AddDataGroup(cg, 1, 0);
            var mdf = Open(b.Build(dg, 1));

            var channel = mdf.HDBlock.DataGroups[0].ChannelGroups[0].Channels[0];
            Assert.Equal("old", channel.Name);
            Assert.Null(channel.LongSignalName);
            Assert.Equal(0, channel.AdditionalByteOffset);
            Assert.Equal(218, channel.Size);
        }

        [Fact]
        public void HeaderBeforeVersion320UsesDefaults()
        {
            var b = new Mdf3Builder(version: 300, codePage: 0);
            var mdf = Open(b.Build());
            Assert.Equal(0, mdf.IDBlock.CodePage);
            Assert.Equal(0UL, mdf.HDBlock.TimeStamp);
            Assert.Equal(string.Empty, mdf.HDBlock.TimerIdentification);
            Assert.Equal(new DateTime(2020, 12, 24, 13, 14, 15), mdf.HDBlock.StartTime);
        }

        [Fact]
        public void TextBlockConvertsImplicitlyToString()
        {
            var mdf = Open(BuildSimpleFile());
            string text = mdf.HDBlock.FileComment;
            Assert.Equal("file comment äöü", text);
            TextBlock none = null;
            string nullText = none;
            Assert.Null(nullText);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ParsesChannelExtensionSupplements(bool littleEndian)
        {
            var b = new Mdf3Builder(littleEndian: littleEndian);
            uint ceCan = b.AddBlock("CE", b.W().U16(19).U32(0x123).U32(2).Str("EngineMsg", 36).Str("ECU1", 36));
            uint ceDim = b.AddBlock("CE", b.W().U16(2).U16(7).U32(0xABCD).Str("Module", 80).Str("ECU-ID", 32));
            uint cn2 = b.AddChannel("b", 0, 8, 0, extension: ceDim);
            uint cn1 = b.AddChannel("a", 0, 8, 0, extension: ceCan, next: cn2);
            uint cg = b.AddChannelGroup(cn1, 2, 1, 0);
            uint dg = b.AddDataGroup(cg, 1, 0);
            var channels = Open(b.Build(dg, 1)).HDBlock.DataGroups[0].ChannelGroups[0].Channels;

            var can = channels[0].SourceDepending;
            Assert.Equal(ExtensionType.VectorCAN, can.Type);
            Assert.Equal(0x123u, can.VectorCanBlockSupplement.IdentifierOfCanMessage);
            Assert.Equal(2u, can.VectorCanBlockSupplement.IndexOfCanChannel);
            Assert.Equal("EngineMsg", can.VectorCanBlockSupplement.NameOfMessage);
            Assert.Equal("ECU1", can.VectorCanBlockSupplement.NameOfSender);

            var dim = channels[1].SourceDepending;
            Assert.Equal(ExtensionType.DIM, dim.Type);
            Assert.Equal(7, dim.DimBlockSupplement.NumberOfModule);
            Assert.Equal(0xABCDu, dim.DimBlockSupplement.Address);
            Assert.Equal("Module", dim.DimBlockSupplement.Description);
            Assert.Equal("ECU-ID", dim.DimBlockSupplement.IdentificationOfEcu);
        }

        [Fact]
        public void ParsesTriggerSampleReductionAndDependency()
        {
            var b = new Mdf3Builder();
            uint trComment = b.AddText("trigger");
            uint tr = b.AddBlock("TR", b.W().U32(trComment).U16(2).F64(1).F64(0.5).F64(2).F64(10).F64(0).F64(0));
            uint sr2 = b.AddBlock("SR", b.W().U32(0).U32(0).U32(5).F64(0.1));
            uint sr1 = b.AddBlock("SR", b.W().U32(sr2).U32(0).U32(10).F64(0.01));
            uint cd = b.AddBlock("CD", b.W().U16(258).U16(1).U32(1).U32(2).U32(3).U16(4).U16(5));
            uint cn = b.AddChannel("map", 0, 8, 0, dependency: cd);
            uint cg = b.AddChannelGroup(cn, 1, 1, 0, sampleReduction: sr1);
            uint dg = b.AddDataGroup(cg, 1, 0, trigger: tr);
            var dgBlock = Open(b.Build(dg, 1)).HDBlock.DataGroups[0];

            Assert.Equal("trigger", dgBlock.Trigger.Comment.Text);
            Assert.Equal(2, dgBlock.Trigger.TriggerEvents.Count);
            Assert.Equal(0.5, dgBlock.Trigger.TriggerEvents[0].PreTime);
            Assert.Equal(10, dgBlock.Trigger.TriggerEvents[1].Time);

            var srs = dgBlock.ChannelGroups[0].SampleReductions;
            Assert.Equal(new uint[] { 10, 5 }, srs.Select(s => s.NumberOfReducedSamples).ToArray());

            var dep = dgBlock.ChannelGroups[0].Channels[0].Dependency;
            Assert.Equal(DependencyType.NDimensionalDependency, dep.DependencyType);
            Assert.Equal(3u, Assert.Single(dep.References).ChannelAddress);
            Assert.Equal(new ushort[] { 4, 5 }, dep.DimensionSizes.ToArray());
        }

        [Fact]
        public void RejectsNonMdfFiles()
        {
            Assert.Throws<FormatException>(() => Open(new byte[128]));
        }

        [Fact]
        public void RejectsWrongBlockIdentifier()
        {
            var b = new Mdf3Builder();
            uint tx = b.AddText("not a data group");
            Assert.Throws<FormatException>(() => Open(b.Build(tx, 1)));
        }

        [Fact]
        public void RejectsLinksOutsideFile()
        {
            var b = new Mdf3Builder();
            Assert.Throws<FormatException>(() => Open(b.Build(0xFFFFFF, 1)));
        }

        [Fact]
        public void DetectsCyclicChains()
        {
            var b = new Mdf3Builder();
            // A data group linking to itself as "next".
            uint address = b.Position;
            b.AddDataGroup(0, 0, 0, next: address);
            Assert.Throws<FormatException>(() => Open(b.Build(address, 1)));
        }

        [Fact]
        public void ConversionTypeValuesMatchSpecification()
        {
            Assert.Equal(6, (int)ConversionType.Polynomial);
            Assert.Equal(7, (int)ConversionType.Exponential);
            Assert.Equal(8, (int)ConversionType.Logarithmic);
            Assert.Equal(9, (int)ConversionType.RationalConversion);
            Assert.Equal(10, (int)ConversionType.AsamMcd2Formula);
            Assert.Equal(11, (int)ConversionType.AsamMcd2Table);
        }
    }
}
