using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// Read-only list of blocks that are linked via their "next" pointer.
    /// </summary>
    public abstract class BlockCollection<T> : ReadOnlyCollection<T>
        where T : Block, INext<T>
    {
        public Mdf Mdf { get; private set; }

        protected BlockCollection(Mdf mdf, T first)
            : base(first == null ? new List<T>() : Common.BuildBlockList(first))
        {
            Mdf = mdf ?? throw new ArgumentNullException(nameof(mdf));
        }
    }

    public class DataGroupCollection : BlockCollection<DataGroupBlock>
    {
        public DataGroupCollection(Mdf mdf, DataGroupBlock first) : base(mdf, first) { }
    }

    public class ChannelGroupCollection : BlockCollection<ChannelGroupBlock>
    {
        public ChannelGroupCollection(Mdf mdf, ChannelGroupBlock first) : base(mdf, first) { }
    }

    public class ChannelCollection : BlockCollection<ChannelBlock>
    {
        public ChannelCollection(Mdf mdf, ChannelBlock first) : base(mdf, first) { }
    }

    public class SampleReductionCollection : BlockCollection<SampleReductionBlock>
    {
        public SampleReductionCollection(Mdf mdf, SampleReductionBlock first) : base(mdf, first) { }
    }
}
