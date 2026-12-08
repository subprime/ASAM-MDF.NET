using System;
using ASAM.MDF.Libary.Conversion;
using Xunit;

namespace ASAM.MDF.Tests
{
    public class FormulaEvaluatorTests
    {
        [Theory]
        [InlineData("X", 3, 3)]
        [InlineData("X1 * 2 + 1", 3, 7)]
        [InlineData("x*2+1", 3, 7)]
        [InlineData("(X + 1) * (X - 1)", 3, 8)]
        [InlineData("2 ^ 3 ^ 2", 0, 512)]
        [InlineData("X ** 2", 4, 16)]
        [InlineData("-X^2", 3, -9)]
        [InlineData("10 / 4", 0, 2.5)]
        [InlineData("1.5e2 + X", 1, 151)]
        [InlineData("sqrt(abs(X))", -16, 4)]
        [InlineData("exp(ln(X))", 5, 5)]
        [InlineData("sin(PI / 2)", 0, 1)]
        public void EvaluatesFormulas(string formula, double x, double expected)
        {
            Assert.Equal(expected, FormulaEvaluator.Evaluate(formula, x), 9);
        }

        [Theory]
        [InlineData("X +")]
        [InlineData("(X")]
        [InlineData("foo(X)")]
        [InlineData("Y")]
        [InlineData("X $ 2")]
        public void RejectsInvalidFormulas(string formula)
        {
            Assert.Throws<FormatException>(() => FormulaEvaluator.Compile(formula));
        }
    }
}
