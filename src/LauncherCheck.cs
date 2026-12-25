// Netbeast - the launcher check: every half minute, is a game launcher still open that nothing needs anymore? Closing them after a game (Launchers.cs) only works for games started from
// Netbeast while it stays open. This one looks at what's there, so it also finds launchers left after a chat, a download, an update, a game that never started, or a restart of Netbeast.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

static class LauncherCheck {
  public class Look { public bool Used, Showing, Minimized, Steam, Autostart; public int Idle; public string Busy; }      // Used: Netbeast opened it or needed it. Idle: seconds since there was a reason to stay
  class Seen { public DateTime Idle = DateTime.UtcNow, Use = DateTime.MinValue, Until = DateTime.MinValue; public long Written = -1; public string Said = ""; public bool Used; }
  static readonly Dictionary<string, Seen> all = new Dictionary<string, Seen>(); static readonly string file = Path.Combine(Program.DataDir, "launchers-used.txt"); static bool on;

  static Seen For(string store) {
    Seen s; if (all.TryGetValue(store, out s)) return s;
    if (all.Count == 0) Program.Try(() => { if (File.Exists(file)) foreach (var l in File.ReadAllLines(file)) if (l.Trim() != "") all[l.Trim()] = new Seen { Used = true }; });      // from before Netbeast was restarted
    if (!all.TryGetValue(store, out s)) all[store] = s = new Seen(); return s;
  }
  static void Save() { var l = all.Where(k => k.Value.Used).Select(k => k.Key).ToArray(); Program.Try(() => { if (l.Length == 0) File.Delete(file); else File.WriteAllLines(file, l); }); }
  // Netbeast needs this launcher now. minutes: how long it's left alone at least
  public static void Use(string store, int minutes) {
    if (Program.Linux || store == null) return; lock (all) { var s = For(store); s.Use = s.Idle = DateTime.UtcNow; var u = DateTime.UtcNow.AddMinutes(minutes); if (u > s.Until) s.Until = u; if (!s.Used) { s.Used = true; Save(); } }
  }
  public static void Start() {
    if (on || Program.Linux) return; on = true;
    new Thread(() => { Thread.Sleep(45000); string last = null; while (true) { try { Once(); } catch (Exception x) { if (x.Message != last) LauncherCloser.Log("launcher check: " + (last = x.Message)); } Thread.Sleep(30000); } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
  }

  // How long it may stay with nothing to do, in seconds. -1: it's not Netbeast's to close
  internal static int Allowed(Look k) {
    if (k.Showing && k.Steam) return -1;                        // you have Steam or one of its windows open
    if (k.Showing) return k.Used ? 300 : -1;                    // left on the screen after a game. One you opened yourself stays
    if (k.Used) return 90;
    return k.Minimized || !k.Autostart ? 300 : -1;                              // down in the taskbar for 5 minutes. Only an icon by the clock: the same, unless you have it start with Windows, so want it there
  }
  static void Once() {
    if (!Settings.AutoClose || !FpsWatch.Ready) return; Game game = null; bool looked = false;
    foreach (var store in LauncherCloser.Stores) {
      if (!LauncherCloser.IsOpen(store)) { lock (all) { var g = For(store); g.Idle = DateTime.UtcNow; g.Written = -1; g.Said = ""; if (g.Used && DateTime.UtcNow - g.Use > TimeSpan.FromMinutes(3)) { g.Used = false; Save(); } } continue; }
      if (!looked) { looked = true; game = FpsWatch.RunningGame(); }
      Seen s; lock (all) s = For(store); long w = InstallWatch.Written(store); bool writing = w >= 0 && s.Written >= 0 && w - s.Written > 6000000; s.Written = w;
      var k = new Look { Steam = store == "Steam", Used = s.Used, Autostart = WithWindows(store) }; LauncherCloser.Windows(store, out k.Showing, out k.Minimized); k.Busy = game != null ? "a game is running (" + game.Name + ")" : Busy(store) ?? (writing ? "it's downloading" : null);
      var now = DateTime.UtcNow; if (k.Busy != null) s.Idle = now; k.Idle = (int)(now - s.Idle).TotalSeconds; int may = Allowed(k);
      if (k.Busy != null || may < 0 || k.Idle < may || now < s.Until) { var why = k.Busy ?? (may < 0 ? (k.Showing ? "its window is open" : "it's set to start with Windows") : null); if (why != null && why != s.Said) { s.Said = why; LauncherCloser.Log(store + " stays: " + why); } continue; }
      if (FpsWatch.RunningGame() != null || Busy(store) != null) continue;                     // once more, right before
      int n = LauncherCloser.Close(store); s.Idle = now; s.Until = now.AddMinutes(5); s.Said = ""; Thread.Sleep(10000);
      LauncherCloser.Log(store + " wasn't needed for " + k.Idle / 60 + " min: " + (n == 0 ? "couldn't be closed" : LauncherCloser.IsOpen(store) ? "asked to close, still open" : "closed"));
    }
  }
  // Is it set to start with Windows (and not switched off in Task Manager)?
  static bool WithWindows(string store) {
    var exe = Path.GetFileName(StoreIcons.LauncherExe(store) ?? ""); if (exe == "") return false;
    foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine }) foreach (var run in new[] { "Run", @"Run32" }) try {
      using (var k = root.OpenSubKey(run == "Run" ? @"Software\Microsoft\Windows\CurrentVersion\Run" : @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run")) if (k != null) foreach (var n in k.GetValueNames()) if (Starts(k.GetValue(n) as string, exe)) {
        using (var a = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\" + run)) { var b = a == null ? null : a.GetValue(n) as byte[]; if (b == null || b.Length == 0 || (b[0] & 1) == 0) return true; }
      }
    } catch { }
    return false;
  }
  internal static bool Starts(string command, string exe) { return command != null && System.Text.RegularExpressions.Regex.IsMatch(command, "(^|[\\\\/\"])" + System.Text.RegularExpressions.Regex.Escape(exe) + "(\"|\\s|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase); }
  // What needs this launcher, besides a game that's running
  static string Busy(string store) {
    if (PlayTracker.Current != null || PlayTracker.Pending != null) return "a game is starting"; if (LauncherCloser.Watching(store)) return "a game was started with it"; if (LauncherCloser.AskedFor) return "you asked to see it"; if (InstallWatch.On(store)) return "it's installing a game";
    if (store != "Steam") return null;
    return Installs.SteamPlaying() ? "a Steam game is running" : SteamDock.Running ? "a chat is open" : FileCheck.Any ? "it's checking a game's files" : Installs.List().Any(j => j.Game.Store == "Steam" && j.Now == Install.State.Working) ? "it's installing a game" : GameUpdate.SteamWorking() ? "it's downloading" : null;
  }
}
