// Netbeast - per-game notes: a little text note you can keep for each game (where you left off, build setups, reminders).
// Stored locally in the Netbeast data folder, keyed by the game's key. Only the optional cloud save (CloudSave.cs) copies them anywhere: to the folder the person picked.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

static class GameNotes
{
    static readonly string File = Path.Combine(Program.DataDir, "notes.txt");
    static Dictionary<string, string> notes;

    static void Load()
    {
        if (notes != null)
            return;
        notes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Program.Try(() =>
        {
            if (!System.IO.File.Exists(File))
                return;
            foreach (var line in System.IO.File.ReadAllLines(File))
            {
                int tab = line.IndexOf('\t');
                if (tab <= 0)
                    continue;
                // the note text has newlines escaped as \n so each note stays on one line
                notes[line.Substring(0, tab)] = line.Substring(tab + 1).Replace("\\n", "\n").Replace("\\\\", "\\");
            }
        });
    }

    public static string Get(Game g)
    {
        Load();
        string v;
        return g != null && notes.TryGetValue(g.Key, out v) ? v : "";
    }

    public static bool Has(Game g)
    {
        return Get(g).Trim() != "";
    }

    public static void Set(Game g, string text)
    {
        Load();
        if (g == null)
            return;
        if (string.IsNullOrEmpty(text) || text.Trim() == "")
            notes.Remove(g.Key);
        else
            notes[g.Key] = text;
        Program.Try(() =>
        {
            Directory.CreateDirectory(Program.DataDir);
            var sb = new StringBuilder();
            foreach (var kv in notes)
                sb.Append(kv.Key).Append('\t').Append(kv.Value.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "")).Append('\n');
            System.IO.File.WriteAllText(File, sb.ToString());
        });
    }
}

// A small dialog to view and edit one game's note.
class NotesWindow : Form
{
    readonly TextBox box = new TextBox();
    readonly Game game;

    NotesWindow(Game g)
    {
        game = g;
        Text = "Notes \u2014 " + g.Name;
        ClientSize = new Size(460, 360);
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(360, 260);
        BackColor = Theme.Bg;
        ForeColor = Color.White;
        Font = Theme.Font(10);
        ShowInTaskbar = false;
        Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
        Native.BlackTitleBar(this);

        var title = new Label
        {
            Text = "Notes for " + g.Name,
            Location = new Point(18, 14),
            AutoSize = true,
            Font = Theme.Font(13, FontStyle.Bold),
            UseMnemonic = false,
        };
        var sub = new Label
        {
            Text =
                (CloudSave.On ? "Saved with your cloud save" : "Kept on this PC only")
                + " \u2014 where you left off, build setups, reminders\u2026",
            Location = new Point(20, 40),
            AutoSize = true,
            ForeColor = Theme.Dim,
            Font = Theme.Font(8.5f),
        };
        Controls.Add(title);
        Controls.Add(sub);

        box.Multiline = true;
        box.ScrollBars = ScrollBars.Vertical;
        box.BorderStyle = BorderStyle.FixedSingle;
        box.BackColor = Theme.PanelHi;
        box.ForeColor = Color.White;
        box.Font = Theme.Font(10);
        box.Location = new Point(20, 66);
        box.Size = new Size(420, 236);
        box.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
        box.Text = GameNotes.Get(g);
        box.AcceptsTab = true;
        Controls.Add(box);

        var save = Theme.FlatButton("Save", 100, 34);
        save.TextAlign = ContentAlignment.MiddleCenter;
        save.Padding = Padding.Empty;
        save.BackColor = Theme.Accent;
        save.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        save.Location = new Point(460 - 20 - 100, 314);
        save.Click += delegate
        {
            GameNotes.Set(game, box.Text);
            Close();
        };
        var cancel = Theme.FlatButton("Cancel", 90, 34);
        cancel.TextAlign = ContentAlignment.MiddleCenter;
        cancel.Padding = Padding.Empty;
        cancel.BackColor = Theme.PanelHi;
        cancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        cancel.Location = new Point(460 - 20 - 100 - 8 - 90, 314);
        cancel.Click += delegate
        {
            Close();
        };
        CancelButton = cancel;
        Controls.Add(save);
        Controls.Add(cancel);
        AcceptButton = save;
    }

    public static void Open(IWin32Window owner, Game g)
    {
        if (g == null)
            return;
        using (var w = new NotesWindow(g))
            w.ShowDialog(owner);
    }
}
