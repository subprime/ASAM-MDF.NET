using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using ASAM.MDF.Libary.Conversion;

namespace ASAM.MDF.Libary.V4
{
    /// <summary>Conversion types of MDF 4.x.</summary>
    public enum ConversionType4 : byte
    {
        OneToOne = 0,
        Linear = 1,
        Rational = 2,
        Algebraic = 3,
        ValueToValueInterpolation = 4,
        ValueToValue = 5,
        ValueRangeToValue = 6,
        ValueToText = 7,
        ValueRangeToText = 8,
        TextToValue = 9,
        TextToText = 10,
        BitfieldText = 11,
    }

    /// <summary>
    /// Element referenced by a conversion: a text, a nested conversion, or nothing.
    /// </summary>
    public sealed class ConversionReference
    {
        public string Text { get; }
        public ChannelConversionBlock4 Conversion { get; }

        internal ConversionReference(string text, ChannelConversionBlock4 conversion)
        {
            Text = text;
            Conversion = conversion;
        }

        /// <summary>Applies the reference to a raw value: returns the text or the result of the nested conversion.</summary>
        internal string Apply(double raw, bool isInteger)
        {
            if (Conversion == null)
                return Text;
            if (Conversion.IsTextConversion)
                return Conversion.ConvertToText(raw, isInteger);
            return Conversion.Convert(raw).ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>CCBLOCK of MDF 4.x.</summary>
    public class ChannelConversionBlock4 : Block4
    {
        private Func<double, double> m_Formula;

        public string Name { get; private set; }
        public string Unit { get; private set; }
        public string Comment { get; private set; }
        public ConversionType4 ConversionType { get; private set; }
        public byte Precision { get; private set; }
        public ushort Flags { get; private set; }
        public double PhysicalRangeMin { get; private set; }
        public double PhysicalRangeMax { get; private set; }

        public ReadOnlyCollection<double> Values { get; private set; }
        public ReadOnlyCollection<ConversionReference> References { get; private set; }

        /// <summary>Formula of an algebraic conversion.</summary>
        public string Formula { get; private set; }

        public bool IsTextConversion =>
            ConversionType == ConversionType4.ValueToText ||
            ConversionType == ConversionType4.ValueRangeToText ||
            ConversionType == ConversionType4.BitfieldText;

        /// <summary>True for conversions that take a string as input (text to value, text to text).</summary>
        public bool IsTextInput =>
            ConversionType == ConversionType4.TextToValue || ConversionType == ConversionType4.TextToText;

        public ChannelConversionBlock4(Mdf4 mdf, long address)
            : this(mdf, address, new HashSet<long>())
        {
        }

        private ChannelConversionBlock4(Mdf4 mdf, long address, HashSet<long> visited)
            : base(mdf, address, "CC")
        {
            if (!visited.Add(address))
                throw new FormatException($"Cyclic conversion reference at 0x{address:X}.");

            ConversionType = (ConversionType4)Body.Byte(0);
            Precision = Body.Byte(1);
            Flags = Body.UInt16(2);
            ushort refCount = Body.UInt16(4);
            ushort valCount = Body.UInt16(6);
            PhysicalRangeMin = Body.Double(8);
            PhysicalRangeMax = Body.Double(16);

            var values = new double[valCount];
            for (int i = 0; i < valCount; i++)
                values[i] = Body.Double(24 + i * 8);
            Values = Array.AsReadOnly(values);

            Name = mdf.ReadText(Link(0));
            Unit = mdf.ReadText(Link(1));
            Comment = mdf.ReadText(Link(2));

            var refs = new List<ConversionReference>(refCount);
            for (int i = 0; i < refCount; i++)
            {
                long link = Link(4 + i);
                if (link == 0)
                    refs.Add(new ConversionReference(null, null));
                else if (mdf.PeekIdentifier(link) == "CC")
                    refs.Add(new ConversionReference(null, new ChannelConversionBlock4(mdf, link, visited)));
                else
                    refs.Add(new ConversionReference(mdf.ReadText(link), null));
            }
            References = refs.AsReadOnly();

            if (ConversionType == ConversionType4.Algebraic)
                Formula = refs.Count > 0 ? refs[0].Text : null;

            visited.Remove(address);
        }

        private double V(int i) => i < Values.Count ? Values[i] : 0.0;

        /// <summary>Converts a numeric raw value into a physical value.</summary>
        public double Convert(double x)
        {
            switch (ConversionType)
            {
                case ConversionType4.Linear:
                    return V(0) + V(1) * x;

                case ConversionType4.Rational:
                    return (V(0) * x * x + V(1) * x + V(2)) / (V(3) * x * x + V(4) * x + V(5));

                case ConversionType4.Algebraic:
                    if (m_Formula == null)
                        m_Formula = FormulaEvaluator.Compile(Formula ?? "X");
                    return m_Formula(x);

                case ConversionType4.ValueToValueInterpolation:
                case ConversionType4.ValueToValue:
                    return LookupTable(x, ConversionType == ConversionType4.ValueToValueInterpolation);

                case ConversionType4.ValueRangeToValue:
                    {
                        int n = Values.Count / 3;
                        for (int i = 0; i < n; i++)
                        {
                            // Float semantics would use x < max; integers use x <= max. Inclusive is used here.
                            if (x >= V(3 * i) && x <= V(3 * i + 1))
                                return V(3 * i + 2);
                        }
                        return V(Values.Count - 1);
                    }

                default:
                    return x;
            }
        }

        private double LookupTable(double x, bool interpolate)
        {
            int n = Values.Count / 2;
            if (n == 0)
                return x;
            double Key(int i) => V(2 * i);
            double Val(int i) => V(2 * i + 1);

            if (x <= Key(0))
                return Val(0);
            if (x >= Key(n - 1))
                return Val(n - 1);

            for (int i = 1; i < n; i++)
            {
                if (x == Key(i))
                    return Val(i);
                if (x < Key(i))
                {
                    if (interpolate)
                        return Val(i - 1) + (Val(i) - Val(i - 1)) * (x - Key(i - 1)) / (Key(i) - Key(i - 1));
                    return (x - Key(i - 1)) <= (Key(i) - x) ? Val(i - 1) : Val(i);
                }
            }
            return Val(n - 1);
        }

        /// <summary>Converts a numeric raw value into text (value to text, range to text, bitfield).</summary>
        public string ConvertToText(double x, bool isInteger = true)
        {
            switch (ConversionType)
            {
                case ConversionType4.ValueToText:
                    for (int i = 0; i < Values.Count && i < References.Count; i++)
                        if (Values[i] == x)
                            return References[i].Apply(x, isInteger);
                    return References.Count > Values.Count ? References[Values.Count].Apply(x, isInteger) : null;

                case ConversionType4.ValueRangeToText:
                    {
                        int n = Values.Count / 2;
                        for (int i = 0; i < n && i < References.Count; i++)
                        {
                            double min = V(2 * i), max = V(2 * i + 1);
                            if (x >= min && (isInteger ? x <= max : x < max))
                                return References[i].Apply(x, isInteger);
                        }
                        return References.Count > n ? References[n].Apply(x, isInteger) : null;
                    }

                case ConversionType4.BitfieldText:
                    {
                        ulong raw = (ulong)x;
                        var parts = new List<string>();
                        for (int i = 0; i < Values.Count && i < References.Count; i++)
                        {
                            ulong mask = (ulong)BitConverter.DoubleToInt64Bits(Values[i]);
                            var reference = References[i];
                            string text = reference.Apply(raw & mask, true);
                            if (text == null)
                                continue;
                            string name = reference.Conversion?.Name;
                            parts.Add(string.IsNullOrEmpty(name) ? text : name + " = " + text);
                        }
                        return string.Join("|", parts);
                    }

                default:
                    return null;
            }
        }

        /// <summary>Converts a string value (text to value conversion).</summary>
        public double ConvertText(string text)
        {
            if (ConversionType != ConversionType4.TextToValue)
                throw new InvalidOperationException("Not a text to value conversion.");

            for (int i = 0; i < References.Count && i < Values.Count; i++)
                if (References[i].Text == text)
                    return Values[i];
            return Values.Count > References.Count ? Values[References.Count] : double.NaN;
        }

        /// <summary>Converts a string value (text to text conversion; text to value returns the number as text).</summary>
        public string ConvertTextToText(string text)
        {
            if (ConversionType == ConversionType4.TextToValue)
                return ConvertText(text).ToString(CultureInfo.InvariantCulture);
            if (ConversionType != ConversionType4.TextToText)
                return text;

            int pairs = References.Count / 2;
            for (int i = 0; i < pairs; i++)
                if (References[2 * i].Text == text)
                    return References[2 * i + 1].Text;

            // Default: last reference; NIL means the input is kept.
            return References.Count % 2 == 1 ? References[References.Count - 1].Text ?? text : text;
        }
    }
}
