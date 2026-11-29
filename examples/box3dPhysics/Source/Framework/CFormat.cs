// SPDX-License-Identifier: MIT
// printf-style formatting for the Box3D samples port. The C samples pass format strings such as
// "%.2f", "%5.1f ms", "%d", "%g", "%s", "%x", "%%" to sliders and text lines; keeping them verbatim keeps the
// port line-for-line. Supports flags -+ 0#, width, precision (also '*'), length modifiers (ignored) and
// d i u x X o f F e E g G s c p %.

using System.Globalization;
using System.Text;

namespace Box3DSamples;

public static class CFormat
{
    [ThreadStatic] static StringBuilder? t_sb;

    public static string Format(string fmt, params object?[] args)
    {
        var sb = t_sb ??= new StringBuilder(128);
        sb.Clear();
        int argIndex = 0;
        int n = fmt.Length;
        for (int i = 0; i < n; ++i)
        {
            char c = fmt[i];
            if (c != '%') { sb.Append(c); continue; }
            if (i + 1 < n && fmt[i + 1] == '%') { sb.Append('%'); ++i; continue; }

            int j = i + 1;
            bool left = false, plus = false, space = false, zero = false, alt = false;
            for (; j < n; ++j)
            {
                char f = fmt[j];
                if (f == '-') left = true;
                else if (f == '+') plus = true;
                else if (f == ' ') space = true;
                else if (f == '0') zero = true;
                else if (f == '#') alt = true;
                else break;
            }

            int width = -1;
            if (j < n && fmt[j] == '*') { width = ToInt(Next(args, ref argIndex)); ++j; if (width < 0) { left = true; width = -width; } }
            else
            {
                int w = 0; bool any = false;
                while (j < n && char.IsDigit(fmt[j])) { w = w * 10 + (fmt[j] - '0'); ++j; any = true; }
                if (any) width = w;
            }

            int precision = -1;
            if (j < n && fmt[j] == '.')
            {
                ++j;
                if (j < n && fmt[j] == '*') { precision = ToInt(Next(args, ref argIndex)); ++j; }
                else
                {
                    int p = 0;
                    while (j < n && char.IsDigit(fmt[j])) { p = p * 10 + (fmt[j] - '0'); ++j; }
                    precision = p;
                }
            }

            // length modifiers: h hh l ll L z j t I64
            while (j < n && "hlLzjtqI".IndexOf(fmt[j]) >= 0)
            {
                if (fmt[j] == 'I' && j + 2 < n && fmt[j + 1] == '6' && fmt[j + 2] == '4') j += 2;
                ++j;
            }
            if (j >= n) { sb.Append(fmt, i, n - i); break; }

            char conv = fmt[j];
            string body;
            object? arg = conv == 'n' ? null : Next(args, ref argIndex);
            switch (conv)
            {
                case 'd':
                case 'i':
                {
                    long v = ToLong(arg);
                    body = Math.Abs(v).ToString(CultureInfo.InvariantCulture);
                    if (v == long.MinValue) body = "9223372036854775808";
                    if (precision >= 0) body = body.PadLeft(precision, '0');
                    string sign = v < 0 ? "-" : plus ? "+" : space ? " " : "";
                    body = Pad(sign, body, width, left, zero && precision < 0);
                    break;
                }
                case 'u':
                {
                    ulong v = ToULong(arg);
                    body = v.ToString(CultureInfo.InvariantCulture);
                    if (precision >= 0) body = body.PadLeft(precision, '0');
                    body = Pad("", body, width, left, zero && precision < 0);
                    break;
                }
                case 'x':
                case 'X':
                case 'o':
                {
                    ulong v = ToULong(arg);
                    body = conv == 'o' ? Convert.ToString((long)v, 8) : v.ToString(conv == 'x' ? "x" : "X", CultureInfo.InvariantCulture);
                    if (precision >= 0) body = body.PadLeft(precision, '0');
                    string prefix = alt && v != 0 ? (conv == 'o' ? "0" : conv == 'x' ? "0x" : "0X") : "";
                    body = Pad(prefix, body, width, left, zero && precision < 0);
                    break;
                }
                case 'p':
                {
                    ulong v = ToULong(arg);
                    body = Pad("0x", v.ToString("x", CultureInfo.InvariantCulture), width, left, false);
                    break;
                }
                case 'f':
                case 'F':
                case 'e':
                case 'E':
                case 'g':
                case 'G':
                {
                    double v = ToDouble(arg);
                    body = FormatFloat(v, conv, precision < 0 ? 6 : precision, alt, out bool negative);
                    string sign = negative ? "-" : plus ? "+" : space ? " " : "";
                    bool finite = !double.IsNaN(v) && !double.IsInfinity(v);
                    body = Pad(sign, body, width, left, zero && finite);
                    break;
                }
                case 's':
                {
                    string s = arg?.ToString() ?? "(null)";
                    if (precision >= 0 && s.Length > precision) s = s.Substring(0, precision);
                    body = Pad("", s, width, left, false);
                    break;
                }
                case 'c':
                {
                    string s = arg is char ch ? ch.ToString() : ((char)ToInt(arg)).ToString();
                    body = Pad("", s, width, left, false);
                    break;
                }
                default:
                    body = fmt.Substring(i, j - i + 1);
                    break;
            }
            sb.Append(body);
            i = j;
        }
        return sb.ToString();
    }

    static object? Next(object?[] args, ref int index) => index < args.Length ? args[index++] : null;

    static string Pad(string prefix, string body, int width, bool left, bool zero)
    {
        int len = prefix.Length + body.Length;
        if (width <= len) return prefix + body;
        if (left) return prefix + body + new string(' ', width - len);
        if (zero) return prefix + new string('0', width - len) + body;
        return new string(' ', width - len) + prefix + body;
    }

    static string FormatFloat(double v, char conv, int precision, bool alt, out bool negative)
    {
        negative = v < 0 || (v == 0 && double.IsNegative(v));
        bool upper = char.IsUpper(conv);
        if (double.IsNaN(v)) { negative = false; return upper ? "NAN" : "nan"; }
        if (double.IsInfinity(v)) return upper ? "INF" : "inf";
        double a = Math.Abs(v);
        switch (char.ToLowerInvariant(conv))
        {
            case 'f':
            {
                string s = a.ToString("F" + precision, CultureInfo.InvariantCulture);
                if (alt && precision == 0) s += ".";
                return s;
            }
            case 'e':
                return Exp(a, precision, upper, alt);
            default: // g
            {
                int p = precision == 0 ? 1 : precision;
                if (a == 0) return alt ? "0." + new string('0', p - 1) : "0";
                int exp = (int)Math.Floor(Math.Log10(a));
                // rounding may bump the exponent (9.99 -> 10.0)
                string probe = a.ToString("E" + (p - 1), CultureInfo.InvariantCulture);
                int ePos = probe.IndexOf('E');
                exp = int.Parse(probe.AsSpan(ePos + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                string s;
                if (exp < -4 || exp >= p)
                {
                    s = Exp(a, p - 1, upper, alt);
                    if (!alt) s = TrimExpZeros(s);
                }
                else
                {
                    s = a.ToString("F" + Math.Max(0, p - 1 - exp), CultureInfo.InvariantCulture);
                    if (!alt && s.Contains('.')) s = s.TrimEnd('0').TrimEnd('.');
                }
                return s;
            }
        }
    }

    static string Exp(double a, int precision, bool upper, bool alt)
    {
        string s = a.ToString((upper ? "E" : "e") + precision, CultureInfo.InvariantCulture);
        // .NET prints e+006; C prints e+06
        int ePos = s.IndexOfAny(new[] { 'e', 'E' });
        string mant = s.Substring(0, ePos);
        if (alt && precision == 0) mant += ".";
        char sign = s[ePos + 1];
        string digits = s.Substring(ePos + 2).TrimStart('0');
        if (digits.Length < 2) digits = digits.PadLeft(2, '0');
        return mant + s[ePos] + sign + digits;
    }

    static string TrimExpZeros(string s)
    {
        int ePos = s.IndexOfAny(new[] { 'e', 'E' });
        if (ePos < 0) return s;
        string mant = s.Substring(0, ePos);
        if (mant.Contains('.')) mant = mant.TrimEnd('0').TrimEnd('.');
        return mant + s.Substring(ePos);
    }

    static int ToInt(object? o) => (int)ToLong(o);

    static long ToLong(object? o) => o switch
    {
        null => 0,
        int i => i,
        long l => l,
        uint u => u,
        ulong ul => (long)ul,
        short s => s,
        ushort us => us,
        byte b => b,
        sbyte sb => sb,
        char c => c,
        bool bo => bo ? 1 : 0,
        float f => (long)f,
        double d => (long)d,
        nint ni => ni,
        nuint nu => (long)nu,
        Enum e => Convert.ToInt64(e, CultureInfo.InvariantCulture),
        _ => 0,
    };

    static ulong ToULong(object? o) => o switch
    {
        null => 0,
        ulong ul => ul,
        uint u => u,
        nuint nu => nu,
        _ => unchecked((ulong)ToLong(o)),
    };

    static double ToDouble(object? o) => o switch
    {
        null => 0,
        float f => f,
        double d => d,
        int i => i,
        long l => l,
        uint u => u,
        ulong ul => ul,
        _ => ToLong(o),
    };
}
