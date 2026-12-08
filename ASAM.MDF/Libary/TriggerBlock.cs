using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// TRBLOCK: trigger events of a data group.
    /// </summary>
    public class TriggerBlock : Block
    {
        public TextBlock Comment { get; private set; }
        public ushort Events { get; private set; }
        public ReadOnlyCollection<TriggerEvent> TriggerEvents { get; private set; }

        public TriggerBlock(Mdf mdf)
          : base(mdf, "TR")
        {
            uint ptrComment = Body.UInt32(0);
            Events = Body.UInt16(4);

            var events = new List<TriggerEvent>(Events);
            for (int i = 0; i < Events; i++)
            {
                int offset = 6 + i * 24;
                events.Add(new TriggerEvent(Body.Double(offset), Body.Double(offset + 8), Body.Double(offset + 16)));
            }
            TriggerEvents = events.AsReadOnly();

            Comment = Mdf.ReadLink(ptrComment, m => new TextBlock(m));
        }
    }

    public struct TriggerEvent
    {
        /// <summary>Trigger time in seconds.</summary>
        public double Time { get; private set; }
        /// <summary>Pre trigger time in seconds.</summary>
        public double PreTime { get; private set; }
        /// <summary>Post trigger time in seconds.</summary>
        public double PostTime { get; private set; }

        public TriggerEvent(double time, double preTime, double postTime)
        {
            Time = time;
            PreTime = preTime;
            PostTime = postTime;
        }
    }
}
