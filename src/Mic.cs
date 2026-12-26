// Netbeast - microphone picker for voice commands. Lists the PC's recording devices (WinMM) and, when the
// person picks one, captures 16 kHz mono audio from it and feeds it to the speech recognizer as a stream.
// Windows only. If anything here fails, Voice falls back to the system default device.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

static class Mic
{
    public static Action<string> Log = delegate { }; // set by Voice so capture diagnostics land in voice.log

    [DllImport("winmm.dll")]
    static extern int waveInGetNumDevs();

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int waveInGetDevCapsW(IntPtr id, ref WAVEINCAPS caps, int size);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WAVEINCAPS
    {
        public short wMid,
            wPid;
        public int vDriverVersion;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szPname;
        public int dwFormats;
        public short wChannels;
        public short wReserved1;
    }

    // Product names of the PC's recording devices (empty on Linux or when none). Names are WinMM-truncated (~31 chars).
    public static List<string> Devices()
    {
        var list = new List<string>();
        if (Program.Linux)
            return list;
        Program.Try(() =>
        {
            int n = waveInGetNumDevs();
            for (int i = 0; i < n; i++)
            {
                var caps = new WAVEINCAPS();
                if (waveInGetDevCapsW((IntPtr)i, ref caps, Marshal.SizeOf(typeof(WAVEINCAPS))) == 0)
                {
                    var name = (caps.szPname ?? "").Trim();
                    if (name != "")
                        list.Add(name);
                }
            }
        });
        return list;
    }

    [DllImport("winmm.dll")]
    static extern int waveOutGetNumDevs();

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int waveOutGetDevCapsW(IntPtr id, ref WAVEOUTCAPS caps, int size);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WAVEOUTCAPS
    {
        public short wMid,
            wPid;
        public int vDriverVersion;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szPname;
        public int dwFormats;
        public short wChannels;
        public short wReserved1;
        public int dwSupport;
    }

    // The same for speakers and headphones
    public static List<string> Outputs()
    {
        var list = new List<string>();
        if (Program.Linux)
            return list;
        Program.Try(() =>
        {
            int n = waveOutGetNumDevs();
            for (int i = 0; i < n; i++)
            {
                var caps = new WAVEOUTCAPS();
                if (waveOutGetDevCapsW((IntPtr)i, ref caps, Marshal.SizeOf(typeof(WAVEOUTCAPS))) == 0)
                {
                    var name = (caps.szPname ?? "").Trim();
                    if (name != "")
                        list.Add(name);
                }
            }
        });
        return list;
    }

    // The device index whose name matches, or -1 for "use the default".
    public static int IndexOf(string name)
    {
        if (string.IsNullOrEmpty(name) || Program.Linux)
            return -1;
        var devs = Devices();
        for (int i = 0; i < devs.Count; i++)
            if (string.Equals(devs[i], name, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    // ---- capture: a blocking Stream of 16 kHz / 16-bit / mono PCM from a chosen device ----
    public class CaptureStream : Stream
    {
        [DllImport("winmm.dll")]
        static extern int waveInOpen(out IntPtr h, int dev, byte[] fmt, WaveInProc cb, IntPtr inst, int flags);

        [DllImport("winmm.dll")]
        static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, int size);

        [DllImport("winmm.dll")]
        static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, int size);

        [DllImport("winmm.dll")]
        static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, int size);

        [DllImport("winmm.dll")]
        static extern int waveInStart(IntPtr h);

        [DllImport("winmm.dll")]
        static extern int waveInStop(IntPtr h);

        [DllImport("winmm.dll")]
        static extern int waveInReset(IntPtr h);

        [DllImport("winmm.dll")]
        static extern int waveInClose(IntPtr h);

        delegate void WaveInProc(IntPtr h, int msg, IntPtr inst, IntPtr p1, IntPtr p2);

        const int CALLBACK_FUNCTION = 0x30000,
            WIM_DATA = 0x3C0;
        const int NBUF = 6,
            BUFBYTES = 3200; // ~100 ms each at 16 kHz mono 16-bit

        [StructLayout(LayoutKind.Sequential)]
        struct WAVEHDR
        {
            public IntPtr lpData;
            public int dwBufferLength;
            public int dwBytesRecorded;
            public IntPtr dwUser;
            public int dwFlags;
            public int dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        IntPtr h;
        WaveInProc proc; // kept alive for the device's lifetime
        readonly IntPtr[] hdrPtr = new IntPtr[NBUF];
        readonly IntPtr[] bufPtr = new IntPtr[NBUF];
        readonly int hdrSize = Marshal.SizeOf(typeof(WAVEHDR));
        readonly Queue<byte[]> queue = new Queue<byte[]>();
        int queued;
        const int MaxQueued = 1 << 20; // about half a minute: if listening falls behind, the oldest sound is dropped instead of piling up
        byte[] partial;
        int partialPos;
        volatile bool closed;
        readonly object gate = new object();

        public CaptureStream(int device)
        {
            // WAVEFORMATEX: PCM, 1 channel, 16000 Hz, 16-bit
            var fmt = new byte[18];
            BitConverter.GetBytes((short)1).CopyTo(fmt, 0); // wFormatTag = WAVE_FORMAT_PCM
            BitConverter.GetBytes((short)1).CopyTo(fmt, 2); // nChannels
            BitConverter.GetBytes(16000).CopyTo(fmt, 4); // nSamplesPerSec
            BitConverter.GetBytes(16000 * 2).CopyTo(fmt, 8); // nAvgBytesPerSec
            BitConverter.GetBytes((short)2).CopyTo(fmt, 12); // nBlockAlign
            BitConverter.GetBytes((short)16).CopyTo(fmt, 14); // wBitsPerSample
            BitConverter.GetBytes((short)0).CopyTo(fmt, 16); // cbSize

            proc = Callback;
            int ro = waveInOpen(out h, device, fmt, proc, IntPtr.Zero, CALLBACK_FUNCTION);
            if (ro != 0)
                throw new InvalidOperationException("waveInOpen=" + ro);
            int rp = 0,
                ra = 0;
            for (int i = 0; i < NBUF; i++)
            {
                bufPtr[i] = Marshal.AllocHGlobal(BUFBYTES);
                var hdr = new WAVEHDR { lpData = bufPtr[i], dwBufferLength = BUFBYTES };
                hdrPtr[i] = Marshal.AllocHGlobal(hdrSize);
                Marshal.StructureToPtr(hdr, hdrPtr[i], false);
                rp |= waveInPrepareHeader(h, hdrPtr[i], hdrSize);
                ra |= waveInAddBuffer(h, hdrPtr[i], hdrSize);
            }
            int rs = waveInStart(h);
            Log("capture: open=" + ro + " prepare=" + rp + " addbuf=" + ra + " start=" + rs);
        }

        int cbCount,
            cbBytes;

        void Callback(IntPtr hw, int msg, IntPtr inst, IntPtr p1, IntPtr p2)
        {
            if (msg != WIM_DATA || closed)
                return;
            Program.Try(() =>
            {
                var hdr = (WAVEHDR)Marshal.PtrToStructure(p1, typeof(WAVEHDR));
                int n = hdr.dwBytesRecorded;
                if (n > 0)
                {
                    var chunk = new byte[n];
                    Marshal.Copy(hdr.lpData, chunk, 0, n);
                    lock (gate)
                    {
                        queue.Enqueue(chunk);
                        queued += n;
                        while (queued > MaxQueued && queue.Count > 1)
                            queued -= queue.Dequeue().Length;
                        Monitor.PulseAll(gate);
                    }
                    cbCount++;
                    cbBytes += n;
                    if (cbCount == 1)
                        Log("capture: receiving audio (" + n + " bytes/buffer)"); // confirms the device is feeding; no per-buffer spam
                }
                if (!closed)
                    waveInAddBuffer(hw, p1, hdrSize); // recycle this buffer
            });
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int wrote = 0;
            // Block until the whole request is filled. The speech recognizer treats a short read as end-of-stream,
            // so we must NOT hand back a partial buffer while more audio is still coming.
            while (wrote < count)
            {
                if (partial == null || partialPos >= partial.Length)
                {
                    lock (gate)
                    {
                        while (queue.Count == 0 && !closed)
                            Monitor.Wait(gate);
                        if (queue.Count == 0 && closed)
                            break; // only true EOF, on dispose
                        partial = queue.Dequeue();
                        queued -= partial.Length;
                        partialPos = 0;
                    }
                }
                int take = Math.Min(count - wrote, partial.Length - partialPos);
                Buffer.BlockCopy(partial, partialPos, buffer, offset + wrote, take);
                partialPos += take;
                wrote += take;
            }
            if (wrote == 0)
                Log("capture: Read returned 0 (EOF) — closed=" + closed + " buffers so far=" + cbCount);
            return wrote;
        }

        protected override void Dispose(bool disposing)
        {
            if (!closed)
            {
                Log("capture: dispose (delivered " + cbCount + " buffers, " + cbBytes + " bytes)");
                closed = true;
                lock (gate)
                    Monitor.PulseAll(gate);
                Program.Try(() =>
                {
                    if (h != IntPtr.Zero)
                    {
                        waveInStop(h);
                        waveInReset(h);
                    }
                });
                for (int i = 0; i < NBUF; i++)
                    Program.Try(() =>
                    {
                        if (hdrPtr[i] != IntPtr.Zero)
                            waveInUnprepareHeader(h, hdrPtr[i], hdrSize);
                    });
                Program.Try(() =>
                {
                    if (h != IntPtr.Zero)
                        waveInClose(h);
                });
                for (int i = 0; i < NBUF; i++)
                {
                    if (hdrPtr[i] != IntPtr.Zero)
                        Marshal.FreeHGlobal(hdrPtr[i]);
                    if (bufPtr[i] != IntPtr.Zero)
                        Marshal.FreeHGlobal(bufPtr[i]);
                }
                h = IntPtr.Zero;
            }
            base.Dispose(disposing);
        }

        // The speech recognizer probes the stream (Length/Seek/Position); for a live capture these must not throw,
        // or SetInputToAudioStream fails with NotSupportedException. Report an effectively endless, non-seekable stream.
        public override bool CanRead
        {
            get { return true; }
        }
        public override bool CanSeek
        {
            get { return false; }
        }
        public override bool CanWrite
        {
            get { return false; }
        }
        public override long Length
        {
            get { return long.MaxValue; }
        }
        public override long Position
        {
            get { return 0; }
            set { }
        }

        public override void Flush() { }

        public override long Seek(long o, SeekOrigin r)
        {
            return 0;
        }

        public override void SetLength(long v) { }

        public override void Write(byte[] b, int o, int c) { }
    }
}
