using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace QuickFind
{
    /// <summary>
    /// Inline calculator for the search box. Supports the usual arithmetic operators,
    /// parentheses, powers, percentages and a handful of single-argument functions.
    /// </summary>
    public static class Calculator
    {
        public static bool TryEvaluate(string input, out double value)
        {
            value = 0;
            if (string.IsNullOrEmpty(input))
            {
                return false;
            }

            string text = Normalize(input);
            if (text.Length == 0 || text.Length > 256)
            {
                return false;
            }
            if (!LooksLikeExpression(text))
            {
                return false;
            }

            try
            {
                Parser parser = new Parser(text);
                double result = parser.ParseExpression();
                parser.SkipSpaces();
                if (!parser.AtEnd)
                {
                    return false;
                }
                if (double.IsNaN(result) || double.IsInfinity(result))
                {
                    return false;
                }
                if (Math.Abs(result) > 1e300)
                {
                    return false;
                }
                value = result;
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
            catch (OverflowException)
            {
                return false;
            }
            catch (DivideByZeroException)
            {
                return false;
            }
            catch (ArithmeticException)
            {
                return false;
            }
        }

        /// <summary>Formats a result with thousands separators, trimming float noise.</summary>
        public static string Format(double value)
        {
            double rounded = Math.Round(value, 10, MidpointRounding.AwayFromZero);
            if (rounded == 0)
            {
                rounded = 0; // normalize -0
            }
            double abs = Math.Abs(rounded);
            if (abs >= 1e15 || (abs > 0 && abs < 0.000000001))
            {
                return rounded.ToString("0.##########E+0", CultureInfo.InvariantCulture);
            }
            if (rounded == Math.Floor(rounded))
            {
                return rounded.ToString("#,0", CultureInfo.CurrentCulture);
            }
            return rounded.ToString("#,0.##########", CultureInfo.CurrentCulture);
        }

        private static string Normalize(string input)
        {
            StringBuilder sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c >= '０' && c <= '９')
                {
                    sb.Append((char)('0' + (c - '０')));
                    continue;
                }
                if (c >= 'Ａ' && c <= 'Ｚ')
                {
                    sb.Append((char)('A' + (c - 'Ａ')));
                    continue;
                }
                if (c >= 'ａ' && c <= 'ｚ')
                {
                    sb.Append((char)('a' + (c - 'ａ')));
                    continue;
                }
                switch (c)
                {
                    case '×':
                    case '✕':
                    case '＊':
                        sb.Append('*');
                        break;
                    case '÷':
                    case '／':
                        sb.Append('/');
                        break;
                    case '−':
                    case '–':
                    case '—':
                    case '－':
                    case '﹣':
                        sb.Append('-');
                        break;
                    case '＋':
                        sb.Append('+');
                        break;
                    case '（':
                        sb.Append('(');
                        break;
                    case '）':
                        sb.Append(')');
                        break;
                    case '＾':
                        sb.Append('^');
                        break;
                    case '％':
                        sb.Append('%');
                        break;
                    case '，':
                        sb.Append(',');
                        break;
                    case '．':
                        sb.Append('.');
                        break;
                    case '＝':
                    case '=':
                        sb.Append('=');
                        break;
                    case '　':
                        sb.Append(' ');
                        break;
                    default:
                        sb.Append(c);
                        break;
                }
            }

            string text = sb.ToString().Trim();
            while (text.Length > 0 && (text[text.Length - 1] == '=' || text[text.Length - 1] == ' '))
            {
                text = text.Substring(0, text.Length - 1).TrimEnd();
            }
            text = RemoveGrouping(text);
            text = text.Replace("**", "^");
            return text.Trim();
        }

        /// <summary>Drops thousands separators such as the comma in 1,234,567.</summary>
        private static string RemoveGrouping(string text)
        {
            if (text.IndexOf(',') < 0)
            {
                return text;
            }

            StringBuilder sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == ',')
                {
                    bool previousDigit = sb.Length > 0 && sb[sb.Length - 1] >= '0' && sb[sb.Length - 1] <= '9';
                    int digits = 0;
                    int j = i + 1;
                    while (j < text.Length && text[j] >= '0' && text[j] <= '9' && digits < 4)
                    {
                        digits++;
                        j++;
                    }
                    bool threeDigits = digits == 3 && (j >= text.Length || text[j] < '0' || text[j] > '9');
                    if (previousDigit && threeDigits)
                    {
                        continue;
                    }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static bool LooksLikeExpression(string text)
        {
            bool hasDigit = false;
            bool hasOperator = false;
            bool hasLetter = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= '0' && c <= '9')
                {
                    hasDigit = true;
                }
                else if (c == '+' || c == '-' || c == '*' || c == '/' || c == '^' || c == '%' || c == '(' || c == ')')
                {
                    hasOperator = true;
                }
                else if (char.IsLetter(c) || c == 'π')
                {
                    hasLetter = true;
                }
                else if (c != ' ' && c != '.' && c != ',')
                {
                    return false;
                }
            }
            if (!hasDigit)
            {
                // Allow constant-only calls such as ln(e), but keep bare words out so a
                // query like "e" or "pi" still searches files.
                return hasLetter && hasOperator;
            }
            // A bare number is not a calculation, otherwise every file called 2026
            // would be shadowed by the calculator.
            return hasOperator || hasLetter;
        }

        private sealed class Parser
        {
            private readonly string _text;
            private int _pos;

            public Parser(string text)
            {
                _text = text;
            }

            public bool AtEnd
            {
                get { return _pos >= _text.Length; }
            }

            public void SkipSpaces()
            {
                while (_pos < _text.Length && _text[_pos] == ' ')
                {
                    _pos++;
                }
            }

            private char Peek()
            {
                SkipSpaces();
                return _pos < _text.Length ? _text[_pos] : '\0';
            }

            private bool Take(char c)
            {
                SkipSpaces();
                if (_pos < _text.Length && _text[_pos] == c)
                {
                    _pos++;
                    return true;
                }
                return false;
            }

            private bool TakeWord(string word)
            {
                SkipSpaces();
                if (_pos + word.Length > _text.Length)
                {
                    return false;
                }
                for (int i = 0; i < word.Length; i++)
                {
                    char c = char.ToLowerInvariant(_text[_pos + i]);
                    if (c != word[i])
                    {
                        return false;
                    }
                }
                _pos += word.Length;
                return true;
            }

            public double ParseExpression()
            {
                double value = ParseTerm();
                while (true)
                {
                    char c = Peek();
                    if (c == '+')
                    {
                        _pos++;
                        value += ParseTerm();
                    }
                    else if (c == '-')
                    {
                        _pos++;
                        value -= ParseTerm();
                    }
                    else
                    {
                        break;
                    }
                }
                return value;
            }

            private double ParseTerm()
            {
                double value = ParseUnary();
                while (true)
                {
                    char c = Peek();
                    if (c == '*')
                    {
                        _pos++;
                        value *= ParseUnary();
                    }
                    else if (c == '/')
                    {
                        _pos++;
                        double divisor = ParseUnary();
                        if (divisor == 0)
                        {
                            throw new DivideByZeroException();
                        }
                        value /= divisor;
                    }
                    else if (c == '%')
                    {
                        // 10% is a percentage, 10 % 3 is a remainder.
                        _pos++;
                        char next = Peek();
                        if (next == '\0' || next == '+' || next == '-' || next == '*' || next == '/' || next == '^' || next == ')')
                        {
                            value = value / 100.0;
                        }
                        else
                        {
                            double divisor = ParseUnary();
                            if (divisor == 0)
                            {
                                throw new DivideByZeroException();
                            }
                            value = value % divisor;
                        }
                    }
                    else if (c == 'm' && TakeWord("mod"))
                    {
                        double divisor = ParseUnary();
                        if (divisor == 0)
                        {
                            throw new DivideByZeroException();
                        }
                        value = value % divisor;
                    }
                    else if (c == '(' || c == 'π' || char.IsLetter(c))
                    {
                        // Implicit multiplication: 2(3+4), 2pi.
                        value *= ParseUnary();
                    }
                    else
                    {
                        break;
                    }
                }
                return value;
            }

            private double ParseUnary()
            {
                char c = Peek();
                if (c == '+')
                {
                    _pos++;
                    return ParseUnary();
                }
                if (c == '-')
                {
                    _pos++;
                    return -ParseUnary();
                }
                return ParsePower();
            }

            private double ParsePower()
            {
                double value = ParsePrimary();
                if (Peek() == '^')
                {
                    _pos++;
                    double exponent = ParseUnary();
                    value = Math.Pow(value, exponent);
                }
                return value;
            }

            private double ParsePrimary()
            {
                SkipSpaces();
                if (AtEnd)
                {
                    throw new FormatException();
                }

                char c = _text[_pos];
                if (c == '(')
                {
                    _pos++;
                    double value = ParseExpression();
                    if (!Take(')'))
                    {
                        throw new FormatException();
                    }
                    return value;
                }
                if ((c >= '0' && c <= '9') || c == '.')
                {
                    return ParseNumber();
                }
                if (c == 'π' || char.IsLetter(c))
                {
                    return ParseIdentifier();
                }
                throw new FormatException();
            }

            private double ParseNumber()
            {
                int start = _pos;
                bool dot = false;
                bool digit = false;
                while (_pos < _text.Length)
                {
                    char c = _text[_pos];
                    if (c >= '0' && c <= '9')
                    {
                        digit = true;
                        _pos++;
                    }
                    else if (c == '.' && !dot)
                    {
                        dot = true;
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
                if (!digit)
                {
                    throw new FormatException();
                }
                string number = _text.Substring(start, _pos - start);
                double parsed;
                if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                {
                    throw new FormatException();
                }
                return parsed;
            }

            private double ParseIdentifier()
            {
                int start = _pos;
                StringBuilder name = new StringBuilder();
                while (_pos < _text.Length)
                {
                    char c = _text[_pos];
                    if (c == 'π')
                    {
                        name.Append(c);
                        _pos++;
                    }
                    else if (char.IsLetter(c))
                    {
                        name.Append(char.ToLowerInvariant(c));
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
                string identifier = name.ToString();
                if (identifier.Length == 0)
                {
                    throw new FormatException();
                }

                if (Take('('))
                {
                    List<double> args = new List<double>();
                    args.Add(ParseExpression());
                    while (Take(','))
                    {
                        args.Add(ParseExpression());
                    }
                    if (!Take(')'))
                    {
                        throw new FormatException();
                    }
                    return ApplyFunction(identifier, args);
                }

                if (identifier == "pi" || identifier == "π")
                {
                    return Math.PI;
                }
                if (identifier == "e")
                {
                    return Math.E;
                }
                if (identifier == "tau")
                {
                    return Math.PI * 2.0;
                }
                throw new FormatException();
            }

            private static double ApplyFunction(string name, List<double> args)
            {
                if (name == "min" || name == "max")
                {
                    if (args.Count < 1)
                    {
                        throw new FormatException();
                    }
                    double result = args[0];
                    for (int i = 1; i < args.Count; i++)
                    {
                        result = name == "min" ? Math.Min(result, args[i]) : Math.Max(result, args[i]);
                    }
                    return result;
                }

                if (name == "log" && args.Count == 2)
                {
                    return Math.Log(args[0], args[1]);
                }

                if (args.Count != 1)
                {
                    throw new FormatException();
                }

                double value = args[0];
                switch (name)
                {
                    case "abs":
                        return Math.Abs(value);
                    case "sqrt":
                        return Math.Sqrt(value);
                    case "cbrt":
                        return value < 0 ? -Math.Pow(-value, 1.0 / 3.0) : Math.Pow(value, 1.0 / 3.0);
                    case "round":
                        return Math.Round(value, MidpointRounding.AwayFromZero);
                    case "floor":
                        return Math.Floor(value);
                    case "ceil":
                    case "ceiling":
                        return Math.Ceiling(value);
                    case "trunc":
                    case "truncate":
                        return Math.Truncate(value);
                    case "sign":
                        return Math.Sign(value);
                    case "exp":
                        return Math.Exp(value);
                    case "ln":
                        return Math.Log(value);
                    case "lg":
                    case "log":
                        return Math.Log10(value);
                    case "log2":
                        return Math.Log(value, 2.0);
                    case "sin":
                        return Math.Sin(value * Math.PI / 180.0);
                    case "cos":
                        return Math.Cos(value * Math.PI / 180.0);
                    case "tan":
                        return Math.Tan(value * Math.PI / 180.0);
                    case "asin":
                        return Math.Asin(value) * 180.0 / Math.PI;
                    case "acos":
                        return Math.Acos(value) * 180.0 / Math.PI;
                    case "atan":
                        return Math.Atan(value) * 180.0 / Math.PI;
                    case "sinh":
                        return Math.Sinh(value);
                    case "cosh":
                        return Math.Cosh(value);
                    case "tanh":
                        return Math.Tanh(value);
                    default:
                        throw new FormatException();
                }
            }
        }
    }
}
