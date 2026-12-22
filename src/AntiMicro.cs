// Netbeast - AntiMicroX integration (github.com/AntiMicroX/antimicrox, GPL-3.0, installed separately):
// a keyboard/mouse mapping profile per game, loaded when the game starts and unloaded when it closes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

static class AntiMicro {
  public const string Releases = "https://github.com/AntiMicroX/antimicrox/releases/latest";
  static string found;
  static bool looked;

  // Where AntiMicroX is installed, or null
  public static string Exe {
    get {
      if (looked && (found == null || File.Exists(found) || found == "flatpak")) return found;
      looked = true; found = null;
      if (Program.Linux) {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':'))
          if (dir != "" && File.Exists(Path.Combine(dir, "antimicrox"))) return found = Path.Combine(dir, "antimicrox");
        if (Directory.Exists("/var/lib/flatpak/app/io.github.antimicrox.antimicrox") ||
            Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), ".local/share/flatpak/app/io.github.antimicrox.antimicrox")))
          return found = "flatpak";
        return null;
      }
      var candidates = new List<string>();
      foreach (var pf in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
        if (!string.IsNullOrEmpty(pf)) { candidates.Add(Path.Combine(pf, "AntiMicroX", "bin", "antimicrox.exe")); candidates.Add(Path.Combine(pf, "AntiMicroX", "antimicrox.exe")); }
      // the installer's uninstall entry says where it went
      Program.Try(() => {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
          using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
          using (var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")) {
            if (k == null) continue;
            foreach (var name in k.GetSubKeyNames())
              using (var e = k.OpenSubKey(name)) {
                var display = e == null ? null : e.GetValue("DisplayName") as string;
                if (display == null || display.IndexOf("AntiMicroX", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var dir = e.GetValue("InstallLocation") as string;
                if (string.IsNullOrEmpty(dir)) { var un = e.GetValue("UninstallString") as string; if (un != null) dir = Path.GetDirectoryName(un.Trim('"')); }
                if (!string.IsNullOrEmpty(dir)) { candidates.Add(Path.Combine(dir, "bin", "antimicrox.exe")); candidates.Add(Path.Combine(dir, "antimicrox.exe")); }
              }
          }
      });
      return found = candidates.FirstOrDefault(File.Exists);
    }
  }

  public static bool Installed { get { looked = false; return Exe != null; } }

  static void Run(string args) {
    var exe = Exe;
    if (exe == null) return;
    if (exe == "flatpak") Process.Start(new ProcessStartInfo("flatpak", "run io.github.antimicrox.antimicrox " + args) { UseShellExecute = false }).Dispose();
    else Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) }).Dispose();
  }

  public static void OpenApp() { Run("--show"); }

  public static string ProfileFor(Game g) { string p; return g != null && Settings.Profiles.TryGetValue(g.Key, out p) && File.Exists(p) ? p : null; }

  static Game loadedFor;

  // A game started: load its profile (AntiMicroX passes this on to a copy that's already running)
  public static void GameStarted(Game g) {
    if (!Settings.UseAntiMicro) return;
    var p = ProfileFor(g);
    if (p == null || Exe == null) return;
    Program.Try(() => { Run("--tray --profile \"" + p + "\""); loadedFor = g; });
  }

  // The game closed: take the mapping off again, so the controller is a controller.
  // AntiMicroX's --unload wants a controller after it ("missing value after --unload" without one), so unload each
  // connected controller by its number. A number with no controller is simply ignored.
  public static void GameEnded(Game g) {
    if (!Settings.UseAntiMicro) { loadedFor = null; return; }
    if (loadedFor == null || (g != null && loadedFor != g)) return;
    loadedFor = null;
    Program.Try(() => {
      int n = Math.Max(1, Gamepad.Count());
      for (int i = 1; i <= n; i++) Run("--tray --unload " + i);
    });
  }
}
