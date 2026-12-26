// Netbeast - weather card and city picker (data from Open-Meteo, no account needed)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

class WeatherCard : Control
{
    readonly SynchronizationContext ui = Program.Ui ?? new WindowsFormsSynchronizationContext();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 10 * 60 * 1000 };
    Bitmap picture;
    int busy;

    // latest reading
    string temp = "--",
        sky = "Loading...",
        wind = "",
        highLow = "",
        place = "";
    int code = 3;
    bool day = true;

    public WeatherCard()
    {
        Size = new Size(192, 92);
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        timer.Tick += delegate
        {
            RefreshWeather();
        };
        timer.Start();
        OnAir.Changed += Render;
        Render();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            OnAir.Changed -= Render;
            timer.Dispose();
            if (picture != null)
                picture.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width > 0 && Height > 0)
            Render();
    }

    // Called after the location is changed in Settings
    public void CityChanged()
    {
        sky = "Loading...";
        temp = "--";
        wind = highLow = place = "";
        Render();
        RefreshWeather();
    }

    public void RefreshWeather()
    {
        if (Interlocked.Exchange(ref busy, 1) == 1)
            return;
        var city = Settings.City;
        if (string.IsNullOrEmpty(city))
        {
            busy = 0;
            temp = "--";
            sky = Lang.T("Pick your city");
            wind = "";
            highLow = Lang.T("Click to open settings");
            place = "";
            code = 3;
            day = true;
            Render();
            return;
        } // nothing is asked for until a city is chosen
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                string t = "--",
                    s = "",
                    w = "",
                    hl = "",
                    name = "";
                int c = 3;
                bool d = true;
                string error = null;
                try
                {
                    string lat,
                        lon;
                    int b2 = city.LastIndexOf('|'),
                        b1 = b2 > 0 ? city.LastIndexOf('|', b2 - 1) : -1;
                    if (b1 > 0)
                    {
                        name = city.Substring(0, b1);
                        lat = city.Substring(b1 + 1, b2 - b1 - 1);
                        lon = city.Substring(b2 + 1);
                    }
                    else
                    {
                        var found = Web.Get(
                            "https://geocoding-api.open-meteo.com/v1/search?count=1&language=en&name=" + Uri.EscapeDataString(city)
                        );
                        lat = Json.Number(found, "latitude");
                        lon = Json.Number(found, "longitude");
                        if (lat == "")
                            throw new Exception("City not found");
                        name = Json.Text(found, "name") + ", " + Json.Text(found, "admin1");
                    }
                    var json = Web.Get(
                        "https://api.open-meteo.com/v1/forecast?latitude="
                            + lat
                            + "&longitude="
                            + lon
                            + "&current=temperature_2m,weather_code,wind_speed_10m,is_day&daily=temperature_2m_max,temperature_2m_min&forecast_days=1&timezone=auto"
                            + "&temperature_unit=fahrenheit&wind_speed_unit=mph"
                    );
                    var current = json.Substring(Math.Max(0, json.IndexOf("\"current\"")));
                    c = int.Parse(Json.Number(current, "weather_code"));
                    d = Json.Number(current, "is_day") != "0";
                    t =
                        Math.Round(double.Parse(Json.Number(current, "temperature_2m"), System.Globalization.CultureInfo.InvariantCulture))
                        + "\u00B0";
                    s = Sky(c);
                    w =
                        Math.Round(double.Parse(Json.Number(current, "wind_speed_10m"), System.Globalization.CultureInfo.InvariantCulture))
                        + " mph";
                    var hi = System.Text.RegularExpressions.Regex.Match(json, "\"temperature_2m_max\"\\s*:\\s*\\[\\s*(-?[\\d.]+)");
                    var lo = System.Text.RegularExpressions.Regex.Match(json, "\"temperature_2m_min\"\\s*:\\s*\\[\\s*(-?[\\d.]+)");
                    if (hi.Success && lo.Success)
                        hl =
                            "H "
                            + Math.Round(double.Parse(hi.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
                            + "\u00B0   L "
                            + Math.Round(double.Parse(lo.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
                            + "\u00B0";
                }
                catch (Exception x)
                {
                    error = x.Message;
                }
                ui.Post(
                    delegate
                    {
                        busy = 0;
                        if (IsDisposed)
                            return;
                        if (error != null)
                        {
                            temp = "--";
                            sky = "Weather unavailable";
                            wind = "";
                            highLow = Lang.T("Click to open settings");
                            place = "";
                            code = 3;
                            day = true;
                        }
                        else
                        {
                            temp = t;
                            sky = s;
                            wind = w;
                            highLow = hl;
                            place = name;
                            code = c;
                            day = d;
                        }
                        Render();
                    },
                    null
                );
            }
        );
    }

    static string Sky(int c)
    {
        if (c == 0)
            return "Clear";
        if (c == 1)
            return "Mostly clear";
        if (c == 2)
            return "Partly cloudy";
        if (c == 3)
            return "Cloudy";
        if (c <= 48)
            return "Fog";
        if (c <= 57)
            return "Drizzle";
        if (c <= 67)
            return "Rain";
        if (c <= 77)
            return "Snow";
        if (c <= 82)
            return "Showers";
        if (c <= 86)
            return "Snow showers";
        return "Thunderstorm";
    }

    void Render()
    {
        var bmp = new Bitmap(Width, Height);
        using (var g = Graphics.FromImage(bmp))
        {
            try
            {
                Draw(g);
            }
            catch (Exception x)
            {
                g.Clear(Theme.PanelHi);
                g.DrawString("Weather: " + x.Message, Theme.Font(9), Brushes.White, new RectangleF(8, 8, Width - 16, Height - 16));
            }
        }
        var old = picture;
        picture = bmp;
        if (old != null)
            old.Dispose();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            if (picture != null)
                e.Graphics.DrawImage(picture, 0, 0);
        }
        catch { }
    }

    void Draw(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Panel);
        var top =
            !day ? Color.FromArgb(28, 32, 82)
            : code <= 1 ? Color.FromArgb(38, 132, 225)
            : code <= 48 ? Color.FromArgb(86, 108, 140)
            : Color.FromArgb(52, 70, 118);
        var card = new RectangleF(0, 0, Width - 1, Height - 1);
        using (var shape = Theme.Round(card, 14))
        {
            using (var back = new LinearGradientBrush(card, top, Theme.PanelHi, 90f))
                g.FillPath(back, shape);
            g.SetClip(shape);
            var was = g.Save();
            g.TranslateTransform(48, Height / 2f - 3);
            g.ScaleTransform(0.85f, 0.85f);
            DrawIcon(g, 0, 0);
            g.Restore(was);
            g.ResetClip();
        }
        // beside the picture: temperature with the day's high and low, the sky and wind, then the place
        float x = 92,
            w = Width - x - 8;
        using (var line = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        using (var bright = new SolidBrush(Color.FromArgb(220, 225, 235)))
        using (var dim = new SolidBrush(Color.FromArgb(190, 200, 215)))
        {
            g.DrawString(temp, Theme.Font(20, FontStyle.Bold), Brushes.White, x - 4, 6);
            float after = x + g.MeasureString(temp, Theme.Font(20, FontStyle.Bold)).Width;
            var hl = highLow;
            if (after + g.MeasureString(hl, Theme.Font(8.5f, FontStyle.Bold)).Width > Width - 4)
                hl = hl.Replace("H ", "").Replace("   L ", "/"); // a narrow menu: 61/51
            if (place != "")
                g.DrawString(
                    hl,
                    Theme.Font(8.5f, FontStyle.Bold),
                    bright,
                    new RectangleF(after, 20, Math.Max(1, Width - after - 6), 18),
                    line
                );
            g.DrawString(sky + (wind != "" ? "  \u00B7  " + wind : ""), Theme.Font(9), Brushes.White, new RectangleF(x, 45, w, 18), line);
            g.DrawString(
                place != "" ? (OnAir.Private ? OnAir.Instead : place) : highLow,
                Theme.Font(8.5f),
                dim,
                new RectangleF(x, 65, w, 18),
                line
            );
        }
    }

    void DrawIcon(Graphics g, float cx, float cy)
    {
        var sky = !day ? Color.FromArgb(28, 32, 82) : Color.FromArgb(38, 132, 225);
        using (var cloud = new SolidBrush(Color.FromArgb(238, 242, 250)))
        using (var rain = new Pen(Color.FromArgb(90, 200, 255), 3) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var ray = new Pen(Theme.Gold, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            if (code <= 2)
            {
                float sx = code == 0 ? cx : cx - 14,
                    sy = code == 0 ? cy : cy - 8;
                if (day)
                {
                    g.FillEllipse(new SolidBrush(Theme.Gold), sx - 22, sy - 22, 44, 44);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4;
                        g.DrawLine(
                            ray,
                            sx + (float)Math.Cos(a) * 28,
                            sy + (float)Math.Sin(a) * 28,
                            sx + (float)Math.Cos(a) * 35,
                            sy + (float)Math.Sin(a) * 35
                        );
                    }
                }
                else
                {
                    g.FillEllipse(new SolidBrush(Color.FromArgb(240, 236, 210)), sx - 21, sy - 21, 42, 42);
                    using (var cut = new SolidBrush(sky))
                        g.FillEllipse(cut, sx - 8, sy - 27, 38, 38);
                }
            }
            if (code >= 1)
            {
                float ox = code <= 2 ? 10 : 0,
                    oy = code <= 2 ? 8 : 0;
                if (code >= 2 || code == 1)
                {
                    float s = code == 1 ? 0.7f : 1f;
                    float x = cx + ox * (code == 1 ? 1.6f : 1),
                        y = cy + oy;
                    g.FillEllipse(cloud, x - 34 * s, y - 2 * s, 30 * s, 24 * s);
                    g.FillEllipse(cloud, x - 18 * s, y - 20 * s, 38 * s, 38 * s);
                    g.FillEllipse(cloud, x + 8 * s, y - 4 * s, 28 * s, 24 * s);
                    g.FillRectangle(cloud, x - 20 * s, y + 8 * s, 42 * s, 14 * s);
                }
            }
            bool snow = (code >= 71 && code <= 77) || code == 85 || code == 86;
            if (code >= 51 && code < 95)
                for (int i = 0; i < 4; i++)
                {
                    float x = cx - 18 + i * 12,
                        y = cy + 26;
                    if (snow)
                        g.FillEllipse(Brushes.White, x - 3, y, 6, 6);
                    else
                        g.DrawLine(rain, x + 3, y, x - 1, y + 9);
                }
            if (code >= 95)
                g.FillPolygon(
                    new SolidBrush(Theme.Gold),
                    new[]
                    {
                        new PointF(cx + 2, cy + 14),
                        new PointF(cx - 10, cy + 32),
                        new PointF(cx, cy + 32),
                        new PointF(cx - 6, cy + 46),
                        new PointF(cx + 14, cy + 26),
                        new PointF(cx + 3, cy + 26),
                        new PointF(cx + 10, cy + 14),
                    }
                );
        }
    }
}

class Place
{
    public string Label,
        Value;

    public override string ToString()
    {
        return Label;
    }
}

class CityPicker : Form
{
    static readonly string[] presets =
    {
        "New York, NY|40.7128|-74.0060",
        "Boston, MA|42.3601|-71.0589",
        "Philadelphia, PA|39.9526|-75.1652",
        "Atlanta, GA|33.7490|-84.3880",
        "Miami, FL|25.7617|-80.1918",
        "Chicago, IL|41.8781|-87.6298",
        "Houston, TX|29.7604|-95.3698",
        "Dallas, TX|32.7767|-96.7970",
        "Austin, TX|30.2672|-97.7431",
        "Denver, CO|39.7392|-104.9903",
        "Phoenix, AZ|33.4484|-112.0740",
        "Las Vegas, NV|36.1699|-115.1398",
        "Los Angeles, CA|34.0522|-118.2437",
        "San Diego, CA|32.7157|-117.1611",
        "San Jose, CA|37.3382|-121.8863",
        "Seattle, WA|47.6062|-122.3321",
    };

    readonly ComboBox favorites = new ComboBox
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        FlatStyle = FlatStyle.Flat,
        Dock = DockStyle.Top,
        Font = Theme.Font(11),
    };
    readonly TextBox box = new TextBox
    {
        Dock = DockStyle.Top,
        BorderStyle = BorderStyle.FixedSingle,
        Font = Theme.Font(11),
    };
    readonly ListBox results = new ListBox
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        Font = Theme.Font(11),
        IntegralHeight = false,
    };
    readonly Label hint = new Label
    {
        Dock = DockStyle.Bottom,
        Height = 28,
        ForeColor = Theme.Dim,
        TextAlign = ContentAlignment.MiddleLeft,
        Text = "Type a city name to search",
    };
    readonly System.Windows.Forms.Timer delay = new System.Windows.Forms.Timer { Interval = 450 };
    string chosen;

    CityPicker()
    {
        Text = "Weather city";
        ClientSize = new Size(430, 450);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Padding = new Padding(18);
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath));
        Native.BlackTitleBar(this);
        favorites.BackColor = box.BackColor = results.BackColor = Theme.PanelHi;
        favorites.ForeColor = box.ForeColor = results.ForeColor = Color.White;
        Theme.Placeholder(box, "e.g. London");

        favorites.Items.Add(new Place { Label = "Choose a city..." });
        foreach (var p in presets)
            favorites.Items.Add(new Place { Label = p.Substring(0, p.IndexOf('|')), Value = p });
        favorites.SelectedIndex = 0;
        favorites.SelectedIndexChanged += delegate
        {
            var p = favorites.SelectedItem as Place;
            if (p != null && p.Value != null)
            {
                chosen = p.Value;
                DialogResult = DialogResult.OK;
            }
        };

        var head1 = new Label
        {
            Text = "Popular cities",
            Dock = DockStyle.Top,
            Height = 26,
            ForeColor = Color.Gainsboro,
            Font = Theme.Font(10, FontStyle.Bold),
        };
        var head2 = new Label
        {
            Text = "Or search any city in the world",
            Dock = DockStyle.Top,
            Height = 40,
            ForeColor = Color.Gainsboro,
            Font = Theme.Font(10, FontStyle.Bold),
            TextAlign = ContentAlignment.BottomLeft,
        };
        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 10, 0, 0) };
        host.Controls.Add(results);
        // docked controls stack in reverse order of adding
        Controls.Add(host);
        Controls.Add(hint);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6 });
        Controls.Add(box);
        Controls.Add(head2);
        Controls.Add(favorites);
        Controls.Add(head1);

        box.TextChanged += delegate
        {
            delay.Stop();
            delay.Start();
        };
        delay.Tick += delegate
        {
            delay.Stop();
            Search(box.Text.Trim());
        };
        results.DoubleClick += delegate
        {
            Choose();
        };
        results.KeyDown += (o, e) =>
        {
            if (e.KeyCode == Keys.Enter)
                Choose();
        };
        box.KeyDown += (o, e) =>
        {
            if (e.KeyCode == Keys.Down && results.Items.Count > 0)
            {
                results.Focus();
                results.SelectedIndex = 0;
            }
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (results.Items.Count > 0)
                {
                    results.SelectedIndex = Math.Max(0, results.SelectedIndex);
                    Choose();
                }
            }
        };
        FormClosed += delegate
        {
            delay.Dispose();
        };
    }

    void Choose()
    {
        var p = results.SelectedItem as Place;
        if (p == null)
            return;
        chosen = p.Value;
        DialogResult = DialogResult.OK;
    }

    void Search(string query)
    {
        if (query.Length < 2)
        {
            results.Items.Clear();
            hint.Text = "Type a city name to search";
            return;
        }
        hint.Text = "Searching...";
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                var found = new List<Place>();
                string note = "";
                try
                {
                    var json = Web.Get(
                        "https://geocoding-api.open-meteo.com/v1/search?count=8&language=en&name=" + Uri.EscapeDataString(query)
                    );
                    foreach (var o in Json.Objects(json, "latitude"))
                    {
                        var name = Json.Text(o, "name");
                        var admin = Json.Text(o, "admin1");
                        var country = Json.Text(o, "country");
                        var lat = Json.Number(o, "latitude");
                        var lon = Json.Number(o, "longitude");
                        if (name == "" || lat == "" || lon == "")
                            continue;
                        var label = name + (admin != "" ? ", " + admin : "") + (country != "" ? ", " + country : "");
                        found.Add(new Place { Label = label, Value = label + "|" + lat + "|" + lon });
                    }
                    if (found.Count == 0)
                        note = "No cities found";
                }
                catch (Exception x)
                {
                    note = "Search failed: " + x.Message;
                }
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    if (IsDisposed || box.Text.Trim() != query)
                                        return; // typing moved on
                                    results.Items.Clear();
                                    foreach (var p in found)
                                        results.Items.Add(p);
                                    if (results.Items.Count > 0)
                                        results.SelectedIndex = 0;
                                    hint.Text = note != "" ? note : "Double-click a city, or press Enter";
                                }
                            )
                        )
                );
            }
        );
    }

    // Returns "label|lat|lon", or null if cancelled
    public static string Pick(IWin32Window owner)
    {
        using (var f = new CityPicker())
            return f.ShowDialog(owner) == DialogResult.OK ? f.chosen : null;
    }
}
