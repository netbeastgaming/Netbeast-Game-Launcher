// Netbeast - checking GitHub for a newer version, downloading it and swapping it in
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;

static class Updater
{
    public const string Repo = "netbeastgaming/netbeast";

    public class Release
    {
        public string Version,
            Url,
            Page;
    }

    public static string ExePath
    {
        get { return Assembly.GetEntryAssembly().Location; }
    }

    static Version Parse(string tag)
    {
        tag = (tag ?? "").Trim().TrimStart('v', 'V');
        if (tag.IndexOf('.') < 0)
            tag += ".0";
        Version v;
        return Version.TryParse(tag, out v) ? v : null;
    }

    // The newest release if it's newer than this copy; null when up to date or nothing is published yet
    public static Release CheckNewer()
    {
        string json;
        try
        {
            json = Web.Get("https://api.github.com/repos/" + Repo + "/releases/latest");
        }
        catch (WebException x)
        {
            var r = x.Response as HttpWebResponse;
            if (r != null && r.StatusCode == HttpStatusCode.NotFound)
                return null; // no releases yet
            throw;
        }
        return FromJson(json, Program.Version);
    }

    public static Release FromJson(string json, string myVersion)
    {
        var tag = Json.Text(json, "tag_name");
        Version latest = Parse(tag),
            mine = Parse(myVersion);
        if (latest == null || mine == null || latest <= mine)
            return null;
        // the Linux file brings its own kind of update
        if (LinuxApp.File != null)
        {
            var image = Regex
                .Matches(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"")
                .Cast<Match>()
                .Select(m => m.Groups[1].Value)
                .FirstOrDefault(u => u.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase));
            return image == null
                ? null
                : new Release
                {
                    Version = tag.TrimStart('v', 'V'),
                    Url = image,
                    Page = Json.Text(json, "html_url"),
                };
        }
        var exes = new List<string>();
        foreach (Match m in Regex.Matches(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\""))
            if (m.Groups[1].Value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                exes.Add(m.Groups[1].Value);
        if (exes.Count == 0)
            return null;
        // the update swaps the program in place, so pick the standalone Netbeast.exe, never the installer — whatever order the release lists its files in
        string url =
            exes.FirstOrDefault(u => AssetName(u).Equals("Netbeast.exe", StringComparison.OrdinalIgnoreCase))
            ?? exes.FirstOrDefault(u => AssetName(u).IndexOf("setup", StringComparison.OrdinalIgnoreCase) < 0)
            ?? exes[0];
        return new Release
        {
            Version = tag.TrimStart('v', 'V'),
            Url = url,
            Page = Json.Text(json, "html_url"),
        };
    }

    static string AssetName(string url)
    {
        int q = url.IndexOf('?');
        if (q >= 0)
            url = url.Substring(0, q);
        int s = url.LastIndexOf('/');
        return s >= 0 ? url.Substring(s + 1) : url;
    }

    // Downloads in the background; progress and done are called on the window thread
    public static void Download(Release r, Action<int> progress, Action<Exception, string> done)
    {
        var file = LinuxApp.File != null ? LinuxApp.File + ".new" : Path.Combine(Path.GetTempPath(), "Netbeast-" + r.Version + ".exe");
        var w = Web.Client();
        w.DownloadProgressChanged += (o, e) => progress(e.ProgressPercentage);
        w.DownloadFileCompleted += (o, e) =>
        {
            w.Dispose();
            done(e.Error, file);
        };
        w.DownloadFileAsync(new Uri(r.Url), file);
    }

    // Swaps the running program for the downloaded one, starts it and closes this copy
    public static void Install(string downloaded, bool newer = true)
    {
        if (newer && Settings.SkipVersion != "")
        {
            Settings.SkipVersion = "";
            Program.Try(Settings.Save);
        }
        if (LinuxApp.File != null)
        {
            InstallImage(downloaded, newer);
            return;
        }
        var bytes = File.ReadAllBytes(downloaded);
        if (bytes.Length < 20000 || bytes[0] != 'M' || bytes[1] != 'Z')
            throw new Exception("The download doesn't look like a Netbeast program file.");
        var exe = ExePath;
        var old = exe + ".old";
        if (File.Exists(old))
            File.Delete(old);
        File.Move(exe, old); // a running program can be renamed, not overwritten
        try
        {
            File.Copy(downloaded, exe);
        }
        catch
        {
            File.Move(old, exe);
            throw;
        }
        Program.Try(() => File.Delete(downloaded));
        var args = "/updated " + Process.GetCurrentProcess().Id;
        if (Program.OnMono)
            LinuxApp.Start(exe, args);
        else
            Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false });
        Application.Exit();
    }

    [System.Runtime.InteropServices.DllImport("libc")]
    static extern int chmod(string path, uint mode);

    // Linux: the new file takes the old one's place in one step (the running copy keeps its own until it closes)
    static void InstallImage(string downloaded, bool newer)
    {
        var h = new byte[11];
        long size = new FileInfo(downloaded).Length;
        using (var f = File.OpenRead(downloaded))
            f.Read(h, 0, 11);
        if (size < 5000000 || h[0] != 0x7f || h[1] != 'E' || h[2] != 'L' || h[3] != 'F' || h[8] != 'A' || h[9] != 'I' || h[10] != 2)
        {
            Program.Try(() => File.Delete(downloaded));
            throw new Exception("The download doesn't look like a Netbeast AppImage.");
        }
        chmod(downloaded, 493); // rwxr-xr-x
        if (newer)
            Program.Try(() => GoBack.Keep(LinuxApp.File, Program.Version));
        var here = LinuxApp.File;
        if (rename(downloaded, here) != 0)
            throw new Exception("Netbeast can't write to " + Path.GetDirectoryName(here) + ".");
        LinuxApp.Start(null, "/updated " + Process.GetCurrentProcess().Id);
        Application.Exit();
    }

    [System.Runtime.InteropServices.DllImport("libc")]
    static extern int rename(string from, string to);

    // Windows' list of apps (and winget) goes by the version the installer wrote there. Netbeast updates itself, so it keeps that right
    internal static void TellWindows()
    {
        using (
            var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Netbeast Gaming Launcher",
                true
            )
        )
        {
            var dir = k == null ? null : k.GetValue("InstallLocation") as string;
            if (string.IsNullOrEmpty(dir) || (k.GetValue("DisplayVersion") as string) == Program.Version)
                return;
            // only the installed copy, not one that runs from somewhere else
            if (Path.GetFullPath(Path.Combine(dir, "Netbeast.exe")).Equals(Path.GetFullPath(ExePath), StringComparison.OrdinalIgnoreCase))
                k.SetValue("DisplayVersion", Program.Version);
        }
    }

    // Run by the new copy: the previous program file is kept in Netbeast's folder (to go back to), and removed here
    public static void CleanUp()
    {
        for (int i = 0; i < 10; i++)
        {
            try
            {
                var old = ExePath + ".old";
                if (File.Exists(old))
                {
                    if (i == 0)
                        Program.Try(() => GoBack.Replaced(old));
                    File.Delete(old);
                }
                return;
            }
            catch
            {
                System.Threading.Thread.Sleep(500);
            }
        }
    }
}
