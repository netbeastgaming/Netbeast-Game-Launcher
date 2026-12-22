// Netbeast - offer to add a Windows Defender exclusion for Netbeast, so its real-time scanning doesn't flag or slow
// it on startup. Netbeast is new and unsigned, which Defender treats as suspicious. Adding the exclusion needs
// administrator rights, so Windows shows a UAC prompt; the person does it themselves and can always say no.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;

static class Defender {
  // The folder Netbeast runs from, and its settings folder: both are excluded together
  static string ExeDir { get { try { return Path.GetDirectoryName(Updater.ExePath); } catch { return null; } } }
  static string[] Paths {
    get {
      var list = new System.Collections.Generic.List<string>();
      var dir = ExeDir; if (!string.IsNullOrEmpty(dir)) list.Add(dir);
      list.Add(Program.DataDir);
      return list.ToArray();
    }
  }

  // Runs a bit of PowerShell and gives back what it wrote (null when it couldn't run)
  static string PowerShell(string script, bool asAdmin, out int exit) {
    exit = -1;
    try {
      var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + script.Replace("\"", "\\\"") + "\"") { UseShellExecute = asAdmin, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
      if (asAdmin) psi.Verb = "runas";           // ask Windows for administrator rights (the UAC prompt)
      else { psi.RedirectStandardOutput = true; psi.RedirectStandardError = true; }
      using (var p = Process.Start(psi)) {
        string outp = asAdmin ? "" : p.StandardOutput.ReadToEnd();
        p.WaitForExit(asAdmin ? 120000 : 15000);
        exit = p.HasExited ? p.ExitCode : -1;
        return outp;
      }
    } catch (System.ComponentModel.Win32Exception) { exit = -2; return null; }   // the person cancelled the UAC prompt
    catch { return null; }
  }

  // Is Netbeast's folder already excluded? null = couldn't tell (no Defender, or the check failed)
  public static bool? IsExcluded() {
    if (Program.Linux) return null;
    int exit;
    var outp = PowerShell("try { (Get-MpPreference).ExclusionPath -join '|' } catch { 'NODEFENDER' }", false, out exit);
    if (outp == null || exit != 0) return null;
    outp = outp.Trim();
    if (outp == "NODEFENDER") return null;                 // Defender isn't the antivirus in charge (another one is)
    var have = outp.Split('|').Select(s => s.Trim().TrimEnd('\\')).Where(s => s.Length > 0).ToArray();
    var dir = ExeDir;
    return dir != null && have.Any(h => h.Equals(dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
  }

  // Adds the exclusion (one UAC prompt). Returns true when it's in place afterwards.
  public static bool Add() {
    if (Program.Linux) return false;
    var quoted = string.Join(",", Paths.Select(p => "'" + p.Replace("'", "''") + "'"));
    int exit;
    PowerShell("Add-MpPreference -ExclusionPath " + quoted, true, out exit);
    if (exit == -2) return false;                          // cancelled at the UAC prompt
    var now = IsExcluded();
    return now == true;
  }

  // Removes it again (one UAC prompt)
  public static bool Remove() {
    if (Program.Linux) return false;
    var quoted = string.Join(",", Paths.Select(p => "'" + p.Replace("'", "''") + "'"));
    int exit;
    PowerShell("Remove-MpPreference -ExclusionPath " + quoted, true, out exit);
    return exit != -2;
  }

  // On startup: if Netbeast isn't excluded yet and we haven't asked before, offer it once.
  public static void OfferOnce(IWin32Window owner) {
    if (Program.Linux || Settings.DefenderAsked) return;
    System.Threading.ThreadPool.QueueUserWorkItem(delegate {
      var excluded = IsExcluded();
      if (excluded != false) { Settings.DefenderAsked = true; Program.Try(Settings.Save); return; }   // already excluded, or no Defender to ask about
      Program.Try(() => {
        var form = owner as Form;
        Action ask = () => {
          Settings.DefenderAsked = true; Program.Try(Settings.Save);
          using (var d = new Dialog()) d.ShowDialog(owner);
        };
        if (form != null && form.IsHandleCreated) form.BeginInvoke(ask); else ask();
      });
    });
  }

  // A friendly explain-and-choose dialog (not a bare Yes/No box)
  class Dialog : Form {
    public Dialog() {
      Text = "Windows Defender"; ClientSize = new System.Drawing.Size(460, 250); FormBorderStyle = FormBorderStyle.FixedDialog;
      StartPosition = FormStartPosition.CenterParent; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
      BackColor = Theme.Bg; ForeColor = System.Drawing.Color.White; Font = Theme.Font(10);
      Native.BlackTitleBar(this);
      Program.Try(() => Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath));
      Controls.Add(new Label { Text = "Add Netbeast to Windows Defender's exclusions?", Location = new System.Drawing.Point(20, 18), AutoSize = true, Font = Theme.Font(12, System.Drawing.FontStyle.Bold) });
      Controls.Add(new Label { Location = new System.Drawing.Point(20, 52), Size = new System.Drawing.Size(420, 110), ForeColor = System.Drawing.Color.Gainsboro, Font = Theme.Font(9.5f),
        Text = "Netbeast is a new app and isn't digitally signed yet, so Windows Defender may flag it or slow it down when it starts.\n\nExcluding Netbeast's own folder stops that. Windows will ask for administrator permission.\n\nOnly do this for apps you trust. You can undo it any time in Settings." });
      var yes = Theme.FlatButton("Add exclusion", 150, 36); yes.TextAlign = System.Drawing.ContentAlignment.MiddleCenter; yes.Padding = Padding.Empty; yes.BackColor = Theme.Accent; yes.Location = new System.Drawing.Point(20, 196);
      var no = Theme.FlatButton("Not now", 110, 36); no.TextAlign = System.Drawing.ContentAlignment.MiddleCenter; no.Padding = Padding.Empty; no.BackColor = Theme.PanelHi; no.Location = new System.Drawing.Point(180, 196);
      var status = new Label { Location = new System.Drawing.Point(302, 206), Size = new System.Drawing.Size(150, 36), ForeColor = Theme.Dim, Font = Theme.Font(9) };
      yes.Click += delegate {
        yes.Enabled = false; status.Text = "Asking Windows\u2026";
        System.Threading.ThreadPool.QueueUserWorkItem(delegate {
          bool ok = Defender.Add();
          Program.Try(() => BeginInvoke((Action)(() => {
            if (ok) { status.ForeColor = System.Drawing.Color.FromArgb(120, 210, 120); status.Text = "Added \u2714"; var close = new Timer { Interval = 900 }; close.Tick += delegate { close.Stop(); Close(); }; close.Start(); }
            else { yes.Enabled = true; status.ForeColor = System.Drawing.Color.FromArgb(255, 150, 150); status.Text = "Not added."; }
          })));
        });
      };
      no.Click += delegate { Close(); };
      Controls.Add(yes); Controls.Add(no); Controls.Add(status);
      Sfx.Hook(this);
    }
  }
}
