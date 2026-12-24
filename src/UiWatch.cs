// Netbeast - notices when the window stops responding for a moment, and writes down how long and what was going on
// (freezes.log in Netbeast's data folder, on this PC only), so whatever is slow can be found.
using System;
using System.IO;
using System.Linq;
using System.Threading;

static class UiWatch {
  static volatile string doing = "";              // what the window thread started last; cleared once it answers again
  static SynchronizationContext ui; static int sent, answered; static Thread thread;
  public static volatile bool Paused;             // the window is hidden or minimized: nobody would notice
  public static void Doing(string what) { doing = what; }

  public static void Start(SynchronizationContext context) {
    if (thread != null || context == null) return;
    ui = context; thread = new Thread(Watch) { IsBackground = true, Name = "UiWatch" }; thread.Start();
  }
  static void Watch() {
    while (true) {
      Thread.Sleep(500);
      if (Paused) continue;
      int mine = ++sent, from = Environment.TickCount; string during = "";
      try { ui.Post(delegate { answered = mine; doing = ""; }, null); } catch { return; }
      while (Thread.VolatileRead(ref answered) != mine) { Thread.Sleep(50); var d = doing; if (d != "") during = d; if (Environment.TickCount - from > 120000) break; }
      int ms = Environment.TickCount - from;
      if (ms >= 700 && ms < 100000) Note(ms, during);
    }
  }
  static void Note(int ms, string during) {
    Program.Try(() => {
      var f = Path.Combine(Program.DataDir, "freezes.log"); var g = PlayTracker.Current;
      var had = File.Exists(f) ? File.ReadAllLines(f) : new string[0];
      File.WriteAllLines(f, had.Skip(Math.Max(0, had.Length - 199)).Concat(new[] { DateTime.Now.ToString("MM-dd HH:mm:ss") + "  " + (ms / 1000.0).ToString("0.0") + " s" + (during != "" ? "  while " + during : "") + (g != null ? "  (" + (PlayTracker.Detected ? "playing" : "starting") + " a game)" : "") }).ToArray());
    });
  }
}
