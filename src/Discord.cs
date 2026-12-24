// Netbeast - Discord Rich Presence: shows the game you're playing on your Discord profile while it runs.
// Talks to the local Discord client over its IPC pipe. Needs a Discord application (client) ID, set in Settings
// (or baked into BuiltInKeys for the official build). Entirely optional and off until an ID is provided.
using System;
using System.Diagnostics;
using System.IO.Pipes;
using System.Net;
using System.Text;
using System.Threading;

static class Discord {
  static NamedPipeClientStream pipe;
  static Thread reader;
  static readonly object gate = new object();
  // Everything said to the Discord app is said in the background (looking for it takes a second when it isn't running), and only the
  // newest counts: a game that has closed by the time Discord answers isn't shown any more
  static int turn;
  static void Do(Action say) { int mine = Interlocked.Increment(ref turn); ThreadPool.QueueUserWorkItem(delegate { Program.Try(() => { lock (gate) if (mine == Thread.VolatileRead(ref turn)) say(); }); }); }

  static string AppId { get { return !string.IsNullOrEmpty(Settings.DiscordAppId) ? Settings.DiscordAppId.Trim() : BuiltInKeys.DiscordAppId; } }
  static bool Ready { get { return !Program.Linux && Settings.DiscordRpc && !string.IsNullOrEmpty(AppId); } }

  // Call when a game starts: set the presence to "Playing <game>".
  public static void Playing(Game g) {
    if (!Ready || g == null) return;
    long start = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
    Do(() => {
        if (!EnsureConnected()) return;
        // keep the activity minimal: details + state + elapsed time. (No assets block: a large_text without a large_image makes Discord drop the whole activity.)
        string activity = "{\"details\":" + J("Playing " + Clip(g.Name, 110)) + ",\"state\":\"via Netbeast\",\"timestamps\":{\"start\":" + start + "}}";
        Frame(1, "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" + Process.GetCurrentProcess().Id + ",\"activity\":" + activity + "},\"nonce\":\"" + Guid.NewGuid() + "\"}");
    });
  }

  // Post a "Now playing" / "Finished playing" message to a Discord channel via a webhook. Works WITHOUT the Discord app installed.
  public static void Announce(Game g, bool starting) {
    if (!Settings.DiscordAnnounce || string.IsNullOrEmpty(Settings.DiscordAnnounceWebhook) || g == null) return;
    var hook = Settings.DiscordAnnounceWebhook.Trim();
    var msg = (starting ? "\uD83C\uDFAE Now playing: **" : "\u23F9\uFE0F Finished playing: **") + g.Name + "**";
    new Thread(() => Program.Try(() => {
      ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
      var json = "{\"content\":" + J(msg) + "}";
      var req = (HttpWebRequest)WebRequest.Create(hook);
      req.Method = "POST"; req.ContentType = "application/json"; req.Timeout = 8000; req.UserAgent = "Netbeast/" + Program.Version;
      var bytes = Encoding.UTF8.GetBytes(json); req.ContentLength = bytes.Length;
      using (var s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
      using (var resp = (HttpWebResponse)req.GetResponse()) { }
    })) { IsBackground = true }.Start();
  }

  // Call when the game ends (or on exit): remove the presence.
  public static void Clear() {
    if (Program.Linux) return;
    Do(() => {
        if (pipe == null || !pipe.IsConnected) return;
        Frame(1, "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" + Process.GetCurrentProcess().Id + ",\"activity\":null},\"nonce\":\"" + Guid.NewGuid() + "\"}");
    });
  }

  static bool EnsureConnected() {
    if (pipe != null && pipe.IsConnected) return true;
    Disconnect();
    for (int i = 0; i < 10; i++) {
      NamedPipeClientStream p = null;
      try {
        p = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.Asynchronous);
        p.Connect(100);
        pipe = p;
        Frame(0, "{\"v\":1,\"client_id\":\"" + AppId + "\"}");   // handshake
        StartReader();
        Thread.Sleep(120);   // let Discord process the handshake (READY) before the first SET_ACTIVITY, or it can be dropped
        return true;
      } catch { pipe = null; if (p != null) Program.Try(p.Dispose); }
    }
    pipe = null; return false;
  }

  // A background reader just drains Discord's replies so the pipe never backs up; it ends when the pipe closes.
  static void StartReader() {
    var p = pipe;
    reader = new Thread(() => {
      try {
        var hdr = new byte[8];
        while (p != null && p.IsConnected) {
          if (!ReadFull(p, hdr, 8)) break;
          int len = BitConverter.ToInt32(hdr, 4);
          if (len > 0 && len < 1 << 20) { var body = new byte[len]; if (!ReadFull(p, body, len)) break; }
        }
      } catch { }
    }) { IsBackground = true };
    reader.Start();
  }
  static bool ReadFull(NamedPipeClientStream s, byte[] buf, int n) {
    int got = 0;
    while (got < n) { int r; try { r = s.Read(buf, got, n - got); } catch { return false; } if (r <= 0) return false; got += r; }
    return true;
  }

  static void Frame(int op, string json) {
    if (pipe == null) return;
    var data = Encoding.UTF8.GetBytes(json);
    var hdr = new byte[8];
    BitConverter.GetBytes(op).CopyTo(hdr, 0);
    BitConverter.GetBytes(data.Length).CopyTo(hdr, 4);
    pipe.Write(hdr, 0, 8); pipe.Write(data, 0, data.Length); pipe.Flush();
  }

  static void Disconnect() { try { if (pipe != null) pipe.Dispose(); } catch { } pipe = null; }

  static string Clip(string s, int max) { s = s ?? ""; return s.Length > max ? s.Substring(0, max) : s; }
  static string J(string s) {
    var sb = new StringBuilder("\"");
    foreach (char c in s ?? "") { if (c == '"' || c == '\\') sb.Append('\\').Append(c); else if (c < 32) sb.Append(' '); else sb.Append(c); }
    sb.Append('"'); return sb.ToString();
  }
}
