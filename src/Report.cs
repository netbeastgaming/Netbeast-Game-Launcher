// Netbeast - "Report a problem": tells the developer what went wrong, in your own words. Only what you see in the window is sent, and only when you press Send.
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

class ReportWindow : Form
{
    readonly TextBox what = new TextBox(),
        who = new TextBox(),
        info = new TextBox();
    readonly CheckBox with = new CheckBox();
    readonly Label state = new Label();
    readonly Button send;
    static DateTime last = DateTime.MinValue;

    ReportWindow(string storesFound)
    {
        Text = "Report a problem";
        ClientSize = new Size(600, 596);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        Native.BlackTitleBar(this);
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Controls.Add(
            new Label
            {
                Text = "\uD83D\uDC1E  Report a problem",
                AutoSize = true,
                Location = new Point(20, 14),
                Font = Theme.Font(16, FontStyle.Bold),
                UseMnemonic = false,
            }
        );
        Say("What happened? What did you expect instead?", 56);
        Box(what, 78, 150, true);
        what.MaxLength = 1500;
        Say("How can the developer reach you? (optional: Discord name or email)", 240);
        Box(who, 262, 26, false);
        who.MaxLength = 100;
        with.Text = "Send this too. It helps to find the cause:";
        with.Checked = true;
        with.AutoSize = true;
        with.Location = new Point(22, 302);
        Controls.Add(with);
        Box(info, 328, 176, true);
        info.ReadOnly = true;
        info.ForeColor = Color.Silver;
        info.Font = new Font("Consolas", 8.5f);
        info.Text = "Looking\u2026";
        with.CheckedChanged += delegate
        {
            info.Enabled = with.Checked;
        };
        state.Location = new Point(20, 514);
        state.Size = new Size(330, 66);
        state.ForeColor = Theme.Dim;
        state.Font = Theme.Font(9);
        state.UseMnemonic = false;
        state.Text = CrashReport.CanSend
            ? "Goes to the developer\u2019s private Discord channel. Don\u2019t include passwords."
            : "Opens GitHub in your browser with this filled in. Reports there are public.";
        Controls.Add(state);
        send = Theme.FlatButton(CrashReport.CanSend ? "Send" : "Continue on GitHub", 130, 36);
        send.TextAlign = ContentAlignment.MiddleCenter;
        send.Padding = Padding.Empty;
        send.BackColor = Theme.Accent;
        send.Location = new Point(450, 520);
        send.Click += delegate
        {
            Go();
        };
        Controls.Add(send);
        var close = Theme.FlatButton("Close", 84, 36);
        close.TextAlign = ContentAlignment.MiddleCenter;
        close.Padding = Padding.Empty;
        close.BackColor = Theme.PanelHi;
        close.Location = new Point(358, 520);
        close.DialogResult = DialogResult.Cancel;
        Controls.Add(close);
        CancelButton = close;
        Shown += delegate
        {
            what.Focus();
            ThreadPool.QueueUserWorkItem(
                delegate
                {
                    string t;
                    try
                    {
                        t = Details(storesFound);
                    }
                    catch
                    {
                        t = "Netbeast " + Program.Version;
                    }
                    Program.Try(
                        () =>
                            BeginInvoke(
                                (Action)(
                                    () =>
                                    {
                                        if (!IsDisposed)
                                            info.Text = t.Replace("\r", "").Replace("\n", "\r\n");
                                    }
                                )
                            )
                    );
                }
            );
        };
    }

    void Say(string t, int y)
    {
        Controls.Add(
            new Label
            {
                Text = t,
                AutoSize = true,
                Location = new Point(20, y),
                UseMnemonic = false,
            }
        );
    }

    void Box(TextBox b, int y, int h, bool lines)
    {
        b.Multiline = lines;
        b.ScrollBars = lines ? ScrollBars.Vertical : ScrollBars.None;
        b.AcceptsReturn = lines;
        b.Location = new Point(22, y);
        b.Size = new Size(556, h);
        b.BorderStyle = BorderStyle.FixedSingle;
        b.BackColor = Theme.PanelHi;
        b.ForeColor = Color.White;
        Controls.Add(b);
    }

    // About this PC and Netbeast: no names, places, sign-ins or game titles
    internal static string Details(string stores)
    {
        var sb = new StringBuilder();
        Action<string, Func<string>> add = (n, f) =>
        {
            string v = null;
            try
            {
                v = f();
            }
            catch { }
            if (!string.IsNullOrEmpty(v))
                sb.Append(n.PadRight(11)).Append(v).Append('\n');
        };
        add(
            "Netbeast",
            () =>
                Program.Version
                + (
                    LinuxApp.File != null ? " (AppImage)"
                    : Program.OnMono ? " (Mono)"
                    : ""
                )
        );
        add(
            "System",
            () =>
                Program.Linux
                    ? "Linux "
                        + (
                            (
                                File.Exists("/etc/os-release")
                                    ? File.ReadAllLines("/etc/os-release")
                                        .Where(l => l.StartsWith("PRETTY_NAME="))
                                        .Select(l => l.Substring(12).Trim('"'))
                                        .FirstOrDefault()
                                    : null
                            ) ?? ""
                        )
                    : "Windows " + Environment.OSVersion.Version
        );
        add("Processor", () => MyPc.Get().Cpu);
        add(
            "Graphics",
            () =>
            {
                var g = MyPc.Get().Gpu;
                return g.Contains("unavailable") ? null : g;
            }
        );
        add(
            "Memory",
            () =>
            {
                var g = MyPc.Get().RamGb;
                return g > 0 ? g.ToString("0") + " GB" : null;
            }
        );
        add("Screens", () => string.Join(", ", Screen.AllScreens.Select(s => s.Bounds.Width + "x" + s.Bounds.Height).ToArray()));
        add("Games", () => stores);
        add("Theme", () => Settings.Theme + (Settings.Minimal ? ", minimal mode" : "") + (Settings.Transparent ? ", see-through" : ""));
        var crash = CrashReport.Last(14);
        if (crash != null)
            sb.Append("\nThe last crash:\n").Append(crash.Trim()).Append('\n');
        return sb.ToString();
    }

    void Go()
    {
        var text = what.Text.Trim();
        if (text.Length < 5)
        {
            state.ForeColor = Theme.Gold;
            state.Text = "Write a few words about what happened first.";
            what.Focus();
            return;
        }
        var from = who.Text.Trim();
        var more = with.Checked ? info.Text.Replace("\r", "") : "Netbeast " + Program.Version + "\n";
        if (!CrashReport.CanSend)
        {
            OnGitHub(text, more);
            return;
        }
        if ((DateTime.Now - last).TotalSeconds < 60)
        {
            state.ForeColor = Theme.Gold;
            state.Text = "You just sent one. Wait a minute before the next.";
            return;
        }
        send.Enabled = false;
        send.Text = "Sending\u2026";
        state.ForeColor = Theme.Dim;
        state.Text = "";
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                bool ok = CrashReport.Problem(text, from, more);
                Program.Try(
                    () =>
                        BeginInvoke(
                            (Action)(
                                () =>
                                {
                                    if (IsDisposed)
                                        return;
                                    send.Text = "Send";
                                    if (ok)
                                    {
                                        last = DateTime.Now;
                                        what.Text = "";
                                        state.ForeColor = Color.FromArgb(70, 210, 130);
                                        state.Text = "Sent. Thank you, this helps make Netbeast better.";
                                        send.Enabled = true;
                                        return;
                                    }
                                    send.Enabled = true;
                                    state.ForeColor = Theme.Gold;
                                    state.Text = "It couldn\u2019t be sent. Your text is still here.";
                                    if (
                                        MessageBox.Show(
                                            this,
                                            "The report couldn\u2019t be sent. Open it on GitHub instead?\n\nReports on GitHub are public, so your contact details are left out.",
                                            "Report a problem",
                                            MessageBoxButtons.YesNo,
                                            MessageBoxIcon.Question
                                        ) == DialogResult.Yes
                                    )
                                        OnGitHub(text, more);
                                }
                            )
                        )
                );
            }
        );
    }

    static void OnGitHub(string text, string more)
    {
        if (more.Length > 2500)
            more = more.Substring(0, 2500) + "\n(shortened)";
        Program.Try(
            () =>
                Program.Open(
                    "https://github.com/netbeastgaming/Netbeast-Game-Launcher/issues/new?title="
                        + Uri.EscapeDataString(Title(text))
                        + "&body="
                        + Uri.EscapeDataString(text + "\n\n```\n" + more + "\n```")
                )
        );
    }

    internal static string Title(string text)
    {
        var l = text.Split('\n')[0].Trim();
        return l.Length > 70 ? l.Substring(0, 67) + "..." : l;
    }

    public static void Open(IWin32Window owner, string stores)
    {
        using (var w = new ReportWindow(stores))
            w.ShowDialog(owner);
    }
}
