// Netbeast - voice commands: "Netbeast, open <game>" and "Netbeast, close the game".
// Uses the speech recognition built into Windows (it works offline; nothing to install). Only the phrases below are
// listened for: Netbeast doesn't record, keep or send anything you say.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;

static class Voice
{
    public static readonly string[] OpenWords = { "open", "launch", "start" }; // not "play" - too easily tripped by music/game audio ("play <game>")
    public static readonly string[] CloseWords = { "close", "quit", "exit" };
    public static readonly string[] AnyGame = { "the game", "game", "my game", "this game" };
    public static readonly string[] Wake = { "Netbeast", "Net beast", "Hey Netbeast", "Hey Net beast" };

    // music control for the Spotify player
    public static readonly string[] NextWords = { "skip", "skip song", "skip track", "next", "next song", "next track" };
    public static readonly string[] PrevWords = { "previous", "previous song", "previous track", "last song", "go back" };
    public static readonly string[] PauseWords = { "pause", "pause music", "pause song", "stop music" };
    public static readonly string[] ResumeWords = { "resume", "resume music", "resume song", "play music" };
    static string[] AllMedia
    {
        get { return NextWords.Concat(PrevWords).Concat(PauseWords).Concat(ResumeWords).ToArray(); }
    }

    public static bool Listening { get; private set; }
    public static bool KeyTaken; // the on/off key belongs to another app
    public static string Problem = ""; // why voice commands couldn't start ("" = fine)
    public static Action<Game> OnOpen; // called on the window's thread
    public static Action<Game> OnClose; // null game = whichever game is running
    public static Action<string> OnMedia; // music control: "next" / "prev" / "pause" / "play"
    public static Action<string> OnHeard; // a short note for the status bar

    static object engine;
    static Mic.CaptureStream micStream;
    static Dictionary<string, Game> names = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);

    // Route the recognizer to the chosen microphone, if one is set and present; otherwise the system default.
    static void SetInput(Type tEngine, object e)
    {
        int dev = Mic.IndexOf(Settings.VoiceDevice);
        if (dev >= 0)
        {
            Mic.CaptureStream stream = null;
            try
            {
                stream = new Mic.CaptureStream(dev);
                var asmSpeech = tEngine.Assembly;
                var tFmt = asmSpeech.GetType("System.Speech.AudioFormat.SpeechAudioFormatInfo", true);
                var tBits = asmSpeech.GetType("System.Speech.AudioFormat.AudioBitsPerSample", true);
                var tChan = asmSpeech.GetType("System.Speech.AudioFormat.AudioChannel", true);
                var fmt = Activator.CreateInstance(tFmt, new object[] { 16000, Enum.Parse(tBits, "Sixteen"), Enum.Parse(tChan, "Mono") });
                tEngine
                    .GetMethod("SetInputToAudioStream", new[] { typeof(System.IO.Stream), tFmt })
                    .Invoke(e, new object[] { stream, fmt });
                micStream = stream;
                Log("voice input: \"" + Settings.VoiceDevice + "\" (device " + dev + ")");
                return;
            }
            catch (Exception ex)
            {
                var inner = ex.InnerException ?? ex; // Invoke() wraps the real cause in TargetInvocationException
                Log("chosen mic failed, using default: " + inner.GetType().Name + ": " + inner.Message);
                if (stream != null)
                    Program.Try(stream.Dispose); // never orphan a half-opened device (its callback delegate would be collected -> crash)
                micStream = null;
            }
        }
        tEngine.GetMethod("SetInputToDefaultAudioDevice", Type.EmptyTypes).Invoke(e, null);
    }

    static SynchronizationContext ui;
    static Assembly speech;

    static Type T(string name)
    {
        if (speech == null)
            speech = Assembly.Load("System.Speech, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35"); // part of .NET Framework on every Windows PC
        return speech.GetType("System.Speech.Recognition." + name, true);
    }

    // What a game can be called out loud: its name without symbols, the part before a colon or dash
    // ("Call of Duty: Black Ops 6" -> "Call of Duty"), and the name without numbers ("Cyberpunk 2077" -> "Cyberpunk")
    internal static List<string> SpokenNames(string name)
    {
        var list = new List<string>();
        Action<string> add = s =>
        {
            s = Clean(s);
            if (s.Length >= 3 && !list.Contains(s, StringComparer.OrdinalIgnoreCase))
                list.Add(s);
        };
        add(name);
        int cut = name.IndexOfAny(new[] { ':', '\u2013', '\u2014' });
        if (cut < 0)
            cut = name.IndexOf(" - ");
        if (cut > 0)
            add(name.Substring(0, cut));
        add(SayNumbers(Clean(name))); // "Grand Theft Auto V" -> "Grand Theft Auto five", "Cyberpunk 2077" -> "Cyberpunk twenty seventy seven"
        if (cut > 0)
            add(SayNumbers(Clean(name.Substring(0, cut))));
        var noDigits = new string(name.Where(c => !char.IsDigit(c)).ToArray());
        if (noDigits.Trim().Length >= 4)
            add(noDigits);
        return list;
    }

    static readonly string[] small =
    {
        "zero",
        "one",
        "two",
        "three",
        "four",
        "five",
        "six",
        "seven",
        "eight",
        "nine",
        "ten",
        "eleven",
        "twelve",
        "thirteen",
        "fourteen",
        "fifteen",
        "sixteen",
        "seventeen",
        "eighteen",
        "nineteen",
    };
    static readonly string[] tens = { "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };
    static readonly string[] roman = { "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII", "XIII", "XIV", "XV", "XVI" };

    static string Under100(int n)
    {
        return n < 20 ? small[n] : tens[n / 10] + (n % 10 > 0 ? " " + small[n % 10] : "");
    }

    // numbers and Roman numerals as they're said out loud
    internal static string SayNumbers(string s)
    {
        var words = s.Split(' ');
        for (int i = 0; i < words.Length; i++)
        {
            var w = words[i];
            int n;
            int r = Array.IndexOf(roman, w);
            if (r >= 0 && i > 0)
                words[i] = Under100(r + 2); // not a first word: "V Rising" stays as it is
            else if (w.Length <= 4 && int.TryParse(w, NumberStyles.None, CultureInfo.InvariantCulture, out n))
            {
                if (n < 100)
                    words[i] = Under100(n);
                else if (n % 1000 == 0)
                    words[i] = Under100(n / 1000) + " thousand";
                else if (w.Length == 4 && n % 100 != 0 && !((n / 100) % 10 == 0 && n % 100 < 10))
                    words[i] = Under100(n / 100) + " " + (n % 100 < 10 ? "oh " + small[n % 100] : Under100(n % 100)); // 2077 -> twenty seventy seven
                else if (w.Length == 4 && n % 100 == 0)
                    words[i] = Under100(n / 100) + " hundred";
                else if (n < 1000)
                    words[i] = small[n / 100] + " hundred" + (n % 100 > 0 ? " " + Under100(n % 100) : "");
                else
                    words[i] =
                        Under100(n / 1000)
                        + " thousand "
                        + (n % 1000 >= 100 ? small[(n % 1000) / 100] + " hundred " : "")
                        + (n % 100 > 0 ? Under100(n % 100) : "");
            }
        }
        return string.Join(" ", string.Join(" ", words).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
    }

    internal static string Clean(string s)
    {
        var b = new StringBuilder();
        foreach (var c in s ?? "")
        {
            if (c == '&')
                b.Append(" and ");
            else if (char.IsLetterOrDigit(c) || c == '\'')
                b.Append(c);
            else
                b.Append(' ');
        }
        return string.Join(" ", b.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
    }

    // Spoken name -> game; a short name two games share is left out (their full names still work)
    internal static Dictionary<string, Game> NameMap(IEnumerable<Game> games)
    {
        var map = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
        var shared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var full = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in games)
        {
            if (string.IsNullOrEmpty(g.Name))
                continue;
            var spoken = SpokenNames(g.Name);
            for (int i = 0; i < spoken.Count; i++)
            {
                var s = spoken[i];
                if (AnyGame.Contains(s, StringComparer.OrdinalIgnoreCase))
                    continue;
                Game other;
                if (map.TryGetValue(s, out other) && other != g)
                {
                    if (i == 0 && !full.Contains(s))
                    {
                        map[s] = g;
                        full.Add(s);
                    } // a full name beats someone else's short name
                    else if (!full.Contains(s))
                        shared.Add(s);
                    continue;
                }
                map[s] = g;
                if (i == 0)
                    full.Add(s);
            }
        }
        foreach (var s in shared)
            if (!full.Contains(s))
                map.Remove(s);
        return map;
    }

    // What was heard -> what to do. Returns "open"/"close" and the game (null for "close the game"), or null
    internal static string Understand(string text, Dictionary<string, Game> map, out Game game)
    {
        game = null;
        var t = " " + (text ?? "").Trim() + " ";
        foreach (var w in Wake)
            if (t.StartsWith(" " + w + " ", StringComparison.OrdinalIgnoreCase))
            {
                t = t.Substring(w.Length + 1);
                break;
            }
        t = t.Trim();
        // music control phrases (whole utterance), e.g. "skip song", "pause music"
        if (NextWords.Contains(t, StringComparer.OrdinalIgnoreCase))
            return "media:next";
        if (PrevWords.Contains(t, StringComparer.OrdinalIgnoreCase))
            return "media:prev";
        if (PauseWords.Contains(t, StringComparer.OrdinalIgnoreCase))
            return "media:pause";
        if (ResumeWords.Contains(t, StringComparer.OrdinalIgnoreCase))
            return "media:play";
        foreach (var verb in OpenWords.Concat(CloseWords))
        {
            if (!t.StartsWith(verb + " ", StringComparison.OrdinalIgnoreCase))
                continue;
            var rest = t.Substring(verb.Length + 1).Trim();
            bool close = CloseWords.Contains(verb);
            if (close && AnyGame.Contains(rest, StringComparer.OrdinalIgnoreCase))
                return "close";
            if (map.TryGetValue(rest, out game))
                return close ? "close" : "open";
        }
        return null;
    }

    // Starts listening (or listens again with a new game list). False when it can't: Problem says why.
    // All the work with Windows' speech recognition and the microphone happens on a thread of its own, one job at a time:
    // it can take a second or two, and the window mustn't wait for it.
    static readonly System.Collections.Concurrent.BlockingCollection<Action> jobs =
        new System.Collections.Concurrent.BlockingCollection<Action>();
    static Thread worker;
    static int turn;

    static void Do(Action job)
    {
        if (worker == null)
        {
            worker = new Thread(() =>
            {
                foreach (var j in jobs.GetConsumingEnumerable())
                    Program.Try(j);
            })
            {
                IsBackground = true,
                Name = "Voice",
            };
            worker.Start();
        }
        jobs.Add(job);
    }

    // Window thread. done(started) comes back on it too, unless something newer was asked for meanwhile
    public static void Start(IEnumerable<Game> games, bool needWake, Action<bool> done)
    {
        int mine = ++turn;
        var list = games.ToList();
        ui = SynchronizationContext.Current;
        var back = ui;
        Do(() =>
        {
            if (mine != turn)
                return;
            bool ok = StartNow(list, needWake);
            back.Post(
                delegate
                {
                    if (mine == turn)
                        done(ok);
                },
                null
            );
        });
    }

    public static void Stop()
    {
        turn++;
        Listening = false;
        if (worker != null)
            Do(StopNow);
    }

    // Netbeast is closing: let go of the microphone first, but don't wait long for it
    public static void Quit()
    {
        if (worker == null)
            return;
        Stop();
        var gone = new ManualResetEvent(false);
        Do(() => gone.Set());
        gone.WaitOne(1500);
    }

    static bool StartNow(List<Game> games, bool needWake)
    {
        StopNow();
        Mic.Log = Log;
        names = NameMap(games);
        object made = null;
        try
        {
            var tEngine = T("SpeechRecognitionEngine");
            // a speech recognizer for this PC's language, or English
            var installed = ((IEnumerable)tEngine.GetMethod("InstalledRecognizers").Invoke(null, null)).Cast<object>().ToList();
            Func<object, CultureInfo> culture = r => (CultureInfo)r.GetType().GetProperty("Culture").GetValue(r, null);
            var pick =
                installed.FirstOrDefault(r => culture(r).Name == CultureInfo.CurrentUICulture.Name)
                ?? installed.FirstOrDefault(r =>
                    culture(r).TwoLetterISOLanguageName == CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
                )
                ?? installed.FirstOrDefault(r => culture(r).TwoLetterISOLanguageName == "en")
                ?? installed.FirstOrDefault();
            Log("speech recognizers in Windows: " + installed.Count);
            if (pick == null)
            {
                Log("none installed");
                Problem = "Windows has no speech recognition installed. Add it in Windows Settings \u2192 Time & language \u2192 Speech.";
                return false;
            }
            var e = made = Activator.CreateInstance(tEngine, pick);
            SetInput(tEngine, e);

            var tChoices = T("Choices");
            var tBuilder = T("GrammarBuilder");
            var tGrammar = T("Grammar");
            Func<string[], object> choices = words => Activator.CreateInstance(tChoices, new object[] { words });
            Func<object, object> builder = c => Activator.CreateInstance(tBuilder, c);
            var append = tBuilder.GetMethod("Append", new[] { tChoices });
            var gameNames = names.Keys.ToArray();
            var opening = builder(choices(OpenWords));
            if (gameNames.Length > 0)
                append.Invoke(opening, new[] { choices(gameNames) });
            var closing = builder(choices(CloseWords));
            append.Invoke(closing, new[] { choices(AnyGame.Concat(gameNames).ToArray()) });
            var media = builder(choices(AllMedia)); // "skip song", "pause music", etc. (no game name)
            var parts = new List<object>();
            if (Settings.VoiceGames)
            {
                if (gameNames.Length > 0)
                    parts.Add(opening);
                parts.Add(closing);
            } // only listen for game phrases when games-by-voice is on
            parts.Add(media);
            var arr = Array.CreateInstance(tBuilder, parts.Count);
            for (int i = 0; i < parts.Count; i++)
                arr.SetValue(parts[i], i);
            var command = Activator.CreateInstance(tChoices, new object[] { arr });
            Action<object> load = b =>
            {
                tBuilder.GetProperty("Culture").SetValue(b, culture(pick), null);
                tEngine.GetMethod("LoadGrammar", new[] { tGrammar }).Invoke(e, new[] { Activator.CreateInstance(tGrammar, b) });
            };
            var withWake = builder(choices(Wake));
            append.Invoke(withWake, new[] { command });
            load(withWake);
            if (!needWake)
                load(builder(command));

            Action<string, string> hook = (evName, method) =>
            {
                var ev = tEngine.GetEvent(evName);
                ev.AddEventHandler(
                    e,
                    Delegate.CreateDelegate(
                        ev.EventHandlerType,
                        typeof(Voice).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)
                    )
                );
            };
            hook("SpeechRecognized", "Recognized");
            hook("SpeechRecognitionRejected", "Rejected");
            hook("AudioLevelUpdated", "Level");
            hook("AudioStateChanged", "AudioState");
            hook("RecognizeCompleted", "Completed");
            Log(
                "listening with "
                    + pick.GetType().GetProperty("Description").GetValue(pick, null)
                    + " ("
                    + culture(pick).Name
                    + "), "
                    + names.Count
                    + " game names, "
                    + (needWake ? "\u201CNetbeast\u201D needed first" : "\u201CNetbeast\u201D optional")
                    + "; microphone: "
                    + (micStream != null ? Settings.VoiceDevice : "Windows' default recording device")
            );
            var mode = T("RecognizeMode");
            tEngine.GetMethod("RecognizeAsync", new[] { mode }).Invoke(e, new[] { Enum.Parse(mode, "Multiple") });
            engine = e;
            Listening = true;
            Problem = "";
            requireWake = needWake;
            return true;
        }
        catch (Exception x)
        {
            var inner = x is TargetInvocationException && x.InnerException != null ? x.InnerException : x;
            Problem =
                inner is InvalidOperationException && inner.Message.IndexOf("audio", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "No microphone was found. Plug one in (or turn it on in Windows' sound settings) and try again."
                    : "Voice commands couldn't start: " + inner.Message;
            Log("couldn't start: " + inner.GetType().Name + ": " + inner.Message);
            if (made != null && engine == null)
            {
                var m = made;
                Program.Try(() => ((IDisposable)m).Dispose());
                if (micStream != null)
                {
                    Program.Try(micStream.Dispose);
                    micStream = null;
                }
            }
            StopNow();
            return false;
        }
    }

    static bool requireWake = true;

    // how sure Windows has to be. Launching/closing a game is disruptive, so it's held to a higher bar than music control,
    // and the no-wake-word bar is high so open-mic speech or music doesn't trip a game launch.
    // Confidence gates. The recognizer always maps audio to the nearest grammar phrase, so a loose gate lets
    // ambient talk fire commands. Real spoken commands land ~70-95% depending on the microphone, so what can't be undone asks for more.
    const float MinWoke = 0.70f; // music command, after the "Netbeast" wake word
    const float MinWoke2 = 0.84f; // close a game (or open one without a countdown), after the wake word: or said twice
    const float MinPlainMedia = 0.86f; // music command, no wake word
    const float MinPlain = 0.93f; // launch/close a game, no wake word

    const float MinAsks = 0.68f; // open a game, after the wake word, when a countdown asks first
    static string lastHeard = "";
    static float lastSure;
    static DateTime lastHeardAt;

    internal static bool Twice(string text, float sure, float least)
    {
        bool yes = text == lastHeard && (DateTime.UtcNow - lastHeardAt).TotalSeconds < 20 && sure >= least && lastSure >= least;
        lastHeard = yes ? "" : text;
        lastSure = sure;
        lastHeardAt = DateTime.UtcNow;
        return yes;
    }

    static void Note(string what)
    {
        var c = ui;
        if (c != null)
            c.Post(
                delegate
                {
                    if (OnHeard != null)
                        Program.Try(() => OnHeard(what));
                },
                null
            );
    }

    // what Windows heard, step by step: %AppData%\Netbeast\voice.log (started again each time voice commands start)
    static readonly object logLock = new object();
    static bool logStarted;

    internal static void Log(string what)
    {
        lock (logLock)
            Program.Try(() =>
            {
                var f = System.IO.Path.Combine(Program.DataDir, "voice.log");
                var line = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + what + Environment.NewLine;
                if (!logStarted || (System.IO.File.Exists(f) && new System.IO.FileInfo(f).Length > 200000))
                {
                    logStarted = true;
                    System.IO.File.WriteAllText(f, line);
                }
                else
                    System.IO.File.AppendAllText(f, line);
            });
    }

    // something was said that isn't one of the phrases (or Windows couldn't tell which)
    static void Rejected(object sender, EventArgs args)
    {
        try
        {
            var result = args.GetType().GetProperty("Result").GetValue(args, null);
            var text = result == null ? "" : (string)result.GetType().GetProperty("Text").GetValue(result, null);
            var sure = result == null ? 0f : (float)result.GetType().GetProperty("Confidence").GetValue(result, null);
            Log(
                "speech that isn't a command"
                    + (string.IsNullOrEmpty(text) ? "" : " (closest: \u201C" + text + "\u201D, sure " + Math.Round(sure * 100) + "%)")
            );
        }
        catch { }
    }

    // how loud the microphone is: the loudest moment is written down every 15 seconds, so a silent or wrong microphone shows up
    static int peak,
        lastLevelLog = Environment.TickCount;

    static void Level(object sender, EventArgs args)
    {
        try
        {
            int level = (int)args.GetType().GetProperty("AudioLevel").GetValue(args, null);
            if (level > peak)
                peak = level;
            if (Environment.TickCount - lastLevelLog > 15000)
            {
                Log(
                    "microphone loudness (0-100), loudest in the last 15 seconds: "
                        + peak
                        + (peak == 0 ? " \u2014 silent: is the right microphone set as Windows' default recording device?" : "")
                );
                peak = 0;
                lastLevelLog = Environment.TickCount;
            }
        }
        catch { }
    }

    static string lastState = "";

    static void AudioState(object sender, EventArgs args)
    {
        try
        {
            var st = args.GetType().GetProperty("AudioState").GetValue(args, null).ToString();
            if (st == "Stopped" && st != lastState)
                Log("microphone stopped");
            lastState = st;
        }
        catch { }
    }

    static void Completed(object sender, EventArgs args)
    {
        try
        {
            var err = args.GetType().GetProperty("Error").GetValue(args, null) as Exception;
            Log("stopped listening" + (err != null ? ": " + err.Message : ""));
            if (err != null)
                Note("\uD83C\uDFA4 Voice commands stopped: " + err.Message);
        }
        catch { }
    }

    static void StopNow()
    {
        var e = engine;
        engine = null;
        Listening = false;
        if (e == null)
            return;
        Program.Try(() => e.GetType().GetMethod("RecognizeAsyncCancel").Invoke(e, null));
        Program.Try(() => ((IDisposable)e).Dispose());
        if (micStream != null)
        {
            Program.Try(micStream.Dispose);
            micStream = null;
        }
    }

    // Windows heard one of the phrases (on a background thread)
    static void Recognized(object sender, EventArgs args)
    {
        try
        {
            var result = args.GetType().GetProperty("Result").GetValue(args, null);
            var text = (string)result.GetType().GetProperty("Text").GetValue(result, null);
            var sure = (float)result.GetType().GetProperty("Confidence").GetValue(result, null);
            bool woke = Wake.Any(w => text.StartsWith(w + " ", StringComparison.OrdinalIgnoreCase));
            Game g;
            var what = Understand(text, names, out g);
            // launching or closing a game is disruptive, so it needs much higher confidence than a music command,
            // especially with no wake word (open-mic speech or music can otherwise trip "play/open/start <game>")
            bool media = what != null && what.StartsWith("media:");
            float bias =
                Settings.VoiceStrictness == 2 ? (woke ? 0.12f : 0.06f)
                : Settings.VoiceStrictness == 0 ? -0.06f
                : 0f; // Strict demands more certainty; Relaxed less
            float need = Math.Min(0.98f, Math.Max(0.30f, (media ? (woke ? MinWoke : MinPlainMedia) : (woke ? MinWoke2 : MinPlain)) + bias));
            bool gameCmd = what == "open" || what == "close";
            // "Netbeast, open ..." shows a countdown with Cancel first, so it needn't be near-certain; and anything heard the same way twice in a row is meant
            bool asks = woke && what == "open" && Settings.VoiceConfirmOpen;
            if (asks)
                need = MinAsks + bias;
            bool twice =
                woke
                && gameCmd
                && Settings.VoiceStrictness != 2
                && Twice(what + "|" + (g == null ? "" : g.Key), sure, what == "open" && asks ? 0.55f : 0.68f);
            if (twice)
                need = Math.Min(need, sure);
            string skip =
                requireWake && !woke ? "\u201CNetbeast\u201D wasn't said first"
                : (gameCmd && !Settings.VoiceGames) ? "game commands are off"
                : sure < need ? "not sure enough"
                : what == null ? "not understood"
                : null;
            if (skip == null && what == "open" && PlayTracker.Current != null && (!asks || (g != null && PlayTracker.Current.Key == g.Key)))
                skip = g != null && PlayTracker.Current.Key == g.Key ? "it's already running" : "a game is already running"; // don't voice-launch while playing (game audio trips it)
            Log(
                "heard \u201C"
                    + text
                    + "\u201D, sure "
                    + Math.Round(sure * 100)
                    + "%"
                    + (skip != null ? " \u2014 ignored: " + skip : " \u2014 " + what + (g != null ? " " + g.Name : ""))
            );
            if (skip != null)
            {
                if (skip == "it's already running" || skip == "a game is already running")
                    Note("\uD83C\uDFA4 Heard \u201C" + text + "\u201D, but " + skip);
                if (skip == "not sure enough")
                    Note(
                        "\uD83C\uDFA4 Heard \u201C"
                            + text
                            + "\u201D but wasn\u2019t sure: say it again"
                            + (what == "close" && Settings.VoiceStrictness != 2 ? " to close it" : "")
                    );
                return;
            }
            Action run = () =>
            {
                if (OnHeard != null)
                    OnHeard("\uD83C\uDFA4 Heard \u201C" + text + "\u201D");
                if (what == "open" && OnOpen != null)
                    OnOpen(g);
                if (what == "close" && OnClose != null)
                    OnClose(g);
                if (what != null && what.StartsWith("media:") && OnMedia != null)
                    OnMedia(what.Substring(6));
            };
            if (ui != null)
                ui.Post(
                    delegate
                    {
                        Program.Try(run);
                    },
                    null
                );
            else
                run();
        }
        catch { }
    }
}
