// Netbeast - on air: while streaming software (OBS and others) is open and streamer mode is on, private things on screen are covered:
// the town on the weather card and in Settings, and the names and pictures in the Steam friends list.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

static class OnAir
{
    static readonly HashSet<string> apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "obs64",
        "obs32",
        "obs",
        "streamlabs obs",
        "streamlabs desktop",
        "xsplit.core",
        "xsplit.gamecaster",
        "twitchstudio",
        "twitch studio",
        "tiktok live studio",
        "prismlivestudio",
        "meld",
    };
    static volatile bool open;
    static Thread look;
    public static event Action Changed; // window thread
    public static bool Private
    {
        get { return open && Settings.StreamerMode && Settings.StreamPrivate; }
    }
    public const string Instead = "Hidden while you stream";

    internal static bool IsStreamingApp(string process)
    {
        return process != null
            && apps.Contains(
                process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? process.Substring(0, process.Length - 4) : process
            );
    }

    public static void Start(SynchronizationContext ui)
    {
        if (look != null)
            return;
        look = new Thread(() =>
        {
            while (true)
            {
                if (Settings.StreamerMode && Settings.StreamPrivate)
                    Program.Try(() => Set(Running(), ui));
                Thread.Sleep(5000);
            }
        })
        {
            IsBackground = true,
        };
        look.Start();
    }

    static bool Running()
    {
        bool found = false;
        foreach (var p in Process.GetProcesses())
        {
            if (!found)
                try
                {
                    found = IsStreamingApp(p.ProcessName);
                }
                catch { }
            p.Dispose();
        }
        return found;
    }

    internal static void Set(bool on, SynchronizationContext ui)
    {
        if (open == on)
            return;
        open = on;
        if (ui != null)
            ui.Post(
                delegate
                {
                    Tell();
                },
                null
            );
        else
            Tell();
    }

    public static void Tell()
    {
        var c = Changed;
        if (c != null)
            c();
    } // also when a setting it depends on was changed
}
