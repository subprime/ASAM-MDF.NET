using System;
using System.Collections.Generic;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// Version independent view of an MDF file.
    /// </summary>
    public interface IMdfFile : IDisposable
    {
        /// <summary>Format version, e.g. 330 or 410.</summary>
        ushort Version { get; }

        /// <summary>Start of the recording, if known.</summary>
        DateTime? StartTime { get; }

        string Author { get; }
        string Comment { get; }

        /// <summary>All channels of all channel groups.</summary>
        IReadOnlyList<IMdfChannel> Channels { get; }
    }

    /// <summary>
    /// Version independent view of a channel (signal).
    /// </summary>
    public interface IMdfChannel
    {
        string Name { get; }
        string Unit { get; }
        string Comment { get; }

        /// <summary>True for the master (time) channel of its group.</summary>
        bool IsMaster { get; }

        /// <summary>Number of samples.</summary>
        long SampleCount { get; }

        /// <summary>Raw values (ulong, long, double, string or byte[]; System.Numerics.Complex for MDF 4 complex channels).</summary>
        object[] ReadRaw();

        /// <summary>Physical values. Raw values are returned for text conversions. Throws for non numeric channels.</summary>
        double[] ReadPhysical();

        /// <summary>Values converted to text by a value-to-text conversion, or the string value of string channels; otherwise null entries.</summary>
        string[] ReadText();

        /// <summary>Physical values of the master channel of the same group, or null if the group has none.</summary>
        double[] ReadTime();
    }
}
