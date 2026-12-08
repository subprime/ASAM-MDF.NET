namespace ASAM.MDF.Libary.Types
{
    /// <summary>
    /// Conversion formula identifier of a CCBLOCK (MDF 3.x).
    /// </summary>
    public enum ConversionType : ushort
    {
        Linear = 0,
        TabularInterpolated = 1,
        Tabular = 2,
        Polynomial = 6,
        Exponential = 7,
        Logarithmic = 8,
        RationalConversion = 9,
        AsamMcd2Formula = 10,
        AsamMcd2Table = 11,
        AsamMcd2RangeTable = 12,
        Date = 132,
        Time = 133,
        OneToOne = 65535,
    }
}
