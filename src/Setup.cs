// Netbeast - first-run setup checklist. Shown once, the first time the app runs. Every step is optional and there's a Skip button.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

class SetupStep {
  public string Icon, Title, Desc, Button;
  public Action Do;
}

class SetupWindow : Form {
  SetupWindow(List<SetupStep> steps) {
    Text = "Welcome to Netbeast"; ClientSize = new Size(560, 150 + steps.Count * 78 + 64); StartPosition = FormStartPosition.CenterParent;
    FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(10); ShowInTaskbar = false;
    Program.Try(() => Icon = Icon.ExtractAssociatedIcon(Updater.ExePath));
    Native.BlackTitleBar(this);

    var title = new Label { Text = "Welcome to Netbeast Gaming Launcher", Location = new Point(24, 20), AutoSize = true, Font = Theme.Font(16, FontStyle.Bold), UseMnemonic = false };
    var sub = new Label { Text = "A few quick things to get you set up \u2014 all optional. You can skip any or all of them.", Location = new Point(26, 50), AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Font(9) };
    Controls.Add(title); Controls.Add(sub);

    int y = 92;
    foreach (var step in steps) {
      var s = step;
      var row = new Panel { Location = new Point(24, y), Size = new Size(512, 68), BackColor = Theme.Panel };
      var done = new Label { Text = "", Location = new Point(12, 10), Size = new Size(26, 48), Font = Theme.Font(16, FontStyle.Bold), ForeColor = Color.FromArgb(70, 210, 130), TextAlign = ContentAlignment.MiddleCenter };
      var name = new Label { Text = s.Icon + "  " + s.Title, Location = new Point(44, 10), AutoSize = true, Font = Theme.Font(11, FontStyle.Bold), UseMnemonic = false };
      var desc = new Label { Text = s.Desc, Location = new Point(46, 34), AutoSize = false, Size = new Size(308, 20), AutoEllipsis = true, ForeColor = Theme.Dim, Font = Theme.Font(8.5f) };
      var act = Theme.FlatButton(s.Button, 130, 34); act.TextAlign = ContentAlignment.MiddleCenter; act.Padding = Padding.Empty; act.BackColor = Theme.Accent;
      act.Location = new Point(512 - 12 - 130, 17);
      act.Click += delegate { Program.Try(s.Do); done.Text = "\u2713"; };
      row.Controls.AddRange(new Control[] { done, name, desc, act });
      Controls.Add(row);
      y += 78;
    }

    var skip = Theme.FlatButton("Skip setup", 130, 36); skip.TextAlign = ContentAlignment.MiddleCenter; skip.Padding = Padding.Empty; skip.BackColor = Theme.PanelHi;
    skip.Location = new Point(24, y + 8);
    skip.Click += delegate { Close(); };
    var done2 = Theme.FlatButton("Done", 130, 36); done2.TextAlign = ContentAlignment.MiddleCenter; done2.Padding = Padding.Empty; done2.BackColor = Theme.Accent;
    done2.Location = new Point(560 - 24 - 130, y + 8);
    done2.Click += delegate { Close(); };
    Controls.Add(skip); Controls.Add(done2);
    AcceptButton = done2; CancelButton = skip;

    FormClosed += delegate { Program.Try(Settings.Save); };   // persist so the checklist only appears once
  }

  public static void Open(IWin32Window owner, List<SetupStep> steps) { using (var w = new SetupWindow(steps)) w.ShowDialog(owner); }
}
