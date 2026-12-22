// Netbeast - signing in to Rumble on Rumble's own page (Windows). Rumble's website no longer accepts the old password
// method for every account, so Netbeast shows auth.rumble.com in a WebView2 window (Microsoft Edge's engine, part of
// Windows 10 and 11) and keeps only Rumble's sign-in cookies, encrypted on this PC. Google, Apple and two-step sign-in
// work as they do on rumble.com.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// Microsoft's WebView2 files ride inside Netbeast.exe and are unpacked to Netbeast's folder when first needed
static class WebView2Files {
  static bool registered, loaderSet;
  static string Dir { get { return Path.Combine(Program.DataDir, "webview2", "1.0.3856.49"); } }
  public static string DataFolder { get { return Path.Combine(Program.DataDir, "webview2-data"); } }

  // Forgets the sign-in page's own saved data, so Disconnect leaves nothing behind
  public static void ForgetSignIns() {
    Program.Try(() => { if (Directory.Exists(DataFolder)) Directory.Delete(DataFolder, true); });
  }

  // Called at start-up: when .NET looks for the WebView2 assemblies, hand it the unpacked copies
  public static void Register() {
    if (registered) return;
    registered = true;
    AppDomain.CurrentDomain.AssemblyResolve += (o, e) => {
      var name = new AssemblyName(e.Name).Name;
      if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.WinForms") return null;
      try { return Assembly.LoadFrom(Unpack(name + ".dll", name + ".dll")); } catch { return null; }
    };
  }

  static string Unpack(string resource, string fileName) {
    var path = Path.Combine(Dir, fileName);
    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)) {
      if (s == null) throw new FileNotFoundException("Netbeast is missing " + resource);
      if (File.Exists(path) && new FileInfo(path).Length == s.Length) return path;
      Directory.CreateDirectory(Path.GetDirectoryName(path));
      var tmp = path + ".tmp";
      using (var f = File.Create(tmp)) s.CopyTo(f);
      if (File.Exists(path)) File.Delete(path);
      File.Move(tmp, path);
    }
    return path;
  }

  // The small native loader for this PC's processor
  public static void PrepareLoader() {
    if (loaderSet) return;
    var arch = string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "ARM64", StringComparison.OrdinalIgnoreCase) ? "arm64"
      : Environment.Is64BitProcess ? "x64" : "x86";
    var file = Unpack("WebView2Loader." + arch + ".dll", Path.Combine(arch, "WebView2Loader.dll"));
    CoreWebView2Environment.SetLoaderDllFolderPath(Path.GetDirectoryName(file));
    loaderSet = true;
  }
}

class RumbleWebSignIn : Form {
  public const string SignInUrl = "https://auth.rumble.com/?theme=s&redirect_uri=https%3A%2F%2Frumble.com%2Faccount%2Fcontent&lang=en_US";
  public const string RuntimePage = "https://developer.microsoft.com/microsoft-edge/webview2/";
  readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill };
  readonly Label note = new Label { Dock = DockStyle.Top, Height = 44, Padding = new Padding(14, 8, 14, 4), ForeColor = Color.Gainsboro };
  bool finishing;
  public bool Done, NoRuntime;
  public string Problem;

  RumbleWebSignIn() {
    Text = "Sign in to Rumble"; ClientSize = new Size(520, 760); StartPosition = FormStartPosition.CenterParent; MinimizeBox = false; ShowInTaskbar = false;
    BackColor = Theme.Bg; ForeColor = Color.White; Font = Theme.Font(9.5f);
    Native.BlackTitleBar(this);
    note.Text = "Sign in with your Rumble account. Netbeast keeps only Rumble's sign-in, encrypted on this PC, to change your stream's category.";
    Controls.Add(view); Controls.Add(note);
    Shown += async delegate {
      try {
        WebView2Files.PrepareLoader();
        var env = await CoreWebView2Environment.CreateAsync(null, WebView2Files.DataFolder);
        await view.EnsureCoreWebView2Async(env);
        view.CoreWebView2.NavigationCompleted += delegate { Check(); };
        view.CoreWebView2.Navigate(SignInUrl);
      } catch (WebView2RuntimeNotFoundException) { NoRuntime = true; Close(); }
      catch (Exception x) { Problem = x.Message; Close(); }
    };
  }

  // Back on rumble.com (not the sign-in page) means Rumble signed you in: keep its cookies and close
  async void Check() {
    if (finishing || IsDisposed || view.CoreWebView2 == null) return;
    Uri at;
    if (!Uri.TryCreate(view.CoreWebView2.Source, UriKind.Absolute, out at)) return;
    var host = at.Host.ToLowerInvariant();
    if (host != "rumble.com" && host != "www.rumble.com") return;
    if (!at.AbsolutePath.StartsWith("/account", StringComparison.OrdinalIgnoreCase)) return;
    finishing = true;
    try {
      var cookies = await view.CoreWebView2.CookieManager.GetCookiesAsync("https://rumble.com");
      var pairs = cookies.Where(c => !string.IsNullOrEmpty(c.Name)).Select(c => c.Name + "=" + c.Value).Distinct().ToList();
      var session = cookies.FirstOrDefault(c => c.Name == "u_s");
      if (pairs.Count == 0) { finishing = false; return; }
      RumbleStream.KeepCookies(string.Join("; ", pairs.ToArray()), session != null ? session.Value : "");
      Done = true; DialogResult = DialogResult.OK; Close();
    } catch (Exception x) { Problem = x.Message; finishing = false; }
  }

  // true = signed in, false = closed, null = WebView2 can't run here (use the password form instead)
  [MethodImpl(MethodImplOptions.NoInlining)]
  public static bool? Run(IWin32Window owner) {
    using (var f = new RumbleWebSignIn()) {
      f.ShowDialog(owner);
      if (f.Done) return true;
      if (f.NoRuntime) {
        if (MessageBox.Show(owner, "Rumble's sign-in page needs Microsoft Edge WebView2, which isn't installed on this PC. Open Microsoft's download page?\n\nYou can also sign in with your username and password instead.",
              "Connect Rumble", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) Program.Try(() => Program.Open(RuntimePage));
        return null;
      }
      if (f.Problem != null) { MessageBox.Show(owner, "Rumble's sign-in page couldn't open: " + f.Problem + "\n\nYou can sign in with your username and password instead.", "Connect Rumble"); return null; }
      return false;
    }
  }

}
