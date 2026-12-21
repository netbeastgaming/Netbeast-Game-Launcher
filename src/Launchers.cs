// Netbeast - closing a game's launcher a minute after the game exits
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

static class LauncherCloser {
  static readonly List<string> watching = new List<string>();
  static readonly string[] skip = { "setup", "crash", "redist", "unins", "prereq", "helper", "report", "anticheat" };

  public static void Watch(Game g) {
    if (Program.Linux || g.Store == "GOG" || g.Store == "Added" || g.Store == "Emulators" || g.Store == "Amazon" || g.Store == "Xbox") return; // Windows only
    if (g.Target != null && g.Target.StartsWith("heroic://")) return;                // Heroic isn't one of the launchers Netbeast closes
    var store = g.Store; var dir = g.Folder;
    var t = new Thread(() => Program.Try(() => {
      if (dir == null || !Directory.Exists(dir)) return;
      var names = new DirectoryInfo(dir).EnumerateFiles("*.exe", SearchOption.AllDirectories)
        .Select(f => Path.GetFileNameWithoutExtension(f.Name))
        .Where(n => !skip.Any(x => n.ToLowerInvariant().Contains(x))).Distinct().ToArray();
      if (names.Length == 0) return;
      Func<bool> running = () => names.Any(n => Process.GetProcessesByName(n).Length > 0);
      lock (watching) watching.Add(store);
      try {
        // wait up to 15 minutes for the game to start (updates, sign-ins)
        for (int i = 0; !running(); i++) { if (i > 180) return; Thread.Sleep(5000); }
        // then wait until it has been closed for a full minute
        for (int gone = 0; gone < 12; gone++) { Thread.Sleep(5000); if (running()) gone = -1; }
        bool others;
        lock (watching) others = watching.Count(x => x == store) > 1;
        if (Settings.AutoClose && !others) Close(store);
      } finally { lock (watching) watching.Remove(store); }
    })) { IsBackground = true };
    t.Start();
  }

  static void Close(string store) {
    if (store == "Steam") {
      using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) {
        if (k == null || Convert.ToInt32(k.GetValue("RunningAppID", 0)) != 0) return; // another Steam game is running
        var exe = k.GetValue("SteamExe") as string;
        if (exe != null) Process.Start(exe.Replace('/', '\\'), "-shutdown");
      }
    } else if (store == "Epic") {
      foreach (var p in Process.GetProcessesByName("EpicGamesLauncher")) Program.Try(p.Kill);
    } else if (store == "Ubisoft" || store == "EA" || store == "Battle.net") {
      var names = store == "Ubisoft" ? new[] { "upc", "UbisoftConnect" } : store == "EA" ? new[] { "EADesktop" } : new[] { "Battle.net" };
      foreach (var n in names) foreach (var p in Process.GetProcessesByName(n)) Program.Try(p.Kill);
    } else if (store == "Rockstar") {
      foreach (var p in Process.GetProcessesByName("Launcher"))
        Program.Try(() => { if (p.MainModule.FileName.IndexOf("Rockstar", StringComparison.OrdinalIgnoreCase) >= 0) p.Kill(); });
    }
  }
}
