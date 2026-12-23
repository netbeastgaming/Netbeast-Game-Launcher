// Netbeast - back up and restore your library data (collections, ratings, completion, notes, wishlist, hidden games,
// launch options, playtime history and all settings). Saves to a single .nbbackup (zip) file you can keep or move to another PC.
using System;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Windows.Forms;

static class BackupData {
  // The data files worth backing up. Account/credential files and re-downloadable caches (covers, WebView data) are left out.
  static readonly string[] Files = { "settings.txt", "notes.txt", "launchopts.txt", "played.txt", "playdays.txt", "plugins.txt", "upcoming.txt" };

  public static int Export(string zipPath) {
    int n = 0;
    if (File.Exists(zipPath)) File.Delete(zipPath);
    using (var z = ZipFile.Open(zipPath, ZipArchiveMode.Create))
      foreach (var f in Files) {
        var p = Path.Combine(Program.DataDir, f);
        if (File.Exists(p)) { z.CreateEntryFromFile(p, f); n++; }
      }
    return n;
  }

  public static int Import(string zipPath) {
    int n = 0;
    Directory.CreateDirectory(Program.DataDir);
    using (var z = ZipFile.OpenRead(zipPath))
      foreach (var e in z.Entries) {
        if (string.IsNullOrEmpty(e.Name)) continue;
        if (Array.IndexOf(Files, e.FullName) < 0) continue;          // only our known data files
        e.ExtractToFile(Path.Combine(Program.DataDir, e.Name), true);
        n++;
      }
    return n;
  }
}

class BackupWindow : Form {
  BackupWindow() {
    Text = "Back up & restore"; ClientSize = new Size(500, 288); StartPosition = FormStartPosition.CenterParent;
    FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10); ShowInTaskbar = false;
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
    Native.BlackTitleBar(this);

    var title = new Label { Text = "Back up & restore your library data", Location = new Point(20, 18), AutoSize = true, Font = Theme.Font(14, FontStyle.Bold), UseMnemonic = false };
    var what = new Label { Text = "Saves your collections, star ratings, completion status, notes, wishlist,\nhidden games, launch options, playtime history and all settings to a single\nfile. Your game files and sign-ins aren't included.", Location = new Point(22, 50), AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Font(9) };

    var backup = Theme.FlatButton("\uD83D\uDCBE  Back up to a file\u2026", 440, 44); backup.Location = new Point(30, 130); backup.BackColor = Theme.Accent; backup.TextAlign = ContentAlignment.MiddleCenter; backup.Padding = Padding.Empty; backup.Font = Theme.Font(10, FontStyle.Bold);
    backup.Click += delegate {
      using (var d = new SaveFileDialog { Filter = "Netbeast backup (*.nbbackup)|*.nbbackup", FileName = "Netbeast-" + DateTime.Now.ToString("yyyy-MM-dd") + ".nbbackup" }) {
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try { int n = BackupData.Export(d.FileName); MessageBox.Show(this, "Backed up " + n + " data file" + (n == 1 ? "" : "s") + " to:\n" + d.FileName, "Backup complete", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        catch (Exception x) { MessageBox.Show(this, "Couldn't create the backup:\n" + x.Message, "Backup", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
      }
    };

    var restore = Theme.FlatButton("\u21BA  Restore from a file\u2026", 440, 44); restore.Location = new Point(30, 184); restore.BackColor = Theme.PanelHi; restore.TextAlign = ContentAlignment.MiddleCenter; restore.Padding = Padding.Empty; restore.Font = Theme.Font(10, FontStyle.Bold);
    restore.Click += delegate {
      using (var d = new OpenFileDialog { Filter = "Netbeast backup (*.nbbackup)|*.nbbackup|All files (*.*)|*.*" }) {
        if (d.ShowDialog(this) != DialogResult.OK) return;
        if (MessageBox.Show(this, "Restore your library data from this backup?\n\nThis replaces your current collections, ratings, notes, settings and more with the ones in the file. Netbeast will restart to apply them.", "Restore", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
        try {
          int n = BackupData.Import(d.FileName);
          if (n == 0) { MessageBox.Show(this, "That file didn't contain any Netbeast data.", "Restore", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
          MessageBox.Show(this, "Restored " + n + " data file" + (n == 1 ? "" : "s") + ". Netbeast will restart now.", "Restore complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
          Settings.Frozen = true;                // closing must not write the old settings over the restored ones
          Program.Try(Program.Restart);
        } catch (Exception x) { MessageBox.Show(this, "Couldn't restore the backup:\n" + x.Message, "Restore", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
      }
    };

    var close = Theme.FlatButton("Close", 90, 28); close.Location = new Point(380, 250); close.BackColor = Theme.Panel; close.TextAlign = ContentAlignment.MiddleCenter; close.Padding = Padding.Empty; close.Click += delegate { Close(); };
    Controls.AddRange(new Control[] { title, what, backup, restore, close });
    CancelButton = close;
  }

  public static void Open(IWin32Window owner) { using (var w = new BackupWindow()) w.ShowDialog(owner); }
}
