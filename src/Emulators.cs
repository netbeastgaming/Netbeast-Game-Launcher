// Netbeast - emulators and ROM folders the user sets up (Netbeast includes no emulators, BIOS files or games)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

class EmulatorSetup
{
    public string Name = "",
        Program = "",
        Args = "\"{rom}\"",
        RomFolder = "",
        Types = "";

    public string Save()
    {
        return string.Join("|", new[] { Name, Program, Args, RomFolder, Types });
    }

    public static EmulatorSetup Parse(string line)
    {
        var p = line.Split('|');
        if (p.Length < 5)
            return null;
        return new EmulatorSetup
        {
            Name = p[0],
            Program = p[1],
            Args = p[2],
            RomFolder = p[3],
            Types = p[4],
        };
    }

    public string[] Extensions()
    {
        return Types
            .Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(e => (e.StartsWith(".") ? e : "." + e).ToLowerInvariant())
            .Distinct()
            .ToArray();
    }

    public static readonly string[][] Presets =
    {
        new[] { "NES", ".nes, .zip" },
        new[] { "SNES", ".sfc, .smc, .zip" },
        new[] { "Nintendo 64", ".n64, .z64, .v64" },
        new[] { "Game Boy / Color", ".gb, .gbc" },
        new[] { "Game Boy Advance", ".gba" },
        new[] { "Nintendo DS", ".nds" },
        new[] { "GameCube / Wii", ".iso, .rvz, .gcm, .wbfs" },
        new[] { "PlayStation", ".cue, .chd, .pbp" },
        new[] { "PlayStation 2", ".iso, .chd" },
        new[] { "PSP", ".iso, .cso" },
        new[] { "Sega Genesis", ".md, .gen, .smd" },
        new[] { "Arcade", ".zip" },
    };
}

static class Roms
{
    static readonly string[] coverDirs = { "", "covers", "boxart", "images" };

    // "Starfall Racer (USA) [!].sfc" -> "Starfall Racer"
    public static string CleanName(string file)
    {
        var raw = Path.GetFileNameWithoutExtension(file);
        var name = Regex.Replace(raw, @"\([^)]*\)|\[[^\]]*\]", " ").Replace('_', ' ');
        name = Regex.Replace(name, @"\s+", " ").Trim();
        return name == "" ? raw : name;
    }

    public static void Scan(List<Game> games)
    {
        foreach (var e in Settings.Emulators)
            Program.Try(() =>
            {
                if (e.Program == "" || !Directory.Exists(e.RomFolder))
                    return;
                var types = e.Extensions();
                if (types.Length == 0)
                    return;
                foreach (
                    var file in Directory
                        .EnumerateFiles(e.RomFolder, "*", SearchOption.AllDirectories)
                        .Where(f => types.Contains(Path.GetExtension(f).ToLowerInvariant()))
                        .Take(5000)
                )
                {
                    var args = e.Args.Contains("{rom}") ? e.Args.Replace("{rom}", file) : (e.Args + " \"" + file + "\"").Trim();
                    games.Add(
                        new Game
                        {
                            Name = CleanName(file),
                            Store = "Emulators",
                            Platform = e.Name,
                            AppId = file,
                            Target = e.Program,
                            Args = args,
                            Folder = Path.GetDirectoryName(file),
                            WatchExe = e.Program,
                            RomFile = file,
                            RomRoot = e.RomFolder,
                            Size = new FileInfo(file).Length,
                        }
                    );
                }
            });
    }

    // A picture named like the ROM, next to it or in a covers/boxart/images folder
    public static string FindCover(Game g)
    {
        var base1 = Path.GetFileNameWithoutExtension(g.RomFile);
        foreach (var root in new[] { g.Folder, g.RomRoot }.Where(r => r != null).Distinct())
        foreach (var sub in coverDirs)
        foreach (var ext in new[] { ".png", ".jpg", ".jpeg" })
        {
            var f = Path.Combine(Path.Combine(root, sub), base1 + ext);
            if (File.Exists(f))
                return f;
        }
        return null;
    }
}

// ---------- Manager window ----------
class EmulatorsWindow : Form
{
    readonly ListBox list = new ListBox
    {
        Dock = DockStyle.Fill,
        DrawMode = DrawMode.OwnerDrawFixed,
        ItemHeight = 58,
        BorderStyle = BorderStyle.None,
        IntegralHeight = false,
    };
    readonly Label empty = new Label
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Theme.Dim,
        Font = Theme.Font(10.5f),
        Text = "No emulators set up yet.\nClick \u201CAdd emulator\u201D to add one.",
    };
    public bool Changed;

    EmulatorsWindow()
    {
        Text = "Emulators & ROMs";
        ClientSize = new Size(600, 500);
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
        list.BackColor = Theme.Bg;
        list.ForeColor = Color.White;
        list.DrawItem += DrawRow;
        list.DoubleClick += delegate
        {
            Edit();
        };

        var head = new Panel
        {
            Dock = DockStyle.Top,
            Height = 92,
            Padding = new Padding(22, 16, 22, 0),
        };
        head.Controls.Add(
            new Label
            {
                Text =
                    "Netbeast doesn\u2019t include emulators, BIOS files or games. Point it at emulators you\u2019ve installed and at ROMs of games you own.",
                Dock = DockStyle.Fill,
                ForeColor = Theme.Dim,
                Font = Theme.Font(9),
            }
        );
        head.Controls.Add(
            new Label
            {
                Text = "Emulators & ROMs",
                UseMnemonic = false,
                Dock = DockStyle.Top,
                Height = 38,
                Font = Theme.Font(17, FontStyle.Bold),
            }
        );

        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(22, 6, 22, 6) };
        host.Controls.Add(list);
        host.Controls.Add(empty);

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 62,
            Padding = new Padding(20, 12, 20, 12),
            FlowDirection = FlowDirection.LeftToRight,
        };
        var add = Button("+  Add emulator", 150, Theme.Accent);
        add.Click += delegate
        {
            Add();
        };
        var edit = Button("Edit", 90, Theme.PanelHi);
        edit.Click += delegate
        {
            Edit();
        };
        var remove = Button("Remove", 100, Theme.PanelHi);
        remove.Click += delegate
        {
            Remove();
        };
        var done = Button("Done", 100, Theme.PanelHi);
        done.DialogResult = DialogResult.OK;
        done.Margin = new Padding(78, 0, 0, 0);
        bar.Controls.AddRange(new Control[] { add, edit, remove, done });
        AcceptButton = done;
        CancelButton = done;
        Controls.Add(host);
        Controls.Add(bar);
        Controls.Add(head);
        Fill();
    }

    static Button Button(string text, int width, Color back)
    {
        var b = Theme.FlatButton(text, width, 36);
        b.TextAlign = ContentAlignment.MiddleCenter;
        b.Padding = Padding.Empty;
        b.BackColor = back;
        b.Margin = new Padding(0, 0, 8, 0);
        return b;
    }

    void Fill()
    {
        list.Items.Clear();
        foreach (var e in Settings.Emulators)
            list.Items.Add(e);
        empty.Visible = list.Items.Count == 0;
        list.Visible = !empty.Visible;
        if (list.Items.Count > 0)
            list.SelectedIndex = 0;
    }

    void Add()
    {
        var e = EmulatorEditor.Edit(this, new EmulatorSetup());
        if (e == null)
            return;
        Settings.Emulators.Add(e);
        Settings.Save();
        Changed = true;
        Fill();
    }

    void Edit()
    {
        var e = list.SelectedItem as EmulatorSetup;
        if (e == null)
            return;
        var copy = EmulatorSetup.Parse(e.Save());
        var result = EmulatorEditor.Edit(this, copy);
        if (result == null)
            return;
        Settings.Emulators[Settings.Emulators.IndexOf(e)] = result;
        Settings.Save();
        Changed = true;
        Fill();
    }

    void Remove()
    {
        var e = list.SelectedItem as EmulatorSetup;
        if (e == null)
            return;
        if (
            MessageBox.Show(
                this,
                "Remove " + e.Name + " from Netbeast? Your emulator and ROM files are not touched.",
                "Remove emulator",
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Question
            ) != DialogResult.OK
        )
            return;
        Settings.Emulators.Remove(e);
        Settings.Save();
        Changed = true;
        Fill();
    }

    void DrawRow(object o, DrawItemEventArgs e)
    {
        if (e.Index < 0)
            return;
        try
        {
            var s = (EmulatorSetup)list.Items[e.Index];
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Theme.Bg))
                g.FillRectangle(bg, e.Bounds);
            bool selected = (e.State & DrawItemState.Selected) != 0;
            var card = new RectangleF(e.Bounds.X, e.Bounds.Y + 3, e.Bounds.Width - 2, e.Bounds.Height - 6);
            using (var p = Theme.Round(card, 9))
            {
                using (var b = new SolidBrush(selected ? Theme.PanelHi : Theme.Panel))
                    g.FillPath(b, p);
                if (selected)
                    using (var pen = new Pen(Theme.Accent))
                        g.DrawPath(pen, p);
            }
            var icon = new RectangleF(card.X + 10, card.Y + 9, 34, 34);
            using (var p = Theme.Round(icon, 8))
            using (var b = new SolidBrush(Theme.StoreColor("Emulators")))
                g.FillPath(b, p);
            using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("\uD83C\uDFAE", Theme.Font(12), Brushes.White, icon, mid);
            using (var one = new StringFormat { Trimming = StringTrimming.EllipsisPath, FormatFlags = StringFormatFlags.NoWrap })
            using (var dim = new SolidBrush(Theme.Dim))
            {
                g.DrawString(s.Name, Theme.Font(11, FontStyle.Bold), Brushes.White, card.X + 54, card.Y + 6);
                g.DrawString(
                    Path.GetFileName(s.Program) + "   \u00B7   " + s.RomFolder,
                    Theme.Font(8.5f),
                    dim,
                    new RectangleF(card.X + 55, card.Y + 29, card.Width - 70, 18),
                    one
                );
            }
        }
        catch { }
    }

    public static bool Open(IWin32Window owner)
    {
        using (var f = new EmulatorsWindow())
        {
            f.ShowDialog(owner);
            return f.Changed;
        }
    }
}

// ---------- Add / edit one emulator ----------
class EmulatorEditor : Form
{
    readonly ComboBox system = new ComboBox
    {
        DropDownStyle = ComboBoxStyle.DropDown,
        FlatStyle = FlatStyle.Flat,
        Width = 360,
    };
    readonly TextBox program = Box(),
        args = Box(),
        folder = Box(),
        types = Box();
    readonly Label error = new Label
    {
        AutoSize = false,
        ForeColor = Color.FromArgb(255, 110, 110),
        Font = Theme.Font(9),
    };
    EmulatorSetup result;

    static TextBox Box()
    {
        return new TextBox
        {
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            Font = Theme.Font(10.5f),
        };
    }

    EmulatorEditor(EmulatorSetup e)
    {
        Text = e.Name == "" ? "Add emulator" : "Edit " + e.Name;
        ClientSize = new Size(580, 520);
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
        system.BackColor = Theme.PanelHi;
        system.ForeColor = Color.White;
        system.Font = Theme.Font(10.5f);
        foreach (var p in EmulatorSetup.Presets)
            system.Items.Add(p[0]);
        system.Text = e.Name;
        program.Text = e.Program;
        args.Text = e.Args;
        folder.Text = e.RomFolder;
        types.Text = e.Types;
        system.SelectedIndexChanged += delegate
        {
            var preset = EmulatorSetup.Presets.FirstOrDefault(p => p[0] == (string)system.SelectedItem);
            if (preset != null)
                types.Text = preset[1];
        };

        int y = 20;
        Action<string, Control, int, Control, string> row = (label, box, width, extra, hint) =>
        {
            Controls.Add(
                new Label
                {
                    Text = label,
                    Location = new Point(24, y),
                    AutoSize = true,
                    Font = Theme.Font(10, FontStyle.Bold),
                }
            );
            box.Location = new Point(24, y + 24);
            box.Width = width;
            Controls.Add(box);
            if (extra != null)
            {
                extra.Location = new Point(24 + width + 8, y + 22);
                Controls.Add(extra);
            }
            if (hint != null)
                Controls.Add(
                    new Label
                    {
                        Text = hint,
                        Location = new Point(24, y + 54),
                        Size = new Size(532, 34),
                        ForeColor = Theme.Dim,
                        Font = Theme.Font(8.5f),
                    }
                );
            y += hint != null ? 92 : 64;
        };
        var browseProgram = BrowseButton();
        browseProgram.Click += delegate
        {
            PickProgram();
        };
        var browseFolder = BrowseButton();
        browseFolder.Click += delegate
        {
            PickFolder();
        };
        row("System", system, 360, null, "Pick one from the list, or type your own name.");
        row("Emulator program", program, 430, browseProgram, null);
        row(
            "Launch options",
            args,
            532,
            null,
            "{rom} is replaced with the game file. RetroArch example: -L cores\\snes9x_libretro.dll \"{rom}\""
        );
        row("ROM folder", folder, 430, browseFolder, null);
        row("File types", types, 532, null, "Separate with commas, for example: .sfc, .smc, .zip");

        error.Location = new Point(24, y - 4);
        error.Size = new Size(532, 20);
        Controls.Add(error);
        var save = Theme.FlatButton("Save", 110, 36);
        save.TextAlign = ContentAlignment.MiddleCenter;
        save.Padding = Padding.Empty;
        save.BackColor = Theme.Accent;
        var cancel = Theme.FlatButton("Cancel", 110, 36);
        cancel.TextAlign = ContentAlignment.MiddleCenter;
        cancel.Padding = Padding.Empty;
        cancel.BackColor = Theme.PanelHi;
        save.Location = new Point(ClientSize.Width - 24 - 110 - 8 - 110, ClientSize.Height - 56);
        cancel.Location = new Point(ClientSize.Width - 24 - 110, ClientSize.Height - 56);
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        save.Click += delegate
        {
            Save();
        };
        Controls.Add(save);
        Controls.Add(cancel);
    }

    static Button BrowseButton()
    {
        var b = Theme.FlatButton("Browse\u2026", 94, 30);
        b.TextAlign = ContentAlignment.MiddleCenter;
        b.Padding = Padding.Empty;
        b.BackColor = Theme.PanelHi;
        return b;
    }

    void PickProgram()
    {
        using (
            var d = new OpenFileDialog
            {
                Title = "Choose the emulator's program file",
                Filter = Program.Linux ? "All files|*" : "Programs (*.exe)|*.exe",
            }
        )
            if (d.ShowDialog(this) == DialogResult.OK)
                program.Text = d.FileName;
    }

    void PickFolder()
    {
        using (var d = new FolderBrowserDialog { Description = "Choose the folder with your ROMs" })
        {
            if (Directory.Exists(folder.Text))
                d.SelectedPath = folder.Text;
            if (d.ShowDialog(this) == DialogResult.OK)
                folder.Text = d.SelectedPath;
        }
    }

    void Save()
    {
        var name = system.Text.Trim();
        var exe = program.Text.Trim().Trim('"');
        if (name == "")
        {
            error.Text = "Give the system a name.";
            return;
        }
        if (name.Contains("|"))
        {
            error.Text = "The name can't contain the | character.";
            return;
        }
        if (exe == "" || (!File.Exists(exe) && !(Program.Linux && !exe.Contains("/"))))
        {
            error.Text = "Choose the emulator's program file.";
            return;
        }
        if (!Directory.Exists(folder.Text.Trim()))
        {
            error.Text = "Choose a ROM folder that exists.";
            return;
        }
        var e = new EmulatorSetup
        {
            Name = name,
            Program = exe,
            Args = args.Text.Trim() == "" ? "\"{rom}\"" : args.Text.Trim(),
            RomFolder = folder.Text.Trim(),
            Types = types.Text.Trim(),
        };
        if (e.Extensions().Length == 0)
        {
            error.Text = "Add at least one file type, like .sfc";
            return;
        }
        result = e;
        DialogResult = DialogResult.OK;
    }

    public static EmulatorSetup Edit(IWin32Window owner, EmulatorSetup e)
    {
        using (var f = new EmulatorEditor(e))
            return f.ShowDialog(owner) == DialogResult.OK ? f.result : null;
    }
}
