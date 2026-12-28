// Netbeast - what's using the memory: the biggest programs and Netbeast's own share (the app and the web pages it shows), in the same numbers
// as Task Manager's Memory column. Shown when the mouse is over RAM; noted in memory.log every 10 minutes (on this PC only, for finding problems).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading;

static class MemoryUse
{
    public class Proc
    {
        public int Id,
            Parent;
        public string Name;
        public long Bytes,
            Busy; // processor time so far, in Windows' ten-millionths of a second
    }

    public class Row
    {
        public string Name;
        public long Bytes;
        public bool Ours;
    }

    // The web pages Netbeast has open: name -> the browser process behind each. The rest of its processes are that one's children.
    static readonly Dictionary<string, int> pages = new Dictionary<string, int>();

    public static void PageOpened(string name, uint browser)
    {
        lock (pages)
            pages[name] = (int)browser;
    }

    public static void PageClosed(string name)
    {
        lock (pages)
            pages.Remove(name);
    }

    [DllImport("ntdll.dll")]
    static extern int NtQuerySystemInformation(int kind, IntPtr buffer, int size, out int needed);

    // Every process with its private working set. Asked of Windows in one go, so protected games are counted too.
    static List<Proc> Processes()
    {
        var list = new List<Proc>();
        if (Program.Linux || IntPtr.Size != 8)
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    list.Add(
                        new Proc
                        {
                            Id = p.Id,
                            Name = p.ProcessName,
                            Bytes = p.WorkingSet64,
                        }
                    );
                }
                catch { }
                p.Dispose();
            }
            return list;
        }
        int size = 1 << 20;
        for (int go = 0; go < 6; go++)
        {
            var buf = Marshal.AllocHGlobal(size);
            try
            {
                int needed;
                int r = NtQuerySystemInformation(5, buf, size, out needed);
                if (r == unchecked((int)0xC0000004))
                {
                    size = Math.Max(size * 2, needed + (1 << 16));
                    continue;
                } // more processes than fit
                if (r != 0)
                    return list;
                for (long at = 0; ; )
                {
                    var e = new IntPtr(buf.ToInt64() + at);
                    int len = Marshal.ReadInt16(e, 56) & 0xFFFF;
                    var name = Marshal.ReadIntPtr(e, 64);
                    list.Add(
                        new Proc
                        {
                            Bytes = Marshal.ReadInt64(e, 8),
                            Busy = Marshal.ReadInt64(e, 40) + Marshal.ReadInt64(e, 48),
                            Id = (int)Marshal.ReadInt64(e, 80),
                            Parent = (int)Marshal.ReadInt64(e, 88),
                            Name = len == 0 || name == IntPtr.Zero ? "" : Marshal.PtrToStringUni(name, len / 2),
                        }
                    );
                    int next = Marshal.ReadInt32(e, 0);
                    if (next == 0)
                        return list;
                    at += next;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }
        return list;
    }

    // Processor seconds so far of the browser behind one of Netbeast's pages, with its helpers. -1: not known
    public static double PageSeconds(string page)
    {
        int b;
        lock (pages)
            if (!pages.TryGetValue(page, out b))
                return -1;
        if (Program.Linux || IntPtr.Size != 8)
            return -1;
        return PageSeconds(Processes(), b);
    }

    internal static double PageSeconds(List<Proc> all, int browser)
    {
        return all.Where(p => p.Id == browser || p.Parent == browser).Sum(p => p.Busy) / 1e7;
    }

    // Added up per program, biggest first. Netbeast and its pages are rows of their own.
    public static List<Row> Rows()
    {
        Dictionary<string, int> mine;
        lock (pages)
            mine = new Dictionary<string, int>(pages);
        return Rows(Processes(), Process.GetCurrentProcess().Id, mine);
    }

    internal static List<Row> Rows(List<Proc> all, int self, Dictionary<string, int> mine)
    {
        var rows = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in all)
        {
            if (p.Id == 0)
                continue;
            string name = null;
            bool ours = p.Id == self;
            if (ours)
                name = "Netbeast";
            else
            { // pages that share a browser are one row
                int b = mine.Values.FirstOrDefault(v => p.Id == v || p.Parent == v);
                if (b != 0)
                {
                    name =
                        string.Join(" + ", mine.Where(kv => kv.Value == b).Select(kv => kv.Key).OrderBy(k => k).ToArray())
                        + " (in Netbeast)";
                    ours = true;
                }
            }
            if (name == null)
            {
                name = p.Name;
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    name = name.Substring(0, name.Length - 4);
            }
            Row r;
            if (!rows.TryGetValue(name, out r))
                rows[name] = r = new Row { Name = name, Ours = ours };
            r.Bytes += p.Bytes;
        }
        return rows.Values.OrderByDescending(r => r.Bytes).ToList();
    }

    public static string Text()
    {
        var rows = Rows();
        if (rows.Count == 0)
            return "";
        Func<Row, string> line = r => r.Name + "  \u2014  " + Storage.Size(r.Bytes);
        return "Using the most memory:\n"
            + string.Join("\n", rows.Where(r => !r.Ours).Take(5).Select(line).ToArray())
            + "\n\nNetbeast:  "
            + Storage.Size(rows.Where(r => r.Ours).Sum(r => r.Bytes))
            + " in all\n"
            + string.Join("\n", Plain(rows).Select(line).ToArray());
    }

    // On screen, the pages (Spotify, Discord, Steam chat) are one row; memory.log says which ones they are
    internal static List<Row> Plain(List<Row> rows)
    {
        var app = rows.Where(r => r.Ours && r.Name == "Netbeast").ToList();
        long rest = rows.Where(r => r.Ours && r.Name != "Netbeast").Sum(r => r.Bytes);
        if (rest > 0)
            app.Add(
                new Row
                {
                    Name = "External plugins",
                    Bytes = rest,
                    Ours = true,
                }
            );
        return app;
    }

    static Timer note;

    public static void Start()
    {
        if (!Program.Linux && note == null)
            note = new Timer(
                delegate
                {
                    Program.Try(Note);
                },
                null,
                120000,
                600000
            );
    }

    static void Note()
    {
        var f = Path.Combine(Program.DataDir, "memory.log");
        var rows = Rows();
        if (rows.Count == 0)
            return;
        var m = new Native.MemoryStatus();
        Native.GlobalMemoryStatusEx(m);
        Func<IEnumerable<Row>, string> list = q => string.Join(", ", q.Select(r => r.Name + " " + Storage.Size(r.Bytes)).ToArray());
        var line =
            DateTime.Now.ToString("MM-dd HH:mm")
            + "  RAM "
            + m.Load
            + "%  | "
            + list(rows.Where(r => r.Ours))
            + "  | managed "
            + Storage.Size(GC.GetTotalMemory(false))
            + "  | "
            + list(rows.Where(r => !r.Ours).Take(6));
        var had = File.Exists(f) ? File.ReadAllLines(f) : new string[0];
        File.WriteAllLines(f, had.Skip(Math.Max(0, had.Length - 299)).Concat(new[] { line }).ToArray());
    }

    // Hands memory that's no longer needed back to Windows (after the library has loaded, or a big list was read)
    public static void Tidy()
    {
        Program.Try(() =>
        {
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        });
    }
}
