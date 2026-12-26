// Netbeast - icons for the store tiles on the left: each launcher's own icon, taken from the copy installed on this PC
// (as File Explorer shows it). Stores with no launcher program to take one from get a simple Netbeast symbol instead.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

static class StoreIcons
{
    static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
    public const int Size = 26;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, uint[] ids, uint count, uint flags);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);

    // Forget cached icons so a launcher installed since Netbeast opened gets its real icon re-resolved (on rescan).
    public static void Refresh()
    {
        lock (cache)
            cache.Clear();
    }

    public static Bitmap For(string store)
    {
        lock (cache)
        {
            Bitmap b;
            if (cache.TryGetValue(store, out b))
                return b;
            b = null;
            if (!Program.Linux)
                try
                {
                    var exe = LauncherExe(store);
                    if (exe != null)
                        b = FromExe(exe);
                }
                catch
                {
                    b = null;
                }
            if (b == null && store == "GOG")
                try
                {
                    b = GogBrand();
                }
                catch
                {
                    b = null;
                } // GOG without Galaxy: its real icon, fetched from gog.com and cached
            if (b == null && store == "Xbox" && !Program.Linux)
                try
                {
                    b = XboxAppIcon();
                }
                catch
                {
                    b = null;
                } // the Xbox app is a Store app: take its icon from the installed package
            if (b == null)
                b = Symbol(store);
            cache[store] = b;
            return b;
        }
    }

    // ---------- where each launcher is installed ----------
    static string Pf86
    {
        get { return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86); }
    }
    static string Pf
    {
        get
        {
            var p = Environment.GetEnvironmentVariable("ProgramW6432");
            return string.IsNullOrEmpty(p) ? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) : p;
        }
    }
    static string Local
    {
        get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }
    }

    static string Reg(string key, string value)
    {
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            try
            {
                using (
                    var root = RegistryKey.OpenBaseKey(
                        hive == Registry.LocalMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser,
                        view
                    )
                )
                using (var k = root.OpenSubKey(key))
                {
                    var v = k == null ? null : k.GetValue(value) as string;
                    if (!string.IsNullOrEmpty(v))
                        return v;
                }
            }
            catch { }
        return null;
    }

    static string In(string folder, params string[] names)
    {
        if (string.IsNullOrEmpty(folder))
            return null;
        foreach (var n in names)
        {
            var p = Path.Combine(folder.Trim('"'), n);
            if (File.Exists(p))
                return p;
        }
        return null;
    }

    static string First(params string[] paths)
    {
        return paths.FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(p.Trim('"')));
    }

    // The program Windows opens for a launcher's links (steam://, com.epicgames.launcher://...): finds it wherever it's installed
    static string FromLink(params string[] schemes)
    {
        foreach (var scheme in schemes)
        {
            var cmd = Reg(@"Software\Classes\" + scheme + @"\shell\open\command", "") ?? ClassesRoot(scheme);
            if (string.IsNullOrEmpty(cmd))
                continue;
            var m = System.Text.RegularExpressions.Regex.Match(
                cmd.Trim(),
                "^\"([^\"]+\\.exe)\"|^([^\"\\s][^\"]*?\\.exe)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            );
            var exe = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            if (exe != "" && File.Exists(exe) && !Path.GetFileName(exe).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase))
                return exe;
        }
        return null;
    }

    static string ClassesRoot(string scheme)
    {
        try
        {
            using (var k = Registry.ClassesRoot.OpenSubKey(scheme + @"\shell\open\command"))
                return k == null ? null : k.GetValue("") as string;
        }
        catch
        {
            return null;
        }
    }

    internal static string LauncherExe(string store)
    {
        var found = Installed(store);
        if (found != null)
            return found;
        switch (store)
        { // otherwise ask Windows which program opens the launcher's links
            case "Steam":
                return FromLink("steam");
            case "Epic":
                return FromLink("com.epicgames.launcher");
            case "GOG":
                return FromLink("goggalaxy");
            case "Ubisoft":
                return FromLink("uplay");
            case "EA":
                return FromLink("link2ea", "origin2", "origin");
            case "Battle.net":
                return FromLink("battlenet", "blizzard");
            case "Rockstar":
                return FromLink("rockstar");
            case "Amazon":
                return FromLink("amazon-games");
            default:
                return null;
        }
    }

    // ---------- the Xbox app's icon (a Microsoft Store / UWP app, so there's no plain .exe to read) ----------
    static Bitmap XboxAppIcon()
    {
        var root = UwpPackageFolder("Microsoft.GamingApp_") ?? UwpPackageFolder("Microsoft.XboxApp_");
        if (root == null)
            return null;
        var manifest = Path.Combine(root, "AppxManifest.xml");
        if (!File.Exists(manifest))
            return null;
        var xml = System.Xml.Linq.XDocument.Load(manifest);
        string logo = null;
        foreach (var e in xml.Descendants())
        {
            var a = e.Attribute("Square44x44Logo") ?? e.Attribute("Square150x150Logo") ?? e.Attribute("Logo");
            if (a != null)
            {
                logo = a.Value;
                break;
            }
        }
        if (logo == null)
            return null;
        var file = ResolveLogoFile(root, logo);
        if (file == null)
            return null;
        using (var raw = new Bitmap(file))
        {
            var bmp = new Bitmap(Size, Size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(raw, new Rectangle(0, 0, Size, Size));
            }
            return bmp;
        }
    }

    // The install folder of an installed Store app whose package name starts with the given prefix.
    static string UwpPackageFolder(string prefix)
    {
        using (
            var k = Registry.CurrentUser.OpenSubKey(
                @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"
            )
        )
        {
            if (k == null)
                return null;
            foreach (var name in k.GetSubKeyNames())
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    using (var p = k.OpenSubKey(name))
                    {
                        var root = p == null ? null : p.GetValue("PackageRootFolder") as string;
                        if (!string.IsNullOrEmpty(root) && Directory.Exists(root) && File.Exists(Path.Combine(root, "AppxManifest.xml")))
                            return root;
                    }
        }
        return null;
    }

    // The manifest names a logo like "Assets\Square44x44Logo.png"; on disk it exists as scale/targetsize variants. Pick the best.
    static string ResolveLogoFile(string root, string logo)
    {
        logo = logo.Replace('/', '\\');
        var full = Path.Combine(root, logo);
        if (File.Exists(full))
            return full;
        var dir = Path.GetDirectoryName(full);
        var baseName = Path.GetFileNameWithoutExtension(full);
        var ext = Path.GetExtension(full);
        if (!Directory.Exists(dir))
            return null;
        var candidates = Directory.GetFiles(dir, baseName + "*" + ext);
        if (candidates.Length == 0)
            return null;
        Func<string, int> score = f =>
        {
            var n = Path.GetFileName(f).ToLowerInvariant();
            int s =
                n.Contains("targetsize-44") ? 100
                : n.Contains("targetsize-48") ? 95
                : n.Contains("scale-200") ? 80
                : n.Contains("scale-100") ? 70
                : n.Contains("targetsize") ? 60
                : 50;
            return n.Contains("unplated") ? s - 40 : s; // prefer the plated icon (with its background) - more recognizable
        };
        return candidates.OrderByDescending(score).First();
    }

    static string Installed(string store)
    {
        switch (store)
        {
            case "Steam":
                return First(
                    Library.SteamRoot == null ? null : Path.Combine(Library.SteamRoot, "steam.exe"),
                    Reg(@"Software\Valve\Steam", "SteamExe"),
                    Path.Combine(Pf86, "Steam", "steam.exe")
                );
            case "Epic":
                return First(
                    Path.Combine(Local, "Epic Games", "Launcher", "EpicGamesLauncher.exe"), // the newer launcher installs for just your Windows account
                    Path.Combine(Pf86, "Epic Games", "Launcher", "Portal", "Binaries", "Win64", "EpicGamesLauncher.exe"),
                    Path.Combine(Pf86, "Epic Games", "Launcher", "Portal", "Binaries", "Win32", "EpicGamesLauncher.exe"),
                    Path.Combine(Pf, "Epic Games", "Launcher", "Portal", "Binaries", "Win64", "EpicGamesLauncher.exe")
                );
            case "GOG":
                return First(
                    In(Reg(@"SOFTWARE\GOG.com\GalaxyClient\paths", "client"), "GalaxyClient.exe"),
                    Path.Combine(Pf86, "GOG Galaxy", "GalaxyClient.exe")
                );
            case "Ubisoft":
                return First(
                    In(Reg(@"SOFTWARE\Ubisoft\Launcher", "InstallDir"), "UbisoftConnect.exe", "upc.exe"),
                    Path.Combine(Pf86, "Ubisoft", "Ubisoft Game Launcher", "UbisoftConnect.exe"),
                    Path.Combine(Pf86, "Ubisoft", "Ubisoft Game Launcher", "upc.exe")
                );
            case "EA":
                return First(
                    Reg(@"SOFTWARE\Electronic Arts\EA Desktop", "DesktopAppPath"),
                    Path.Combine(Pf, "Electronic Arts", "EA Desktop", "EA Desktop", "EADesktop.exe")
                );
            case "Battle.net":
                return First(
                    Path.Combine(Pf86, "Battle.net", "Battle.net Launcher.exe"),
                    Path.Combine(Pf86, "Battle.net", "Battle.net.exe"),
                    Path.Combine(Pf, "Battle.net", "Battle.net Launcher.exe")
                );
            case "Rockstar":
                return First(
                    In(Reg(@"SOFTWARE\Rockstar Games\Launcher", "InstallFolder"), "Launcher.exe", "LauncherPatcher.exe"),
                    Path.Combine(Pf, "Rockstar Games", "Launcher", "Launcher.exe")
                );
            case "Amazon":
                return First(Path.Combine(Local, "Amazon Games", "App", "Amazon Games.exe"));
            default:
                return null; // Xbox (a Store app), Emulators, Added, All, Favorites: Netbeast symbols
        }
    }

    // The Spotify app's own icon, when Spotify is installed on this PC (null otherwise)
    // Spotify's icon: from the Spotify app on this PC (the download from spotify.com or the Microsoft Store version), or else the
    // icon Spotify's own website gave the Spotify player in Netbeast's main window (kept in spotify-icon.png). Null when neither is here yet.
    internal static Bitmap Spotify()
    {
        if (Program.Linux)
            return null;
        Bitmap b = null;
        Program.Try(() =>
        {
            var exe =
                First(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Spotify", "Spotify.exe"),
                    Path.Combine(Local, "Spotify", "Spotify.exe")
                ) ?? FromLink("spotify");
            if (exe != null)
                b = FromExe(exe);
        });
        if (b == null)
            Program.Try(() => b = FromStoreApp("SpotifyAB.SpotifyMusic_", "Spotify.exe"));
        if (b == null)
            Program.Try(() =>
            {
                var f = SpotifyIconFile;
                if (File.Exists(f))
                    using (var img = Image.FromFile(f))
                        b = Fit(new Bitmap(img));
            });
        return b;
    }

    internal static string SpotifyIconFile
    {
        get { return Path.Combine(Program.DataDir, "spotify-icon.png"); }
    }

    // ---------- Discord's real icon, for the buttons that open Discord (like a browser tab shows a site's icon) ----------
    // From the Discord app when it's on this PC, otherwise the icon discord.com itself gives browsers; kept in discord-icon.png. Null until it's here.
    static string DiscordIconFile
    {
        get { return Path.Combine(Program.DataDir, "discord-icon.png"); }
    }
    static volatile Bitmap discord;
    static int discordTried;
    public static event Action DiscordArrived; // background thread

    internal static Bitmap Discord()
    {
        if (discord == null && Interlocked.Exchange(ref discordTried, 1) == 0)
        {
            Program.Try(() =>
            {
                if (File.Exists(DiscordIconFile))
                    using (var ms = new MemoryStream(File.ReadAllBytes(DiscordIconFile)))
                    using (var img = Image.FromStream(ms))
                        discord = new Bitmap(img);
            });
            if (discord == null && !Program.Linux)
                ThreadPool.QueueUserWorkItem(
                    delegate
                    {
                        Program.Try(FetchDiscord);
                    }
                );
        }
        return discord;
    }

    internal static bool HasDiscord
    {
        get { return discord != null; }
    }

    static void FetchDiscord()
    {
        var app = Path.Combine(Local, "Discord", "app.ico");
        if (File.Exists(app) && Program.Try2(() => KeepDiscord(File.ReadAllBytes(app))) && HasDiscord)
            return;
        foreach (var url in new[] { "https://discord.com/favicon.ico", "https://discord.com/assets/favicon.ico" })
            if (Program.Try2(() => KeepDiscord(Web.Bytes(url))) && HasDiscord)
                return;
        // otherwise Discord's own page brings it along when it's opened in Netbeast (DiscordChat.cs)
    }

    internal static void KeepDiscord(byte[] data)
    {
        using (var b = Largest(data))
        {
            if (b == null || b.Width < 16)
                return;
            const int big = 96;
            var fit = new Bitmap(big, big);
            using (var g = Graphics.FromImage(fit))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(b, 0, 0, big, big);
            }
            discord = fit;
            Program.Try(() =>
            {
                using (var copy = new Bitmap(fit))
                    copy.Save(DiscordIconFile, System.Drawing.Imaging.ImageFormat.Png);
            });
        }
        var a = DiscordArrived;
        if (a != null)
            a();
    }

    // The biggest picture in an .ico file (which may hold PNGs), or any ordinary picture
    internal static Bitmap Largest(byte[] d)
    {
        if (d == null || d.Length < 22)
            return null;
        if (d[0] != 0 || d[1] != 0 || d[2] != 1 || d[3] != 0)
            using (var ms = new MemoryStream(d))
            using (var img = Image.FromStream(ms))
                return new Bitmap(img);
        int best = -1,
            size = 0;
        for (int i = 0, n = BitConverter.ToUInt16(d, 4); i < n && 6 + i * 16 + 16 <= d.Length; i++)
        {
            int w = d[6 + i * 16] == 0 ? 256 : d[6 + i * 16];
            if (w > size)
            {
                size = w;
                best = 6 + i * 16;
            }
        }
        if (best < 0)
            return null;
        int len = BitConverter.ToInt32(d, best + 8),
            at = BitConverter.ToInt32(d, best + 12);
        if (len <= 8 || at < 0 || at > d.Length - len)
            return null;
        if (d[at] == 0x89 && d[at + 1] == 0x50)
            using (var ms = new MemoryStream(d, at, len))
            using (var img = Image.FromStream(ms))
                return new Bitmap(img);
        using (var ms = new MemoryStream(d))
        using (var ic = new Icon(ms, size, size))
            return ic.ToBitmap();
    }

    internal static void DrawDiscord(Graphics g, Bitmap icon, RectangleF where)
    {
        var was = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        lock (icon)
            g.DrawImage(icon, where);
        g.InterpolationMode = was;
        g.PixelOffsetMode = PixelOffsetMode.Default;
    }

    // A Microsoft Store app's icon: its program's icon, or the logo picture listed in its package
    static Bitmap FromStoreApp(string packagePrefix, string exeName)
    {
        using (
            var repo = Registry.CurrentUser.OpenSubKey(
                @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"
            )
        )
        {
            if (repo == null)
                return null;
            foreach (
                var name in repo.GetSubKeyNames()
                    .Where(n => n.StartsWith(packagePrefix, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(n => n)
            )
            {
                string root;
                using (var k = repo.OpenSubKey(name))
                    root = k == null ? null : k.GetValue("PackageRootFolder") as string;
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                    continue;
                var exe = Path.Combine(root, exeName);
                if (File.Exists(exe))
                {
                    var b = FromExe(exe);
                    if (b != null)
                        return b;
                }
                var manifest = Path.Combine(root, "AppxManifest.xml");
                if (!File.Exists(manifest))
                    continue;
                var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(manifest), "Square44x44Logo=\"([^\"]+)\"");
                if (!m.Success)
                    m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(manifest), "<Logo>([^<]+)</Logo>");
                if (!m.Success)
                    continue;
                var logo = Path.Combine(root, m.Groups[1].Value);
                var dir = Path.GetDirectoryName(logo);
                var stem = Path.GetFileNameWithoutExtension(logo);
                if (!Directory.Exists(dir))
                    continue;
                // the picture comes in several sizes (Logo.targetsize-32.png, Logo.scale-200.png...): take one near 32 pixels
                var pick = Directory
                    .GetFiles(dir, stem + "*.png")
                    .OrderBy(f =>
                        f.Contains("targetsize-32") && !f.Contains("unplated") ? 0
                        : f.Contains("targetsize-48") ? 1
                        : f.Contains("scale-200") ? 2
                        : f.Contains("targetsize") ? 3
                        : 4
                    )
                    .FirstOrDefault();
                if (pick == null && File.Exists(logo))
                    pick = logo;
                if (pick != null)
                    using (var img = Image.FromFile(pick))
                        return Fit(new Bitmap(img));
            }
        }
        return null;
    }

    // The launcher's own icon at 32 px (scaled to the tile)
    static Bitmap FromExe(string exe)
    {
        var handles = new IntPtr[1];
        var ids = new uint[1];
        if (PrivateExtractIcons(exe.Trim('"'), 0, 32, 32, handles, ids, 1, 0) == 0 || handles[0] == IntPtr.Zero)
        {
            using (var ic = Icon.ExtractAssociatedIcon(exe.Trim('"')))
                return ic == null ? null : Fit(ic.ToBitmap());
        }
        try
        {
            using (var ic = Icon.FromHandle(handles[0]))
                return Fit(ic.ToBitmap());
        }
        finally
        {
            DestroyIcon(handles[0]);
        }
    }

    static Bitmap Fit(Bitmap src)
    {
        using (src)
        {
            var b = new Bitmap(Size, Size);
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawImage(src, 0, 0, Size, Size);
            }
            return b;
        }
    }

    // A launcher's real installed icon, or null when it isn't installed (no Netbeast-symbol fallback) — for the intro's "Powered by" row
    internal static Bitmap Real(string store)
    {
        if (Program.Linux)
            return null;
        try
        {
            var exe = LauncherExe(store);
            if (exe != null)
                return FromExe(exe);
        }
        catch { }
        if (store == "GOG")
            try
            {
                return GogBrand();
            }
            catch { } // GOG without Galaxy still shows its real icon once fetched
        if (store == "Xbox")
            try
            {
                return XboxAppIcon();
            }
            catch { } // the Xbox app's icon from its installed package
        return null;
    }

    // GOG's real icon when GOG Galaxy isn't installed: fetched from gog.com (nominative use) and cached, like Spotify's
    internal static string GogIconFile
    {
        get { return Path.Combine(Program.DataDir, "gog-icon.png"); }
    }

    static Bitmap GogBrand()
    {
        var f = GogIconFile;
        if (!File.Exists(f))
            return null;
        using (var img = Image.FromFile(f))
            return Fit(new Bitmap(img));
    }

    // Fetches GOG's official icon once, but only when GOG is actually in use (signed in, or you own/installed GOG games) and Galaxy isn't installed
    internal static void EnsureGogBrandIcon(bool inUse)
    {
        if (Program.Linux || !inUse)
            return;
        try
        {
            if (LauncherExe("GOG") != null)
                return;
        }
        catch { } // Galaxy installed: real icon already available
        if (File.Exists(GogIconFile))
            return;
        System.Threading.ThreadPool.QueueUserWorkItem(
            delegate
            {
                Program.Try(FetchGogBrandIconSync);
            }
        );
    }

    // Fetches GOG's real icon now (used right after sign-in so the real icon is cached before the library renders)
    internal static void FetchGogBrandIconSync()
    {
        if (Program.Linux)
            return;
        try
        {
            if (LauncherExe("GOG") != null)
                return;
        }
        catch { }
        if (File.Exists(GogIconFile))
            return;
        byte[] data = null;
        string from = null;
        foreach (
            var url in new[]
            {
                "https://www.gog.com/favicon.ico",
                "https://items.gog.com/favicon.ico",
                "https://www.gog.com/apple-touch-icon.png",
            }
        )
        {
            try
            {
                data = Web.Bytes(url);
                if (data != null && data.Length > 64)
                {
                    from = url;
                    break;
                }
            }
            catch
            {
                data = null;
            }
        }
        if (data == null || data.Length <= 64)
        {
            GogAccount.LogLine("gog icon: fetch failed (gog.com unreachable or empty)");
            return;
        }
        try
        {
            using (var ms = new MemoryStream(data))
            using (var img = Image.FromStream(ms))
            using (var fit = Fit(new Bitmap(img)))
                fit.Save(GogIconFile, System.Drawing.Imaging.ImageFormat.Png);
            lock (cache)
                cache.Remove("GOG"); // so the store tile reloads with the real icon
            GogAccount.LogLine("gog icon: saved from " + from);
        }
        catch (Exception x)
        {
            GogAccount.LogLine("gog icon: couldn't read the image (" + x.Message + ")");
        }
    }

    // ---------- Netbeast's own symbols ----------
    internal static Bitmap Symbol(string store)
    {
        var b = new Bitmap(Size, Size);
        using (var g = Graphics.FromImage(b))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var box = new RectangleF(1, 1, Size - 2, Size - 2);
            Color c =
                store == "All" ? Theme.Accent
                : store == "Favorites" ? Color.FromArgb(225, 60, 95)
                : store == "Added" ? Color.FromArgb(90, 96, 120)
                : Theme.StoreColor(store);
            using (var p = Theme.Round(box, 7))
            using (var br = new SolidBrush(c))
                g.FillPath(br, p);
            float m = Size / 2f;
            if (store == "All")
            {
                using (var w = new SolidBrush(Color.White))
                    foreach (var o in new[] { new PointF(7, 7), new PointF(14, 7), new PointF(7, 14), new PointF(14, 14) })
                        g.FillRectangle(w, o.X, o.Y, 5, 5);
            }
            else if (store == "Favorites")
            {
                using (var path = new GraphicsPath())
                {
                    path.AddBezier(m, 20, 4, 13, 7, 4, m, 9);
                    path.AddBezier(m, 9, 19, 4, 22, 13, m, 20);
                    g.FillPath(Brushes.White, path);
                }
            }
            else if (store == "Added")
            {
                using (var pen = new Pen(Color.White, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, m, 7, m, 19);
                    g.DrawLine(pen, 7, m, 19, m);
                }
            }
            else if (store == "Emulators")
            { // a simple game pad
                using (var w = new SolidBrush(Color.White))
                {
                    using (var pad = Theme.Round(new RectangleF(4, 8, 18, 11), 5))
                        g.FillPath(w, pad);
                    using (var dark = new SolidBrush(c))
                    {
                        g.FillRectangle(dark, 7, 12.5f, 5, 2);
                        g.FillRectangle(dark, 8.5f, 11, 2, 5);
                        g.FillEllipse(dark, 15, 11, 2.5f, 2.5f);
                        g.FillEllipse(dark, 17.5f, 13.5f, 2.5f, 2.5f);
                    }
                }
            }
            else
            { // initials of the store's name
                var text =
                    store == "Battle.net" ? "B"
                    : store == "Xbox" ? "X"
                    : store == "Ubisoft" ? "U"
                    : store == "Rockstar" ? "R"
                    : store == "Amazon" ? "a"
                    : OtherStores.Is(store) && store.Contains(" ") ? store.Substring(0, 1) + store[store.IndexOf(' ') + 1]
                    : store.Length <= 3 ? store
                    : store.Substring(0, 1);
                var f = Theme.Font(
                    text.Length >= 3 ? 7f
                        : text.Length == 2 ? 8.5f
                        : 11f,
                    FontStyle.Bold
                ); // shared font: not disposed
                using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(text, f, Brushes.White, new RectangleF(0, 1, Size, Size), mid);
            }
        }
        return b;
    }
}
