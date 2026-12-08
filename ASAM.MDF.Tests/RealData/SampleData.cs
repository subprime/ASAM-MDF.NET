using System;
using System.IO;
using System.Linq;
using Xunit;

namespace ASAM.MDF.Tests.RealData
{
    /// <summary>
    /// Locates the public sample files downloaded by tools/sample-data/fetch.sh.
    /// Tests using them are skipped when the files are not available.
    /// </summary>
    internal static class SampleData
    {
        public static readonly string Root = FindRoot();

        private static string FindRoot()
        {
            string env = Environment.GetEnvironmentVariable("MDF_SAMPLE_DATA");
            if (!string.IsNullOrEmpty(env))
                return Path.GetFullPath(env);

            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "sample-data");
                if (Directory.Exists(candidate))
                    return candidate;
            }
            return null;
        }

        /// <summary>Returns the full path of a sample file or skips the test.</summary>
        public static string Require(string relativePath)
        {
            string path = Root == null ? null : Path.Combine(new[] { Root }.Concat(relativePath.Split('/')).ToArray());
            Skip.If(path == null || !File.Exists(path),
                $"Sample file '{relativePath}' not found. Run tools/sample-data/fetch.sh or set MDF_SAMPLE_DATA.");
            return path;
        }

        /// <summary>Compares with the reference value computed by tools/reference (relative tolerance 1e-9).</summary>
        public static void Near(double expected, double actual, string what)
        {
            double tolerance = 1e-9 * Math.Max(1, Math.Max(Math.Abs(expected), Math.Abs(actual)));
            Assert.True(expected.Equals(actual) || Math.Abs(expected - actual) <= tolerance,
                $"{what}: expected {expected:R}, actual {actual:R}");
        }

        /// <summary>Checks count, sum, min, max, first and last value of a physical signal.</summary>
        public static void AssertStats(double[] values, long count, double sum, double min, double max, double first, double last, string name)
        {
            Assert.Equal(count, values.LongLength);
            Near(sum, values.Sum(), name + " sum");
            Near(min, values.Min(), name + " min");
            Near(max, values.Max(), name + " max");
            Near(first, values[0], name + " first");
            Near(last, values[values.Length - 1], name + " last");
        }
    }
}
