// Netbeast - OBS Studio, through its own remote control (the WebSocket server that comes with OBS 28 and newer). Only after you click Connect, and only on this PC.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

class Obs : IDisposable
{
    readonly ClientWebSocket s = new ClientWebSocket();
    int id;
    readonly CancellationTokenSource late = new CancellationTokenSource();

    public class Refused : Exception
    {
        public int Code;

        public Refused(int c, string m)
            : base(m)
        {
            Code = c;
        }
    }

    // OBS keeps its port and password in a file of its own
    internal static string File = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "obs-studio",
        "plugin_config",
        "obs-websocket",
        "config.json"
    );
    public static bool On
    {
        get { return Settings.ObsOn; }
    }

    // Opens the line for one job. Every wait ends after a few seconds
    public Obs(int seconds = 5)
    {
        try
        {
            object c;
            try
            {
                c = Json.Parse(System.IO.File.ReadAllText(File));
            }
            catch
            {
                throw new Exception("OBS 28 or newer wasn\u2019t found on this PC.");
            }
            if (!(Json.At(c, "server_enabled") as bool? ?? false))
                throw new Exception(
                    "OBS doesn\u2019t let other apps in yet. In OBS: Tools \u2192 WebSocket Server Settings \u2192 tick Enable WebSocket server, then OK."
                );
            int port = Convert.ToInt32(Json.At(c, "server_port") ?? 4455);
            late.CancelAfter(seconds * 1000);
            try
            {
                s.ConnectAsync(new Uri("ws://127.0.0.1:" + port), late.Token).GetAwaiter().GetResult();
            }
            catch
            {
                throw new Exception("OBS isn\u2019t open.");
            }
            var hello = Read();
            var need = Json.At(hello, "d.authentication");
            string answer = "";
            if (need != null)
                answer =
                    ",\"authentication\":\""
                    + Answer(
                        Json.At(c, "server_password") as string ?? "",
                        Json.At(need, "salt") as string ?? "",
                        Json.At(need, "challenge") as string ?? ""
                    )
                    + "\"";
            Send("{\"op\":1,\"d\":{\"rpcVersion\":1,\"eventSubscriptions\":0" + answer + "}}");
            try
            {
                if (Convert.ToInt32(Json.At(Read(), "op")) != 2)
                    throw new Exception();
            }
            catch
            {
                throw new Exception("OBS didn\u2019t accept the password. Open OBS once more, then try again.");
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal static string Answer(string password, string salt, string challenge)
    {
        using (var h = SHA256.Create())
        {
            Func<string, string> f = x => Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes(x)));
            return f(f(password + salt) + challenge);
        }
    }

    void Send(string t)
    {
        s.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(t)), WebSocketMessageType.Text, true, late.Token)
            .GetAwaiter()
            .GetResult();
    }

    object Read()
    {
        var b = new byte[16384];
        using (var m = new MemoryStream())
            for (; ; )
            {
                var r = s.ReceiveAsync(new ArraySegment<byte>(b), late.Token).GetAwaiter().GetResult();
                if (r.MessageType == WebSocketMessageType.Close)
                    throw new Exception("OBS closed the connection.");
                m.Write(b, 0, r.Count);
                if (m.Length > 20000000)
                    throw new Exception("too much");
                if (r.EndOfMessage)
                    return Json.Parse(Encoding.UTF8.GetString(m.ToArray()));
            }
    }

    // One request. data: what goes with it, as JSON. Gives OBS's answer; a no from OBS is a Refused with its number
    public object Ask(string what, string data = null)
    {
        var mine = "n" + ++id;
        Send(
            "{\"op\":6,\"d\":{\"requestType\":\""
                + what
                + "\",\"requestId\":\""
                + mine
                + "\""
                + (data != null ? ",\"requestData\":" + data : "")
                + "}}"
        );
        for (; ; )
        {
            var a = Json.At(Read(), "d");
            if (Json.At(a, "requestId") as string != mine)
                continue;
            if (!(Json.At(a, "requestStatus.result") as bool? ?? false))
                throw new Refused(
                    Convert.ToInt32(Json.At(a, "requestStatus.code") ?? 0),
                    Json.At(a, "requestStatus.comment") as string ?? "OBS said no."
                );
            return Json.At(a, "responseData");
        }
    }

    public bool Active(string what)
    {
        try
        {
            return Json.At(Ask(what), "outputActive") as bool? ?? false;
        }
        catch (Refused)
        {
            return false;
        }
    } // (no replay buffer set up: a no)

    public List<string> Scenes()
    {
        var l = (Json.At(Ask("GetSceneList"), "scenes") as List<object> ?? new List<object>())
            .Select(x => Json.At(x, "sceneName") as string)
            .Where(x => !string.IsNullOrEmpty(x))
            .ToList();
        l.Reverse();
        return l;
    } // OBS lists them bottom up

    public string Scene
    {
        get { return Json.At(Ask("GetCurrentProgramScene"), "currentProgramSceneName") as string ?? ""; }
        set { Ask("SetCurrentProgramScene", "{\"sceneName\":\"" + StreamJson.Escape(value) + "\"}"); }
    }

    public void Dispose()
    {
        Program.Try(() => s.Abort());
        Program.Try(() => s.Dispose());
        Program.Try(() => late.Dispose());
    }

    // ---------- the scene that goes with a game ----------
    static readonly object line = new object();
    static string back,
        went;

    public static void SceneFor(Game g)
    {
        if (!On || (went == null && StreamSetups.Get(g).Scene == ""))
            return;
        ThreadPool.QueueUserWorkItem(
            delegate
            {
                lock (line)
                    try
                    {
                        var want = StreamSetups.Get(g).Scene;
                        using (var o = new Obs())
                        {
                            var now = o.Scene;
                            if (want != "")
                            {
                                if (went == null || now != went)
                                    back = now;
                                if (now != want)
                                    o.Scene = want;
                                went = want;
                            }
                            else
                            {
                                if (now == went && back != null && back != now)
                                    o.Scene = back;
                                went = back = null;
                            } // you changed it yourself meanwhile: it stays
                        }
                    }
                    catch (Exception x)
                    {
                        Program.Log("obs.log", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  scene: " + x.Message);
                    }
            }
        );
    }
}
