using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ASAM.MDF.Libary.Conversion;
using ASAM.MDF.Libary.Types;

namespace ASAM.MDF.Libary
{
    /// <summary>
    /// CCBLOCK: describes how raw values are converted into physical values.
    /// </summary>
    public class ChannelConversionBlock : Block
    {
        /// <summary>Offset of the conversion specific data within the block body.</summary>
        internal const int ParameterOffset = 42;

        private Func<double, double> m_Formula;

        public bool PhysicalValueRangeValid { get; private set; }
        public double MinPhysicalValue { get; private set; }
        public double MaxPhysicalValue { get; private set; }
        public string PhysicalUnit { get; private set; }
        public ConversionType ConversionType { get; private set; }

        /// <summary>
        /// Size information about the additional conversion data (number of parameters or table entries).
        /// </summary>
        public ushort AdditionalConversionDataSizeInfo { get; private set; }

        /// <summary>Parameters P1..Pn of algebraic conversions (linear, polynomial, exponential, logarithmic, rational).</summary>
        public ReadOnlyCollection<double> Parameters { get; private set; }

        /// <summary>Value pairs (raw, physical) of tabular conversions.</summary>
        public ReadOnlyCollection<KeyValuePair<double, double>> Table { get; private set; }

        /// <summary>Value to text entries of ASAM-MCD2 text table conversions.</summary>
        public ReadOnlyCollection<KeyValuePair<double, string>> TextTable { get; private set; }

        /// <summary>Range to text entries of ASAM-MCD2 text range table conversions.</summary>
        public ReadOnlyCollection<TextRange> TextRanges { get; private set; }

        /// <summary>Default text of a text range table conversion.</summary>
        public string DefaultText { get; private set; }

        /// <summary>Formula of an ASAM-MCD2 text formula conversion.</summary>
        public string Formula { get; private set; }

        /// <summary>True when the conversion maps raw values to text (text table, text range table).</summary>
        public bool IsTextConversion
        {
            get { return ConversionType == ConversionType.AsamMcd2Table || ConversionType == ConversionType.AsamMcd2RangeTable; }
        }

        public ChannelConversionBlock(Mdf mdf)
            : base(mdf, "CC")
        {
            PhysicalValueRangeValid = Body.Bool16(0);
            MinPhysicalValue = Body.Double(2);
            MaxPhysicalValue = Body.Double(10);
            PhysicalUnit = ReadString(18, 20);
            ConversionType = (ConversionType)Body.UInt16(38);
            AdditionalConversionDataSizeInfo = Body.Has(40, 2) ? Body.UInt16(40) : (ushort)0;

            Parameters = new ReadOnlyCollection<double>(new double[0]);
            Table = new ReadOnlyCollection<KeyValuePair<double, double>>(new KeyValuePair<double, double>[0]);
            TextTable = new ReadOnlyCollection<KeyValuePair<double, string>>(new KeyValuePair<double, string>[0]);
            TextRanges = new ReadOnlyCollection<TextRange>(new TextRange[0]);

            int n = AdditionalConversionDataSizeInfo;
            const int p = ParameterOffset;

            switch (ConversionType)
            {
                case ConversionType.Linear:
                case ConversionType.Polynomial:
                case ConversionType.Exponential:
                case ConversionType.Logarithmic:
                case ConversionType.RationalConversion:
                    {
                        var values = new List<double>();
                        for (int i = 0; i < n && Body.Has(p + i * 8, 8); i++)
                            values.Add(Body.Double(p + i * 8));
                        Parameters = values.AsReadOnly();
                        break;
                    }

                case ConversionType.TabularInterpolated:
                case ConversionType.Tabular:
                    {
                        var table = new List<KeyValuePair<double, double>>(n);
                        for (int i = 0; i < n; i++)
                            table.Add(new KeyValuePair<double, double>(Body.Double(p + i * 16), Body.Double(p + i * 16 + 8)));
                        Table = table.AsReadOnly();
                        break;
                    }

                case ConversionType.AsamMcd2Formula:
                    Formula = ReadString(p, Math.Min(256, Body.Length - p));
                    break;

                case ConversionType.AsamMcd2Table:
                    {
                        var table = new List<KeyValuePair<double, string>>(n);
                        for (int i = 0; i < n; i++)
                            table.Add(new KeyValuePair<double, string>(Body.Double(p + i * 40), ReadString(p + i * 40 + 8, 32)));
                        TextTable = table.AsReadOnly();
                        break;
                    }

                case ConversionType.AsamMcd2RangeTable:
                    {
                        // First entry holds the default text; the remaining n-1 entries are the ranges.
                        var links = new List<Tuple<double, double, uint>>(n);
                        for (int i = 0; i < n; i++)
                        {
                            int offset = p + i * 20;
                            links.Add(Tuple.Create(Body.Double(offset), Body.Double(offset + 8), Body.UInt32(offset + 16)));
                        }

                        var ranges = new List<TextRange>();
                        for (int i = 0; i < links.Count; i++)
                        {
                            string text = Mdf.ReadLink(links[i].Item3, m => new TextBlock(m));
                            if (i == 0)
                                DefaultText = text;
                            else
                                ranges.Add(new TextRange(links[i].Item1, links[i].Item2, text));
                        }
                        TextRanges = ranges.AsReadOnly();
                        break;
                    }
            }
        }

        private double P(int index)
        {
            return index < Parameters.Count ? Parameters[index] : 0.0;
        }

        /// <summary>
        /// Converts a raw value into its physical value. Text conversions and unsupported
        /// conversion types (date, time, 1:1) return the raw value.
        /// </summary>
        public double Convert(double x)
        {
            switch (ConversionType)
            {
                case ConversionType.Linear:
                    return x * P(1) + P(0);

                case ConversionType.TabularInterpolated:
                    return InterpolateTable(x, interpolate: true);

                case ConversionType.Tabular:
                    return InterpolateTable(x, interpolate: false);

                case ConversionType.Polynomial:
                    {
                        double d = x - P(4) - P(5);
                        return (P(1) - P(3) * d) / (P(2) * d - P(0));
                    }

                case ConversionType.Exponential:
                    if (P(3) == 0)
                        return Math.Log(((x - P(6)) * P(5) - P(2)) / P(0)) / P(1);
                    return Math.Log((P(2) / (x - P(6)) - P(5)) / P(3)) / P(4);

                case ConversionType.Logarithmic:
                    if (P(3) == 0)
                        return Math.Exp(((x - P(6)) * P(5) - P(2)) / P(0)) / P(1);
                    return Math.Exp((P(2) / (x - P(6)) - P(5)) / P(3)) / P(4);

                case ConversionType.RationalConversion:
                    return (P(0) * x * x + P(1) * x + P(2)) / (P(3) * x * x + P(4) * x + P(5));

                case ConversionType.AsamMcd2Formula:
                    if (m_Formula == null)
                        m_Formula = FormulaEvaluator.Compile(Formula ?? "X");
                    return m_Formula(x);

                default:
                    return x;
            }
        }

        /// <summary>
        /// Converts a raw value into text for text conversions. Returns null for non-text conversions.
        /// </summary>
        public string ConvertToText(double x, bool isInteger = true)
        {
            if (ConversionType == ConversionType.AsamMcd2Table)
            {
                foreach (var entry in TextTable)
                    if (entry.Key == x)
                        return entry.Value;
                return null;
            }

            if (ConversionType == ConversionType.AsamMcd2RangeTable)
            {
                foreach (var range in TextRanges)
                {
                    // Integer raw values: lower <= x <= upper; floating point: lower <= x < upper.
                    if (x >= range.Lower && (isInteger ? x <= range.Upper : x < range.Upper))
                        return range.Text;
                }
                return DefaultText;
            }

            return null;
        }

        private double InterpolateTable(double x, bool interpolate)
        {
            var table = Table;
            if (table.Count == 0)
                return x;
            if (x <= table[0].Key)
                return table[0].Value;
            if (x >= table[table.Count - 1].Key)
                return table[table.Count - 1].Value;

            for (int i = 1; i < table.Count; i++)
            {
                if (x < table[i].Key)
                {
                    var lo = table[i - 1];
                    var hi = table[i];
                    if (interpolate)
                        return lo.Value + (hi.Value - lo.Value) * (x - lo.Key) / (hi.Key - lo.Key);

                    // Without interpolation the nearest table entry is used (lower one on ties).
                    return (x - lo.Key) <= (hi.Key - x) ? lo.Value : hi.Value;
                }
                if (x == table[i].Key)
                    return table[i].Value;
            }

            return table[table.Count - 1].Value;
        }
    }

    /// <summary>Entry of a text range table conversion.</summary>
    public struct TextRange
    {
        public double Lower { get; private set; }
        public double Upper { get; private set; }
        public string Text { get; private set; }

        public TextRange(double lower, double upper, string text)
        {
            Lower = lower;
            Upper = upper;
            Text = text;
        }
    }
}
