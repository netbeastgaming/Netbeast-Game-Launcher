// The translations: complete lines, with the same {0} and {n} as the English
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

static class LanguageTests
{
    static string Marks(string s)
    {
        return string.Join(" ", Regex.Matches(s, @"\{\w+\}").Cast<Match>().Select(m => m.Value).OrderBy(x => x).ToArray());
    }

    public static void Run()
    {
        string[] first = null;
        foreach (var code in new[] { "es", "pt", "de" })
        {
            string[] lines;
            using (var r = new StreamReader(typeof(Lang).Assembly.GetManifestResourceStream("lang-" + code + ".txt")))
                lines = r.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l != "" && l[0] != '#').ToArray();
            var pairs = lines.Select(l => l.Split(new[] { " = " }, 2, System.StringSplitOptions.None)).ToArray();
            Check.That(
                code + ": " + pairs.Length + " lines, each with a translation",
                pairs.Length > 500 && pairs.All(p => p.Length == 2 && p[1].Trim() != "")
            );
            var lost = pairs.Where(p => p.Length == 2 && Marks(p[0]) != Marks(p[1])).Select(p => p[0]).ToArray();
            Check.That(
                code + ": names and numbers keep their place" + (lost.Length > 0 ? " (not in: " + lost[0] + ")" : ""),
                lost.Length == 0
            );
            var twice = pairs.GroupBy(p => p[0]).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
            Check.That(code + ": nothing is in it twice" + (twice.Length > 0 ? " (" + twice[0] + ")" : ""), twice.Length == 0);
            var keys = pairs.Select(p => p[0]).Where(k => k != "name").OrderBy(k => k, System.StringComparer.Ordinal).ToArray();
            if (first == null)
                first = keys;
            else
                Check.That(code + ": the same texts as es", keys.SequenceEqual(first));
        }
    }
}
