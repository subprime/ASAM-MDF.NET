using System;
using System.Collections.Generic;

namespace ASAM.MDF.Libary
{
    internal static class Common
    {
        /// <summary>
        /// Follows the <see cref="INext{T}.Next"/> chain starting at <paramref name="first"/>.
        /// Detects cycles (corrupt files) instead of looping forever.
        /// </summary>
        internal static List<T> BuildBlockList<T>(T first)
            where T : Block, INext<T>
        {
            var list = new List<T>();
            var visited = new HashSet<uint>();
            T current = first;

            while (current != null)
            {
                if (!visited.Add(current.BlockAddress))
                    throw new FormatException($"Cyclic block chain detected at 0x{current.BlockAddress:X}.");

                list.Add(current);
                current = current.Next;
            }

            return list;
        }
    }
}
