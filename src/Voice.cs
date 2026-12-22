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

static class Voice {
  public static readonly string[] OpenWords = { "open", "launch", "play", "start" };
  public static readonly string[] CloseWords = { "close", "quit", "exit" };
  public static readonly string[] AnyGame = { "the game", "game", "my game", "this game" };
  public static readonly string[] Wake = { "Netbeast", "Net beast" };

  public static bool Listening { get; private set; }
  public static string Problem = "";                // why voice commands couldn't start ("" = fine)
  public static Action<Game> OnOpen;                 // called on the window's thread
  public static Action<Game> OnClose;                // null game = whichever game is running
  public static Action<string> OnHeard;              // a short note for the status bar

  static object engine;
  static Dictionary<string, Game> names = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
  static SynchronizationContext ui;
  static Assembly speech;
  static Type T(string name) {
    if (speech == null) speech = Assembly.Load("System.Speech, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35");   // part of .NET Framework on every Windows PC
    return speech.GetType("System.Speech.Recognition." + name, true);
  }

  // What a game can be called out loud: its name without symbols, the part before a colon or dash
  // ("Call of Duty: Black Ops 6" -> "Call of Duty"), and the name without numbers ("Cyberpunk 2077" -> "Cyberpunk")
  internal static List<string> SpokenNames(string name) {
    var list = new List<string>();
    Action<string> add = s => { s = Clean(s); if (s.Length >= 3 && !list.Contains(s, StringComparer.OrdinalIgnoreCase)) list.Add(s); };
    add(name);
    int cut = name.IndexOfAny(new[] { ':', '\u2013', '\u2014' }); if (cut < 0) cut = name.IndexOf(" - ");
    if (cut > 0) add(name.Substring(0, cut));
    add(SayNumbers(Clean(name)));                                  // "Grand Theft Auto V" -> "Grand Theft Auto five", "Cyberpunk 2077" -> "Cyberpunk twenty seventy seven"
    if (cut > 0) add(SayNumbers(Clean(name.Substring(0, cut))));
    var noDigits = new string(name.Where(c => !char.IsDigit(c)).ToArray());
    if (noDigits.Trim().Length >= 4) add(noDigits);
    return list;
  }
  static readonly string[] small = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve",
    "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen" };
  static readonly string[] tens = { "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };
  static readonly string[] roman = { "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII", "XIII", "XIV", "XV", "XVI" };
  static string Under100(int n) { return n < 20 ? small[n] : tens[n / 10] + (n % 10 > 0 ? " " + small[n % 10] : ""); }
  // numbers and Roman numerals as they're said out loud
  internal static string SayNumbers(string s) {
    var words = s.Split(' ');
    for (int i = 0; i < words.Length; i++) {
      var w = words[i]; int n;
      int r = Array.IndexOf(roman, w);
      if (r >= 0 && i > 0) words[i] = Under100(r + 2);                       // not a first word: "V Rising" stays as it is
      else if (w.Length <= 4 && int.TryParse(w, NumberStyles.None, CultureInfo.InvariantCulture, out n)) {
        if (n < 100) words[i] = Under100(n);
        else if (n % 1000 == 0) words[i] = Under100(n / 1000) + " thousand";
        else if (w.Length == 4 && n % 100 != 0 && !((n / 100) % 10 == 0 && n % 100 < 10)) words[i] = Under100(n / 100) + " " + (n % 100 < 10 ? "oh " + small[n % 100] : Under100(n % 100));   // 2077 -> twenty seventy seven
        else if (w.Length == 4 && n % 100 == 0) words[i] = Under100(n / 100) + " hundred";
        else if (n < 1000) words[i] = small[n / 100] + " hundred" + (n % 100 > 0 ? " " + Under100(n % 100) : "");
        else words[i] = Under100(n / 1000) + " thousand " + (n % 1000 >= 100 ? small[(n % 1000) / 100] + " hundred " : "") + (n % 100 > 0 ? Under100(n % 100) : "");
      }
    }
    return string.Join(" ", string.Join(" ", words).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
  }

  internal static string Clean(string s) {
    var b = new StringBuilder();
    foreach (var c in s ?? "") {
      if (c == '&') b.Append(" and ");
      else if (char.IsLetterOrDigit(c) || c == '\'') b.Append(c);
      else b.Append(' ');
    }
    return string.Join(" ", b.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
  }

  // Spoken name -> game; a short name two games share is left out (their full names still work)
  internal static Dictionary<string, Game> NameMap(IEnumerable<Game> games) {
    var map = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
    var shared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var full = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var g in games) {
      if (string.IsNullOrEmpty(g.Name)) continue;
      var spoken = SpokenNames(g.Name);
      for (int i = 0; i < spoken.Count; i++) {
        var s = spoken[i];
        if (AnyGame.Contains(s, StringComparer.OrdinalIgnoreCase)) continue;
        Game other;
        if (map.TryGetValue(s, out other) && other != g) {
          if (i == 0 && !full.Contains(s)) { map[s] = g; full.Add(s); }    // a full name beats someone else's short name
          else if (!full.Contains(s)) shared.Add(s);
          continue;
        }
        map[s] = g; if (i == 0) full.Add(s);
      }
    }
    foreach (var s in shared) if (!full.Contains(s)) map.Remove(s);
    return map;
  }

  // What was heard -> what to do. Returns "open"/"close" and the game (null for "close the game"), or null
  internal static string Understand(string text, Dictionary<string, Game> map, out Game game) {
    game = null;
    var t = " " + (text ?? "").Trim() + " ";
    foreach (var w in Wake) if (t.StartsWith(" " + w + " ", StringComparison.OrdinalIgnoreCase)) { t = t.Substring(w.Length + 1); break; }
    t = t.Trim();
    foreach (var verb in OpenWords.Concat(CloseWords)) {
      if (!t.StartsWith(verb + " ", StringComparison.OrdinalIgnoreCase)) continue;
      var rest = t.Substring(verb.Length + 1).Trim();
      bool close = CloseWords.Contains(verb);
      if (close && AnyGame.Contains(rest, StringComparer.OrdinalIgnoreCase)) return "close";
      if (map.TryGetValue(rest, out game)) return close ? "close" : "open";
    }
    return null;
  }

  // Starts listening (or listens again with a new game list). False when it can't: Problem says why.
  public static bool Start(IEnumerable<Game> games, bool needWake) {
    Stop();
    ui = SynchronizationContext.Current;
    names = NameMap(games);
    try {
      var tEngine = T("SpeechRecognitionEngine");
      // a speech recognizer for this PC's language, or English
      var installed = ((IEnumerable)tEngine.GetMethod("InstalledRecognizers").Invoke(null, null)).Cast<object>().ToList();
      Func<object, CultureInfo> culture = r => (CultureInfo)r.GetType().GetProperty("Culture").GetValue(r, null);
      var pick = installed.FirstOrDefault(r => culture(r).Name == CultureInfo.CurrentUICulture.Name)
              ?? installed.FirstOrDefault(r => culture(r).TwoLetterISOLanguageName == CultureInfo.CurrentUICulture.TwoLetterISOLanguageName)
              ?? installed.FirstOrDefault(r => culture(r).TwoLetterISOLanguageName == "en")
              ?? installed.FirstOrDefault();
      if (pick == null) { Problem = "Windows has no speech recognition installed. Add it in Windows Settings \u2192 Time & language \u2192 Speech."; return false; }
      var e = Activator.CreateInstance(tEngine, pick);
      tEngine.GetMethod("SetInputToDefaultAudioDevice", Type.EmptyTypes).Invoke(e, null);

      var tChoices = T("Choices"); var tBuilder = T("GrammarBuilder"); var tGrammar = T("Grammar");
      Func<string[], object> choices = words => Activator.CreateInstance(tChoices, new object[] { words });
      Func<object, object> builder = c => Activator.CreateInstance(tBuilder, c);
      var append = tBuilder.GetMethod("Append", new[] { tChoices });
      var gameNames = names.Keys.ToArray();
      var opening = builder(choices(OpenWords)); if (gameNames.Length > 0) append.Invoke(opening, new[] { choices(gameNames) });
      var closing = builder(choices(CloseWords)); append.Invoke(closing, new[] { choices(AnyGame.Concat(gameNames).ToArray()) });
      var arr = Array.CreateInstance(tBuilder, gameNames.Length > 0 ? 2 : 1);
      if (gameNames.Length > 0) { arr.SetValue(opening, 0); arr.SetValue(closing, 1); } else arr.SetValue(closing, 0);
      var command = Activator.CreateInstance(tChoices, new object[] { arr });
      Action<object> load = b => {
        tBuilder.GetProperty("Culture").SetValue(b, culture(pick), null);
        tEngine.GetMethod("LoadGrammar", new[] { tGrammar }).Invoke(e, new[] { Activator.CreateInstance(tGrammar, b) });
      };
      var withWake = builder(choices(Wake)); append.Invoke(withWake, new[] { command });
      load(withWake);
      if (!needWake) load(builder(command));

      var ev = tEngine.GetEvent("SpeechRecognized");
      ev.AddEventHandler(e, Delegate.CreateDelegate(ev.EventHandlerType, typeof(Voice).GetMethod("Recognized", BindingFlags.NonPublic | BindingFlags.Static)));
      var mode = T("RecognizeMode");
      tEngine.GetMethod("RecognizeAsync", new[] { mode }).Invoke(e, new[] { Enum.Parse(mode, "Multiple") });
      engine = e; Listening = true; Problem = "";
      requireWake = needWake;
      return true;
    } catch (Exception x) {
      var inner = x is TargetInvocationException && x.InnerException != null ? x.InnerException : x;
      Problem = inner is InvalidOperationException && inner.Message.IndexOf("audio", StringComparison.OrdinalIgnoreCase) >= 0
        ? "No microphone was found. Plug one in (or turn it on in Windows' sound settings) and try again."
        : "Voice commands couldn't start: " + inner.Message;
      Stop();
      return false;
    }
  }
  static bool requireWake = true;

  public static void Stop() {
    var e = engine; engine = null; Listening = false;
    if (e == null) return;
    Program.Try(() => e.GetType().GetMethod("RecognizeAsyncCancel").Invoke(e, null));
    Program.Try(() => ((IDisposable)e).Dispose());
  }

  // Windows heard one of the phrases (on a background thread)
  static void Recognized(object sender, EventArgs args) {
    try {
      var result = args.GetType().GetProperty("Result").GetValue(args, null);
      var text = (string)result.GetType().GetProperty("Text").GetValue(result, null);
      var sure = (float)result.GetType().GetProperty("Confidence").GetValue(result, null);
      bool woke = Wake.Any(w => text.StartsWith(w + " ", StringComparison.OrdinalIgnoreCase));
      if (sure < (woke ? 0.6f : 0.8f)) return;                 // not sure enough: better to do nothing
      if (requireWake && !woke) return;
      Game g; var what = Understand(text, names, out g);
      if (what == null) return;
      Action run = () => {
        if (OnHeard != null) OnHeard("\uD83C\uDFA4 Heard \u201C" + text + "\u201D");
        if (what == "open" && OnOpen != null) OnOpen(g);
        if (what == "close" && OnClose != null) OnClose(g);
      };
      if (ui != null) ui.Post(delegate { Program.Try(run); }, null); else run();
    } catch { }
  }
}
