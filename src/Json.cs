// Netbeast - reading JSON
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

static class Json
{
    public static string Text(string json, string key)
    {
        var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
        if (!m.Success)
            return "";
        try
        {
            return Regex.Unescape(m.Groups[1].Value);
        }
        catch
        {
            return m.Groups[1].Value;
        }
    }

    public static string Number(string json, string key)
    {
        return Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?[\\d.]+)").Groups[1].Value;
    }

    public static bool True(string json, string key)
    {
        return Regex.IsMatch(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*true", RegexOptions.IgnoreCase);
    }

    // Flat objects (no nested braces) that contain the given key
    // A full parse, for files whose layout isn't flat: objects become Dictionary<string, object>, arrays List<object>,
    // strings string, numbers double, true/false bool, null null
    public static object Parse(string json)
    {
        int i = 0;
        var v = Value(json, ref i);
        return v;
    }

    static void Space(string s, ref int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i]))
            i++;
    }

    static object Value(string s, ref int i)
    {
        Space(s, ref i);
        if (i >= s.Length)
            throw new FormatException("JSON ended early");
        char c = s[i];
        if (c == '{')
        {
            var d = new Dictionary<string, object>();
            i++;
            Space(s, ref i);
            if (i < s.Length && s[i] == '}')
            {
                i++;
                return d;
            }
            while (true)
            {
                Space(s, ref i);
                var key = (string)Value(s, ref i);
                Space(s, ref i);
                if (i >= s.Length || s[i] != ':')
                    throw new FormatException("expected :");
                i++;
                d[key] = Value(s, ref i);
                Space(s, ref i);
                if (i < s.Length && s[i] == ',')
                {
                    i++;
                    continue;
                }
                if (i < s.Length && s[i] == '}')
                {
                    i++;
                    return d;
                }
                throw new FormatException("expected , or }");
            }
        }
        if (c == '[')
        {
            var l = new List<object>();
            i++;
            Space(s, ref i);
            if (i < s.Length && s[i] == ']')
            {
                i++;
                return l;
            }
            while (true)
            {
                l.Add(Value(s, ref i));
                Space(s, ref i);
                if (i < s.Length && s[i] == ',')
                {
                    i++;
                    continue;
                }
                if (i < s.Length && s[i] == ']')
                {
                    i++;
                    return l;
                }
                throw new FormatException("expected , or ]");
            }
        }
        if (c == '"')
        {
            var sb = new System.Text.StringBuilder();
            i++;
            while (i < s.Length && s[i] != '"')
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char e = s[++i];
                    switch (e)
                    {
                        case 'n':
                            sb.Append('\n');
                            break;
                        case 't':
                            sb.Append('\t');
                            break;
                        case 'r':
                            sb.Append('\r');
                            break;
                        case 'b':
                            sb.Append('\b');
                            break;
                        case 'f':
                            sb.Append('\f');
                            break;
                        case 'u':
                            sb.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16));
                            i += 4;
                            break;
                        default:
                            sb.Append(e);
                            break;
                    }
                    i++;
                }
                else
                    sb.Append(s[i++]);
            }
            i++;
            return sb.ToString();
        }
        if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "true", 0, 4) == 0)
        {
            i += 4;
            return true;
        }
        if (s.Length - i >= 5 && string.CompareOrdinal(s, i, "false", 0, 5) == 0)
        {
            i += 5;
            return false;
        }
        if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "null", 0, 4) == 0)
        {
            i += 4;
            return null;
        }
        int start = i;
        while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0)
            i++;
        if (i == start)
            throw new FormatException("unexpected " + c);
        return double.Parse(s.Substring(start, i - start), System.Globalization.CultureInfo.InvariantCulture);
    }

    // Reads a path like "product.title" from a parsed object; null when missing
    public static object At(object node, string path)
    {
        foreach (var part in path.Split('.'))
        {
            var d = node as Dictionary<string, object>;
            object next;
            if (d == null || !d.TryGetValue(part, out next))
                return null;
            node = next;
        }
        return node;
    }

    public static IEnumerable<string> Objects(string json, string key)
    {
        foreach (Match m in Regex.Matches(json, "\\{(?:\"(?:\\\\.|[^\"\\\\])*\"|[^{}\"])*\\}"))
            if (m.Value.Contains("\"" + key + "\""))
                yield return m.Value;
    }
}
