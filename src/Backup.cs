// Netbeast - back up and restore your library data (collections, ratings, completion, notes, wishlist, hidden games,
// launch options, playtime history and all settings). Saves to a single .nbbackup (zip) file you can keep or move to another PC.
using System;
using System.IO;
using System.IO.Compression;
using System.Windows.Forms;

static class BackupData
{
    // The data files worth backing up. Account/credential files and re-downloadable caches (covers, WebView data) are left out.
    static readonly string[] Files =
    {
        "settings.txt",
        "notes.txt",
        "launchopts.txt",
        "played.txt",
        "playdays.txt",
        "plugins.txt",
        "upcoming.txt",
    };

    public static int Export(string zipPath)
    {
        int n = 0;
        if (File.Exists(zipPath))
            File.Delete(zipPath);
        using (var z = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            foreach (var f in Files)
            {
                var p = Path.Combine(Program.DataDir, f);
                if (File.Exists(p))
                {
                    z.CreateEntryFromFile(p, f);
                    n++;
                }
            }
        return n;
    }

    public static int Import(string zipPath)
    {
        int n = 0;
        Directory.CreateDirectory(Program.DataDir);
        using (var z = ZipFile.OpenRead(zipPath))
            foreach (var e in z.Entries)
            {
                if (string.IsNullOrEmpty(e.Name))
                    continue;
                if (Array.IndexOf(Files, e.FullName) < 0)
                    continue; // only our known data files
                e.ExtractToFile(Path.Combine(Program.DataDir, e.Name), true);
                n++;
            }
        return n;
    }

    // The two buttons in Settings (General, Backup)
    public static void Save(IWin32Window owner)
    {
        Settings.Save();
        using (
            var d = new SaveFileDialog
            {
                Filter = "Netbeast backup (*.nbbackup)|*.nbbackup",
                FileName = "Netbeast-" + DateTime.Now.ToString("yyyy-MM-dd") + ".nbbackup",
            }
        )
        {
            if (d.ShowDialog(owner) != DialogResult.OK)
                return;
            try
            {
                int n = BackupData.Export(d.FileName);
                MessageBox.Show(
                    owner,
                    "Backed up " + n + " data file" + (n == 1 ? "" : "s") + " to:\n" + d.FileName,
                    "Backup complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );
            }
            catch (Exception x)
            {
                MessageBox.Show(owner, "Couldn't create the backup:\n" + x.Message, "Backup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    public static void Restore(IWin32Window owner)
    {
        using (var d = new OpenFileDialog { Filter = "Netbeast backup (*.nbbackup)|*.nbbackup|All files (*.*)|*.*" })
        {
            if (d.ShowDialog(owner) != DialogResult.OK)
                return;
            if (
                MessageBox.Show(
                    owner,
                    "Restore your library data from this backup?\n\nThis replaces your current collections, ratings, notes, settings and more with the ones in the file. Netbeast will restart to apply them.",
                    "Restore",
                    MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Warning
                ) != DialogResult.OK
            )
                return;
            try
            {
                int n = BackupData.Import(d.FileName);
                if (n == 0)
                {
                    MessageBox.Show(
                        owner,
                        "That file didn't contain any Netbeast data.",
                        "Restore",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );
                    return;
                }
                MessageBox.Show(
                    owner,
                    "Restored " + n + " data file" + (n == 1 ? "" : "s") + ". Netbeast will restart now.",
                    "Restore complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );
                Settings.Frozen = true; // closing must not write the old settings over the restored ones
                Program.Try(Program.Restart);
            }
            catch (Exception x)
            {
                MessageBox.Show(
                    owner,
                    "Couldn't restore the backup:\n" + x.Message,
                    "Restore",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning
                );
            }
        }
    }
}
