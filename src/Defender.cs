// Netbeast - offer to add a Windows Defender exclusion for Netbeast, so its real-time scanning doesn't flag or slow
// it on startup. Netbeast is new and unsigned, which Defender treats as suspicious. Adding the exclusion needs
// administrator rights, so Windows shows a UAC prompt; the person does it themselves and can always say no.
// Windows "Tamper Protection" (on by default) can block apps from changing exclusions even with admin, so when the
// change doesn't take, Netbeast points the person to do it by hand in Windows Security.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;

static class Defender
{
    public enum Result
    {
        Added,
        Cancelled,
        Blocked,
        NoDefender,
    }

    // The folder Netbeast runs from, and its settings folder: both are excluded together
    internal static string ExeDir
    {
        get
        {
            try
            {
                return Path.GetDirectoryName(Updater.ExePath);
            }
            catch
            {
                return null;
            }
        }
    }
    static string[] Paths
    {
        get
        {
            var list = new System.Collections.Generic.List<string>();
            var dir = ExeDir;
            if (!string.IsNullOrEmpty(dir))
                list.Add(dir);
            list.Add(Program.DataDir);
            return list.ToArray();
        }
    }

    static string Quoted(string s)
    {
        return "'" + (s ?? "").Replace("'", "''") + "'";
    }

    static string QuotedPaths()
    {
        return string.Join(",", Paths.Select(Quoted));
    }

    // Runs a bit of PowerShell. asAdmin shows the UAC prompt; the result is its exit code (-2 = UAC cancelled, -1 = couldn't run).
    static string PowerShell(string script, bool asAdmin, out int exit)
    {
        exit = -1;
        try
        {
            var psi = new ProcessStartInfo(
                "powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -Command \"" + script.Replace("\"", "\\\"") + "\""
            )
            {
                UseShellExecute = asAdmin,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            if (asAdmin)
                psi.Verb = "runas"; // ask Windows for administrator rights (the UAC prompt)
            else
            {
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
            }
            using (var p = Process.Start(psi))
            {
                string outp = asAdmin ? "" : p.StandardOutput.ReadToEnd();
                p.WaitForExit(asAdmin ? 120000 : 15000);
                exit = p.HasExited ? p.ExitCode : -1;
                return outp;
            }
        }
        catch (System.ComponentModel.Win32Exception)
        {
            exit = -2;
            return null;
        } // the person cancelled the UAC prompt
        catch
        {
            return null;
        }
    }

    // Is Netbeast's folder already excluded? null = couldn't tell (no Defender in charge, or the check failed)
    public static bool? IsExcluded()
    {
        if (Program.Linux)
            return null;
        int exit;
        var outp = PowerShell(
            "try { (Get-MpPreference -ErrorAction Stop).ExclusionPath -join '|' } catch { 'NODEFENDER' }",
            false,
            out exit
        );
        if (outp == null || exit != 0)
            return null;
        outp = outp.Trim();
        if (outp == "NODEFENDER")
            return null; // Defender isn't the antivirus in charge (another one is)
        var have = outp.Split('|').Select(s => s.Trim().TrimEnd('\\')).Where(s => s.Length > 0).ToArray();
        var dir = ExeDir;
        return dir != null && have.Any(h => h.Equals(dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
    }

    // Adds the exclusion (one UAC prompt). The elevated step adds it AND checks it landed, so Tamper Protection blocking it
    // shows up as Blocked rather than a false success.
    public static Result Add()
    {
        if (Program.Linux)
            return Result.Blocked;
        var dir = (ExeDir ?? "").TrimEnd('\\');
        string script =
            "try { Add-MpPreference -ExclusionPath "
            + QuotedPaths()
            + " -ErrorAction Stop } catch { exit 4 }; "
            + "$e = (Get-MpPreference).ExclusionPath; "
            + "if ($e | Where-Object { $_.TrimEnd('\\') -ieq "
            + Quoted(dir)
            + " }) { exit 0 } else { exit 3 }";
        int exit;
        PowerShell(script, true, out exit);
        if (exit == -2)
            return Result.Cancelled; // cancelled at the UAC prompt
        if (exit == 0)
            return Result.Added;
        return Result.Blocked; // added but didn't stick (Tamper Protection), or the command failed
    }

    // Opens Windows Security at the Virus & threat protection settings (where Exclusions and Tamper Protection live),
    // and copies the folder path so it can be pasted into "Add an exclusion".
    public static void OpenWindowsSecurity()
    {
        Program.Try(() =>
        {
            var d = ExeDir;
            if (d != null)
                Clipboard.SetText(d);
        });
        if (!Program.Try2(() => Program.Open("windowsdefender://threatsettings")))
            Program.Try(() => Program.Open("windowsdefender:"));
    }

    // The manual steps, shown when the change is blocked
    public static string ManualSteps()
    {
        return "Windows Tamper Protection is most likely blocking apps from changing exclusions.\n\n"
            + "To add it by hand:\n"
            + "1. Open Windows Security \u2192 Virus & threat protection.\n"
            + "2. Under \u201CVirus & threat protection settings\u201D click Manage settings.\n"
            + "3. (If you want Netbeast to add it for you in future, turn Tamper Protection off here.)\n"
            + "4. Scroll to Exclusions \u2192 Add or remove exclusions \u2192 Add an exclusion \u2192 Folder.\n"
            + "5. Paste this folder (it's on your clipboard) and choose it:\n     "
            + (ExeDir ?? "");
    }

    // On startup: if Netbeast isn't excluded yet and we haven't asked before, offer it once.
    public static void OfferOnce(IWin32Window owner)
    {
        if (Program.Linux || Settings.DefenderAsked)
            return;
        System.Threading.ThreadPool.QueueUserWorkItem(
            delegate
            {
                var excluded = IsExcluded();
                if (excluded != false)
                {
                    Settings.DefenderAsked = true;
                    Program.Try(Settings.Save);
                    return;
                } // already excluded, or no Defender to ask about
                Program.Try(() =>
                {
                    var form = owner as Form;
                    Action ask = () =>
                    {
                        Settings.DefenderAsked = true;
                        Program.Try(Settings.Save);
                        using (var d = new Dialog())
                            d.ShowDialog(owner);
                    };
                    if (form != null && form.IsHandleCreated)
                        form.BeginInvoke(ask);
                    else
                        ask();
                });
            }
        );
    }

    // When an add was Blocked: explain and offer to open Windows Security so the person can add it by hand
    public static void AfterBlocked(IWin32Window owner)
    {
        if (
            MessageBox.Show(
                owner,
                ManualSteps() + "\n\nOpen Windows Security now?",
                "Add Netbeast exclusion",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information
            ) == DialogResult.Yes
        )
            OpenWindowsSecurity();
    }

    // A friendly explain-and-choose dialog (not a bare Yes/No box)
    class Dialog : Form
    {
        public Dialog()
        {
            Text = "Windows Defender";
            ClientSize = new System.Drawing.Size(460, 296);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Theme.Bg;
            ForeColor = System.Drawing.Color.White;
            Font = Theme.Font(10);
            Native.BlackTitleBar(this);
            Program.Try(() => Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath));
            Controls.Add(
                new Label
                {
                    Text = "Add Netbeast to Windows Defender's exclusions?",
                    Location = new System.Drawing.Point(20, 18),
                    AutoSize = true,
                    Font = Theme.Font(12, System.Drawing.FontStyle.Bold),
                }
            );
            Controls.Add(
                new Label
                {
                    Location = new System.Drawing.Point(20, 52),
                    Size = new System.Drawing.Size(420, 166),
                    ForeColor = System.Drawing.Color.Gainsboro,
                    Font = Theme.Font(9.5f),
                    Text =
                        "Netbeast is a new app and isn't digitally signed yet, so Windows Defender may flag it or slow it down when it starts.\n\nExcluding Netbeast's own folder stops that. Windows will ask for administrator permission.\n\nOnly do this for apps you trust. You can undo it any time in Windows Security, under Exclusions.",
                }
            );
            var yes = Theme.FlatButton("Add exclusion", 150, 36);
            yes.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            yes.Padding = Padding.Empty;
            yes.BackColor = Theme.Accent;
            yes.Location = new System.Drawing.Point(20, 240);
            var no = Theme.FlatButton("Not now", 110, 36);
            no.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            no.Padding = Padding.Empty;
            no.BackColor = Theme.PanelHi;
            no.Location = new System.Drawing.Point(180, 240);
            var status = new Label
            {
                Location = new System.Drawing.Point(300, 238),
                Size = new System.Drawing.Size(150, 40),
                ForeColor = Theme.Dim,
                Font = Theme.Font(9),
                TextAlign = System.Drawing.ContentAlignment.MiddleLeft,
            };
            yes.Click += delegate
            {
                yes.Enabled = false;
                status.ForeColor = Theme.Dim;
                status.Text = "Asking Windows\u2026";
                System.Threading.ThreadPool.QueueUserWorkItem(
                    delegate
                    {
                        Result r = Defender.Add();
                        Program.Try(
                            () =>
                                BeginInvoke(
                                    (Action)(
                                        () =>
                                        {
                                            if (r == Result.Added)
                                            {
                                                status.ForeColor = System.Drawing.Color.FromArgb(120, 210, 120);
                                                status.Text = "Added \u2714";
                                                var close = new Timer { Interval = 1100 };
                                                close.Tick += delegate
                                                {
                                                    close.Stop();
                                                    Close();
                                                };
                                                close.Start();
                                                return;
                                            }
                                            yes.Enabled = true;
                                            if (r == Result.Cancelled)
                                            {
                                                status.ForeColor = Theme.Dim;
                                                status.Text = "";
                                                return;
                                            }
                                            if (r == Result.NoDefender)
                                            {
                                                status.ForeColor = Theme.Dim;
                                                status.Text = "Defender isn't in charge here.";
                                                return;
                                            }
                                            status.ForeColor = System.Drawing.Color.FromArgb(255, 150, 150);
                                            status.Text = "Blocked \u2014 see the steps";
                                            Defender.AfterBlocked(this);
                                        }
                                    )
                                )
                        );
                    }
                );
            };
            no.Click += delegate
            {
                Close();
            };
            Controls.Add(yes);
            Controls.Add(no);
            Controls.Add(status);
            Sfx.Hook(this);
        }
    }
}
