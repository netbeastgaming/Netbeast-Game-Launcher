// Netbeast - Screenshots gallery: browse screenshots from your Steam library and a Netbeast captures folder.
// Read-only: clicking a thumbnail opens the full image in your default viewer. Nothing is uploaded.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

class ScreenshotsWindow : Form
{
    readonly FlowLayoutPanel flow = new FlowLayoutPanel();
    readonly Label empty = new Label();

    ScreenshotsWindow()
    {
        Text = "Screenshots";
        ClientSize = new Size(820, 620);
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(560, 440);
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        ShowInTaskbar = false;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);

        var title = new Label
        {
            Text = "\uD83D\uDDBC  Screenshots",
            Location = new Point(18, 14),
            AutoSize = true,
            Font = Theme.Font(16, FontStyle.Bold),
            UseMnemonic = false,
        };
        var sub = new Label
        {
            Text = "From your Steam screenshots and the Netbeast captures folder. Click one to open it full size.",
            Location = new Point(20, 46),
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Font(8.5f),
        };
        Controls.Add(title);
        Controls.Add(sub);

        flow.Location = new Point(14, 76);
        flow.Size = new Size(792, 496);
        flow.AutoScroll = true;
        flow.BackColor = Theme.Panel;
        flow.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
        flow.Padding = new Padding(8);
        Controls.Add(flow);

        empty.Text = "Scanning for screenshots\u2026";
        empty.AutoSize = true;
        empty.ForeColor = Theme.Dim;
        empty.Location = new Point(28, 92);
        Controls.Add(empty);
        empty.BringToFront();

        var openFolder = Theme.FlatButton("Open captures folder", 180, 34);
        openFolder.TextAlign = ContentAlignment.MiddleCenter;
        openFolder.Padding = Padding.Empty;
        openFolder.BackColor = Theme.PanelHi;
        openFolder.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        openFolder.Location = new Point(14, 580);
        openFolder.Click += delegate
        {
            Program.Try(() =>
            {
                Directory.CreateDirectory(CaptureDir);
                Program.Open(CaptureDir);
            });
        };
        var close = Theme.FlatButton("Close", 100, 34);
        close.TextAlign = ContentAlignment.MiddleCenter;
        close.Padding = Padding.Empty;
        close.BackColor = Theme.PanelHi;
        close.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
        close.Location = new Point(820 - 20 - 100, 580);
        close.Click += delegate
        {
            Close();
        };
        CancelButton = close;
        Controls.Add(openFolder);
        Controls.Add(close);
    }

    bool started;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (started)
            return;
        started = true; // the handle exists now, so BeginInvoke from the scan thread is safe
        new Thread(Load) { IsBackground = true }.Start();
    }

    static string CaptureDir
    {
        get { return Path.Combine(Program.DataDir, "Screenshots"); }
    }

    static List<string> Gather()
    {
        var list = new List<string>();
        Program.Try(() =>
        {
            if (Directory.Exists(CaptureDir))
                list.AddRange(Directory.GetFiles(CaptureDir, "*.png").Concat(Directory.GetFiles(CaptureDir, "*.jpg")));
        });
        Program.Try(() =>
        {
            var root = Library.SteamRoot;
            if (string.IsNullOrEmpty(root))
                return;
            var ud = Path.Combine(root, "userdata");
            if (!Directory.Exists(ud))
                return;
            foreach (var user in Directory.GetDirectories(ud))
            {
                var remote = Path.Combine(user, "760", "remote");
                if (!Directory.Exists(remote))
                    continue;
                foreach (var app in Directory.GetDirectories(remote))
                {
                    var shots = Path.Combine(app, "screenshots");
                    if (!Directory.Exists(shots))
                        continue;
                    Program.Try(() => list.AddRange(Directory.GetFiles(shots, "*.jpg")));
                }
            }
        });
        return list.Where(f =>
            {
                try
                {
                    return new FileInfo(f).Length > 0;
                }
                catch
                {
                    return false;
                }
            })
            .OrderByDescending(f =>
            {
                try
                {
                    return File.GetLastWriteTimeUtc(f);
                }
                catch
                {
                    return DateTime.MinValue;
                }
            })
            .Take(120)
            .ToList();
    }

    new void Load()
    {
        var files = Gather();
        foreach (var file in files)
        {
            Image thumb = null;
            Program.Try(() =>
            {
                using (var src = Image.FromFile(file))
                {
                    int tw = 180,
                        th = Math.Max(1, (int)(src.Height * (180.0 / src.Width)));
                    if (th > 180)
                    {
                        th = 120;
                        tw = Math.Max(1, (int)(src.Width * (120.0 / src.Height)));
                    }
                    var bmp = new Bitmap(tw, th);
                    using (var gr = Graphics.FromImage(bmp))
                    {
                        gr.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        gr.DrawImage(src, 0, 0, tw, th);
                    }
                    thumb = bmp;
                }
            });
            if (thumb == null)
                continue;
            var path = file;
            var img = thumb;
            if (!IsHandleCreated)
            {
                img.Dispose();
                return;
            }
            BeginInvoke(
                (Action)(
                    () =>
                    {
                        var pb = new PictureBox
                        {
                            Image = img,
                            SizeMode = PictureBoxSizeMode.Zoom,
                            Width = 186,
                            Height = 126,
                            Margin = new Padding(6),
                            BackColor = Color.Black,
                            Cursor = Cursors.Hand,
                        };
                        pb.Click += delegate
                        {
                            Program.Try(() => Program.Open(path));
                        };
                        flow.Controls.Add(pb);
                        empty.Visible = false;
                    }
                )
            );
        }
        if (IsHandleCreated)
            BeginInvoke(
                (Action)(
                    () =>
                    {
                        if (flow.Controls.Count == 0)
                        {
                            empty.Text =
                                "No screenshots found yet. Steam saves yours under Steam \u2192 userdata; or drop images into the captures folder below.";
                            empty.Visible = true;
                        }
                    }
                )
            );
    }

    public static void Open(IWin32Window owner)
    {
        using (var w = new ScreenshotsWindow())
            w.ShowDialog(owner);
    }
}
