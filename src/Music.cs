// Netbeast - original intro soundtrack, synthesised in code to match the intro's timing
using System;
using System.IO;

static class IntroMusic {
  const int Rate = 22050;
  const double Hit = 3.0, Beat = 60.0 / 128;   // impact time, 128 BPM
  static readonly double[][] Chords = {          // A minor, F, C, G
    new[] { 220.0, 261.63, 329.63 }, new[] { 174.61, 220.0, 261.63 },
    new[] { 261.63, 329.63, 392.0 }, new[] { 196.0, 246.94, 293.66 } };
  static readonly double[] Bass = { 55.0, 43.65, 65.41, 49.0 };
  static readonly double[] Heartbeats = { 0.35, 0.7, 1.35, 1.7 };
  static readonly int[] Arp = { 0, 1, 2, 1, 0, 2, 1, 2 };
  const double Tau = Math.PI * 2;

  static double Clamp(double x) { return Math.Max(0, Math.Min(1, x)); }

  public static float[] Samples(double length) {
    int n = (int)(Rate * length);
    var buf = new float[n];
    var rnd = new Random(5);
    double low = 0, prevNoise = 0;
    for (int i = 0; i < n; i++) {
      double t = (double)i / Rate, v = 0;
      double noise = rnd.NextDouble() * 2 - 1, crisp = noise - prevNoise; prevNoise = noise;

      // heartbeat thumps under the eyes
      foreach (var b in Heartbeats) {
        double d = t - b;
        if (d >= 0 && d < 0.4) v += 0.9 * Math.Exp(-d * 9) * Math.Sin(Tau * (48 * d + 40.0 / 30 * (1 - Math.Exp(-30 * d))));
      }
      // low drone that swells until the impact
      if (t < Hit + 1) {
        double amp = 0.13 * Clamp(t / 1.5) * (t < Hit ? 1 : Math.Exp(-(t - Hit) * 4));
        v += amp * (Math.Sin(Tau * 41 * t) + 0.5 * Math.Sin(Tau * 82 * t));
      }
      // rising whoosh through the warp
      if (t > 1.3 && t < Hit) {
        double p = (t - 1.3) / (Hit - 1.3);
        v += 0.16 * p * p * Math.Sin(Tau * 200 * 1.7 / Math.Log(8) * (Math.Pow(8, p) - 1));
        low += (0.02 + 0.5 * p) * (noise - low);
        v += 0.3 * p * p * low;
      }
      // impact: deep boom and a crash
      if (t >= Hit) {
        double d = t - Hit;
        v += 1.0 * Math.Exp(-d * 2.2) * Math.Sin(Tau * (35 * d + 85.0 / 6 * (1 - Math.Exp(-6 * d))));
        v += 0.2 * Math.Exp(-d * 2.5) * crisp;
      }
      // the beat under the title
      if (t >= Hit) {
        double m = t - Hit;
        int chord = Math.Min(3, (int)(m / (Beat * 2)));
        double swell = Clamp(m / 0.08);
        // pad: two slightly detuned voices per note
        foreach (var f in Chords[chord])
          foreach (var detune in new[] { 0.994, 1.006 }) {
            double ff = f * detune;
            v += swell * 0.03 * (Math.Sin(Tau * ff * t) + 0.5 * Math.Sin(Tau * 2 * ff * t) + 0.3 * Math.Sin(Tau * 3 * ff * t));
          }
        // pulsing bass on eighth notes
        double e8 = m % (Beat / 2);
        v += 0.3 * Math.Exp(-e8 * 6) * (Math.Sin(Tau * Bass[chord] * t) + 0.4 * Math.Sin(Tau * 2 * Bass[chord] * t));
        // kick on every beat
        double eb = m % Beat;
        v += 0.75 * Math.Exp(-eb * 12) * Math.Sin(Tau * (45 * eb + 105.0 / 25 * (1 - Math.Exp(-25 * eb))));
        // snare on beats 2 and 4
        if (((int)(m / Beat)) % 2 == 1) v += Math.Exp(-eb * 18) * (0.22 * noise + 0.15 * Math.Sin(Tau * 190 * eb));
        // hi-hat on the off-beats
        double off = (m + Beat / 2) % Beat;
        v += 0.09 * Math.Exp(-off * 60) * crisp;
        // arpeggio on sixteenth notes
        double s16 = Beat / 4, e16 = m % s16;
        double note = Chords[chord][Arp[((int)(m / s16)) % Arp.Length]] * 2;
        v += 0.075 * Math.Exp(-e16 * 12) * Math.Tanh(3 * Math.Sin(Tau * note * t));
      }
      // fade out at the end
      v *= Clamp((length - t) / 0.6);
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
