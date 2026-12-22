// Netbeast - original intro soundtrack ("The forge"), synthesised in code to match the intro's timing
using System;
using System.IO;

static class IntroMusic {
  const int Rate = 22050;
  const double Hit = 3.0;                               // impact time, same as the movie
  const double Tau = Math.PI * 2;
  internal const double E8 = 60.0 / 112 / 2;            // eighth note at 112 BPM: a heavy, half-time groove
  internal const double GrooveStart = Hit + 0.35;       // when the riff and drums come in

  struct Note { public double Freq; public bool Mute, Hold; public Note(double f, bool mute, bool hold) { Freq = f; Mute = mute; Hold = hold; } }
  const double D2 = 73.42, F2 = 87.31, G2 = 98.0, A2 = 110.0, C3 = 130.81, Bb2 = 116.54;
  // Netbeast's own riff in D (two bars of eighths): low D chugs answered by slow, ringing chords
  static readonly Note[] Riff = {
    new Note(D2, true, false), new Note(D2, true, false), new Note(D2, true, false), new Note(F2, false, false),
    new Note(F2, false, true), new Note(D2, true, false), new Note(G2, false, false), new Note(G2, false, true),
    new Note(D2, true, false), new Note(D2, true, false), new Note(D2, true, false), new Note(C3, false, false),
    new Note(Bb2, false, false), new Note(Bb2, false, true), new Note(A2, false, false), new Note(A2, false, true) };

  static double Clamp(double x) { return Math.Max(0, Math.Min(1, x)); }
  static double Saw(double phase) { return 2 * (phase - Math.Floor(phase + 0.5)); }

  // A struck metal plate: partials that don't line up like a musical note, each dying away at its own rate
  static double Anvil(double d, double pitch) {
    if (d < 0 || d > 1.2) return 0;
    double v = 0;
    double[] ratio = { 1.0, 2.76, 5.40, 8.93, 13.3 };
    for (int k = 0; k < ratio.Length; k++) v += Math.Exp(-d * (4 + k * 5)) * Math.Sin(Tau * pitch * ratio[k] * d) / (1 + k * 0.6);
    return v;
  }

  // A heartbeat that speeds up through the build-up: starts slow and quiet, races and grows louder, and stops dead at the impact
  static double[] HeartTimes() {
    var list = new System.Collections.Generic.List<double>();
    double at = 0.05;
    while (at < Hit - 0.12) {
      list.Add(at);
      double p = at / Hit;
      at += 0.64 - 0.34 * p * p;                       // about 94 bpm at first, about 190 bpm just before the impact
    }
    return list.ToArray();
  }
  internal static readonly double[] Heart = HeartTimes();
  internal static double HeartGap(double at) { return 0.17 - 0.05 * Clamp(at / Hit); }      // lub to dub

  // One thump of the heart: a deep sine that drops in pitch, a little body above it, and a soft attack
  static double Thump(double d, double pitch, double softness) {
    if (d < 0 || d > 0.35) return 0;
    double env = (1 - Math.Exp(-d * 400)) * Math.Exp(-d * (11 + softness * 6));
    double sweep = pitch * d + pitch * 0.7 / 30 * (1 - Math.Exp(-30 * d));     // starts higher, settles on the pitch
    return env * (Math.Sin(Tau * sweep) + 0.45 * Math.Sin(Tau * 2 * sweep) + 0.15 * Math.Sin(Tau * 3 * sweep));
  }

  public static float[] Samples(double length) {
    int n = (int)(Rate * length);
    var buf = new float[n];
    var rnd = new Random(11);
    double prevNoise = 0, tone = 0, riser = 0;
    for (int i = 0; i < n; i++) {
      double t = (double)i / Rate, v = 0;
      double noise = rnd.NextDouble() * 2 - 1, crisp = noise - prevNoise; prevNoise = noise;

      // the core powering up: a low hum that climbs in pitch, with a tick for each of the six segments lighting
      if (t > 0.3 && t < Hit + 0.1) {
        double p = Clamp((t - 0.3) / (Hit - 0.3));
        double f = 55 + 165 * p * p;
        double amp = 0.16 * Clamp((t - 0.3) / 0.6) * (t < Hit ? 1 : Math.Exp(-(t - Hit) * 30));
        v += amp * (Math.Sin(Tau * f * t) + 0.35 * Math.Sin(Tau * 2 * f * t) + 0.2 * Math.Sin(Tau * 3.01 * f * t));
      }
      for (int s = 0; s < 6; s++) {
        double d = t - (0.4 + s / 6.0);
        if (d >= 0 && d < 0.15) v += 0.18 * Math.Exp(-d * 45) * Math.Sin(Tau * (900 + s * 120) * d);
      }
      // anvil strikes as each armour plate locks in (the same beats the movie uses)
      for (int k = 0; k < Intro.PlateTimes.Length; k++) {
        double d = t - Intro.PlateTimes[k];
        v += 0.32 * Anvil(d, 210 + k * 9);
        if (d >= 0 && d < 0.25) v += 0.4 * Math.Exp(-d * 18) * Math.Sin(Tau * (52 * d + 70.0 / 20 * (1 - Math.Exp(-20 * d))));   // weight under it
      }
      // the heartbeat: "lub" then a softer "dub", louder and closer together as the impact nears
      for (int h = 0; h < Heart.Length; h++) {
        double d = t - Heart[h];
        if (d < -0.01 || d > 0.6) continue;
        double loud = 0.45 + 0.5 * Clamp(Heart[h] / Hit);
        double gap = HeartGap(Heart[h]);                                // lub-dub gets tighter as it races
        v += loud * Thump(d, 52, 0) + 0.7 * loud * Thump(d - gap, 60, 1);
      }
      // a rushing noise riser into the impact
      if (t > 1.2 && t < Hit) {
        double p = (t - 1.2) / (Hit - 1.2);
        riser += (0.02 + 0.45 * p) * (noise - riser);
        v += 0.32 * p * p * p * riser;
      }
      // impact: a deep boom, a crash and one huge anvil hit
      if (t >= Hit) {
        double d = t - Hit;
        v += 1.0 * Math.Exp(-d * 2.0) * Math.Sin(Tau * (32 * d + 90.0 / 6 * (1 - Math.Exp(-6 * d))));
        v += 0.25 * Math.Exp(-d * 2.2) * crisp;
        v += 0.5 * Anvil(d, 150);
      }
      // after the impact: the groove
      if (t >= GrooveStart) {
        double m = t - GrooveStart;
        int step = (int)(m / E8);
        var r = Riff[step % Riff.Length];
        double e = m - step * E8;
        int first = step; while (first > 0 && Riff[(first - 1) % Riff.Length].Freq == r.Freq && Riff[first % Riff.Length].Hold) first--;
        double since = m - first * E8;
        double decay = r.Mute ? Math.Exp(-e * 20) : Math.Exp(-since * 1.2);
        double gtr = 0;
        foreach (var detune in new[] { 0.996, 1.004 })
          foreach (var part in new[] { 1.0, 1.5, 2.0 })
            gtr += Saw(r.Freq * part * detune * t) * (part == 1.0 ? 1 : 0.65);
        gtr = Math.Tanh(gtr * 3.0) * decay;
        tone += (r.Mute ? 0.1 : 0.28) * (gtr - tone);
        v += 0.4 * tone;
        v += 0.24 * Math.Exp(-e * 5) * Math.Sin(Tau * r.Freq / 2 * t);           // bass
        // half-time drums: kick on 1 and the "and" of 2, snare on 3, hats on every eighth
        double bar = m % (8 * E8);
        foreach (var k in new[] { 0.0, 3.0 }) { double ek = bar - k * E8; if (ek >= 0 && ek < 0.4) v += 0.8 * Math.Exp(-ek * 12) * Math.Sin(Tau * (48 * ek + 110.0 / 25 * (1 - Math.Exp(-25 * ek)))); }
        double es = bar - 4 * E8; if (es >= 0 && es < 0.5) v += Math.Exp(-es * 12) * (0.34 * noise + 0.2 * Math.Sin(Tau * 180 * es));
        v += 0.06 * Math.Exp(-e * 45) * crisp;
        if (bar < 0.6) v += 0.1 * Math.Exp(-bar * 3) * crisp;                   // crash at the top of each bar
      }
      // fade in and out
      v *= Clamp(t / 0.05) * Clamp((length - t) / 0.6);
      buf[i] = (float)Math.Tanh(v * 0.85);
    }
    float peak = 0.001f;
    foreach (var s in buf) peak = Math.Max(peak, Math.Abs(s));
    for (int i = 0; i < n; i++) buf[i] *= 0.9f / peak;
    return buf;
  }

  // A 16-bit mono WAV file in memory
  public static byte[] Wav(double length) {
    var samples = Samples(length);
    using (var ms = new MemoryStream())
    using (var w = new BinaryWriter(ms)) {
      int bytes = samples.Length * 2;
      w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes); w.Write(new[] { 'W', 'A', 'V', 'E' });
      w.Write(new[] { 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)1);
      w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
      w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
      foreach (var s in samples) w.Write((short)(s * 32767));
      w.Flush();
      return ms.ToArray();
    }
  }
}
