// Netbeast - your own themes: making them, and sharing them as a short code anyone can paste
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

static class ThemeShare
{
    // netbeast-theme:Name:background-panel-raised-lines-accent-second, as colour numbers
    static readonly Regex Shape = new Regex(
        @"netbeast-theme:([^:\r\n]{1,60}):((?:[0-9a-f]{6}-){5}[0-9a-f]{6})(?![0-9a-f])",
        RegexOptions.IgnoreCase
    );
    internal const int Most = 60;

    public static string Code(ThemePreset t)
    {
        return "netbeast-theme:" + Clean(t.Name) + ":" + string.Join("-", Colors(t).Select(Themes.Hex));
    }

    internal static Color[] Colors(ThemePreset t)
    {
        return new[] { t.Bg, t.Panel, t.PanelHi, t.Line, t.Accent, t.Second };
    }

    // The first theme in a text, or null. It's only ever a name and six colours, so there's nothing in it that can do harm
    public static ThemePreset Read(string text)
    {
        var m = Shape.Match(text ?? "");
        if (!m.Success)
            return null;
        var name = Clean(m.Groups[1].Value);
        var c = m.Groups[2].Value.Split('-').Select(h => Themes.FromHex(h).Value).ToArray();
        return name == "" ? null : new ThemePreset(name, c[0], c[1], c[2], c[3], c[4], c[5]);
    }

    internal static string Clean(string name)
    {
        var s = Regex.Replace(name ?? "", @"[\p{C}:|=]", " ");
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s.Length > 24 ? s.Substring(0, 24).Trim() : s;
    }

    // Netbeast's text is white: what's behind it has to be dark. Null: fine
    public static string Problem(ThemePreset t)
    {
        return new[] { t.Bg, t.Panel, t.PanelHi }.Any(c => Light(c) > 0.06)
            ? "Netbeast\u2019s text is white, so the background, panels and buttons have to be dark. Pick darker colours for those."
            : null;
    }

    // How bright a colour looks, 0 to 1
    internal static double Light(Color c)
    {
        Func<int, double> f = v => v / 255.0 <= 0.03928 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
        return 0.2126 * f(c.R) + 0.7152 * f(c.G) + 0.0722 * f(c.B);
    }

    public static List<ThemePreset> Mine()
    {
        return Settings.MyThemes.Select(Read).Where(t => t != null && Problem(t) == null).ToList();
    }

    // Keeps a theme. A name that's taken gets a number; the same theme twice stays one. Returns the one that was kept
    public static ThemePreset Add(ThemePreset t, ThemePreset instead)
    {
        var all = Mine();
        if (instead == null)
        {
            var same = all.FirstOrDefault(x => Code(x) == Code(t));
            if (same != null)
                return same;
            if (all.Count >= Most)
                throw new Exception("That\u2019s as many themes as Netbeast can keep. Remove one first.");
        }
        var taken = Themes
            .All.Concat(Themes.Seasonal)
            .Concat(all)
            .Select(x => x.Name)
            .Where(n => instead == null || n != instead.Name)
            .ToList();
        string name = Clean(t.Name);
        if (name == "")
            name = "My theme";
        var first = name;
        for (int i = 2; taken.Contains(name, StringComparer.OrdinalIgnoreCase); i++)
            name = (first.Length > 20 ? first.Substring(0, 20).Trim() : first) + " " + i;
        t.Name = name;
        int at = instead == null ? -1 : all.FindIndex(x => x.Name == instead.Name);
        if (at < 0)
            all.Add(t);
        else
        {
            all[at] = t;
            if (Settings.Theme == instead.Name)
                Settings.Theme = name;
        }
        Settings.MyThemes = all.Select(Code).ToList();
        Settings.Save();
        return t;
    }

    public static void Remove(ThemePreset t)
    {
        Settings.MyThemes = Mine().Where(x => x.Name != t.Name).Select(Code).ToList();
        Settings.Save();
    }
}

// Make or change a theme: a name, six colours, and how it looks
class ThemeEditor : Form
{
    static readonly string[] Names = { "Background", "Panels", "Buttons", "Lines", "Accent", "Second accent" };
    readonly TextBox name;
    readonly Color[] colors;
    readonly ThemePreview preview = new ThemePreview { Size = new Size(676, 176), Location = new Point(22, 196) };
    readonly Label problem;
    readonly Button save;
    ThemePreset made;

    ThemeEditor(ThemePreset from, bool change)
    {
        colors = ThemeShare.Colors(from);
        Text = change ? "Change theme" : "Make a theme";
        ClientSize = new Size(720, 452);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);
        Controls.Add(
            new Label
            {
                Text = "Name",
                Location = new Point(22, 22),
                AutoSize = true,
                ForeColor = Theme.Dim,
            }
        );
        name = new TextBox
        {
            Text = change ? from.Name : "",
            Location = new Point(22, 44),
            Width = 300,
            MaxLength = 24,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.Font(11),
        };
        Theme.Placeholder(name, "My theme");
        Controls.Add(name);
        for (int i = 0; i < Names.Length; i++)
        {
            int n = i;
            var b = new Button
            {
                Location = new Point(22 + i * 114, 92),
                Size = new Size(104, 42),
                FlatStyle = FlatStyle.Flat,
                BackColor = colors[i],
                Cursor = Cursors.Hand,
                AccessibleName = Lang.T(Names[i]),
            };
            b.FlatAppearance.BorderColor = Theme.Dim;
            b.Click += delegate
            {
                using (var d = new ColorDialog { FullOpen = true, Color = colors[n] })
                    if (d.ShowDialog(this) == DialogResult.OK)
                    {
                        colors[n] = b.BackColor = d.Color;
                        b.FlatAppearance.MouseOverBackColor = b.FlatAppearance.MouseDownBackColor = d.Color;
                        Look();
                    }
            };
            b.FlatAppearance.MouseOverBackColor = b.FlatAppearance.MouseDownBackColor = colors[i];
            Controls.Add(b);
            Controls.Add(
                new Label
                {
                    Text = Names[i],
                    Location = new Point(22 + i * 114, 138),
                    Size = new Size(110, 20),
                    ForeColor = Theme.Dim,
                    Font = Theme.Font(8.5f),
                }
            );
        }
        Controls.Add(preview);
        problem = new Label
        {
            Location = new Point(22, 392),
            Size = new Size(430, 44),
            ForeColor = Theme.Gold,
            Font = Theme.Font(9),
        };
        Controls.Add(problem);
        save = Theme.FlatButton("Save theme", 130, 38);
        save.TextAlign = ContentAlignment.MiddleCenter;
        save.Padding = Padding.Empty;
        save.BackColor = Theme.Accent;
        save.Location = new Point(720 - 22 - 100 - 8 - 130, 394);
        save.Click += delegate
        {
            made = Now();
            DialogResult = DialogResult.OK;
        };
        var cancel = Theme.FlatButton("Cancel", 100, 38);
        cancel.TextAlign = ContentAlignment.MiddleCenter;
        cancel.Padding = Padding.Empty;
        cancel.BackColor = Theme.PanelHi;
        cancel.Location = new Point(720 - 22 - 100, 394);
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        AcceptButton = save;
        Controls.Add(save);
        Controls.Add(cancel);
        Look();
    }

    ThemePreset Now()
    {
        return new ThemePreset(name.Text, colors[0], colors[1], colors[2], colors[3], colors[4], colors[5]);
    }

    void Look()
    {
        var t = Now();
        preview.Show(t, t.Accent);
        problem.Text = ThemeShare.Problem(t) ?? "";
        save.Enabled = problem.Text == "";
    }

    // The finished theme, or null when it was cancelled
    public static ThemePreset Open(IWin32Window owner, ThemePreset from, bool change)
    {
        using (var f = new ThemeEditor(from, change))
            return f.ShowDialog(owner) == DialogResult.OK ? f.made : null;
    }
}
