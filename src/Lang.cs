// Netbeast - other languages. src/lang/es.txt and the like have the English text and its translation, one per line. Anything without one stays in English.
// In English nothing here does any work. Texts are translated as they reach a window, so the rest of the code only knows English.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

static class Lang
{
    class Pattern
    {
        public Regex Find;
        public string Say;
        public bool Name;
        public int Weight;
    }

    static Dictionary<string, string> words;
    static List<Pattern> patterns;
    static readonly Dictionary<string, string> cache = new Dictionary<string, string>();
    public static string Code = "en";
    static string Own
    {
        get { return Path.Combine(Program.DataDir, "lang"); }
    } // a translator's own files: used before the built-in ones

    static TextReader Open(string code)
    {
        var f = Path.Combine(Own, code + ".txt");
        if (File.Exists(f))
            return new StreamReader(f);
        var s = typeof(Lang).Assembly.GetManifestResourceStream("lang-" + code + ".txt");
        return s == null ? null : new StreamReader(s);
    }

    // Code and its own name, English first
    public static List<KeyValuePair<string, string>> All()
    {
        var codes = new[] { "es", "pt", "de" }.ToList();
        Program.Try(() =>
        {
            if (Directory.Exists(Own))
                codes.AddRange(
                    Directory
                        .GetFiles(Own, "*.txt")
                        .Select(Path.GetFileNameWithoutExtension)
                        .Where(c => Regex.IsMatch(c, "^[a-z]{2,3}$") && c != "en")
                );
        });
        var o = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("en", "English") };
        foreach (var c in codes.Distinct())
            Program.Try(() =>
            {
                string name = null;
                using (var r = Open(c))
                    if (r != null)
                        for (string l; name == null && (l = r.ReadLine()) != null; )
                            if (l.StartsWith("name = "))
                                name = l.Substring(7).Trim();
                if (name != null)
                    o.Add(new KeyValuePair<string, string>(c, name));
            });
        return o;
    }

    // Once, after the settings are read
    public static void Begin()
    {
        words = null;
        patterns = null;
        cache.Clear();
        Code = Settings.Language != "" ? Settings.Language : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        if (Code == "en")
            return;
        try
        {
            using (var r = Open(Code))
            {
                if (r != null)
                    Read(r);
            }
        }
        catch
        {
            words = null;
        }
        if (words == null)
            Code = "en";
    }

    static void Read(TextReader r)
    {
        var w = new Dictionary<string, string>();
        var p = new List<Pattern>();
        for (string l; (l = r.ReadLine()) != null; )
        {
            int i = l.IndexOf(" = ");
            if (i <= 0 || l[0] == '#')
                continue;
            string k = Plain(l.Substring(0, i).Replace("\\n", "\n")),
                v = l.Substring(i + 3).Replace("\\n", "\n").TrimEnd();
            if (v == "")
                continue;
            if (k.Contains("{0}") || k.Contains("{n}"))
                p.Add(
                    new Pattern
                    {
                        Find = new Regex(
                            "^" + Regex.Escape(k).Replace("\\{0}", "(.+)").Replace("\\{n}", "([0-9][0-9.,]*)") + "$",
                            RegexOptions.CultureInvariant
                        ),
                        Say = v,
                        Name = k.Contains("{0}"),
                        Weight = k.Length,
                    }
                );
            else
                w[k] = v;
        }
        if (w.Count == 0)
            return;
        patterns = p.OrderByDescending(x => x.Weight).ToList();
        words = w;
    }

    static string Plain(string s)
    {
        return s.Replace('\u2019', '\'').Replace("\r", "");
    }

    // The text in the chosen language, or as it was
    public static string T(string s)
    {
        if (words == null || string.IsNullOrEmpty(s) || s.Length > 1500)
            return s;
        string o;
        lock (cache)
            if (cache.TryGetValue(s, out o))
                return o;
        o = Find(s) ?? s;
        lock (cache)
        {
            if (cache.Count > 5000)
                cache.Clear();
            cache[s] = o;
        }
        return o;
    }

    static readonly Regex core = new Regex(
            "^([^\\p{L}\\p{N}]*)(.*?)((?:\u2026|\\.\\.\\.|:|\\s|[\u25B8\u25BE\u2192])*)$",
            RegexOptions.Singleline
        ),
        gaps = new Regex("( {2,}|\\n+|\u201D| \u00B7 )");

    static string Find(string s)
    {
        var plain = Plain(s);
        string v;
        if (words.TryGetValue(plain, out v))
            return v;
        var m = core.Match(plain);
        string a = m.Groups[1].Value,
            b = m.Groups[2].Value,
            c = m.Groups[3].Value;
        if (b == "")
            return null;
        if (words.TryGetValue(b, out v))
            return a + v + c;
        if (plain.Contains("  ") || plain.IndexOf('\n') >= 0 || plain.Contains(" \u00B7 "))
        {
            var parts = gaps.Split(s);
            if (parts.Length > 1)
            {
                bool any = false;
                for (int i = 0; i < parts.Length; i += 2)
                    if (parts[i] != "")
                    {
                        var x = Find(parts[i]);
                        if (x != null)
                        {
                            parts[i] = x;
                            any = true;
                        }
                    }
                return any ? string.Concat(parts) : null;
            }
        }
        foreach (var p in patterns)
        {
            var f = p.Find.Match(b);
            if (!f.Success)
                continue;
            var x = f.Groups[1].Value;
            if (p.Name && (x.Length > 80 || Regex.IsMatch(x, "^(the|and|a|an|it|its|from|your|to|this) ")))
                continue;
            return a + p.Say.Replace("{0}", x).Replace("{n}", x) + c;
        }
        return null;
    }

    // ---------- windows ----------
    static bool own; // the change is ours
    static readonly ConditionalWeakTable<object, object> hooked = new ConditionalWeakTable<object, object>();

    static bool First(object o)
    {
        object x;
        if (hooked.TryGetValue(o, out x))
            return false;
        hooked.Add(o, o);
        return true;
    }

    public static void Hook(Control c)
    {
        if (words == null || !First(c))
            return;
        c.ControlAdded += (o, e) => Hook(e.Control);
        foreach (Control x in c.Controls.Cast<Control>().ToArray())
            Hook(x);
        var combo = c as ComboBox;
        if (combo != null)
        {
            if (combo.DropDownStyle != ComboBoxStyle.DropDownList)
                return;
            combo.FormattingEnabled = true;
            combo.Format += (o, e) =>
            {
                var t = e.Value as string ?? (e.ListItem as string);
                if (t != null)
                    e.Value = T(t);
            };
            return;
        }
        var link = c as LinkLabel;
        if (link != null && link.LinkArea.Length > 0 && link.LinkArea.Length < link.Text.Length)
            return;
        if (!(c is Label || c is ButtonBase || c is GroupBox || c is Form))
            return;
        c.TextChanged += delegate
        {
            Say(c);
        };
        if (!(c is Form))
            c.SizeChanged += delegate
            {
                Fit(c);
            };
        c.ParentChanged += delegate
        {
            Fit(c);
        };
        Say(c);
    }

    static void Say(Control c)
    {
        if (own)
            return;
        var t = T(c.Text);
        if (t != c.Text)
        {
            own = true;
            try
            {
                c.Text = t;
            }
            finally
            {
                own = false;
            }
        }
        Fit(c);
    }

    // Other languages are often longer than English: the letters get a little smaller where there's no room
    static void Fit(Control c)
    {
        if (own || c is Form || c.Parent == null || c.Text == "" || c.Width < 20)
            return;
        var button = c as SoftButton;
        if (button != null && button.Menu)
            return;
        own = true;
        try
        {
            for (int i = 0; i < 5 && c.Font.Size > 7.6f; i++)
            {
                bool ok;
                if (c.AutoSize)
                    ok = c.Right <= c.Parent.ClientSize.Width - 2 || c.Parent is FlowLayoutPanel;
                else if (c is Button)
                    ok = TextRenderer.MeasureText(c.Text, c.Font).Width <= c.Width - 4;
                else if (c is Label)
                {
                    bool one = c.Height < c.Font.Height * 2 || ((Label)c).AutoEllipsis;
                    var s = TextRenderer.MeasureText(
                        c.Text,
                        c.Font,
                        new Size(one ? 9999 : c.Width, 0),
                        one ? TextFormatFlags.Default : TextFormatFlags.WordBreak
                    );
                    ok = one ? s.Width <= c.Width + 4 : s.Height <= c.Height + 2;
                }
                else
                    ok = true;
                if (ok)
                    return;
                c.Font = Theme.Font(Math.Max(7.5f, c.Font.Size - 0.75f), c.Font.Style);
            }
        }
        finally
        {
            own = false;
        }
    }

    // ---------- right-click menus ----------
    public static void Hook(ToolStrip t)
    {
        var d = t as ToolStripDropDown;
        if (words == null || d == null || !First(d))
            return;
        Action all = () =>
        {
            foreach (ToolStripItem i in d.Items)
                Item(i);
        };
        d.Opening += delegate
        {
            all();
        };
        d.ItemAdded += (o, e) =>
        {
            if (d.Visible)
                Item(e.Item);
        };
        d.Opened += delegate
        {
            all();
        };
    }

    // Mono doesn't say when a menu gets its look, so there it's done as the menu is first drawn
    public static void Now(ToolStrip t)
    {
        if (words != null && Program.OnMono)
            foreach (ToolStripItem i in t.Items.Cast<ToolStripItem>().ToArray())
                Item(i);
    }

    static void Item(ToolStripItem i)
    {
        var t = T(i.Text);
        if (t != i.Text)
            i.Text = t;
        var m = i as ToolStripDropDownItem;
        if (m != null && m.HasDropDownItems)
        {
            Hook(m.DropDown);
            foreach (ToolStripItem x in m.DropDownItems)
                Item(x);
        }
    }
}

// Every message box in Netbeast comes through here, so its text can be translated. (Named the same on purpose: this one is found first)
static class MessageBox
{
    public static DialogResult Show(string text, string title)
    {
        return System.Windows.Forms.MessageBox.Show(Lang.T(text), Lang.T(title));
    }

    public static DialogResult Show(IWin32Window w, string text)
    {
        return System.Windows.Forms.MessageBox.Show(w, Lang.T(text));
    }

    public static DialogResult Show(IWin32Window w, string text, string title)
    {
        return System.Windows.Forms.MessageBox.Show(w, Lang.T(text), Lang.T(title));
    }

    public static DialogResult Show(string text, string title, MessageBoxButtons b, MessageBoxIcon i)
    {
        return System.Windows.Forms.MessageBox.Show(Lang.T(text), Lang.T(title), b, i);
    }

    public static DialogResult Show(IWin32Window w, string text, string title, MessageBoxButtons b)
    {
        return System.Windows.Forms.MessageBox.Show(w, Lang.T(text), Lang.T(title), b);
    }

    public static DialogResult Show(IWin32Window w, string text, string title, MessageBoxButtons b, MessageBoxIcon i)
    {
        return System.Windows.Forms.MessageBox.Show(w, Lang.T(text), Lang.T(title), b, i);
    }

    public static DialogResult Show(
        IWin32Window w,
        string text,
        string title,
        MessageBoxButtons b,
        MessageBoxIcon i,
        MessageBoxDefaultButton d
    )
    {
        return System.Windows.Forms.MessageBox.Show(w, Lang.T(text), Lang.T(title), b, i, d);
    }
}
