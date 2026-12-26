// Netbeast - short sound effects for menus: made here in code (Netbeast's own sounds, no recordings), off with one setting
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

static class Sfx
{
    public enum Kind
    {
        Hover,
        Select,
        Back,
        Toggle,
        Launch,
    }

    static readonly Dictionary<Kind, System.Media.SoundPlayer> players = new Dictionary<Kind, System.Media.SoundPlayer>();
    static int lastHover;
    const int Rate = 22050;

    public static void Hover()
    {
        if (Environment.TickCount - lastHover < 60)
            return;
        lastHover = Environment.TickCount;
        Play(Kind.Hover);
    }

    public static void Select()
    {
        Play(Kind.Select);
    }

    public static void Back()
    {
        Play(Kind.Back);
    }

    public static void Toggle()
    {
        Play(Kind.Toggle);
    }

    public static void Launch()
    {
        Play(Kind.Launch);
    }

    public static void Play(Kind k)
    {
        if (!Settings.MenuSounds || Settings.Minimal)
            return;
        Program.Try(() =>
        {
            System.Media.SoundPlayer p;
            lock (players)
            {
                if (!players.TryGetValue(k, out p))
                {
                    p = new System.Media.SoundPlayer(new MemoryStream(Wav(Make(k))));
                    p.Load();
                    players[k] = p;
                }
            }
            p.Play();
        });
    }

    // Buttons and tick boxes in a window: a soft tick when the mouse reaches one, a click sound when it's chosen
    public static void Hook(Control root)
    {
        foreach (Control c in root.Controls)
        {
            if (c is CheckBox || c is RadioButton)
                c.Click += delegate
                {
                    Toggle();
                };
            else if (c is ButtonBase || c is LinkLabel)
            {
                c.MouseEnter += delegate
                {
                    if (c.Enabled)
                        Hover();
                };
                c.Click += delegate
                {
                    Select();
                };
            }
            Hook(c);
        }
    }

    // ---------- the sounds ----------
    internal static float[] Make(Kind k)
    {
        switch (k)
        {
            case Kind.Hover:
                return Tone(new[] { 2100.0 }, 0.022, 0.10);
            case Kind.Select:
                return Join(Tone(new[] { 880.0, 1320.0 }, 0.040, 0.20), Tone(new[] { 1320.0, 1980.0 }, 0.060, 0.18));
            case Kind.Back:
                return Join(Tone(new[] { 1320.0, 1980.0 }, 0.040, 0.18), Tone(new[] { 880.0, 1320.0 }, 0.060, 0.16));
            case Kind.Toggle:
                return Tone(new[] { 1175.0, 1760.0 }, 0.045, 0.17);
            default:
                return Sweep(260, 1250, 0.32, 0.24);
        }
    }

    // a short bell-like note (a few partials), quick attack and a smooth fade
    static float[] Tone(double[] freqs, double seconds, double amp)
    {
        int n = (int)(Rate * seconds);
        var s = new float[n];
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate,
                env = Math.Min(1, i / (Rate * 0.002)) * Math.Exp(-t / (seconds * 0.35));
            double v = 0;
            for (int f = 0; f < freqs.Length; f++)
                v += Math.Sin(2 * Math.PI * freqs[f] * t) / (f + 1);
            s[i] = (float)(v * env * amp);
        }
        return s;
    }

    // a rising "whoosh" for starting a game
    static float[] Sweep(double from, double to, double seconds, double amp)
    {
        int n = (int)(Rate * seconds);
        var s = new float[n];
        double phase = 0,
            phase2 = 0;
        var rnd = new Random(7);
        for (int i = 0; i < n; i++)
        {
            double p = i / (double)n,
                f = from * Math.Pow(to / from, p);
            phase += 2 * Math.PI * f / Rate;
            phase2 += 2 * Math.PI * f * 1.5 / Rate;
            double env = Math.Sin(Math.PI * Math.Min(1, p * 1.15)) * (1 - p * 0.3);
            double air = (rnd.NextDouble() * 2 - 1) * 0.15 * p;
            s[i] = (float)((Math.Sin(phase) * 0.7 + Math.Sin(phase2) * 0.3 + air) * env * amp);
        }
        return s;
    }

    static float[] Join(float[] a, float[] b)
    {
        var r = new float[a.Length + b.Length];
        a.CopyTo(r, 0);
        b.CopyTo(r, a.Length);
        return r;
    }

    static byte[] Wav(float[] samples)
    {
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms))
        {
            int bytes = samples.Length * 2;
            w.Write(new[] { 'R', 'I', 'F', 'F' });
            w.Write(36 + bytes);
            w.Write(new[] { 'W', 'A', 'V', 'E' });
            w.Write(new[] { 'f', 'm', 't', ' ' });
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(Rate);
            w.Write(Rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' });
            w.Write(bytes);
            foreach (var v in samples)
                w.Write((short)Math.Max(-32767, Math.Min(32767, v * 32767)));
            w.Flush();
            return ms.ToArray();
        }
    }
}
