// Netbeast - going back to the version before, when an update turns out bad: from Settings, or offered at start when this version doesn't get going.
// The version before is kept on this PC after an update; without that copy it comes from Netbeast's releases on GitHub.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

static class GoBack
{
    static readonly string dir = Path.Combine(Program.DataDir, "previous"),
        count = Path.Combine(Program.DataDir, "starting.txt");
    static string Kept
    {
        get { return Path.Combine(dir, LinuxApp.File != null ? "Netbeast.AppImage" : "Netbeast.exe"); }
    }
    static string About
    {
        get { return Path.Combine(dir, "version.txt"); }
    }

    internal static Version V(string s)
    {
        Version v;
        return Version.TryParse((s ?? "").Trim().TrimStart('v', 'V'), out v) ? v : null;
    }

    static bool Older(string v)
    {
        var a = V(v);
        return a != null && a < V(Program.Version);
    }

    // After an update: the program it replaced is kept (only the last one)
    public static void Keep(string program, string version)
    {
        if (V(version) == null)
            return;
        Directory.CreateDirectory(dir);
        if (File.Exists(About))
            File.Delete(About); // (a copy that was cut short has no version, so it's never used)
        File.Copy(program, Kept, true);
        File.WriteAllText(About, version);
    }

    // Which version a Netbeast.exe is, without running it
    // (looked at in a corner of its own each time: two Netbeasts have the same name, and the second would be taken for the first)
    internal static string VersionOf(string exe)
    {
        AppDomain apart = null;
        try
        {
            apart = AppDomain.CreateDomain("look", null, AppDomain.CurrentDomain.SetupInformation);
            apart.SetData("exe", exe);
            apart.DoCallBack(Look);
            return apart.GetData("version") as string;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (apart != null)
                Program.Try(() => AppDomain.Unload(apart));
        }
    }

    static void Look()
    {
        var here = AppDomain.CurrentDomain;
        here.ReflectionOnlyAssemblyResolve += (o, e) =>
        {
            try
            {
                return Assembly.ReflectionOnlyLoad(e.Name);
            }
            catch
            {
                return null;
            }
        };
        here.SetData(
            "version",
            Assembly
                .ReflectionOnlyLoad(File.ReadAllBytes((string)here.GetData("exe")))
                .GetType("Program")
                .GetField("Version", BindingFlags.Public | BindingFlags.Static)
                .GetRawConstantValue() as string
        );
    }

    // The new copy found the one it replaced
    public static void Replaced(string old)
    {
        var v = VersionOf(old);
        if (v != null && Older(v))
            Keep(old, v);
    }

    // The version to go back to: Url is null when it's kept on this PC. Null: there's nothing to go back to
    public static Updater.Release Find()
    {
        try
        {
            if (File.Exists(About) && File.Exists(Kept))
            {
                var v = File.ReadAllText(About).Trim();
                if (Older(v))
                    return new Updater.Release { Version = v };
            }
        }
        catch { }
        return FromList(Web.Get("https://api.github.com/repos/" + Updater.Repo + "/releases?per_page=30"));
    }

    internal static Updater.Release FromList(string json)
    {
        Updater.Release best = null;
        string want = LinuxApp.File != null ? ".AppImage" : "Netbeast.exe";
        foreach (var r in (Json.Parse(json) as List<object>) ?? new List<object>())
        {
            var tag = Json.At(r, "tag_name") as string;
            if (!Older(tag) || true.Equals(Json.At(r, "draft")) || true.Equals(Json.At(r, "prerelease")))
                continue;
            if (best != null && V(tag) <= V(best.Version))
                continue;
            var url = ((Json.At(r, "assets") as List<object>) ?? new List<object>())
                .Select(a => Json.At(a, "browser_download_url") as string)
                .FirstOrDefault(u =>
                    u != null
                    && (
                        u.EndsWith("/" + want, StringComparison.OrdinalIgnoreCase)
                        || (want[0] == '.' && u.EndsWith(want, StringComparison.OrdinalIgnoreCase))
                    )
                );
            if (url != null)
                best = new Updater.Release { Version = tag.TrimStart('v', 'V'), Url = url };
        }
        return best;
    }

    public static bool Ask(IWin32Window owner, string version)
    {
        return MessageBox.Show(
                owner,
                "Go back to Netbeast "
                    + version
                    + "?\n\nNetbeast restarts on it. Your games, collections, notes and playtime stay. Settings that are new in "
                    + Program.Version
                    + " go back to normal."
                    + (
                        V(version) < new Version(1, 4)
                            ? "\n\nNetbeast " + version + " will offer the update again when it opens. Choose Later to stay on it."
                            : "\n\nNetbeast won\u2019t offer " + Program.Version + " again. When a newer version is out, it will."
                    ),
                "Go back",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2
            ) == DialogResult.Yes;
    }

    // Puts that version in place of this one and starts it. done gets what went wrong, or null
    public static void To(Updater.Release r, Action<int> progress, Action<string> done)
    {
        Action<string> put = file =>
        {
            try
            {
                if (LinuxApp.File == null)
                {
                    var v = VersionOf(file);
                    if (v != null && V(v) != V(r.Version))
                        throw new Exception("That file isn\u2019t Netbeast " + r.Version + ".");
                }
                Program.Try(() =>
                {
                    var s = Path.Combine(Program.DataDir, "settings.txt");
                    Directory.CreateDirectory(dir);
                    if (File.Exists(s))
                        File.Copy(s, Path.Combine(dir, "settings-" + Program.Version + ".txt"), true);
                });
                Settings.SkipVersion = Program.Version;
                Settings.Save();
                Started();
                Updater.Install(file, false);
                done(null);
            }
            catch (Exception x)
            {
                Settings.SkipVersion = "";
                Settings.Save();
                done("Netbeast couldn\u2019t go back: " + x.Message);
            }
        };
        if (r.Url == null)
        {
            var copy = LinuxApp.File != null ? LinuxApp.File + ".new" : Path.Combine(Path.GetTempPath(), "Netbeast-" + r.Version + ".exe");
            try
            {
                File.Copy(Kept, copy, true);
            }
            catch (Exception x)
            {
                done("Netbeast couldn\u2019t go back: " + x.Message);
                return;
            }
            put(copy);
        }
        else
            Updater.Download(
                r,
                progress ?? (p => { }),
                (error, file) =>
                {
                    if (error != null)
                        done("The download failed: " + error.Message);
                    else
                        put(file);
                }
            );
    }

    // ---------- a version that doesn't get going ----------
    // Every start is counted until Netbeast has been open for a few seconds (or closed normally). After two that never got there, going back is offered
    public static bool Starting()
    {
        int n = 0;
        Program.Try(() =>
        {
            if (File.Exists(count))
            {
                var p = File.ReadAllText(count).Split('\n');
                if (p[0] == Program.Version)
                    int.TryParse(p[1], out n);
            }
        });
        if (n < 2)
        {
            Program.Try(() =>
            {
                Directory.CreateDirectory(Program.DataDir);
                File.WriteAllText(count, Program.Version + "\n" + (n + 1));
            });
            return false;
        }
        Started();
        Updater.Release r = null;
        Program.Try(() => r = Find());
        if (r == null)
            return false;
        if (
            MessageBox.Show(
                "Netbeast "
                    + Program.Version
                    + " didn\u2019t start properly the last two times.\n\nGo back to Netbeast "
                    + r.Version
                    + "? Your games, collections, notes and playtime stay.",
                "Netbeast",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning
            ) != DialogResult.Yes
        )
            return false;
        string problem = null;
        bool over = false;
        To(
            r,
            null,
            p =>
            {
                problem = p;
                over = true;
            }
        );
        if (!over)
        {
            using (
                var wait = new Form
                {
                    Text = "Netbeast",
                    ClientSize = new System.Drawing.Size(360, 80),
                    StartPosition = FormStartPosition.CenterScreen,
                    FormBorderStyle = FormBorderStyle.FixedDialog,
                    MaximizeBox = false,
                    MinimizeBox = false,
                }
            )
            using (var t = new Timer { Interval = 200 })
            {
                wait.Controls.Add(
                    new Label
                    {
                        Text = "Getting Netbeast " + r.Version + "\u2026",
                        Dock = DockStyle.Fill,
                        TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
                    }
                );
                t.Tick += delegate
                {
                    if (over)
                        wait.Close();
                };
                t.Start();
                wait.ShowDialog();
            }
        }
        if (over && problem == null)
            return true;
        if (problem != null)
            MessageBox.Show(problem, "Netbeast", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }

    public static void Started()
    {
        Program.Try(() =>
        {
            if (File.Exists(count))
                File.Delete(count);
        });
    }
}
