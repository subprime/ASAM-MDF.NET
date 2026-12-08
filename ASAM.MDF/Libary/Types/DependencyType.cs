namespace ASAM.MDF.Libary.Types
{
    public enum DependencyType : ushort
    {
        NoDependency = 0,
        LinearDependency = 1,
        MatrixDependency = 2,
        /// <summary>N-dimensional dependency (raw value 256 + N, since 3.01).</summary>
        NDimensionalDependency = 256,
    }
}
