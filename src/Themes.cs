// Netbeast - theme presets, accent colours and the theme manager window
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

class ThemePreset
{
    public string Name;
    public Color Bg,
        Panel,
        PanelHi,
        Line,
        Accent,
        Second;

    public ThemePreset(string name, Color bg, Color panel, Color hi, Color line, Color accent, Color second)
    {
        Name = name;
        Bg = bg;
        Panel = panel;
        PanelHi = hi;
        Line = line;
        Accent = accent;
        Second = second;
    }
}

static class Themes
{
    static Color C(int r, int g, int b)
    {
        return Color.FromArgb(r, g, b);
    }

    public static readonly ThemePreset[] All =
    {
        new ThemePreset("Netbeast Purple", C(13, 14, 20), C(22, 24, 33), C(34, 37, 51), C(44, 47, 63), C(112, 92, 255), C(0, 214, 255)),
        new ThemePreset("Midnight Blue", C(10, 14, 24), C(17, 24, 40), C(27, 37, 60), C(38, 50, 78), C(56, 132, 255), C(0, 214, 255)),
        new ThemePreset("Crimson", C(16, 11, 13), C(28, 19, 22), C(42, 28, 33), C(60, 40, 46), C(230, 50, 80), C(255, 150, 90)),
        new ThemePreset("Emerald", C(10, 16, 14), C(17, 28, 24), C(26, 42, 36), C(38, 60, 52), C(30, 190, 120), C(120, 230, 255)),
        new ThemePreset("Sunset", C(18, 13, 12), C(31, 22, 20), C(46, 33, 29), C(66, 47, 40), C(255, 120, 40), C(255, 200, 80)),
        new ThemePreset("Neon Pink", C(14, 10, 18), C(26, 18, 32), C(40, 28, 48), C(58, 40, 70), C(255, 60, 170), C(0, 230, 255)),
        new ThemePreset("Stealth Gray", C(12, 12, 13), C(24, 24, 26), C(36, 36, 40), C(52, 52, 58), C(150, 155, 170), C(200, 205, 215)),
    };

    public static readonly Color[] Accents =
    {
        C(112, 92, 255),
        C(56, 132, 255),
        C(0, 190, 230),
        C(30, 190, 120),
        C(255, 196, 40),
        C(255, 120, 40),
        C(230, 50, 80),
        C(255, 60, 170),
    };

    public static ThemePreset Find(string name)
    {
        return All.Concat(Seasonal).FirstOrDefault(t => t.Name == name) ?? ThemeShare.Mine().FirstOrDefault(t => t.Name == name) ?? All[0];
    }

    // ---------- holiday dress-up ----------
    // Each holiday has a date range (recurring every year) and its own colours and greeting. While a holiday is on and
    // "Dress Netbeast up for holidays" is ticked, Netbeast wears it; afterwards it goes straight back to your own theme.
    public class Holiday
    {
        public string Name,
            Greeting,
            Emoji;
        public int StartMonth,
            StartDay,
            EndMonth,
            EndDay;
        public ThemePreset Theme;

        public Holiday(string name, string greeting, string emoji, int sm, int sd, int em, int ed, ThemePreset theme)
        {
            Name = name;
            Greeting = greeting;
            Emoji = emoji;
            StartMonth = sm;
            StartDay = sd;
            EndMonth = em;
            EndDay = ed;
            Theme = theme;
        }

        public bool On(DateTime d)
        {
            int now = d.Month * 100 + d.Day,
                a = StartMonth * 100 + StartDay,
                b = EndMonth * 100 + EndDay;
            return a <= b ? (now >= a && now <= b) : (now >= a || now <= b); // b<a means it wraps the new year
        }
    }

    public static readonly Holiday[] Holidays =
    {
        new Holiday(
            "New Year",
            "Happy New Year",
            "\uD83C\uDF86",
            12,
            31,
            1,
            2,
            new ThemePreset("New Year's", C(10, 11, 16), C(20, 21, 28), C(32, 33, 44), C(48, 49, 64), C(255, 200, 70), C(210, 215, 235))
        ),
        new Holiday(
            "Valentine's Day",
            "Happy Valentine's Day",
            "\uD83D\uDC97",
            2,
            13,
            2,
            14,
            new ThemePreset("Valentine's", C(18, 10, 15), C(31, 18, 26), C(46, 28, 40), C(66, 40, 56), C(255, 70, 150), C(255, 165, 205))
        ),
        new Holiday(
            "St. Patrick's Day",
            "Happy St. Patrick's Day",
            "\u2618",
            3,
            16,
            3,
            17,
            new ThemePreset("St. Patrick's", C(10, 16, 12), C(18, 30, 22), C(28, 46, 34), C(42, 64, 50), C(40, 185, 90), C(225, 195, 70))
        ),
        new Holiday(
            "Independence Day",
            "Happy 4th of July",
            "\uD83C\uDF87",
            7,
            3,
            7,
            4,
            new ThemePreset("4th of July", C(12, 14, 22), C(20, 24, 38), C(30, 36, 56), C(46, 54, 80), C(220, 50, 70), C(70, 130, 255))
        ),
        new Holiday(
            "Halloween",
            "Happy Halloween",
            "\uD83C\uDF83",
            10,
            24,
            10,
            31,
            new ThemePreset("Halloween", C(16, 12, 20), C(28, 20, 34), C(42, 30, 50), C(62, 46, 72), C(255, 120, 30), C(175, 95, 235))
        ),
        new Holiday(
            "the holidays",
            "Happy Holidays",
            "\uD83C\uDF84",
            12,
            20,
            12,
            25,
            new ThemePreset(
                "Holiday (Christmas)",
                C(12, 18, 14),
                C(20, 30, 24),
                C(30, 44, 36),
                C(46, 64, 52),
                C(222, 52, 62),
                C(70, 200, 120)
            )
        ),
    };

    // the holiday looks, also pickable by name in the Theme manager (the auto dress-up above still applies during each date range)
    public static readonly ThemePreset[] Seasonal = Holidays.Select(h => h.Theme).ToArray();

    public static Holiday ActiveHoliday()
    {
        if (!Settings.HolidayThemes)
            return null;
        var today = DateTime.Now;
        foreach (var h in Holidays)
            if (h.On(today))
                return h;
        return null;
    }

    public static Holiday Applied; // the holiday whose colours are live right now (null = your own theme)

    public static Color? FromHex(string hex)
    {
        int v;
        if (string.IsNullOrEmpty(hex) || hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v))
            return null;
        return Color.FromArgb((v >> 16) & 255, (v >> 8) & 255, v & 255);
    }

    public static string Hex(Color c)
    {
        return c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
    }

    // Loads the chosen theme into the colours every window uses. During a holiday it wears the holiday's colours instead
    // (your own theme is untouched in Settings, so it comes back by itself once the holiday is over).
    public static void Apply()
    {
        var h = ActiveHoliday();
        Applied = h;
        if (h != null)
        {
            var t = h.Theme;
            Theme.Bg = t.Bg;
            Theme.Panel = t.Panel;
            Theme.PanelHi = t.PanelHi;
            Theme.Line = t.Line;
            Theme.Cyan = t.Second;
            Theme.Accent = t.Accent;
            return;
        }
        var p = Find(Settings.Theme);
        Theme.Bg = p.Bg;
        Theme.Panel = p.Panel;
        Theme.PanelHi = p.PanelHi;
        Theme.Line = p.Line;
        Theme.Cyan = p.Second;
        Theme.Accent = FromHex(Settings.Accent) ?? p.Accent;
    }
}

class ThemeWindow : Form
{
    ThemePreset chosen;
    Color? accent;
    readonly List<ThemeCard> cards = new List<ThemeCard>();
    readonly List<Control> swatches = new List<Control>();
    readonly ThemePreview preview = new ThemePreview { Size = new Size(676, 176), Margin = new Padding(0, 6, 0, 0) };

    ThemeWindow()
    {
        chosen = Themes.Find(Settings.Theme);
        accent = Themes.FromHex(Settings.Accent);
        Text = "Theme manager";
        ClientSize = new Size(724, 720);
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

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(22, 16, 10, 6),
            AutoScroll = true,
        };
        flow.Controls.Add(
            new Label
            {
                Text = "Theme manager",
                AutoSize = false,
                Size = new Size(670, 40),
                Font = Theme.Font(18, FontStyle.Bold),
            }
        );
        flow.Controls.Add(
            new Label
            {
                Text = "Themes",
                AutoSize = false,
                Size = new Size(670, 26),
                Font = Theme.Font(11, FontStyle.Bold),
            }
        );
        foreach (var t in Themes.All)
        {
            var card = new ThemeCard(t) { Margin = new Padding(0, 0, 10, 10) };
            card.Click += delegate
            {
                chosen = card.Preset;
                Refresh2();
            };
            cards.Add(card);
            flow.Controls.Add(card);
        }

        // yours: made here, or added from a code someone shared
        flow.Controls.Add(
            new Label
            {
                Text = "Your themes",
                AutoSize = false,
                Size = new Size(670, 26),
                Font = Theme.Font(11, FontStyle.Bold),
                TextAlign = ContentAlignment.BottomLeft,
            }
        );
        flow.Controls.Add(mine);
        var buttons = new FlowLayoutPanel { Size = new Size(676, 42), Margin = new Padding(0) };
        Func<string, int, Action, Button> button = (text, width, act) =>
        {
            var b = Theme.FlatButton(text, width, 32);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = Padding.Empty;
            b.Font = Theme.Font(9);
            b.BackColor = Theme.PanelHi;
            b.Margin = new Padding(0, 0, 8, 0);
            b.Click += delegate
            {
                try
                {
                    act();
                }
                catch (Exception x)
                {
                    said.Text = x.Message;
                }
            };
            buttons.Controls.Add(b);
            return b;
        };
        button(
            "Make a theme\u2026",
            124,
            () =>
            {
                var t = ThemeEditor.Open(this, chosen, false);
                if (t != null)
                    Pick(ThemeShare.Add(t, null), "Saved. Share copies a code you can send to anyone.");
            }
        );
        button("Paste a code", 112, Paste);
        button(
            "Share",
            84,
            () =>
            {
                var t = ThemeShare.Colors(chosen);
                // with the accent colour picked below, when there is one
                Clipboard.SetText(ThemeShare.Code(new ThemePreset(chosen.Name, t[0], t[1], t[2], t[3], accent ?? t[4], t[5])));
                said.Text = "The code for this theme is copied. Paste it in a message, and others can add it with Paste a code.";
            }
        );
        change = button(
            "Change\u2026",
            84,
            () =>
            {
                var t = ThemeEditor.Open(this, chosen, true);
                if (t != null)
                    Pick(ThemeShare.Add(t, chosen), "Saved.");
            }
        );
        remove = button(
            "Remove",
            84,
            () =>
            {
                var was = chosen;
                ThemeShare.Remove(was);
                Pick(Settings.Theme == was.Name ? Themes.All[0] : Themes.Find(Settings.Theme), "");
            }
        );
        flow.Controls.Add(buttons);
        flow.Controls.Add(said);
        Fill();

        flow.Controls.Add(
            new Label
            {
                Text = "Seasonal",
                AutoSize = false,
                Size = new Size(670, 26),
                Font = Theme.Font(11, FontStyle.Bold),
                TextAlign = ContentAlignment.BottomLeft,
            }
        );
        flow.Controls.Add(
            new Label
            {
                Text =
                    "Festive looks you can pick any time. They also dress Netbeast up automatically around each holiday (turn that off in Settings \u2192 Plugins).",
                AutoSize = false,
                Size = new Size(670, 36),
                ForeColor = Theme.Dim,
                Font = Theme.Font(8.5f),
            }
        );
        foreach (var t in Themes.Seasonal)
        {
            var card = new ThemeCard(t) { Margin = new Padding(0, 0, 10, 10) };
            card.Click += delegate
            {
                chosen = card.Preset;
                Refresh2();
            };
            cards.Add(card);
            flow.Controls.Add(card);
        }

        flow.Controls.Add(
            new Label
            {
                Text = "Accent colour",
                AutoSize = false,
                Size = new Size(670, 30),
                Font = Theme.Font(11, FontStyle.Bold),
                TextAlign = ContentAlignment.BottomLeft,
            }
        );
        var row = new FlowLayoutPanel { Size = new Size(676, 44), Margin = new Padding(0) };
        var def = new Swatch(null, "Theme's own") { Margin = new Padding(0, 0, 8, 0) };
        def.Click += delegate
        {
            accent = null;
            Refresh2();
        };
        row.Controls.Add(def);
        swatches.Add(def);
        foreach (var c in Themes.Accents)
        {
            var s = new Swatch(c, null) { Margin = new Padding(0, 0, 8, 0) };
            s.Click += delegate
            {
                accent = s.Colour;
                Refresh2();
            };
            row.Controls.Add(s);
            swatches.Add(s);
        }
        var custom = new Swatch(null, "Custom\u2026") { Margin = new Padding(0) };
        custom.Click += delegate
        {
            using (var d = new ColorDialog { FullOpen = true, Color = accent ?? chosen.Accent })
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    accent = d.Color;
                    Refresh2();
                }
        };
        row.Controls.Add(custom);
        flow.Controls.Add(row);

        flow.Controls.Add(
            new Label
            {
                Text = "Preview",
                AutoSize = false,
                Size = new Size(670, 30),
                Font = Theme.Font(11, FontStyle.Bold),
                TextAlign = ContentAlignment.BottomLeft,
            }
        );
        flow.Controls.Add(preview);

        var bottom = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 64,
            Padding = new Padding(22, 12, 22, 14),
        };
        bottom.Controls.Add(
            new Label
            {
                Text = "Netbeast restarts to apply a new theme.",
                AutoSize = true,
                Location = new Point(22, 22),
                ForeColor = Theme.Dim,
            }
        );
        var apply = Theme.FlatButton("Apply theme", 140, 38);
        apply.TextAlign = ContentAlignment.MiddleCenter;
        apply.Padding = Padding.Empty;
        apply.BackColor = Theme.Accent;
        var cancel = Theme.FlatButton("Cancel", 100, 38);
        cancel.TextAlign = ContentAlignment.MiddleCenter;
        cancel.Padding = Padding.Empty;
        cancel.BackColor = Theme.PanelHi;
        apply.Location = new Point(ClientSize.Width - 22 - 100 - 8 - 140, 12);
        cancel.Location = new Point(ClientSize.Width - 22 - 100, 12);
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        apply.Click += delegate
        {
            Settings.Theme = chosen.Name;
            Settings.Accent = accent.HasValue ? Themes.Hex(accent.Value) : "";
            Settings.Save();
            DialogResult = DialogResult.OK;
        };
        bottom.Controls.Add(apply);
        bottom.Controls.Add(cancel);
        Controls.Add(flow);
        Controls.Add(bottom);
        Refresh2();
    }

    readonly FlowLayoutPanel mine = new FlowLayoutPanel { Margin = new Padding(0), Size = new Size(676, 0) };
    readonly Label said = new Label
    {
        AutoSize = false,
        Size = new Size(670, 36),
        ForeColor = Theme.Dim,
        Font = Theme.Font(8.5f),
        UseMnemonic = false,
    };
    Button change,
        remove;

    // Your own themes, or a line about them when there are none
    void Fill()
    {
        foreach (var c in mine.Controls.Cast<Control>().ToList())
        {
            var gone = c as ThemeCard;
            if (gone != null)
                cards.Remove(gone);
            mine.Controls.Remove(c);
            c.Dispose();
        }
        var all = ThemeShare.Mine();
        foreach (var t in all)
        {
            var card = new ThemeCard(t) { Margin = new Padding(0, 0, 10, 10) };
            card.Click += delegate
            {
                chosen = card.Preset;
                Refresh2();
            };
            cards.Add(card);
            mine.Controls.Add(card);
        }
        if (all.Count == 0)
            mine.Controls.Add(
                new Label
                {
                    Text = "None yet. Make one, or paste a code someone shared with you.",
                    AutoSize = false,
                    Size = new Size(660, 24),
                    ForeColor = Theme.Dim,
                    Font = Theme.Font(9),
                    Margin = new Padding(0),
                }
            );
        mine.Height = all.Count == 0 ? 28 : (all.Count + 3) / 4 * 128;
    }

    void Pick(ThemePreset t, string note)
    {
        Fill();
        chosen = cards.Select(c => c.Preset).FirstOrDefault(p => p.Name == t.Name) ?? Themes.All[0];
        accent = null;
        said.Text = note;
        Refresh2();
    }

    void Paste()
    {
        var t = ThemeShare.Read(Clipboard.GetText());
        if (t == null)
        {
            said.Text =
                "There\u2019s no theme code copied. It starts with netbeast-theme: \u2014 copy the whole code, then click this again.";
            return;
        }
        var problem = ThemeShare.Problem(t);
        if (problem != null)
        {
            said.Text = problem;
            return;
        }
        Pick(ThemeShare.Add(t, null), "Added. Click Apply theme to use it.");
    }

    void Refresh2()
    {
        bool yours = Settings.MyThemes.Count > 0 && ThemeShare.Mine().Any(t => t.Name == chosen.Name);
        change.Enabled = remove.Enabled = yours;
        foreach (var c in cards)
        {
            c.Selected = c.Preset == chosen;
            c.Invalidate();
        }
        foreach (Swatch s in swatches)
        {
            s.Selected = s.Colour.HasValue ? accent.HasValue && s.Colour.Value.ToArgb() == accent.Value.ToArgb() : !accent.HasValue;
            s.Invalidate();
        }
        preview.Show(chosen, accent ?? chosen.Accent);
    }

    // true when a new theme was chosen (the caller restarts Netbeast)
    public static bool Open(IWin32Window owner)
    {
        // its colours too: one of your own can change and keep its name
        Func<string> now = () => ThemeShare.Code(Themes.Find(Settings.Theme)) + "|" + Settings.Accent;
        var before = now();
        using (var f = new ThemeWindow())
            return f.ShowDialog(owner) == DialogResult.OK && now() != before;
    }
}

class ThemeCard : Control
{
    public readonly ThemePreset Preset;
    public bool Selected;
    bool hover;

    public ThemeCard(ThemePreset p)
    {
        Preset = p;
        Size = new Size(158, 118);
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Bg);
            var p = Preset;
            var box = new RectangleF(1, 1, Width - 3, 84);
            using (var shape = Theme.Round(box, 9))
            {
                g.SetClip(shape);
                using (var b = new SolidBrush(p.Bg))
                    g.FillRectangle(b, box);
                using (var b = new SolidBrush(p.Panel))
                    g.FillRectangle(b, box.X, box.Y, 38, box.Height);
                using (var b = new SolidBrush(p.Accent))
                    g.FillRectangle(b, box.X + 6, box.Y + 10, 26, 7);
                using (var b = new SolidBrush(p.PanelHi))
                    for (int i = 0; i < 3; i++)
                        g.FillRectangle(b, box.X + 6, box.Y + 22 + i * 10, 26, 5);
                using (var b = new SolidBrush(p.PanelHi))
                    g.FillRectangle(b, box.X + 46, box.Y + 8, box.Width - 54, 9);
                for (int i = 0; i < 4; i++)
                {
                    var tile = new RectangleF(box.X + 46 + i * 27, box.Y + 26, 22, 32);
                    using (var b = new LinearGradientBrush(tile, i == 0 ? p.Accent : p.PanelHi, p.Panel, 90f))
                        g.FillRectangle(b, tile);
                }
                using (var b = new SolidBrush(p.Panel))
                    g.FillRectangle(b, box.X, box.Bottom - 14, box.Width, 14);
                using (var b = new SolidBrush(p.Second))
                    g.FillRectangle(b, box.X + 46, box.Bottom - 9, 40, 4);
                g.ResetClip();
                using (
                    var pen = new Pen(
                        Selected ? p.Accent
                            : hover ? Theme.Dim
                            : Theme.Line,
                        Selected ? 3 : 1
                    )
                )
                    g.DrawPath(pen, shape);
            }
            g.DrawString(
                Preset.Name,
                Theme.Font(9.5f, Selected ? FontStyle.Bold : FontStyle.Regular),
                Selected ? Brushes.White : Brushes.Gainsboro,
                2,
                92
            );
            if (Selected)
            {
                using (var b = new SolidBrush(p.Accent))
                    g.FillEllipse(b, Width - 26, 6, 18, 18);
                using (var pen = new Pen(Color.White, 2))
                    g.DrawLines(pen, new[] { new PointF(Width - 21, 15), new PointF(Width - 18, 18), new PointF(Width - 13, 11) });
            }
        }
        catch { }
    }
}

class Swatch : Control
{
    public Color? Colour { get; private set; }
    public bool Selected;
    readonly string text;

    public Swatch(Color? c, string label)
    {
        Colour = c;
        text = label;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        Size = label != null ? new Size(label.Length > 8 ? 108 : 94, 36) : new Size(36, 36);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Bg);
            if (Colour.HasValue)
            {
                using (var b = new SolidBrush(Colour.Value))
                    g.FillEllipse(b, 4, 4, 28, 28);
                if (Selected)
                    using (var pen = new Pen(Color.White, 3))
                        g.DrawEllipse(pen, 2, 2, 32, 32);
            }
            else
            {
                var r = new RectangleF(1, 2, Width - 3, 32);
                using (var p = Theme.Round(r, 16))
                {
                    using (var b = new SolidBrush(Theme.PanelHi))
                        g.FillPath(b, p);
                    using (var pen = new Pen(Selected ? Color.White : Theme.Line, Selected ? 2 : 1))
                        g.DrawPath(pen, p);
                }
                using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(text, Theme.Font(9), Brushes.White, r, mid);
            }
        }
        catch { }
    }
}

// A small mock-up of the main window in the chosen colours
class ThemePreview : Control
{
    ThemePreset p;
    Color accent;

    public ThemePreview()
    {
        DoubleBuffered = true;
    }

    public void Show(ThemePreset preset, Color a)
    {
        p = preset;
        accent = a;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (p == null)
            return;
        try
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Bg);
            var box = new RectangleF(0, 0, Width - 1, Height - 1);
            using (var shape = Theme.Round(box, 12))
            {
                g.SetClip(shape);
                using (var b = new SolidBrush(p.Bg))
                    g.FillRectangle(b, box);
                using (var b = new SolidBrush(p.Panel))
                    g.FillRectangle(b, 0, 0, 150, Height);
                var badge = new RectangleF(11, 11, 26, 26);
                if (!AppLogo.Draw(g, badge))
                {
                    using (var path = Theme.Round(badge, 6))
                    using (var b = new SolidBrush(accent))
                        g.FillPath(b, path);
                    g.DrawString("N", Theme.Font(11, FontStyle.Bold), Brushes.White, 17, 14);
                }
                g.DrawString("NETBEAST", Theme.Font(10, FontStyle.Bold), Brushes.White, 42, 15);
                string[] tabs = { "All games", "Steam", "Epic", "Emulators" };
                for (int i = 0; i < tabs.Length; i++)
                {
                    var r = new RectangleF(10, 50 + i * 28, 130, 24);
                    if (i == 0)
                        using (var b = new SolidBrush(accent))
                            g.FillRectangle(b, r);
                    g.DrawString(tabs[i], Theme.Font(8.5f), Brushes.White, r.X + 8, r.Y + 4);
                }
                using (var b = new SolidBrush(p.PanelHi))
                    g.FillRectangle(b, 166, 12, Width - 182, 22);
                using (var b = new SolidBrush(Color.FromArgb(140, 150, 170)))
                    g.DrawString("Search your games", Theme.Font(8.5f), b, 174, 15);
                for (int i = 0; i < 6; i++)
                {
                    var tile = new RectangleF(166 + i * 82, 46, 72, 104);
                    if (tile.Right > Width - 10)
                        break;
                    using (var path = Theme.Round(tile, 7))
                    {
                        using (var b = new LinearGradientBrush(tile, i == 1 ? accent : p.PanelHi, p.Panel, 90f))
                            g.FillPath(b, path);
                        using (var pen = new Pen(i == 1 ? accent : p.Line, i == 1 ? 2 : 1))
                            g.DrawPath(pen, path);
                    }
                    using (var b = new SolidBrush(p.Second))
                        g.FillRectangle(b, tile.X + 8, tile.Bottom - 16, 30, 6);
                }
                g.ResetClip();
                using (var pen = new Pen(p.Line))
                    g.DrawPath(pen, shape);
            }
        }
        catch { }
    }
}
