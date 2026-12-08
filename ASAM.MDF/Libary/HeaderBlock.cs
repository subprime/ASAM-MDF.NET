using System;
using ASAM.MDF.Libary.Types;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// The HDBLOCK always begins at file position 64. It contains general information about
    /// the contents of the measured data file.
    /// </summary>
    public class HeaderBlock : Block
    {
        /// <summary>Gets the data groups (empty if the file has none).</summary>
        public DataGroupCollection DataGroups { get; private set; }

        /// <summary>Gets the file comment (may be null).</summary>
        public TextBlock FileComment { get; private set; }

        /// <summary>Gets the program block (may be null).</summary>
        public ProgramBlock ProgramBlock { get; private set; }

        /// <summary>Number of data groups (redundant information).</summary>
        public ushort DataGroupsCount { get; private set; }

        /// <summary>Date at which the recording was started in "DD:MM:YYYY" format.</summary>
        public string Date { get; private set; }

        /// <summary>Time at which the recording was started in "HH:MM:SS" format.</summary>
        public string Time { get; private set; }

        public string Author { get; private set; }
        public string Organization { get; private set; }
        public string Project { get; private set; }

        /// <summary>Subject / Measurement object, e.g. vehicle information.</summary>
        public string Subject { get; private set; }

        /// <summary>
        /// Time stamp at which recording was started in nanoseconds since 00:00:00 01.01.1970 (local time
        /// without DST). Valid since version 3.20, default 0.
        /// </summary>
        [MdfVersion(320, 0)]
        public ulong TimeStamp { get; private set; }

        /// <summary>UTC time offset in hours, range [-12, 12]. Valid since version 3.20, default 0.</summary>
        [MdfVersion(320, 0)]
        public short UTCTimeOffset { get; private set; }

        /// <summary>Time quality class. Valid since version 3.20, default 0.</summary>
        [MdfVersion(320, 0)]
        public TimeQuality TimeQuality { get; private set; }

        /// <summary>Timer identification (time source). Valid since version 3.20, default empty.</summary>
        [MdfVersion(320, "")]
        public string TimerIdentification { get; private set; }

        public HeaderBlock(Mdf mdf)
            : base(mdf, "HD")
        {
            uint ptrFirstDataGroup = Body.UInt32(0);
            uint ptrTextBlock = Body.UInt32(4);
            uint ptrProgramBlock = Body.UInt32(8);
            DataGroupsCount = Body.UInt16(12);
            Date = ReadString(14, 10);
            Time = ReadString(24, 8);
            Author = ReadString(32, 32);
            Organization = ReadString(64, 32);
            Project = ReadString(96, 32);
            Subject = ReadString(128, 32);

            TimerIdentification = string.Empty;
            TimeQuality = TimeQuality.PC;

            // Fields added in version 3.20; also guard against short blocks written by older tools.
            if (Mdf.IDBlock.Version >= 320 && Body.Has(160, 44))
            {
                TimeStamp = Body.UInt64(160);
                UTCTimeOffset = Body.Int16(168);
                TimeQuality = (TimeQuality)Body.UInt16(170);
                TimerIdentification = ReadString(172, 32);
            }

            FileComment = Mdf.ReadLink(ptrTextBlock, m => new TextBlock(m));
            ProgramBlock = Mdf.ReadLink(ptrProgramBlock, m => new ProgramBlock(m));
            DataGroups = new DataGroupCollection(Mdf, Mdf.ReadLink(ptrFirstDataGroup, m => new DataGroupBlock(m)));
        }

        /// <summary>
        /// Start of the recording. Uses <see cref="TimeStamp"/> when available, otherwise
        /// <see cref="Date"/> and <see cref="Time"/>. Returns null if neither can be parsed.
        /// </summary>
        public DateTime? StartTime
        {
            get
            {
                if (TimeStamp != 0)
                    return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Unspecified).AddTicks((long)(TimeStamp / 100));

                if (DateTime.TryParseExact(Date + " " + Time, "dd:MM:yyyy HH:mm:ss",
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var result))
                    return result;

                return null;
            }
        }
    }
}
