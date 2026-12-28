// Netbeast - Xbox bridge: talking on an Xbox through this PC's microphone. Xbox's own Remote Play page carries the microphone and the controller
// that's connected to this PC; you watch the game on your TV or monitor as always. While Remote Play is connected, the Xbox doesn't
// listen to a controller that's paired to the console itself. Nothing here gets around anything: it's Xbox's page, with your own sign-in there.
using System;
using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class XboxMic
{
    public const string Page = "https://www.xbox.com/remoteplay";
    internal static WebDock dock;
    internal static Action<bool> Mute; // set while the page is open
    public static bool Muted { get; internal set; }
    public static bool Live { get; internal set; } // the page is using the microphone
    public static bool Linked { get; internal set; } // Remote Play is connected
    public static bool KeyTaken;
    public static event Action KeyChanged;
    public static Action<string> WantSettings; // the main window: open Settings on this page
    public static event Action StateChanged; // connected or not, muted or not: for the main window's menu, where it shows while this is hidden

    // %AppData%\Netbeast Gaming Launcher\xbox-bridge.log: what the bridge did and when. Never what's said or who you play with
    internal static void Log(string s)
    {
        Program.Log("xbox-bridge.log", DateTime.Now.ToString("MM-dd HH:mm:ss") + "  " + s);
    }

    internal static void Told()
    {
        var c = StateChanged;
        if (c != null)
            Program.Try(c);
    }

    // What to say after the page tells how the link is: nothing while it's fine or on its way, why when it didn't come or went
    public static string TroubleAfter(string said, bool wasLinked, string before)
    {
        return said == "link connected" ? null
            : wasLinked ? "dropped"
            : said == "link failed" ? "no link"
            : before == "dropped" && (said == "link connecting" || said == "link new") ? null
            : before;
    }

    // A link that was up and went by itself is tried again when that's wanted. One the page closed (Disconnect in its menu,
    // or the Xbox switched off cleanly) is left alone
    public static bool RetryAfter(string said, bool wasLinked, bool wanted)
    {
        return wanted && wasLinked && (said == "link disconnected" || said == "link failed");
    }

    // How long to wait before try 1, 2 and 3, in thousandths of a second: a short drop mends itself first. Below zero: no more tries
    public static int RetryWait(int tried)
    {
        return tried == 0 ? 8000
            : tried == 1 ? 30000
            : tried == 2 ? 60000
            : -1;
    }

    // Processor seconds over wall seconds on this many cores, as Task Manager would show it: "3.4%"
    public static string Share(double used, double wall, int cores)
    {
        double part = wall <= 0 || cores <= 0 ? 0 : 100 * used / (wall * cores);
        return Math.Min(100, part).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%";
    }

    // "2 h 5 min", "14 min", "40 s"
    public static string Lasted(TimeSpan t)
    {
        return t.TotalHours >= 1 ? (int)t.TotalHours + " h " + t.Minutes + " min"
            : t.TotalMinutes >= 1 ? (int)t.TotalMinutes + " min"
            : Math.Max(0, (int)t.TotalSeconds) + " s";
    }

    internal static string Trouble; // why it isn't connecting, as the page keeps it; "stuck": it didn't get anywhere by itself

    // In a few words, for the main window's button. Null: Xbox bridge is off
    public static string Status
    {
        get
        {
            return !Running ? null
                : Linked
                    ? (
                        !Live ? "Connected to your Xbox"
                        : Muted ? "Connected to your Xbox. Your microphone is muted"
                        : "Connected to your Xbox. Your microphone is on"
                    )
                : Trouble == "stuck" ? "Xbox bridge couldn\u2019t connect by itself. Open Xbox bridge in the menu to see why"
                : Trouble != null ? Help(Trouble)
                : "Connecting to your Xbox\u2026";
        }
    }

    // On and off from the main window, without its page coming up: it connects to your console by itself
    public static void Toggle()
    {
        if (Running)
            Quit();
        else
            Start(true);
    }

    public static bool Running
    {
        get { return dock != null && dock.Alive; }
    }

    // Only Xbox's own pages get the microphone
    internal static bool IsXbox(string url)
    {
        Uri u;
        if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "https")
            return false;
        var h = u.Host.ToLowerInvariant();
        return h == "xbox.com" || h.EndsWith(".xbox.com");
    }

    public static void Open()
    {
        Start(false);
    }

    static void Start(bool hidden)
    {
        if (Program.Linux)
            return;
        try
        {
            Make(hidden);
        }
        catch (Exception x)
        {
            XboxMic.Log("couldn't open: " + x.Message);
            Quit();
            Program.Try(() => Program.Open(Page));
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Make(bool hidden)
    {
        XboxMicPage.Open(hidden);
    }

    public static void Quit()
    {
        if (Running)
            Program.Try(dock.Quit);
    }

    // Xbox's service says how starting went, and its page only shows "try again in a while". This is what it said: the reason's name, "" while it's going well, null when it's something else
    internal static string Reason(string json)
    {
        if (string.IsNullOrEmpty(json))
            return null;
        var state = System.Text.RegularExpressions.Regex.Match(json, "\"state\"\\s*:\\s*\"(\\w{1,40})\"").Groups[1].Value;
        var code = System.Text.RegularExpressions.Regex.Match(json, "\"code\"\\s*:\\s*\"([\\w.-]{1,60})\"").Groups[1].Value;
        if (code != "")
            return code;
        return state == "" ? null
            : state == "Failed" ? "Failed"
            : "";
    }

    // The same, and what to do about it
    internal static string Help(string why)
    {
        if (why == "ConsoleStreamingDisabled")
            return "Remote Play is off on your Xbox. On the Xbox: Settings, Devices & connections, Remote features, Enable remote features.";
        if (why == "WNSError")
            return "Xbox\u2019s service couldn\u2019t reach your console. Restart the Xbox (hold its power button 10 seconds), then try again.";
        if (why == "dropped")
            return "Remote Play disconnected. Open Xbox bridge and pick your console to connect again.";
        if (why == "no link")
            return "Your Xbox answered, but the connection to it was blocked. Turn off a VPN if you use one, and check that both are on the same network.";
        return "Your Xbox didn\u2019t connect. On the Xbox: Settings, Devices & connections, Remote features, Test remote play.";
    }

    // A name as text for the page's script
    internal static string Quoted(string name)
    {
        var b = new System.Text.StringBuilder("\"");
        foreach (var c in name ?? "")
            if (c == '"' || c == '\\')
                b.Append('\\').Append(c);
            else if (c >= ' ' && c != '\u2028' && c != '\u2029' && c != '<')
                b.Append(c);
        return b.Append('"').ToString();
    }

    // The mute key. Null: there's nothing to mute
    public static bool? Switch()
    {
        if (!Running || Mute == null)
            return null;
        Muted = !Muted;
        Mute(Muted);
        return Muted;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);

    static Timer held;

    // Hold to talk: the microphone is on from the key going down until it's let go
    public static void Hold(int key)
    {
        if (!Running || Mute == null || held != null || key <= 0)
            return;
        Muted = false;
        Mute(false);
        var t = held = new Timer { Interval = 30 };
        t.Tick += delegate
        {
            bool down = false;
            Program.Try(() => down = (GetAsyncKeyState(key) & 0x8000) != 0);
            if (down && Running && Settings.XboxHoldToTalk)
                return;
            t.Dispose();
            held = null;
            if (Running && Mute != null && Settings.XboxHoldToTalk)
            {
                Muted = true;
                Mute(true);
            }
        };
        t.Start();
    }

    // Turning hold to talk on mutes until the key is held; turning it off opens the microphone again
    public static void HoldToTalk(bool on)
    {
        Settings.XboxHoldToTalk = on;
        Settings.Save();
        if (!Running || Mute == null)
            return;
        Muted = on;
        Mute(on);
    }

    public static void SetKey(string key)
    {
        Settings.XboxMuteKey = key;
        Settings.Save();
        Rekey();
    }

    internal static void Rekey()
    {
        var c = KeyChanged;
        if (c != null)
            c();
    }

    // Runs on Xbox's page. It notes when the page starts and stops using the microphone, so Netbeast can say so and mute it,
    // and tells the page it's being looked at, so it doesn't pause while you look at the TV
    internal const string Script =
        @"(function () {
  if (!/(^|\.)xbox\.com$/.test(location.hostname) || window.__nb) return;
  var nb = window.__nb = { muted: false, tracks: [] };
  var say = function (t) { try { window.chrome.webview.postMessage(t); } catch (e) { } };
  var look = function () {
    nb.tracks = nb.tracks.filter(function (t) { return t.readyState === 'live'; });
    if (nb.muted) nb.tracks.forEach(function (t) { t.enabled = false; });
    var now = nb.tracks.length ? 'mic on' : 'mic off';
    if (now !== nb.said) { nb.said = now; say(now); }
  };
  nb.mute = function (on) { nb.muted = on; nb.tracks.forEach(function (t) { t.enabled = !on; }); };
  // The microphone picked in Netbeast, by the start of its name. Empty: the one Windows uses
  nb.want = '';
  var m = navigator.mediaDevices;
  if (m && m.getUserMedia) {
    var get = m.getUserMedia.bind(m);
    var pick = function (c) { // the page's own request, with that microphone in it
      if (!nb.want || !c || !c.audio) return Promise.resolve(c);
      return m.enumerateDevices().then(function (d) {
        for (var i = 0; i < d.length; i++) {
          if (d[i].kind !== 'audioinput' || d[i].label.toLowerCase().indexOf(nb.want.toLowerCase()) !== 0) continue;
          var a = typeof c.audio === 'object' ? Object.assign({}, c.audio) : {};
          a.deviceId = { exact: d[i].deviceId };
          return Object.assign({}, c, { audio: a });
        }
        return c;
      });
    };
    var ask = function (c) {
      return pick(c).then(function (c2) {
        return get(c2).then(function (s) {
          if (c2 !== c || !nb.want || nb.again) return s;
          nb.again = true; // names are only told once the microphone is allowed, so the first time it looks once more
          return pick(c).then(function (c3) {
            if (c3 === c) return s;
            s.getTracks().forEach(function (t) { t.stop(); });
            return get(c3);
          });
        }, function (e) { if (c2 === c) throw e; return get(c); }); // that one's unplugged: the usual one
      });
    };
    m.getUserMedia = function (c) {
      if (c && c.audio) nb.asked = c;
      return ask(c).then(function (s) { s.getAudioTracks().forEach(function (t) { nb.tracks.push(t); }); look(); return s; });
    };
    nb.use = function (want) { // another microphone, also while you're talking
      nb.want = want; nb.again = false;
      var old = nb.tracks.filter(function (t) { return t.readyState === 'live'; })[0];
      if (!old || !nb.pc) return;
      ask(nb.asked || { audio: true }).then(function (s) {
        var t = s.getAudioTracks()[0];
        var from = nb.pc.getSenders().filter(function (x) { return x.track === old; })[0];
        if (!t || !from) { s.getTracks().forEach(function (x) { x.stop(); }); say('ctl microphone stays'); return; }
        return from.replaceTrack(t).then(function () { t.enabled = !nb.muted; nb.tracks = [t]; old.stop(); say('ctl microphone changed'); });
      }).catch(function () { say('ctl microphone stays'); });
    };
  }
  // Where the Xbox's sound plays on this PC, by the start of the speakers' name. Empty: where Windows plays
  nb.out = ''; nb.ctx = [];
  var route = function () {
    if (!m || !m.enumerateDevices || !(nb.out || nb.sink)) return;
    m.enumerateDevices().then(function (d) {
      var id = '';
      for (var i = 0; nb.out && i < d.length; i++)
        if (d[i].kind === 'audiooutput' && d[i].label.toLowerCase().indexOf(nb.out.toLowerCase()) === 0) { id = d[i].deviceId; break; }
      if (nb.out && !id) return; // not there (yet): names are only told once the microphone is on
      nb.sink = id;
      var all = document.querySelectorAll('audio, video');
      for (var k = 0; k < all.length; k++)
        if (all[k].setSinkId && all[k].sinkId !== id) all[k].setSinkId(id).catch(function () { });
      nb.ctx = nb.ctx.filter(function (c) { return c.state !== 'closed'; });
      nb.ctx.forEach(function (c) {
        try { if (c.setSinkId && (typeof c.sinkId === 'string' ? c.sinkId : 'x') !== id) c.setSinkId(id).catch(function () { }); } catch (e) { }
      });
    }).catch(function () { });
  };
  nb.sound = function (want) { nb.out = want; if (!want && nb.sink === undefined) nb.sink = ''; route(); };
  ['AudioContext', 'webkitAudioContext'].forEach(function (n) {
    var A = window[n];
    if (A) window[n] = new Proxy(A, { construct: function (T, a, N) { var c = Reflect.construct(T, a, N); nb.ctx.push(c); return c; } });
  });
  var turn = 0;
  setInterval(function () { look(); if (nb.linked && ++turn % 4 === 0) route(); }, 500); // the page makes its players as it goes: each is sent there
  // Remote Play starts with the microphone off, behind its menu. Once it's connected, this presses the page's own Unmute for you,
  // one time: after that the microphone is yours to switch
  var done = false, tries = 0, told = {}, was = true, closing = 0; // was: the menu was open before this opened it
  var name = function (e) { return ((e.getAttribute('aria-label') || e.title || e.textContent || '') + '').replace(/\s+/g, ' ').trim().slice(0, 40); };
  var unmute = function () {
    if (!nb.linked) { done = false; tries = 0; was = true; closing = 0; return; }
    if (closing > 0) {
      closing--;
      var b = document.querySelectorAll('button, [role=button]'), shut = false;
      for (var c = 0; c < b.length; c++) {
        if (b[c].getAttribute('aria-expanded') !== 'true') continue;
        var n = name(b[c]);
        if (/stream (options|menu)/i.test(n)) { b[c].click(); say('ctl closed ' + n.slice(0, 30)); shut = true; break; }
        if (/^[\w .,:()'-]*$/.test(n)) say('ctl open ' + n.slice(0, 30));
      }
      if (!shut && closing < 6) closing = 0; // it's closed
      return;
    }
    if (nb.tracks.length) done = true;
    if (done || tries > 80) return;
    tries++;
    var all = document.querySelectorAll('button, [role=button], [role=menuitem]');
    var grip = null; // the Stream options button: the microphone is in the menu it opens
    for (var g = 0; !grip && g < all.length; g++)
      if (/^stream (options|menu)$/i.test(name(all[g])) && !all[g].disabled) grip = all[g];
    var open = grip && grip.getAttribute('aria-expanded') === 'true';
    for (var i = 0; i < all.length; i++) {
      var t = name(all[i]);
      if (!/mic|mute/i.test(t) || !/^[\w .,:()'-]+$/.test(t)) continue;
      if (!told[t]) { told[t] = 1; say('ctl sees ' + t); }
      if (all[i].disabled || !/^(muted|unmute|turn on)( your| the)?( mic(rophone)?)?$/i.test(t)) continue;
      done = true; all[i].click(); say('ctl pressed ' + t);
      if (!was) closing = 8; // and its menu is closed again: while it's open, the controller moves through the menu, not the game
      return;
    }
    if (grip && !open && tries % 3 === 1) { was = false; grip.click(); say('ctl opened ' + name(grip)); }
    else if (!grip && tries % 20 === 5) say('ctl no menu yet');
  };
  setInterval(unmute, 700);
  // The consoles to pick from, on the page that lists them: tiles in the page's main part. The last tile adds a console
  var consoles = function () {
    if (!/remote|console/i.test(location.pathname)) return [];
    var all = document.querySelectorAll('main button, main a, main [role=button]'), out = [];
    for (var i = 0; i < all.length; i++) {
      var r = all[i].getBoundingClientRect();
      if (r.width >= 90 && r.width <= 280 && r.height >= 120 && r.height <= 320 && !all[i].disabled) out.push(all[i]);
    }
    return out;
  };
  var ready = 0;
  setInterval(function () {
    if (nb.linked || ready < 0) return;
    ready = consoles().length ? ready + 1 : 0;
    if (ready >= 2) { ready = -1; say('console ready'); }
  }, 500);
  // Picks your console, as a click on its tile would: the first one. With one tile only, it has to be a console, not the add tile
  nb.connect = function () {
    var all = consoles(), pick = null;
    for (var i = 0; i < all.length && !pick; i++) if (/available/i.test(name(all[i]) + ' ' + (all[i].textContent || ''))) pick = all[i];
    if (!pick && all.length > 1) pick = all[0];
    say('ctl consoles ' + all.length + (pick ? ', picked one' : ', none picked'));
    if (pick && !nb.linked) pick.click();
  };
  // How wide the page's own column is (Home, Library, Friends) while it shows: Netbeast keeps it out of sight, so the bridge
  // has just the consoles to pick from. Nothing once the picture is on
  var side = -1;
  setInterval(function () {
    var wide = 0, all = document.querySelectorAll('nav button'), vids = document.querySelectorAll('video');
    for (var v = 0; v < vids.length; v++) if (vids[v].getBoundingClientRect().width > 300) all = [];
    for (var i = 0; i < all.length && !wide; i++) {
      if (!/^home$/i.test(name(all[i])) || all[i].getBoundingClientRect().width < 2) continue;
      var r = all[i].closest('nav').getBoundingClientRect();
      if (r.left >= 0 && r.left < 40 && r.width > 150 && r.width < 500 && r.height > 300) wide = Math.round(r.right);
    }
    if (wide !== side) { side = wide; say('side ' + wide); }
  }, 500);
  nb.linked = false;
  var RTC = window.RTCPeerConnection;
  if (RTC) {
    window.RTCPeerConnection = new Proxy(RTC, { construct: function (T, a, N) {
      var p = Reflect.construct(T, a, N);
      nb.pc = p;
      p.addEventListener('connectionstatechange', function () { nb.linked = p.connectionState === 'connected'; say('link ' + p.connectionState); });
      // why a link went, for the log: the network part goes first
      p.addEventListener('iceconnectionstatechange', function () { if (nb.pc === p && /disconnected|failed|closed/.test(p.iceConnectionState)) say('ctl network ' + p.iceConnectionState); });
      return p;
    } });
  }
  // A link the page ends itself (Disconnect in its menu, or the Xbox switching off cleanly) says nothing when it goes: look
  setInterval(function () {
    var p = nb.pc;
    if (p && nb.linked && p.connectionState !== 'connected') { nb.linked = false; say('link ' + p.connectionState); }
  }, 1000);
  // While it's connected, the mouse doesn't reach the Xbox: resting on the picture, it would pull the Xbox's selection to wherever it is,
  // away from your controller. The page's own buttons and menus still take clicks
  var own = 'button, [role=button], [role=menuitem], [role=menu], [role=dialog], a, input, select, textarea';
  var apart = function (e) {
    if (!nb.linked || !e.isTrusted) return;
    var t = e.target;
    if (t && t.closest && t.closest(own)) return;
    e.stopImmediatePropagation();
    if (!nb.apart) { nb.apart = true; say('ctl the mouse stays off the Xbox'); }
  };
  ['mousemove', 'mousedown', 'mouseup', 'click', 'dblclick', 'contextmenu', 'wheel', 'mouseover', 'mouseout', 'mouseenter', 'mouseleave',
    'pointermove', 'pointerrawupdate', 'pointerdown', 'pointerup', 'pointerover', 'pointerout', 'pointerenter', 'pointerleave', 'pointercancel',
    'touchstart', 'touchmove', 'touchend', 'touchcancel'].forEach(function (n) { window.addEventListener(n, apart, true); });
  try {
    Object.defineProperty(document, 'hidden', { get: function () { return false; } });
    Object.defineProperty(document, 'visibilityState', { get: function () { return 'visible'; } });
    document.addEventListener('visibilitychange', function (e) { e.stopImmediatePropagation(); }, true);
    // clicking somewhere else doesn't pause it either, so your voice goes on. (The controller goes on too: Netbeast reads it and tells the page)
    // (only the window's own: a listener here also hears every button inside the page gaining and losing the keyboard)
    window.addEventListener('blur', function (e) { if (e.target !== window) return; say('focus off'); e.stopImmediatePropagation(); }, true);
    window.addEventListener('focus', function (e) { if (e.target === window) say('focus on'); }, true);
  } catch (e) { }
})();";
}

static class XboxMicPage
{
    // The browser inside only lets a page hear the controller while the page has the keyboard. So Netbeast reads the controller
    // itself and tells the page, which uses that whenever it isn't the selected thing: hidden, or with another window in front
    const string PadScript =
        @"(function () {
  try {
    if (!navigator.getGamepads || !window.chrome || !window.chrome.webview) return;
    var own = navigator.getGamepads.bind(navigator), told = null, heard = false, only = false, noted = {};
    // once each, for the log: which step a controller or key press got to
    var note = function (t) { if (noted[t]) return; noted[t] = 1; try { window.chrome.webview.postMessage('ctl ' + t); } catch (x) { } };
    var make = function () {
      var b = [];
      for (var i = 0; i < 17; i++) b.push({ pressed: false, touched: false, value: 0 });
      var done = function () { return Promise.resolve('complete'); };
      return { id: 'Xbox 360 Controller (XInput STANDARD GAMEPAD)', index: 0, connected: true, mapping: 'standard', timestamp: performance.now(),
        buttons: b, axes: [0, 0, 0, 0], hapticActuators: [], vibrationActuator: { type: 'dual-rumble', effects: ['dual-rumble'], playEffect: done, reset: done } };
    };
    window.addEventListener('gamepadconnected', function (e) { if (e.isTrusted) heard = true; }, true);
    window.chrome.webview.addEventListener('message', function (e) {
      var d = e.data;
      if (typeof d !== 'string' || d.indexOf('pad:') !== 0) return;
      if (d === 'pad:off') { told = null; only = false; return; }
      var p = d.substring(4).split(','), m = +p[0], first = !told;
      note('controller: the page hears Netbeast');
      if (m) note('controller: a button came through Netbeast');
      only = p[7] === '1'; // a controller was picked in Netbeast: the page's own, which may be another one, stays out of it
      if (first) told = make();
      for (var i = 0; i < 17; i++) {
        var v = i === 6 ? p[1] / 255 : i === 7 ? p[2] / 255 : (m >> i) & 1, b = told.buttons[i];
        b.value = v; b.pressed = ((m >> i) & 1) === 1; b.touched = b.pressed;
      }
      for (var k = 0; k < 4; k++) told.axes[k] = Math.max(-1, Math.min(1, p[3 + k] / 32767));
      told.timestamp = performance.now();
      if (first && !heard) {
        // the page was never selected, so it hasn't been told there's a controller at all
        heard = true;
        try { var ev = new Event('gamepadconnected'); ev.gamepad = told; window.dispatchEvent(ev); } catch (x) { }
      }
    });
    navigator.getGamepads = function () {
      var list = own();
      if (!told || (!only && document.hasFocus())) return list;
      if (!only) try {
        var r = list && list[0];
        if (r && r.id) told.id = r.id;
        if (r && r.vibrationActuator) told.vibrationActuator = r.vibrationActuator;
      } catch (x) { }
      note('controller: the game reads what Netbeast tells');
      return [told, null, null, null];
    };
  } catch (e) { }
})();";

    [System.Runtime.InteropServices.DllImport("winmm.dll")]
    static extern uint timeBeginPeriod(uint ms);

    [System.Runtime.InteropServices.DllImport("winmm.dll")]
    static extern uint timeEndPeriod(uint ms);

    static volatile bool feeding;
    static volatile string padNow;
    static int padQueued;

    // Its own thread: 125 looks a second, and a word to the page only when something moved
    static void Feed(WebView2 v)
    {
        string last = null;
        bool fine = false;
        Program.Try(() => fine = timeBeginPeriod(2) == 0); // or a short sleep is a long one
        try
        {
            while (feeding && !v.IsDisposed)
            {
                System.Threading.Thread.Sleep(8);
                if (!XboxMic.Linked)
                {
                    last = null;
                    continue;
                }
                // one you picked is the only one the Xbox hears, also while the page is selected; unplugged, it holds nothing down
                int mine = Settings.XboxPad - 1;
                var now = mine < 0 ? Gamepad.Wire(-1) ?? "pad:off" : (Gamepad.Wire(mine) ?? "pad:0,0,0,0,0,0,0") + ",1";
                if (now == last)
                    continue;
                if (last == null)
                    XboxMic.Log("controller: Netbeast started telling the page");
                last = padNow = now;
                if (System.Threading.Interlocked.Exchange(ref padQueued, 1) != 0)
                    continue; // the one on its way takes the newest
                try
                {
                    v.BeginInvoke(
                        (Action)(
                            () =>
                            {
                                padQueued = 0;
                                var m = padNow;
                                if (m != null && !v.IsDisposed && v.CoreWebView2 != null)
                                    Program.Try(() => v.CoreWebView2.PostWebMessageAsString(m));
                            }
                        )
                    );
                }
                catch
                {
                    padQueued = 0; // no window to ask yet, or not any more
                }
            }
        }
        finally
        {
            if (fine)
                Program.Try(() => timeEndPeriod(2));
        }
    }

    static WebView2 view;
    static Label state;
    static Button mute;
    static string trouble; // why Remote Play didn't start

    static bool background; // started from the main window's button, with its page out of sight

    // Hidden, the page has to stay "showing" as far as the browser inside knows: a page that's out of sight gets no controller.
    // So while the bridge is hidden its page sits in a one-dot corner of the main window, and goes back to its frame when shown
    static DateTime linkedAt;

    // Reconnect if the link drops (your choice, off unless ticked): the page is loaded again and the console picked, as when it opens
    static Timer retry;
    static int tried;
    static bool retrying;

    static void Again(Microsoft.Web.WebView2.Core.CoreWebView2 web, WebDock d)
    {
        int wait = XboxMic.RetryWait(tried);
        if (retry != null || wait < 0)
            return;
        var t = retry = new Timer { Interval = wait };
        t.Tick += delegate
        {
            t.Dispose();
            if (retry == t)
                retry = null;
            if (!d.Alive || XboxMic.Linked || !Settings.XboxReconnect)
                return; // it came back by itself, or it's not wanted any more
            tried++;
            XboxMic.Log("reconnecting: try " + tried + " of 3");
            retrying = true;
            connected = false;
            Program.Try(() => web.Navigate(XboxMic.Page));
            Again(web, d); // looks again later, in case this one doesn't take
        };
        t.Start();
    }

    static void NoRetry()
    {
        var t = retry;
        retry = null;
        if (t != null)
            t.Dispose();
        tried = 0;
        retrying = false;
    }

    // How much of the processor the bridge's pages took since the last look, in the log every five minutes while connected and
    // when it's hidden or shown: so hidden can be compared with showing. (The browser behind it is shared with the music player)
    static double usedBefore = -1;
    static DateTime usedAt;

    static void Used(bool now)
    {
        if (!now && (DateTime.UtcNow - usedAt).TotalMinutes < 5)
            return;
        double total = MemoryUse.PageSeconds("Xbox bridge");
        var at = DateTime.UtcNow;
        double wall = (at - usedAt).TotalSeconds;
        if (XboxMic.Linked && usedBefore >= 0 && total >= usedBefore && wall >= 20)
            XboxMic.Log(
                (parked ? "hidden" : "showing")
                    + ": its pages took "
                    + XboxMic.Share(total - usedBefore, wall, Environment.ProcessorCount)
                    + " of the processor over "
                    + XboxMic.Lasted(TimeSpan.FromSeconds(wall))
            );
        usedBefore = total;
        usedAt = at;
    }

    static Panel home,
        park;
    static bool parked;

    static void Park(bool away)
    {
        var v = view;
        if (v == null || v.IsDisposed || home == null || home.IsDisposed)
            return;
        if (!away)
        {
            if (!parked)
                return;
            Used(true); // up to here it was hidden
            parked = false;
            home.Controls.Add(v);
            Fit();
            XboxMic.Log("showing");
            return;
        }
        if (parked)
            return;
        var main = Application.OpenForms.OfType<MainForm>().FirstOrDefault();
        if (main == null || main.IsDisposed || !main.Visible)
            return; // tried again in a moment
        if (park == null || park.IsDisposed)
        {
            park = new Panel { Size = new Size(1, 1), TabStop = false };
            main.Controls.Add(park);
            park.SendToBack();
        }
        var size = v.Size;
        Used(true); // up to here it was showing
        parked = true;
        park.Controls.Add(v);
        v.SetBounds(0, 0, Math.Max(size.Width, 960), Math.Max(size.Height, 540));
        XboxMic.Log("hidden, its page kept going for the controller");
    }

    static int waited;

    public static void Open(bool hidden)
    {
        if (XboxMic.Running)
        {
            if (!hidden)
                XboxMic.dock.Show();
            return;
        }
        background = hidden;
        waited = 0;
        XboxMic.Live = XboxMic.Linked = false;
        XboxMic.Muted = Settings.XboxHoldToTalk; // hold to talk: quiet until the key is held
        connected = false;
        XboxMic.Trouble = trouble = null;
        var back = Theme.Bg;
        // The page sits in a frame, so its own column on the left (Home, Library, Friends) can be kept past the frame's edge
        var v = view = new WebView2 { DefaultBackgroundColor = back };
        var frame = home = new Panel { Dock = DockStyle.Fill, BackColor = back };
        frame.Controls.Add(v);
        frame.Resize += delegate
        {
            Fit();
        };
        side = 0;
        var all = new Panel { Dock = DockStyle.Fill, BackColor = back };
        var tips = new HoverTips();
        all.Controls.Add(frame);
        all.Controls.Add(Bar(tips));
        var d = XboxMic.dock = new WebDock(
            "Xbox bridge",
            all,
            back,
            840,
            new Size(1100, 760),
            true,
            () => Settings.XboxMicDocked,
            on => Settings.XboxMicDocked = on
        );
        d.Pane.Note = null;
        d.Pane.Title = "\uD83C\uDF09  Xbox bridge";
        Fit();
        d.FocusPage = () =>
        {
            if (v.CoreWebView2 != null)
                v.Focus();
        };
        // The Xbox only gets this PC's controller while the page is on the screen: say so when it isn't, or when there's no controller
        var watch = new Timer { Interval = 2000 };
        watch.Tick += delegate
        {
            Gamepad.Read();
            // out of sight, nobody sees a sign-in page or Xbox's own message: after a while the main window says to look
            if (background && !XboxMic.Linked && XboxMic.Trouble == null && ++waited >= 25)
                XboxMic.Trouble = "stuck";
            if (XboxMic.Linked)
            {
                waited = 0;
                if (XboxMic.Trouble == "stuck")
                    XboxMic.Trouble = null;
            }
            Park(!d.Pane.Visible); // (also when the main window wasn't there yet the first time)
            Used(false);
            ShowState();
        };
        watch.Start();
        d.Pane.VisibleChanged += delegate
        {
            // once it has settled: showing it hides it for a moment on the way
            if (d.Alive && d.Pane.IsHandleCreated)
                d.Pane.BeginInvoke(
                    (Action)(
                        () =>
                        {
                            if (!d.Alive)
                                return;
                            bool was = parked;
                            Park(!d.Pane.Visible);
                            if (was && !parked && d.FocusPage != null)
                                Program.Try(d.FocusPage);
                        }
                    )
                );
        };
        d.Gone += delegate
        {
            watch.Dispose();
            tips.Dispose();
            feeding = false;
            NoRetry();
            var p = park;
            park = null;
            parked = false;
            home = null;
            if (p != null && !p.IsDisposed)
                p.Dispose(); // with the page, when that's where it was
            if (XboxMic.dock != d)
                return;
            XboxMic.dock = null;
            XboxMic.Linked = false;
            XboxMic.Trouble = null;
            XboxMic.Mute = null;
            XboxMic.Live = XboxMic.Muted = false;
            XboxMic.Told();
            view = null;
            MemoryUse.PageClosed("Xbox bridge");
            XboxMic.Rekey();
        };
        XboxMic.Rekey(); // its mute key only works while it's open
        ShowState();
        if (!hidden || !d.Background())
        {
            background = false;
            d.Show();
        }
        Park(!d.Pane.Visible);
        Start(d, v);
        // your Xbox friends beside it, when the friends panel is showing
        var list = FriendsPanel.Now;
        if (!background && list != null && !list.IsDisposed && list.Visible)
            list.Pick("Xbox");
    }

    static Control Bar(HoverTips tips)
    {
        var bar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 208,
            BackColor = Theme.Bg,
        };
        state = new Label
        {
            Location = new Point(14, 10),
            Size = new Size(bar.Width - 174, 22),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            AutoEllipsis = true,
            Font = Theme.Font(11f, FontStyle.Bold),
            UseMnemonic = false,
        };
        bar.Controls.Add(state);
        // one row: each thing takes the room its words need, in any language
        var row = new FlowLayoutPanel
        {
            Location = new Point(10, 38),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            BackColor = Theme.Bg,
        };
        Action picture = () =>
        {
            if (XboxMic.Linked && view != null && !view.IsDisposed)
                Program.Try(() => view.Focus()); // back to the picture, so the controller goes on
        };
        Func<string, int, string, Action, Button> add = (text, width, tip, act) =>
        {
            var b = Theme.FlatButton(text, width, 28);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = Padding.Empty;
            b.Font = Theme.Font(9);
            b.BackColor = Theme.PanelHi;
            b.Margin = new Padding(4, 3, 4, 3);
            b.TabStop = false;
            b.Click += delegate
            {
                Program.Try(act);
                picture();
            };
            tips.SetToolTip(b, tip);
            row.Controls.Add(b);
            return b;
        };
        Action<string> word = text =>
            row.Controls.Add(
                new Label
                {
                    Text = text,
                    AutoSize = true,
                    ForeColor = Theme.Dim,
                    Font = Theme.Font(9),
                    Margin = new Padding(12, 9, 0, 0),
                }
            );
        mute = add("", 96, "The microphone, for everyone on the Xbox", () => XboxMic.Switch());
        mute.BackColor = Theme.Accent;
        word("Microphone:");
        var mics = new ComboBox
        {
            Width = 220,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = Theme.Font(9),
            Margin = new Padding(4, 5, 4, 3),
            TabStop = false,
        };
        tips.SetToolTip(mics, "The microphone your Xbox hears. You can change it while you talk");
        Action fill = () =>
        {
            var all = Mic.Devices();
            mics.Items.Clear();
            mics.Items.Add("System default microphone");
            foreach (var d in all)
                mics.Items.Add(d);
            // one that isn't plugged in right now stays in the list, so it's used again when it's back
            int at = all.FindIndex(d => string.Equals(d, Settings.XboxMicDevice, StringComparison.OrdinalIgnoreCase));
            if (at < 0 && Settings.XboxMicDevice != "")
            {
                mics.Items.Add(Settings.XboxMicDevice);
                at = all.Count;
            }
            mics.SelectedIndex = at + 1;
        };
        fill();
        mics.DropDown += delegate
        {
            int was = mics.SelectedIndex;
            fill(); // what's plugged in now
            if (mics.SelectedIndex != was && was < mics.Items.Count)
                mics.SelectedIndex = was;
        };
        mics.SelectionChangeCommitted += delegate
        {
            var want = mics.SelectedIndex <= 0 ? "" : (string)mics.SelectedItem;
            if (want != Settings.XboxMicDevice)
            {
                Settings.XboxMicDevice = want;
                Settings.Save();
                if (view != null && view.CoreWebView2 != null)
                    Program.Try(
                        () =>
                            view.CoreWebView2.ExecuteScriptAsync(
                                "window.__nb && window.__nb.use && window.__nb.use(" + XboxMic.Quoted(want) + ")"
                            )
                    );
            }
            picture();
        };
        row.Controls.Add(mics);
        word(Settings.XboxHoldToTalk ? "Talk key:" : "Mute key:");
        var keyWord = (Label)row.Controls[row.Controls.Count - 1];
        // the key itself is set with the other keys, in Settings, Hotkeys: here it's shown, and a click goes there
        var key = new Label
        {
            AutoSize = true,
            ForeColor = Theme.Cyan,
            Font = Theme.Font(9, FontStyle.Underline),
            Cursor = Cursors.Hand,
            Margin = new Padding(4, 9, 4, 0),
        };
        Action keyNow = () => key.Text = Settings.XboxMuteKey == "" ? "Set a key" : Settings.XboxMuteKey;
        keyNow();
        tips.SetToolTip(key, "Change it in Settings, Hotkeys");
        key.Click += delegate
        {
            var w = XboxMic.WantSettings;
            if (w != null)
                w("Hotkeys");
        };
        Action changed = () =>
            Program.Try(() =>
            {
                if (key.IsDisposed || !key.IsHandleCreated)
                    return;
                key.BeginInvoke(
                    (Action)(
                        () =>
                        { // (after the main window has asked Windows for the new key)
                            keyNow();
                            ShowState();
                        }
                    )
                );
            });
        XboxMic.KeyChanged += changed;
        key.Disposed += delegate
        {
            XboxMic.KeyChanged -= changed;
        };
        row.Controls.Add(key);
        Func<string, bool, string, Action<bool>, CheckBox> tick = (text, on, tip, act) =>
        {
            var c = new CheckBox
            {
                Text = text,
                Checked = on,
                AutoSize = true,
                ForeColor = Color.Gainsboro,
                Font = Theme.Font(9),
                Margin = new Padding(10, 7, 4, 0),
                TabStop = false,
                UseMnemonic = false,
            };
            c.CheckedChanged += delegate
            {
                Program.Try(() => act(c.Checked));
                ShowState();
                picture();
            };
            tips.SetToolTip(c, tip);
            row.Controls.Add(c);
            return c;
        };
        tick(
            "Hold to talk",
            Settings.XboxHoldToTalk,
            "Your microphone is only on while you hold the key. Off: the key mutes and unmutes",
            on =>
            {
                XboxMic.HoldToTalk(on);
                keyWord.Text = on ? "Talk key:" : "Mute key:";
            }
        );
        // at the top right, out of the way of the things you use while you play
        var again = add(
            "\u21BB",
            34,
            "Loads Xbox\u2019s page again",
            () =>
            {
                if (view.CoreWebView2 != null)
                    view.CoreWebView2.Navigate(XboxMic.Page);
            }
        );
        var leave = add("Disconnect", 104, "Ends Remote Play and closes this page", () => bar.BeginInvoke((Action)XboxMic.Quit));
        foreach (var b in new[] { again, leave })
        {
            row.Controls.Remove(b);
            b.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bar.Controls.Add(b);
        }
        leave.Location = new Point(bar.Width - 14 - leave.Width, 6);
        again.Location = new Point(leave.Left - 6 - again.Width, 6);
        bar.Controls.Add(row);
        // second row: where you hear the Xbox
        var below = new FlowLayoutPanel
        {
            Location = new Point(10, 72),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            BackColor = Theme.Bg,
        };
        row = below;
        word("Xbox sound plays on:");
        ((Label)below.Controls[0]).Margin = new Padding(4, 9, 0, 0);
        var outs = new ComboBox
        {
            Width = 260,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = Theme.Font(9),
            Margin = new Padding(4, 5, 4, 3),
            TabStop = false,
        };
        tips.SetToolTip(
            outs,
            "Where you hear the people you talk to, together with the game\u2019s sound. Wear headphones, so they don\u2019t hear themselves. Off: when you hear them from your TV"
        );
        Action fillOuts = () =>
        {
            var all = Mic.Outputs();
            outs.Items.Clear();
            outs.Items.Add("Off");
            outs.Items.Add("System default speakers");
            foreach (var d in all)
                outs.Items.Add(d);
            int at = all.FindIndex(d => string.Equals(d, Settings.XboxSoundDevice, StringComparison.OrdinalIgnoreCase));
            if (at < 0 && Settings.XboxSoundDevice != "")
            {
                outs.Items.Add(Settings.XboxSoundDevice); // not plugged in right now: used again when it's back
                at = all.Count;
            }
            outs.SelectedIndex = !Settings.XboxSound ? 0 : at + 2;
        };
        fillOuts();
        outs.DropDown += delegate
        {
            int was = outs.SelectedIndex;
            fillOuts();
            if (outs.SelectedIndex != was && was < outs.Items.Count)
                outs.SelectedIndex = was;
        };
        outs.SelectionChangeCommitted += delegate
        {
            int i = outs.SelectedIndex;
            Settings.XboxSound = i != 0;
            if (i > 0)
                Settings.XboxSoundDevice = i == 1 ? "" : (string)outs.SelectedItem;
            Settings.Save();
            if (view != null && view.CoreWebView2 != null)
            {
                view.CoreWebView2.IsMuted = !Settings.XboxSound;
                Program.Try(
                    () =>
                        view.CoreWebView2.ExecuteScriptAsync(
                            "window.__nb && window.__nb.sound && window.__nb.sound(" + XboxMic.Quoted(Settings.XboxSoundDevice) + ")"
                        )
                );
            }
            picture();
        };
        below.Controls.Add(outs);
        tick(
            "Connect by itself",
            Settings.XboxAutoConnect,
            "Picks your console as soon as Xbox bridge opens, so you don\u2019t have to click it. With more than one console: the first",
            on =>
            {
                Settings.XboxAutoConnect = on;
                Settings.Save();
            }
        );
        bar.Controls.Add(below);
        // third row: the controller, and what to do when the link goes
        var third = new FlowLayoutPanel
        {
            Location = new Point(10, 104),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            BackColor = Theme.Bg,
        };
        row = third;
        // which controller, when more than one is plugged in
        word("Controller:");
        var pads = new ComboBox
        {
            Width = 190,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.PanelHi,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = Theme.Font(9),
            Margin = new Padding(4, 5, 4, 3),
            TabStop = false,
        };
        tips.SetToolTip(pads, "The controller that plays the Xbox. With one controller, leave it on the first one found");
        Action fillPads = () =>
        {
            pads.Items.Clear();
            pads.Items.Add("First one found");
            for (int i = 0; i < 4; i++)
                pads.Items.Add("Controller " + (i + 1) + (Gamepad.Plugged(i) ? " (plugged in)" : ""));
            pads.SelectedIndex = Settings.XboxPad;
        };
        fillPads();
        pads.DropDown += delegate
        {
            fillPads(); // what's plugged in now
        };
        pads.SelectionChangeCommitted += delegate
        {
            if (pads.SelectedIndex < 0 || pads.SelectedIndex == Settings.XboxPad)
                return;
            Settings.XboxPad = pads.SelectedIndex;
            Settings.Save();
            XboxMic.Log("controller: " + (Settings.XboxPad == 0 ? "the first one found" : "number " + Settings.XboxPad));
            ShowState();
            picture();
        };
        third.Controls.Add(pads);
        ((Label)third.Controls[0]).Margin = new Padding(4, 9, 0, 0);
        tick(
            "Reconnect if the link drops",
            Settings.XboxReconnect,
            "When Remote Play drops, Netbeast picks your console again by itself, up to three times. Mind: this also switches your Xbox back on if you turn it off while Xbox bridge is open",
            on =>
            {
                Settings.XboxReconnect = on;
                Settings.Save();
            }
        );
        bar.Controls.Add(third);
        // the two things to know, under the buttons. They wrap when the page is narrow
        Action<string, int, int, Color> note = (text, y, tall, color) =>
        {
            var l = new Label
            {
                Text = text,
                Location = new Point(14, y),
                Size = new Size(bar.Width - 28, tall),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = color,
                Font = Theme.Font(9),
                UseMnemonic = false,
            };
            bar.Controls.Add(l);
        };
        note(
            "\uD83C\uDFAE  While your Xbox is connected, this PC\u2019s controller plays the Xbox only: it won\u2019t move around Netbeast. The Xbox ignores its own controller.",
            146,
            18,
            Color.FromArgb(255, 190, 120)
        );
        note(
            "\u23F1  Expect a small input delay: your buttons go through this PC. A USB cable for the controller and network cables for the PC and Xbox keep it lowest.",
            167,
            36,
            Theme.Dim
        );
        return bar;
    }

    static void ShowState()
    {
        XboxMic.Told();
        if (state == null || state.IsDisposed)
            return;
        state.Text =
            XboxMic.KeyTaken ? "Another app uses that key. Pick another."
            : XboxMic.Linked && Settings.XboxPad > 0 && !Gamepad.Plugged(Settings.XboxPad - 1)
                ? "The controller you picked isn\u2019t plugged in. Pick another one above"
            : XboxMic.Linked && !Gamepad.Connected ? "No controller on this PC. Plug yours in with a USB cable"
            : XboxMic.Live
                ? (
                    !XboxMic.Muted ? "\u25CF  Your microphone is going to the Xbox"
                    : !Settings.XboxHoldToTalk ? "\u25CF  Muted"
                    : Settings.XboxMuteKey == "" ? "\u25CF  Muted. Set a talk key to use hold to talk"
                    : "\u25CF  Muted. Hold " + Settings.XboxMuteKey + " to talk"
                )
            : trouble != null ? XboxMic.Help(trouble) + "  (" + trouble + ")"
            : XboxMic.Linked ? "\u25CB  Connected to your Xbox. Turning on your microphone\u2026"
            : "\u25CB  Pick your console below to start. Your microphone turns on by itself";
        state.ForeColor =
            XboxMic.KeyTaken || XboxMic.Linked && (!Gamepad.Connected || Settings.XboxPad > 0 && !Gamepad.Plugged(Settings.XboxPad - 1))
                ? Color.FromArgb(255, 190, 120)
            : !XboxMic.Live ? (trouble != null ? Color.FromArgb(255, 190, 120) : Color.White)
            : XboxMic.Muted ? Color.FromArgb(255, 110, 110)
            : Color.FromArgb(80, 230, 150);
        mute.Text = XboxMic.Muted ? "Unmute" : "Mute";
    }

    // How starting Remote Play goes. Only the reason's name is kept: the rest has your console's number in it
    static async void Said(CoreWebView2WebResourceResponseView r, string about)
    {
        try
        {
            int status = r.StatusCode;
            if (
                status < 400
                    ? about != "state"
                    : Array.IndexOf(new[] { "state", "play", "connect", "configuration", "sdp", "ice" }, about) < 0
            )
                return;
            string text = null;
            if (status != 204)
                using (var s = await r.GetContentAsync())
                    if (s != null)
                        using (var t = new System.IO.StreamReader(s))
                            text = t.ReadToEnd();
            var why = XboxMic.Reason(text);
            if (status >= 400 && string.IsNullOrEmpty(why))
                why = "error " + status;
            if (string.IsNullOrEmpty(why))
            {
                if (why == "" && trouble != null) // trying again, and it's going well so far
                {
                    XboxMic.Trouble = trouble = null;
                    ShowState();
                }
                return;
            }
            XboxMic.Log("Remote Play didn't start: " + why + (status >= 400 ? " (" + status + ")" : ""));
            if (XboxMic.Linked)
                return;
            XboxMic.Trouble = trouble = why;
            ShowState();
        }
        catch (Exception x)
        {
            XboxMic.Log("couldn't read Xbox's answer: " + x.Message);
        }
    }

    static int side; // how wide the page's own column is, as the page said
    static bool connected; // Netbeast picked the console once since the bridge was opened: after a disconnect it's yours to pick

    // The page fills its frame. Before the picture is on, its own column is out of sight to the left
    static void Fit()
    {
        var v = view;
        if (v == null || v.IsDisposed || v.Parent == null || parked)
            return;
        int past = XboxMic.Linked ? 0 : side;
        var room = v.Parent.ClientSize;
        v.SetBounds(-past, 0, room.Width + past, room.Height);
    }

    static async void Start(WebDock d, WebView2 v)
    {
        string problem = null;
        try
        {
            WebView2Files.PrepareLoader();
            await WebPages.Ready(v, "Stores"); // the same sign-in as the Xbox store in Netbeast
            if (!d.Alive)
                return;
            var web = v.CoreWebView2;
            MemoryUse.PageOpened("Xbox bridge", web.BrowserProcessId); // (not in WebMemory: it has to keep going out of sight)
            web.Settings.IsPasswordAutosaveEnabled = false;
            web.Settings.IsGeneralAutofillEnabled = false;
            web.IsMuted = !Settings.XboxSound;
            web.PermissionRequested += (o, e) =>
            {
                if (e.PermissionKind == CoreWebView2PermissionKind.Microphone)
                    e.State = XboxMic.IsXbox(e.Uri) ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            };
            web.WebMessageReceived += (o, e) =>
            {
                if (!XboxMic.IsXbox(e.Source))
                    return;
                string said = null;
                Program.Try(() => said = e.TryGetWebMessageAsString());
                if (
                    said != null
                    && said.StartsWith("ctl ")
                    && said.Length < 140
                    && System.Text.RegularExpressions.Regex.IsMatch(said, @"^[\w .,:()'#|?-]+$")
                )
                {
                    XboxMic.Log(said.Substring(4));
                    return;
                }
                if (said != null && said.StartsWith("link ") && said.Length < 30)
                {
                    bool was = XboxMic.Linked;
                    XboxMic.Linked = said == "link connected";
                    XboxMic.Log(
                        said == "link connected" ? said + ", a controller on this PC: " + (Gamepad.Connected ? "yes" : "no")
                        : was ? said + ": lost after " + XboxMic.Lasted(DateTime.UtcNow - linkedAt) + (parked ? ", hidden" : ", showing")
                        : said
                    );
                    if (XboxMic.Linked && !was)
                        linkedAt = DateTime.UtcNow;
                    if (was != XboxMic.Linked)
                        Used(true);
                    connected |= XboxMic.Linked;
                    Fit();
                    if (XboxMic.Linked)
                        Program.Try(() => v.Focus());
                    // the main window's button says a link that went, so nobody waits for one that isn't coming
                    XboxMic.Trouble = trouble = XboxMic.TroubleAfter(said, was, trouble);
                    if (XboxMic.Linked)
                        NoRetry();
                    else if (XboxMic.RetryAfter(said, was, Settings.XboxReconnect))
                    {
                        tried = 0;
                        Again(web, d);
                    }
                    ShowState();
                    return;
                }
                var col = System.Text.RegularExpressions.Regex.Match(said ?? "", @"^side (\d{1,3})$");
                if (col.Success)
                {
                    side = int.Parse(col.Groups[1].Value);
                    Fit();
                    return;
                }
                if (said == "console ready")
                {
                    if ((Settings.XboxAutoConnect || background || retrying) && !connected && !XboxMic.Linked)
                    {
                        connected = true;
                        Program.Try(() => web.ExecuteScriptAsync("window.__nb && window.__nb.connect && window.__nb.connect()"));
                    }
                    return;
                }
                if (said == "focus on" || said == "focus off")
                {
                    // (the controller goes on either way: see PadScript)
                    XboxMic.Log("the page is " + (said == "focus on" ? "selected" : "not selected"));
                    ShowState();
                    return;
                }
                if (said != "mic on" && said != "mic off")
                    return;
                XboxMic.Live = said == "mic on";
                XboxMic.Log(said);
                if (XboxMic.Live && XboxMic.Muted)
                    XboxMic.Mute(true);
                ShowState();
            };
            web.WebResourceResponseReceived += (o, e) =>
            {
                Uri u;
                if (
                    Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out u)
                    && u.Host.EndsWith(".xboxlive.com", StringComparison.OrdinalIgnoreCase)
                    && u.AbsolutePath.IndexOf("/sessions/", StringComparison.OrdinalIgnoreCase) > 0
                )
                    Said(e.Response, u.AbsolutePath.Substring(u.AbsolutePath.LastIndexOf('/') + 1));
            };
            XboxMic.Mute = on =>
            {
                Program.Try(() => web.ExecuteScriptAsync("window.__nb && window.__nb.mute(" + (on ? "true" : "false") + ")"));
                ShowState();
            };
            web.NavigationStarting += (o, e) =>
            {
                if (e.Uri != "about:blank" && !StorePage.IsWeb(e.Uri))
                    e.Cancel = true;
                else
                {
                    XboxMic.Live = false;
                    ShowState();
                }
            };
            web.NewWindowRequested += (o, e) =>
            {
                if (e.WindowFeatures.HasSize || !StorePage.IsWeb(e.Uri))
                    return;
                e.Handled = true;
                web.Navigate(e.Uri);
            };
            // Remote Play asks for the full screen when it starts. It stays in its place in Netbeast: you watch the game on your TV
            web.ProcessFailed += (o, e) =>
            {
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                    Program.Try(web.Reload);
                else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                {
                    SpotifyHost.Stopped();
                    d.Later(d.Quit);
                }
            };
            await web.AddScriptToExecuteOnDocumentCreatedAsync(
                XboxMic
                    .Script.Replace("nb.want = '';", "nb.want = " + XboxMic.Quoted(Settings.XboxMicDevice) + ";")
                    .Replace("nb.out = '';", "nb.out = " + XboxMic.Quoted(Settings.XboxSoundDevice) + ";")
            );
            await web.AddScriptToExecuteOnDocumentCreatedAsync(PadScript);
            if (d.Alive && !Program.Linux && !feeding)
            {
                feeding = true;
                padQueued = 0;
                new System.Threading.Thread(() => Feed(v)) { IsBackground = true, Name = "Xbox bridge controller" }.Start();
            }
            if (d.Alive)
                web.Navigate(XboxMic.Page);
        }
        catch (Exception x)
        {
            problem = x.GetType().Name + " " + x.HResult.ToString("X8") + ": " + x.Message;
        }
        if (problem == null || !d.Alive)
            return;
        SpotifyHost.ForgetEnv();
        XboxMic.Log("couldn't open: " + problem);
        d.Quit();
        Program.Try(() => Program.Open(XboxMic.Page)); // no WebView2 here: your browser instead
    }
}

// Xbox's own page with your friends, in the friends panel's Xbox tab. The same sign-in as Xbox bridge and the Xbox store
static class XboxFriends
{
    const string Page = "https://play.xbox.com/"; // where xbox.com/play ends up, without the detour
    public static readonly FriendsPage Tab = new FriendsPage("Xbox", Fill);

    // Xbox's page only has its friends list in its wide layout, in a column of its own. So the page is laid out wide,
    // and this box shows just that column: the rest of the page is off to the side, out of sight
    const int Wide = 1280;

    // Puts the page's friends list exactly over the box: its corner at the box's corner, and enlarged or shrunk so it's as
    // wide as the box. So nothing else of the page shows: not its menu above (Home, Library), not its black beside the list.
    // The view grows with the zoom, so the page keeps the same layout and the list stays where it said it was
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Place(Panel b, WebView2 v)
    {
        var at = v.Tag as int[];
        if (at == null || b.IsDisposed || b.ClientSize.Width < 50)
        {
            v.Height = b.ClientSize.Height - v.Top;
            return;
        }
        double zoom = Math.Max(0.75, Math.Min(1.6, b.ClientSize.Width / (double)at[2]));
        Program.Try(() =>
        {
            if (Math.Abs(v.ZoomFactor - zoom) > 0.005)
                v.ZoomFactor = zoom;
        });
        int left = (int)Math.Round(at[0] * zoom),
            top = (int)Math.Round(at[1] * zoom);
        v.SetBounds(-left, -top, (int)Math.Ceiling(Wide * zoom), b.ClientSize.Height + top);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Fill(Panel b)
    {
        var v = new WebView2
        {
            Location = Point.Empty,
            Size = new Size(Wide, 600),
            DefaultBackgroundColor = Theme.Panel,
        };
        b.Controls.Add(v);
        b.Resize += delegate
        {
            Place(b, v);
        };
        v.Height = b.ClientSize.Height;
        Start(b, v);
    }

    // The list is open when its Friends heading can be seen. When it can't, this presses the page's own Friends button,
    // also after the list has been closed. It says where the column is, so the box can show exactly that
    const string Look =
        @"(function () {
  if (!/(^|\.)xbox\.com$/.test(location.hostname) || window.__nbf) return;
  window.__nbf = true;
  var say = function (t) { try { window.chrome.webview.postMessage(t); } catch (e) { } };
  var name = function (e) { return ((e.getAttribute('aria-label') || e.title || e.textContent || '') + '').replace(/\s+/g, ' ').trim(); };
  var seen = function (e) { var r = e.getBoundingClientRect(); return r.width > 1 && r.height > 1; };
  var last = 0, said = '';
  // A window the page opens over itself (to add a friend, say) is somewhere else on the wide page: the box goes to it
  var over = function () {
    var all = document.querySelectorAll('[role=dialog], [aria-modal=true], dialog[open]');
    for (var i = 0; i < all.length; i++) {
      if (!seen(all[i])) continue;
      var q = [all[i]], e;
      while ((e = q.shift())) {
        var r = e.getBoundingClientRect();
        if (r.width >= 200 && r.width <= 700 && r.height > 100) return e;
        for (var c = 0; c < e.children.length && q.length < 200; c++) q.push(e.children[c]);
      }
    }
    return null;
  };
  // What the list's own buttons open (chats, adding a friend) is a pane of its own beside the list: narrow, with a heading
  // at its top. The box goes to it, and back to the list when it's closed
  // What the list's own buttons open (chats, a party, adding a friend) is a pane of its own beside the list. The box goes to
  // it, and back to the list when it's closed
  var beside = function () {
    var all = document.querySelectorAll('aside');
    for (var i = 0; i < all.length; i++) {
      var r = all[i].getBoundingClientRect();
      if (r.width >= 300 && r.width <= 520 && r.height > 300 && r.left > 100 && getComputedStyle(all[i]).position === 'fixed') return all[i];
    }
    return null;
  };
  setInterval(function () {
    var heads = document.querySelectorAll('h2'), list = over();
    if (list) {
      var o = list.getBoundingClientRect(), at = 'pane ' + Math.round(o.left) + ' ' + Math.max(0, Math.round(o.top)) + ' ' + Math.round(o.width);
      if (at !== said) { said = at; say(at); }
      return;
    }
    for (var h = 0; h < heads.length; h++)
      if (/^friends$/i.test(name(heads[h])) && seen(heads[h])) { list = heads[h].closest('section') || heads[h].parentElement; break; }
    if (list) list = beside() || list;
    if (list) {
      // Netbeast's own colour behind the list, in place of the page's black
      if (!list.__nb) {
        list.__nb = true;
        for (var up = list; up && up.style; up = up.parentElement) up.style.setProperty('background', 'PANEL', 'important');
      }
      var r = list.getBoundingClientRect(), now = 'pane ' + Math.round(r.left) + ' ' + Math.round(r.top) + ' ' + Math.round(r.width);
      if (now !== said) { said = now; say(now); }
      return;
    }
    if (said !== 'pane none') { said = 'pane none'; say(said); }
    if (Date.now() - last < 8000) return;
    var all = document.querySelectorAll('button, [role=button]');
    for (var i = 0; i < all.length; i++)
      if (/^friends$/i.test(name(all[i])) && seen(all[i]) && !all[i].disabled && all[i].getAttribute('aria-expanded') !== 'true') { last = Date.now(); all[i].click(); say('pane pressed'); return; }
  }, 250);
})();";

    static async void Start(Panel b, WebView2 v)
    {
        try
        {
            var web = await FriendsPage.Ready(b, v);
            if (web == null)
                return;
            web.IsMuted = true;
            web.NavigationStarting += (o, e) =>
            {
                if (e.Uri != "about:blank" && !StorePage.IsWeb(e.Uri))
                    e.Cancel = true;
            };
            web.NewWindowRequested += (o, e) =>
            {
                e.Handled = true;
                if (StorePage.IsWeb(e.Uri))
                    web.Navigate(e.Uri);
            };
            web.WebMessageReceived += (o, e) =>
            {
                if (!XboxMic.IsXbox(e.Source))
                    return;
                string said = null;
                Program.Try(() => said = e.TryGetWebMessageAsString());
                var m = System.Text.RegularExpressions.Regex.Match(said ?? "", @"^pane (none|pressed|(-?\d{1,5}) (-?\d{1,5}) (\d{1,5}))$");
                if (!m.Success)
                    return;
                XboxMic.Log("friends: " + said);
                if (!m.Groups[2].Success || b.IsDisposed)
                    return;
                int left = int.Parse(m.Groups[2].Value),
                    top = int.Parse(m.Groups[3].Value),
                    width = int.Parse(m.Groups[4].Value);
                if (left < 0 || top < 0 || top > 600 || width < 150 || left + width > Wide)
                    return;
                v.Tag = new[] { left, top, width };
                Place(b, v);
            };
            await web.AddScriptToExecuteOnDocumentCreatedAsync(Look.Replace("PANEL", ColorTranslator.ToHtml(Theme.Panel)));
            if (!b.IsDisposed)
                web.Navigate(Page);
        }
        catch (Exception x)
        {
            XboxMic.Log("friends couldn't open: " + x.GetType().Name + ": " + x.Message);
            Tab.Close();
        }
    }
}
