using System;
using System.IO;
using System.Linq;
using System.Text;
using ASAM.MDF.Libary;
using ASAM.MDF.Libary.V4;
using ASAM.MDF.Tests.Builders;
using Xunit;

namespace ASAM.MDF.Tests
{
    public class Mdf4MlsdTests
    {
        private static Mdf4 Open(byte[] data) => (Mdf4)MdfFile.Open(new MemoryStream(data, writable: false));
        private static BlockWriter W() => Mdf4Builder.W();

        private static byte[] Fixed(byte[] value, int size)
        {
            var result = new byte[size];
            Array.Copy(value, result, value.Length);
            return result;
        }

        /// <summary>Records: [len u8][text: max 8 bytes][blob len u16][blob: max 4 bytes]</summary>
        private static Mdf4 Build(params (string text, byte[] blob, int textLength)[] rows)
        {
            var b = new Mdf4Builder(420);
            var w = W();
            foreach (var row in rows)
            {
                byte[] textBytes = Encoding.UTF8.GetBytes(row.text);
                w.U8((byte)row.textLength).Bytes(Fixed(textBytes, 8)).U16((ushort)row.blob.Length).Bytes(Fixed(row.blob, 4));
            }
            long dt = b.AddDT(w.ToArray());

            long blobSize = b.AddChannel("blob_len", 0, 9, 16);
            long blob = b.AddChannel("blob", 10, 11, 32, channelType: 5, signalData: blobSize, next: blobSize);
            long textSize = b.AddChannel("text_len", 0, 0, 8, next: blob);
            long text = b.AddChannel("text", 7, 1, 64, channelType: 5, signalData: textSize, next: textSize);
            long cg = b.AddChannelGroup(text, (ulong)rows.Length, 15);
            long dg = b.AddDataGroup(cg, dt);
            return Open(b.Build(dg));
        }

        [Fact]
        public void ReadsMaximumLengthStringsAndByteArrays()
        {
            using var file = Build(("ab", new byte[] { 1, 2, 3 }, 2), ("", new byte[0], 0), ("hälló", new byte[] { 9, 8, 7, 6 }, 7));
            var ch = file.Channels.Cast<ChannelBlock4>().ToDictionary(c => c.Name);

            Assert.Equal(ChannelType4.MaximumLength, ch["text"].ChannelType);
            Assert.Equal(new[] { "ab", "", "hälló" }, ch["text"].ReadText());
            Assert.Equal(new[] { "ab", "", "hälló" }, ch["text"].ReadRaw());

            var blobs = ch["blob"].ReadRaw();
            Assert.Equal(new byte[] { 1, 2, 3 }, (byte[])blobs[0]);
            Assert.Empty((byte[])blobs[1]);
            Assert.Equal(new byte[] { 9, 8, 7, 6 }, (byte[])blobs[2]);

            Assert.Equal(new[] { 3.0, 0, 4 }, ch["blob_len"].ReadPhysical());
            Assert.Throws<InvalidOperationException>(() => ch["text"].ReadPhysical());
        }

        [Fact]
        public void RejectsSizeAboveMaximumLength()
        {
            using var file = Build(("abc", new byte[0], 9));
            var text = file.Channels.Single(c => c.Name == "text");
            Assert.Throws<FormatException>(() => text.ReadRaw());
        }

        [Fact]
        public void RejectsMissingOrNonIntegerSizeChannel()
        {
            var b = new Mdf4Builder(420);
            long size = b.AddChannel("size", 4, 0, 32);
            long text = b.AddChannel("text", 7, 4, 32, channelType: 5, signalData: size, next: size);
            long missing = b.AddChannel("nosize", 7, 4, 32, channelType: 5, next: text);
            long cg = b.AddChannelGroup(missing, 1, 8);
            long dg = b.AddDataGroup(cg, b.AddDT(new byte[8]));
            using var file = Open(b.Build(dg));

            Assert.Throws<FormatException>(() => file.Channels.Single(c => c.Name == "text").ReadRaw());
            Assert.Throws<FormatException>(() => file.Channels.Single(c => c.Name == "nosize").ReadRaw());
        }
    }
}
