using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace QingHeCareHome.Core
{
    public static class SimpleJson
    {
        private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

        public static object Parse(string json)
        {
            var reader = new Reader(json ?? throw new ArgumentNullException(nameof(json)));
            var result = reader.Value(0);
            if (!reader.End) throw new FormatException("Unexpected trailing JSON.");
            return result;
        }

        public static string Serialize(object value)
        {
            var output = new StringBuilder();
            Write(output, value, 0);
            return output.ToString();
        }

        private static void Write(StringBuilder output, object value, int depth)
        {
            if (depth > 128) throw new FormatException("Excessive JSON nesting.");
            if (value == null) output.Append("null");
            else if (value is string str) Quote(output, str);
            else if (value is bool flag) output.Append(flag ? "true" : "false");
            else if (value is IDictionary map)
            {
                output.Append('{');
                bool comma = false;
                foreach (DictionaryEntry pair in map)
                {
                    if (!(pair.Key is string key)) throw new FormatException("Expected a string key.");
                    if (comma) output.Append(',');
                    Quote(output, key);
                    output.Append(':');
                    Write(output, pair.Value, depth + 1);
                    comma = true;
                }
                output.Append('}');
            }
            else if (value is IEnumerable array)
            {
                output.Append('[');
                bool comma = false;
                foreach (object item in array)
                {
                    if (comma) output.Append(',');
                    Write(output, item, depth + 1);
                    comma = true;
                }
                output.Append(']');
            }
            else if (value is double || value is float)
            {
                var n = Convert.ToDouble(value, Culture);
                if (double.IsNaN(n) || double.IsInfinity(n)) throw new FormatException("Non-finite number.");
                output.Append(n.ToString("R", Culture));
            }
            else if (value is long || value is int || value is decimal || value is short ||
                     value is uint || value is ulong || value is ushort || value is byte || value is sbyte)
                output.Append(Convert.ToString(value, Culture));
            else throw new FormatException("Unsupported JSON value.");
        }

        private static void Quote(StringBuilder output, string text)
        {
            output.Append('"');
            foreach (char c in text)
            {
                if (c == '"' || c == '\\') output.Append('\\').Append(c);
                else if (c < ' ' || char.IsSurrogate(c)) output.Append("\\u").Append(((int)c).ToString("X4", Culture));
                else output.Append(c);
            }
            output.Append('"');
        }

        private sealed class Reader
        {
            private readonly string input;
            private int index;
            private char Current => index < input.Length ? input[index] : '\0';
            public bool End { get { SkipSpace(); return index == input.Length; } }
            public Reader(string input) { this.input = input; }

            private void SkipSpace()
            {
                while (Current == ' ' || Current == '\t' || Current == '\n' || Current == '\r') index++;
            }

            private bool Take(char c)
            {
                if (Current != c) return false;
                index++;
                return true;
            }

            private FormatException Invalid() => new FormatException("Invalid JSON at offset " + index);

            public object Value(int depth)
            {
                if (depth > 128) throw Invalid();
                SkipSpace();
                switch (Current)
                {
                    case '"': return ReadString();
                    case 'n': return Literal("null", null);
                    case 'f': return Literal("false", false);
                    case 't': return Literal("true", true);
                    case '{':
                        index++;
                        var map = new Dictionary<string, object>(StringComparer.Ordinal);
                        SkipSpace();
                        if (Take('}')) return map;
                        do
                        {
                            SkipSpace();
                            var key = ReadString();
                            SkipSpace();
                            if (!Take(':')) throw Invalid();
                            map[key] = Value(depth + 1);
                            SkipSpace();
                        } while (Take(','));
                        if (!Take('}')) throw Invalid();
                        return map;
                    case '[':
                        index++;
                        var list = new List<object>();
                        SkipSpace();
                        if (Take(']')) return list;
                        do
                        {
                            list.Add(Value(depth + 1));
                            SkipSpace();
                        } while (Take(','));
                        if (!Take(']')) throw Invalid();
                        return list;
                    default: return Number();
                }
            }

            private object Literal(string word, object result)
            {
                foreach (char c in word) if (!Take(c)) throw Invalid();
                return result;
            }

            private string ReadString()
            {
                if (!Take('"')) throw Invalid();
                var buffer = new StringBuilder();
                while (!Take('"'))
                {
                    char c = Current;
                    if (c < ' ') throw Invalid();
                    index++;
                    if (c == '\\')
                    {
                        c = Current;
                        index++;
                        switch (c)
                        {
                            case '"': case '\\': case '/': break;
                            case 'b': c = '\b'; break;
                            case 'f': c = '\f'; break;
                            case 'n': c = '\n'; break;
                            case 'r': c = '\r'; break;
                            case 't': c = '\t'; break;
                            case 'u':
                                if (index + 4 > input.Length ||
                                    !ushort.TryParse(input.Substring(index, 4), NumberStyles.AllowHexSpecifier, Culture, out var hex))
                                    throw Invalid();
                                index += 4;
                                c = (char)hex;
                                break;
                            default: throw Invalid();
                        }
                    }
                    buffer.Append(c);
                }
                return buffer.ToString();
            }

            private bool Digit => Current >= '0' && Current <= '9';

            private void Digits()
            {
                if (!Digit) throw Invalid();
                do { index++; } while (Digit);
            }

            private object Number()
            {
                int start = index;
                Take('-');
                if (!Take('0')) Digits();
                bool fractional = Take('.');
                if (fractional) Digits();
                if (Take('e') || Take('E'))
                {
                    fractional = true;
                    if (!Take('+')) Take('-');
                    Digits();
                }
                var token = input.Substring(start, index - start);
                if (!fractional && long.TryParse(token, NumberStyles.AllowLeadingSign, Culture, out var integer)) return integer;
                if (!double.TryParse(token, NumberStyles.Float, Culture, out var number) ||
                    double.IsInfinity(number) || double.IsNaN(number)) throw Invalid();
                return number;
            }
        }
    }
}
