using System;
using System.Collections.Generic;
using System.Globalization;

namespace ASAM.MDF.Libary.Conversion
{
    /// <summary>
    /// Compiles simple ASAM-MCD2 text formulas (e.g. "X1 * 0.5 + sin(X)") into a delegate.
    /// Supports + - * / ^ (also **), parentheses, unary signs, numeric literals, the variable
    /// X / X1 (case insensitive), the constant PI and common math functions.
    /// </summary>
    public static class FormulaEvaluator
    {
        public static Func<double, double> Compile(string formula)
        {
            if (formula == null)
                throw new ArgumentNullException(nameof(formula));

            var parser = new Parser(formula);
            var expr = parser.ParseExpression();
            parser.SkipWhitespace();
            if (!parser.AtEnd)
                throw new FormatException($"Unexpected character '{parser.Current}' at position {parser.Position} in formula '{formula}'.");
            return expr;
        }

        public static double Evaluate(string formula, double x) => Compile(formula)(x);

        private static readonly Dictionary<string, Func<double, double>> s_Functions =
            new Dictionary<string, Func<double, double>>(StringComparer.OrdinalIgnoreCase)
            {
                ["sin"] = Math.Sin, ["cos"] = Math.Cos, ["tan"] = Math.Tan,
                ["asin"] = Math.Asin, ["acos"] = Math.Acos, ["atan"] = Math.Atan,
                ["arcsin"] = Math.Asin, ["arccos"] = Math.Acos, ["arctan"] = Math.Atan,
                ["sinh"] = Math.Sinh, ["cosh"] = Math.Cosh, ["tanh"] = Math.Tanh,
                ["exp"] = Math.Exp, ["ln"] = Math.Log, ["log"] = Math.Log, ["log10"] = Math.Log10,
                ["sqrt"] = Math.Sqrt, ["abs"] = Math.Abs,
                ["floor"] = Math.Floor, ["ceil"] = Math.Ceiling, ["round"] = Math.Round,
            };

        private sealed class Parser
        {
            private readonly string m_Text;
            public int Position;

            public Parser(string text) { m_Text = text; }

            public bool AtEnd => Position >= m_Text.Length;
            public char Current => m_Text[Position];

            public void SkipWhitespace()
            {
                while (!AtEnd && char.IsWhiteSpace(Current))
                    Position++;
            }

            private bool Accept(string token)
            {
                SkipWhitespace();
                if (string.CompareOrdinal(m_Text, Position, token, 0, token.Length) == 0)
                {
                    Position += token.Length;
                    return true;
                }
                return false;
            }

            // expression := term (('+'|'-') term)*
            public Func<double, double> ParseExpression()
            {
                var left = ParseTerm();
                while (true)
                {
                    if (Accept("+")) { var l = left; var r = ParseTerm(); left = x => l(x) + r(x); }
                    else if (Accept("-")) { var l = left; var r = ParseTerm(); left = x => l(x) - r(x); }
                    else return left;
                }
            }

            // term := unary (('*'|'/') unary)*
            private Func<double, double> ParseTerm()
            {
                var left = ParseUnary();
                while (true)
                {
                    SkipWhitespace();
                    if (!AtEnd && Current == '*' && !(Position + 1 < m_Text.Length && m_Text[Position + 1] == '*'))
                    {
                        Position++;
                        var l = left; var r = ParseUnary(); left = x => l(x) * r(x);
                    }
                    else if (Accept("/")) { var l = left; var r = ParseUnary(); left = x => l(x) / r(x); }
                    else return left;
                }
            }

            // unary := ('+'|'-') unary | power
            private Func<double, double> ParseUnary()
            {
                if (Accept("-")) { var e = ParseUnary(); return x => -e(x); }
                if (Accept("+")) return ParseUnary();
                return ParsePower();
            }

            // power := primary (('^'|'**') unary)?   (right associative)
            private Func<double, double> ParsePower()
            {
                var b = ParsePrimary();
                if (Accept("^") || Accept("**"))
                {
                    var e = ParseUnary();
                    return x => Math.Pow(b(x), e(x));
                }
                return b;
            }

            private Func<double, double> ParsePrimary()
            {
                SkipWhitespace();
                if (AtEnd)
                    throw new FormatException("Unexpected end of formula '" + m_Text + "'.");

                if (Accept("("))
                {
                    var inner = ParseExpression();
                    if (!Accept(")"))
                        throw new FormatException("Missing ')' in formula '" + m_Text + "'.");
                    return inner;
                }

                char c = Current;
                if (char.IsDigit(c) || c == '.')
                {
                    int start = Position;
                    while (!AtEnd && (char.IsDigit(Current) || Current == '.'))
                        Position++;
                    if (!AtEnd && (Current == 'e' || Current == 'E'))
                    {
                        int save = Position;
                        Position++;
                        if (!AtEnd && (Current == '+' || Current == '-'))
                            Position++;
                        if (!AtEnd && char.IsDigit(Current))
                            while (!AtEnd && char.IsDigit(Current)) Position++;
                        else
                            Position = save;
                    }
                    double value = double.Parse(m_Text.Substring(start, Position - start), NumberStyles.Float, CultureInfo.InvariantCulture);
                    return _ => value;
                }

                if (char.IsLetter(c) || c == '_')
                {
                    int start = Position;
                    while (!AtEnd && (char.IsLetterOrDigit(Current) || Current == '_'))
                        Position++;
                    string name = m_Text.Substring(start, Position - start);

                    if (string.Equals(name, "X", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "X1", StringComparison.OrdinalIgnoreCase))
                        return x => x;
                    if (string.Equals(name, "PI", StringComparison.OrdinalIgnoreCase))
                        return _ => Math.PI;

                    if (s_Functions.TryGetValue(name, out var function))
                    {
                        if (!Accept("("))
                            throw new FormatException($"Expected '(' after function '{name}'.");
                        var arg = ParseExpression();
                        if (!Accept(")"))
                            throw new FormatException($"Missing ')' after argument of '{name}'.");
                        return x => function(arg(x));
                    }

                    throw new FormatException($"Unknown identifier '{name}' in formula '{m_Text}'.");
                }

                throw new FormatException($"Unexpected character '{c}' at position {Position} in formula '{m_Text}'.");
            }
        }
    }
}
