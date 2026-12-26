// Netbeast - a capture card, live over your games: the picture and sound of a console or another PC. Nothing is recorded or sent anywhere.
// The page is Netbeast's own (below), shown with the same browser part as Discord: it handles nearly every card and webcam there is.
using System;
using System.Drawing;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class CaptureCard
{
    internal static WebDock dock;

    // Not a real address: it only stands for the folder with Netbeast's page, and it's the only one that gets the camera and microphone
    internal const string Host = "netbeast-capture.example";

    // On the screen now, docked or in its own window
    internal static bool Showing
    {
        get { return dock != null && dock.Alive && dock.Pane.Visible; }
    }

    public static void Open()
    {
        if (Program.Linux)
            return;
        try
        {
            Show();
        }
        catch (Exception x)
        {
            Trouble(x.Message);
        }
    }

    internal static void Trouble(string why)
    {
        SpotifyHost.Log("the capture window couldn't open: " + why);
        if (dock != null && dock.Alive)
            Program.Try(dock.Quit);
        MessageBox.Show(
            Form.ActiveForm,
            "The capture window couldn\u2019t open. It needs Microsoft Edge WebView2, a free part of Windows.\n\n" + why,
            "Capture card",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information
        );
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Show()
    {
        CapturePage.Open();
    }

    // The page with its texts in the chosen language
    internal static string Html()
    {
        return System.Text.RegularExpressions.Regex.Replace(
            Page,
            @"\[\[(.+?)\]\]",
            m => Lang.T(m.Groups[1].Value).Replace("&", "&amp;").Replace("<", "&lt;").Replace("\"", "&quot;").Replace("'", "&#39;")
        );
    }

    const string Page =
        @"<!doctype html><html><head><meta charset=""utf-8""><title>Capture card</title><style>
*{box-sizing:border-box}html,body{margin:0;height:100%;background:#000;color:#e8eaf2;font:14px 'Segoe UI',sans-serif;overflow:hidden}
#v{position:absolute;inset:0;width:100%;height:100%;object-fit:contain;background:#000}
#bar{position:absolute;left:0;right:0;bottom:0;display:flex;flex-wrap:wrap;gap:8px;align-items:center;padding:28px 14px 12px;background:linear-gradient(transparent,rgba(10,11,16,.94) 45%);transition:opacity .25s}
body.idle #bar{opacity:0;pointer-events:none}body.idle{cursor:none}
select,button{background:#262936;color:#fff;border:0;border-radius:7px;padding:7px 10px;font:inherit;max-width:230px}button{cursor:pointer}button:hover,select:hover{background:#343849}
label{color:#a9aec0;font-size:12.5px}input[type=range]{width:110px;accent-color:#7c5cff}#info{color:#a9aec0;font-size:12.5px;margin-left:auto}
#info.slow{color:#ffbe78}
#slow{position:absolute;top:14px;left:50%;transform:translateX(-50%);display:none;gap:14px;align-items:center;max-width:min(680px,92%);padding:11px 12px 11px 16px;border-radius:10px;background:rgba(20,22,31,.94);border:1px solid #5a4630;font-size:13.5px;line-height:1.4}
#slow b{color:#ffbe78}#slow button{flex:none}
#msg{position:absolute;inset:0;display:none;align-items:center;justify-content:center;text-align:center;padding:40px;font-size:16px;line-height:1.5;white-space:pre-line}
</style></head><body>
<video id=""v"" playsinline autoplay></video><div id=""msg""></div><div id=""slow""><span><b></b> <span></span></span><button>[[Got it]]</button></div>
<div id=""bar""><label>[[Picture]]</label><select id=""cam""></select><label>[[Sound]]</label><select id=""mic""></select>
<select id=""size""><option value=""3840x2160x120"">4K 120</option><option value=""3840x2160x60"">4K 60</option><option value=""2560x1440x144"">1440p 144</option><option value=""2560x1440x120"">1440p 120</option><option value=""2560x1440x60"">1440p 60</option><option value=""1920x1080x240"">1080p 240</option><option value=""1920x1080x144"">1080p 144</option><option value=""1920x1080x120"">1080p 120</option><option value=""1920x1080x60"" selected>1080p 60</option><option value=""1920x1080x30"">1080p 30</option><option value=""1280x720x120"">720p 120</option><option value=""1280x720x60"">720p 60</option></select>
<button id=""mute"">[[Mute]]</button><input type=""range"" id=""vol"" min=""0"" max=""100"" value=""100""><button id=""full"">[[Full screen]]</button><span id=""info""></span></div>
<div hidden id=""t"" data-none=""[[No capture card found. Plug it in, and it shows up here by itself.]]"" data-busy=""[[Another app is using this capture card, like OBS. Close it there, or pick OBS Virtual Camera here.]]"" data-bad=""[[This capture card didn't start. Unplug it, plug it in again, and check that the console is on.]]"" data-nosound=""[[No sound]]"" data-mute=""[[Mute]]"" data-unmute=""[[Unmute]]"" data-wait=""[[Starting]]"" data-shown=""[[shown]]"" data-slow=""[[Your capture card is sending {0} of {1} frames a second.]]"" data-why=""[[Netbeast shows every one it gets. Check that the console is set to {1} Hz and that the card is in a fast USB port. Some cards just don't reach their full speed.]]""></div>
<script>
const $ = i => document.getElementById(i), t = $('t').dataset, v = $('v'), md = navigator.mediaDevices;
// your choices are kept by Netbeast, so they're the same whichever way the card is read
const kept = Object.assign({}, window.nbKept || {}), post = m => { try { chrome.webview.postMessage(m); } catch (e) { } };
const keep = (k, x) => { try { if (x === undefined) return k in kept ? kept[k] : localStorage.getItem(k); kept[k] = String(x); localStorage.setItem(k, x); post('kept ' + JSON.stringify(kept)); } catch (e) { return null; } };
try { for (let i = 0; i < localStorage.length; i++) { const k = localStorage.key(i); if (!(k in kept)) keep(k, localStorage.getItem(k)); } } catch (e) { }
const named = i => { const o = $(i).selectedOptions[0]; return o ? o.text : ''; };
let stream = null, turn = 0, on = true, last = '';
const say = s => { $('msg').textContent = s; $('msg').style.display = s ? 'flex' : 'none'; };
const stop = () => { if (stream) stream.getTracks().forEach(x => { x.onended = null; x.stop(); }); stream = null; v.srcObject = null; };
// a capture card rather than a webcam, when there's a choice
const card = /capture|elgato|cam link|hd60|4k60|avermedia|live gamer|magewell|usb video|hdmi|game|razer ripsaw|ugreen|shadowcast|genki|nzxt signal|evga xr/i;
const base = s => s.replace(/\([^)]*\)|\b(audio|video|digital|interface|microphone|hdmi|input|line)\b/gi, ' ').toLowerCase().match(/[a-z0-9]{3,}/g) || [];
async function list() {
  let d = await md.enumerateDevices();
  if (d.some(x => x.kind !== 'audiooutput' && !x.label)) {                                 // names are only given once it's allowed
    try { (await md.getUserMedia({ video: d.some(x => x.kind === 'videoinput'), audio: d.some(x => x.kind === 'audioinput') })).getTracks().forEach(x => x.stop()); } catch (e) { }
    d = await md.enumerateDevices();
  }
  const cams = d.filter(x => x.kind === 'videoinput'), mics = d.filter(x => x.kind === 'audioinput' && x.deviceId !== 'default' && x.deviceId !== 'communications');
  const fill = (s, l, want, none) => { s.textContent = ''; for (const x of l) s.add(new Option(x.label || '?', x.deviceId)); if (none) s.add(new Option(none, '')); if ([...s.options].some(o => o.value === want)) s.value = want; };
  const cam = (cams.find(x => x.label === keep('cam')) || cams.find(x => card.test(x.label)) || cams[0] || {}).deviceId || '';
  fill($('cam'), cams, cam); sound(cams, mics, cam, fill); return cams.length;
}
// the sound that belongs to the picture: the same device, or the same name. Never your own microphone by mistake
function sound(cams, mics, cam, fill) {
  const c = cams.find(x => x.deviceId === cam), saved = keep('mic:' + (c ? c.label : '')); let m = '';
  const old = saved && mics.find(x => x.label === saved); if (saved === '') m = ''; else if (old) m = old.deviceId;
  else if (c) { const w = base(c.label), same = mics.find(x => x.groupId && x.groupId === c.groupId) || mics.find(x => base(x.label).some(y => w.includes(y) && !['usb', 'device', 'the'].includes(y))) || mics.find(x => card.test(x.label)); if (same) m = same.deviceId; }
  fill($('mic'), mics, m, t.nosound); $('mic').value = m;
}
async function start() {
  const mine = ++turn; stop(); $('slow').style.display = 'none'; if (!on) return; const cam = $('cam').value; if (!cam) { say(t.none); return; } say(t.wait + '…');
  const [w, h, f] = $('size').value.split('x').map(Number), mic = $('mic').value, video = { deviceId: { exact: cam }, width: { ideal: w }, height: { ideal: h }, frameRate: { ideal: f } };
  const audio = mic && { deviceId: { exact: mic }, echoCancellation: false, noiseSuppression: false, autoGainControl: false, channelCount: { ideal: 2 }, latency: { ideal: 0.01 } };
  let s = null, bad = null;
  for (const a of audio ? [audio, false] : [false]) try { s = await md.getUserMedia({ video, audio: a }); break; } catch (e) { bad = e; }
  if (mine !== turn) { if (s) s.getTracks().forEach(x => x.stop()); return; }
  if (!s) { say(bad && (bad.name === 'NotReadableError' || bad.name === 'AbortError') ? t.busy : bad && bad.name === 'NotFoundError' ? t.none : t.bad); return; }
  stream = s; for (const x of s.getTracks()) x.onended = () => { if (mine === turn) again(); }; if (s.getVideoTracks()[0]) s.getVideoTracks()[0].contentHint = 'motion';
  if (fits(s.getVideoTracks()[0])) return start();
  v.srcObject = s; if ('latencyHint' in v) v.latencyHint = 0; volume(); try { await v.play(); } catch (e) { } say('');
}
// only the choices this card has. The first time: 1080p, as fast as the card goes
function fits(x) {
  const c = x && x.getCapabilities ? x.getCapabilities() : {}, l = [...$('size').options], num = o => o.value.split('x').map(Number);
  const can = o => { const [w, h, f] = num(o); return !(c.width && c.width.max < w) && !(c.height && c.height.max < h) && !(c.frameRate && c.frameRate.max < f - 1); };
  for (const o of l) o.hidden = o.disabled = !o.selected && !can(o);
  const g = x ? x.getSettings() : {}; note((x ? x.label : '') + ': up to ' + (c.width ? c.width.max + 'x' + c.height.max + ' and ' + Math.round(c.frameRate.max) + ' fps' : '?') + ', asked ' + $('size').value + ', got ' + g.width + 'x' + g.height + 'x' + Math.round(g.frameRate));
  if (keep('size') || picked === $('cam').value) return false; picked = $('cam').value;
  const best = l.filter(o => can(o) && num(o)[1] === 1080).sort((a, b) => num(b)[2] - num(a)[2])[0];
  if (!best || best.selected) return false; best.selected = true; return true;
}
let picked = ''; const note = post;
const volume = () => { v.volume = $('vol').value / 100; v.muted = keep('muted') === '1'; $('mute').textContent = v.muted ? t.unmute : t.mute; };
let soon = 0; const again = () => { clearTimeout(soon); soon = setTimeout(async () => { if (on) { await list(); start(); } }, 800); };
$('cam').onchange = async () => { keep('cam', named('cam')); await list(); start(); }; $('mic').onchange = () => { keep('mic:' + named('cam'), $('mic').value && named('mic')); start(); }; $('size').onchange = () => { keep('size', $('size').value); start(); };
$('vol').oninput = () => { keep('vol', $('vol').value); keep('muted', '0'); volume(); }; $('mute').onclick = () => { keep('muted', v.muted ? '0' : '1'); volume(); };
const full = () => document.fullscreenElement ? document.exitFullscreen() : document.documentElement.requestFullscreen(); $('full').onclick = full; v.ondblclick = full;
let quiet = 0; const awake = () => { document.body.classList.remove('idle'); clearTimeout(quiet); quiet = setTimeout(() => { if (stream && !document.querySelector('select:focus')) document.body.classList.add('idle'); }, 2500); };
for (const e of ['mousemove', 'mousedown', 'keydown']) addEventListener(e, awake); $('bar').addEventListener('change', () => document.activeElement.blur());
// what the card sends, and how much of it the screen shows
let was = null, ticks = 0, told = 0, sum = null; let beating = false; const beat = () => { ticks++; if (beating) requestAnimationFrame(beat); }; // only while it measures
const read = () => { const x = stream && stream.getVideoTracks()[0], q = v.getVideoPlaybackQuality(), s = x && x.stats; return { of: x, at: performance.now(), shown: q.totalVideoFrames - q.droppedVideoFrames, sent: s ? s.totalFrames : q.totalVideoFrames, kept: s ? s.deliveredFrames : q.totalVideoFrames, screen: ticks }; };
const rate = (a, b, k) => Math.max(0, Math.round((b[k] - a[k]) * 1000 / (b.at - a.at)));
setInterval(() => {
  if (!stream && !was) return; const now = read(), old = was; was = stream ? now : null; if (!old || old.of !== now.of || !now.of || !v.videoWidth) { $('info').textContent = ''; told = 0; sum = null; beating = false; return; }
  const f = rate(old, now, 'sent'), g = rate(old, now, 'shown'); const want = +$('size').value.split('x')[2], less = f < want * 0.94; $('info').className = less ? 'slow' : '';
  $('info').textContent = v.videoWidth + '×' + v.videoHeight + '  ' + f + (less ? ' / ' + want : '') + ' fps' + (g < f * 0.94 ? '  (' + t.shown + ' ' + g + ')' : '');
  told++; if (told === 3) { sum = now; beating = true; beat(); } if (told >= 13) beating = false; if (told === 13 && sum) tell(sum, now);                   // ten calm seconds, once, for the log
}, 1000);
async function tell(a, b) {
  let kind = '?'; try { const p = new MediaStreamTrackProcessor({ track: b.of.clone() }), r = p.readable.getReader(), x = await r.read(); if (x.value) { kind = x.value.format; x.value.close(); } r.cancel(); } catch (e) { }
  note('rate|' + $('size').value.split('x')[2] + '|' + rate(a, b, 'sent') + '|' + b.of.label);
  note('per second: card ' + rate(a, b, 'sent') + ', kept ' + rate(a, b, 'kept') + ', shown ' + rate(a, b, 'shown') + ', screen ' + rate(a, b, 'screen') + ', ' + kind);
}
let seen = ''; md.addEventListener('devicechange', async () => { const n = (await md.enumerateDevices()).map(x => x.deviceId).join(); if (n !== seen) { seen = n; if (!stream || !stream.active || !$('cam').value) again(); else list(); } });
// the card is slower than you asked for: said once for each card and speed, until you've read it
let hideSlow = 0; const slow = (asked, got) => {
  const k = 'slow:' + asked + ':' + named('cam'), box = $('slow'), put = x => x.replace('{0}', got).replace('{1}', asked); if (keep(k)) return;
  box.querySelector('b').textContent = put(t.slow); box.querySelector('span span').textContent = put(t.why); box.style.display = 'flex';
  box.querySelector('button').onclick = () => { keep(k, '1'); box.style.display = 'none'; }; clearTimeout(hideSlow); hideSlow = setTimeout(() => box.style.display = 'none', 30000);
};
window.nb = { slow, run: async x => { if (on === x) return; on = x; if (x) { await list(); start(); } else { turn++; stop(); } } };
(async () => { if (keep('size')) $('size').value = keep('size'); if (keep('vol')) $('vol').value = keep('vol'); await list(); seen = (await md.enumerateDevices()).map(x => x.deviceId).join(); awake(); start(); })();
</script></body></html>";
}

// Windows can read a card in three ways, and some cards only reach their full speed with one of them.
// The first time a card is slower than asked at 100 or more frames a second, each way gets a try, and the fastest stays
static class CaptureWays
{
    internal static readonly string[] Switches =
    {
        "", // the usual one: through the graphics card
        "--disable-features=MediaFoundationD3D11VideoCapture", // the same, without the graphics card
        "--disable-features=MediaFoundationVideoCapture", // DirectShow, like OBS
    };

    static readonly int[] seen = { -1, -1, -1 };
    static int goal; // what you asked for: one of the ways may not even offer it

    const string Mark = "2 "; // which version of this test: a new one looks again

    internal static int Now
    {
        get
        {
            return Settings.CaptureTried.StartsWith(Mark) && Settings.CaptureWay > 0 && Settings.CaptureWay < Switches.Length
                ? Settings.CaptureWay
                : 0;
        }
    }

    internal static void Forget()
    {
        for (int i = 0; i < seen.Length; i++)
            seen[i] = -1;
    }

    // It's trying them now
    internal static bool Trying
    {
        get { return seen[0] >= 0; }
    }

    // This way gave so many frames. Which way is next? The same number: this one stays
    internal static int After(int way, int asked, int got, string card)
    {
        if (!Trying && (way != 0 || asked < 100 || got >= asked * 0.96 || card == "" || Settings.CaptureTried == Mark + card))
            return way;
        if (!Trying)
            goal = asked;
        asked = goal;
        seen[way] = got;
        int best = way;
        if (got < asked * 0.96)
        {
            for (int i = 0; i < seen.Length; i++)
                if (seen[i] < 0)
                    return i;
            best = 0; // the usual way, unless another
            for (int i = 1; i < seen.Length; i++)
                if (seen[i] > seen[best] + 2) // only when it's really faster
                    best = i;
        }
        var result = "the three ways gave " + string.Join(", ", seen) + " of " + asked + " a second; using number " + (best + 1);
        SpotifyHost.Log("Capture card: " + result);
        // the log starts over each time, this stays
        Program.Try(() => File.WriteAllText(Path.Combine(Program.DataDir, "capture", "speed.txt"), card + ": " + result + "\r\n"));
        Settings.CaptureWay = best;
        Settings.CaptureTried = Mark + card;
        Settings.Save();
        Forget();
        return best;
    }
}

static class CapturePage
{
    public static void Open()
    {
        if (CaptureCard.dock != null && CaptureCard.dock.Alive)
        {
            CaptureCard.dock.Show();
            return;
        }
        var room = new Panel { Dock = DockStyle.Fill, BackColor = Color.Black };
        CaptureWays.Forget();
        var d = CaptureCard.dock = new WebDock(
            "Capture card",
            room,
            Color.Black,
            560,
            new Size(1280, 760),
            false,
            () => Settings.CaptureDocked,
            on => Settings.CaptureDocked = on
        );
        d.Pane.Note = null;
        d.Pane.Title = Title;
        d.FocusPage = () =>
        {
            if (view != null && view.CoreWebView2 != null)
                view.Focus();
        };
        // out of sight, the card is let go: no sound you can't place, and OBS can have it
        d.Pane.VisibleChanged += delegate
        {
            if (d.Alive && view != null && view.CoreWebView2 != null)
                Program.Try(() => view.CoreWebView2.ExecuteScriptAsync("window.nb && nb.run(" + (d.Pane.Visible ? "true" : "false") + ")"));
        };
        d.Gone += delegate
        {
            if (CaptureCard.dock != d)
                return;
            CaptureCard.dock = null;
            view = null;
            MemoryUse.PageClosed("Capture card");
        };
        d.Show();
        Start(d, room, CaptureWays.Now, false);
    }

    const string Title = "\uD83C\uDFA5  Capture card";
    static WebView2 view;

    // The other ways each need a browser of their own: it only reads its switches when it starts
    [ThreadStatic]
    static System.Threading.Tasks.Task<CoreWebView2Environment>[] envs;

    static async System.Threading.Tasks.Task Ready(WebView2 v, int way)
    {
        if (way == 0)
        {
            await WebPages.Ready(v, "Capture");
            return;
        }
        if (envs == null)
            envs = new System.Threading.Tasks.Task<CoreWebView2Environment>[CaptureWays.Switches.Length];
        if (envs[way] == null || envs[way].IsFaulted || envs[way].IsCanceled)
            envs[way] = CoreWebView2Environment.CreateAsync(
                null,
                Path.Combine(Program.DataDir, "webview2-capture" + way),
                new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required " + CaptureWays.Switches[way])
            );
        var env = await envs[way];
        if (!v.IsDisposed)
            await v.EnsureCoreWebView2Async(env);
    }

    static string Kept
    {
        get { return Path.Combine(Program.DataDir, "capture", "choices.json"); }
    }

    // The page's own messages: your choices, how fast the card is, and what goes in the log
    static void Said(WebDock d, Panel room, WebView2 v, int way, string what)
    {
        if (what == null || v != view)
            return;
        if (what.StartsWith("kept {"))
        {
            if (what.Length < 8000)
                File.WriteAllText(Kept, what.Substring(5));
            return;
        }
        var part = what.Split(new[] { '|' }, 4);
        int asked,
            got;
        if (part.Length == 4 && part[0] == "rate" && int.TryParse(part[1], out asked) && int.TryParse(part[2], out got))
        {
            measured = true;
            lastAsked = asked;
            lastCard = part[3];
            int to = CaptureWays.After(way, asked, got, part[3]);
            Go(d, room, way, to);
            if (to == way && got < asked * 0.94 && v.CoreWebView2 != null)
                v.CoreWebView2.ExecuteScriptAsync("window.nb && nb.slow(" + asked + "," + got + ")");
            return;
        }
        SpotifyHost.Log("Capture card: " + what);
    }

    static bool measured;
    static int lastAsked;
    static string lastCard = "";

    static void Go(WebDock d, Panel room, int from, int to)
    {
        d.Pane.Title = CaptureWays.Trying
            ? Title + "  \u00B7  " + Lang.T("Finding the fastest way to read your card") + " (" + (to + 1) + "/3)"
            : Title;
        if (from == to)
            return;
        Action swap = () =>
        {
            var old = view;
            view = null;
            if (old != null)
            {
                room.Controls.Remove(old);
                old.Dispose(); // lets the card go
            }
            Start(d, room, to, true);
        };
        // not in the middle of full screen: once you leave it
        if (view != null && view.CoreWebView2 != null && view.CoreWebView2.ContainsFullScreenElement)
            later = swap;
        else
            d.Later(swap);
    }

    static Action later;

    // A way that doesn't get a picture at all: on to the next
    static async void Watch(WebDock d, Panel room, WebView2 v, int way)
    {
        measured = false;
        for (int i = 0; i < 35 && d.Alive && v == view && !measured; )
        {
            await System.Threading.Tasks.Task.Delay(1000);
            if (d.Alive && d.Pane.Visible)
                i++;
        }
        if (d.Alive && v == view && !measured && CaptureWays.Trying)
            Go(d, room, way, CaptureWays.After(way, lastAsked, 0, lastCard));
    }

    static async void Start(WebDock d, Panel room, int way, bool another)
    {
        string problem = null;
        later = null;
        if (another)
            await System.Threading.Tasks.Task.Delay(1500); // the card needs a moment between two
        if (!d.Alive)
            return;
        var v = view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
        room.Controls.Add(v);
        try
        {
            var dir = Path.Combine(Program.DataDir, "capture");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "index.html"), CaptureCard.Html());
            WebView2Files.PrepareLoader();
            await Ready(v, way);
            if (!d.Alive || v != view)
                return;
            var web = v.CoreWebView2;
            MemoryUse.PageOpened("Capture card", web.BrowserProcessId);
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.AreDefaultContextMenusEnabled = false;
            web.Settings.IsZoomControlEnabled = false;
            web.SetVirtualHostNameToFolderMapping(CaptureCard.Host, dir, CoreWebView2HostResourceAccessKind.Deny);
            web.WebMessageReceived += (o, e) => Program.Try(() => Said(d, room, v, way, e.TryGetWebMessageAsString()));
            string choices = null;
            Program.Try(() => choices = File.Exists(Kept) ? File.ReadAllText(Kept) : null);
            if (choices != null && Json.Parse(choices) != null)
                await web.AddScriptToExecuteOnDocumentCreatedAsync("window.nbKept = " + choices + ";");
            web.PermissionRequested += (o, e) =>
            {
                Uri u;
                bool ours = Uri.TryCreate(e.Uri, UriKind.Absolute, out u) && u.Scheme == "https" && u.Host == CaptureCard.Host;
                if (e.PermissionKind == CoreWebView2PermissionKind.Microphone || e.PermissionKind == CoreWebView2PermissionKind.Camera)
                    e.State = ours ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            };
            web.NavigationStarting += (o, e) =>
            {
                if (!e.Uri.StartsWith("https://" + CaptureCard.Host + "/", StringComparison.OrdinalIgnoreCase))
                    e.Cancel = true;
            };
            web.NewWindowRequested += (o, e) =>
            {
                e.Handled = true;
            };
            web.ContainsFullScreenElementChanged += delegate
            {
                d.Later(() =>
                {
                    d.FullScreen(web.ContainsFullScreenElement);
                    if (web.ContainsFullScreenElement || later == null)
                        return;
                    var go = later;
                    later = null;
                    go();
                });
            };
            web.ProcessFailed += (o, e) =>
            {
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                    Program.Try(web.Reload);
                else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                {
                    if (way == 0)
                        SpotifyHost.Stopped();
                    else
                        envs = null;
                    if (v == view)
                        d.Later(d.Quit);
                }
            };
            web.Navigate("https://" + CaptureCard.Host + "/index.html");
            Watch(d, room, v, way);
        }
        catch (Exception x)
        {
            problem = x.Message;
            if (way == 0)
                SpotifyHost.ForgetEnv();
            else
                envs = null;
        }
        if (problem == null || !d.Alive || v != view)
            return;
        if (way == 0)
        {
            CaptureCard.Trouble(problem);
            return;
        }
        SpotifyHost.Log("Capture card: way " + (way + 1) + " didn't open: " + problem);
        if (CaptureWays.Trying)
            Go(d, room, way, CaptureWays.After(way, lastAsked, 0, lastCard));
        else
        {
            Settings.CaptureWay = 0;
            Go(d, room, way, 0);
        }
    }
}
