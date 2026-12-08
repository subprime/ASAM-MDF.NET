namespace ASAM.MDF.Libary
{
    /// <summary>
    /// A block that is part of a linked list of blocks of the same type.
    /// </summary>
    public interface INext<T>
        where T : INext<T>
    {
        T Next { get; }
    }
}
