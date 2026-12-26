// Netbeast - unpacks LZMA data (.xz, or the older .lzma), the way Amazon packs its file lists. Written from the format's public description.
using System;
using System.IO;

class Lzma
{
    public static byte[] Unpack(byte[] b, int most)
    {
        try
        {
            if (b.Length >= 32 && b[0] == 0xFD && b[1] == '7' && b[2] == 'z' && b[3] == 'X' && b[4] == 'Z' && b[5] == 0)
                return Xz(b, most);
            if (b.Length < 18)
                throw new InvalidDataException();
            var u = new Lzma(b, 13, most);
            u.Props(b[0]);
            long size = BitConverter.ToInt64(b, 5);
            if (size > most)
                throw new InvalidDataException();
            u.Begin(b.Length - 13);
            u.Run(size < 0 ? long.MaxValue : size, size < 0);
            return u.Out();
        }
        catch (IndexOutOfRangeException)
        {
            throw new InvalidDataException("cut short");
        }
    }

    static long Num(byte[] b, ref int p)
    {
        long v = 0;
        for (int s = 0; s < 63; s += 7)
        {
            var x = b[p++];
            v |= (long)(x & 127) << s;
            if ((x & 128) == 0)
                break;
        }
        return v;
    }

    static byte[] Xz(byte[] b, int most)
    {
        int[] sizes = { 0, 4, 4, 4, 8, 8, 8, 16, 16, 16, 32, 32, 32, 64, 64, 64 };
        int check = sizes[b[7] & 15],
            p = 12;
        var all = new MemoryStream();
        while (b[p] != 0)
        { // (0: the index, everything's been read)
            int start = p,
                head = (b[p] + 1) * 4,
                flags = b[p + 1];
            p += 2;
            if ((flags & 0x40) != 0)
                Num(b, ref p);
            if ((flags & 0x80) != 0)
                Num(b, ref p);
            if ((flags & 3) != 0 || Num(b, ref p) != 0x21)
                throw new NotSupportedException("packed in a way Netbeast doesn't know");
            p = start + head;
            int data = p;
            var u = new Lzma(b, p, most - (int)all.Length);
            u.Chunks();
            p = u.at;
            while ((p - data) % 4 != 0)
                p++;
            p += check;
            var o = u.Out();
            all.Write(o, 0, o.Length);
        }
        return all.ToArray();
    }

    readonly byte[] b;
    int at,
        end;
    byte[] o = new byte[65536];
    int n,
        floor;
    readonly int most; // floor: where the dictionary begins
    uint range,
        code;
    int lc,
        lp,
        pb,
        state;
    int r0,
        r1,
        r2,
        r3;
    ushort[] match,
        rep,
        repG0,
        repG1,
        repG2,
        rep0Long,
        literal,
        special = new ushort[115],
        align = new ushort[16];
    ushort[][] slot;
    Len lens,
        repLens;

    class Len
    {
        public ushort Choice = 1024,
            Choice2 = 1024;
        public ushort[] Low = Fresh(16 << 3),
            Mid = Fresh(16 << 3),
            High = Fresh(256);
    }

    static ushort[] Fresh(int n)
    {
        var a = new ushort[n];
        for (int i = 0; i < n; i++)
            a[i] = 1024;
        return a;
    }

    Lzma(byte[] data, int from, int most)
    {
        b = data;
        at = from;
        this.most = most;
    }

    byte[] Out()
    {
        var x = new byte[n];
        Buffer.BlockCopy(o, 0, x, 0, n);
        return x;
    }

    void Props(int d)
    {
        if (d >= 225)
            throw new InvalidDataException();
        lc = d % 9;
        d /= 9;
        lp = d % 5;
        pb = d / 5;
        Reset();
    }

    void Reset()
    {
        state = r0 = r1 = r2 = r3 = 0;
        match = Fresh(192);
        rep = Fresh(12);
        repG0 = Fresh(12);
        repG1 = Fresh(12);
        repG2 = Fresh(12);
        rep0Long = Fresh(192);
        literal = Fresh(0x300 << (lc + lp));
        special = Fresh(115);
        align = Fresh(16);
        slot = new[] { Fresh(64), Fresh(64), Fresh(64), Fresh(64) };
        lens = new Len();
        repLens = new Len();
    }

    void Begin(int length)
    {
        end = at + length;
        if (b[at] != 0)
            throw new InvalidDataException();
        range = 0xFFFFFFFF;
        code = 0;
        at++;
        for (int i = 0; i < 4; i++)
            code = code << 8 | b[at++];
    }

    void Chunks()
    {
        for (bool first = true; ; first = false)
        {
            int c = b[at++];
            if (c == 0)
                return;
            if (first && c != 1 && c < 0xE0)
                throw new InvalidDataException();
            if (c < 0x80)
            {
                if (c > 2)
                    throw new InvalidDataException();
                int size = (b[at] << 8 | b[at + 1]) + 1;
                at += 2;
                if (c == 1)
                    floor = n;
                for (int i = 0; i < size; i++)
                    Put(b[at++]);
                continue;
            }
            int want = ((c & 31) << 16 | b[at] << 8 | b[at + 1]) + 1,
                packed = (b[at + 2] << 8 | b[at + 3]) + 1,
                reset = c >> 5 & 3;
            at += 4;
            if (reset == 3)
                floor = n;
            if (reset >= 2)
                Props(b[at++]);
            else if (reset == 1)
                Reset();
            int next = at + packed;
            Begin(packed);
            Run(want, false);
            at = next;
        }
    }

    void Put(byte x)
    {
        if (n >= most)
            throw new InvalidDataException("too big");
        if (n == o.Length)
            Array.Resize(ref o, (int)Math.Min((long)most, n * 2L));
        o[n++] = x;
    }

    int Bit(ref ushort p)
    {
        if (range < 0x1000000)
        {
            if (at >= end)
                throw new InvalidDataException("cut short");
            range <<= 8;
            code = code << 8 | b[at++];
        }
        uint bound = (range >> 11) * p;
        if (code < bound)
        {
            range = bound;
            p += (ushort)(2048 - p >> 5);
            return 0;
        }
        range -= bound;
        code -= bound;
        p -= (ushort)(p >> 5);
        return 1;
    }

    int Tree(ushort[] a, int from, int bits)
    {
        int m = 1;
        for (int i = 0; i < bits; i++)
            m = m << 1 | Bit(ref a[from + m]);
        return m - (1 << bits);
    }

    int Back(ushort[] a, int from, int bits)
    {
        int m = 1,
            v = 0;
        for (int i = 0; i < bits; i++)
        {
            int x = Bit(ref a[from + m]);
            m = m << 1 | x;
            v |= x << i;
        }
        return v;
    }

    int Direct(int bits)
    {
        int v = 0;
        while (bits-- > 0)
        {
            if (range < 0x1000000)
            {
                if (at >= end)
                    throw new InvalidDataException("cut short");
                range <<= 8;
                code = code << 8 | b[at++];
            }
            range >>= 1;
            int x = code >= range ? 1 : 0;
            if (x == 1)
                code -= range;
            v = v << 1 | x;
        }
        return v;
    }

    int Length(Len l, int pos)
    {
        return Bit(ref l.Choice) == 0 ? Tree(l.Low, pos << 3, 3)
            : Bit(ref l.Choice2) == 0 ? 8 + Tree(l.Mid, pos << 3, 3)
            : 16 + Tree(l.High, 0, 8);
    }

    void Run(long want, bool marked)
    {
        long left = want;
        while (left > 0)
        {
            int pos = n - floor & (1 << pb) - 1,
                s = state << 4 | pos;
            if (Bit(ref match[s]) == 0)
            { // one byte
                int before = n > floor ? o[n - 1] : 0,
                    t = 0x300 * (((n - floor & (1 << lp) - 1) << lc) + (before >> 8 - lc)),
                    m = 1;
                if (state >= 7)
                {
                    int old = o[n - r0 - 1];
                    do
                    {
                        int hi = old >> 7 & 1;
                        old <<= 1;
                        int x = Bit(ref literal[t + (1 + hi << 8) + m]);
                        m = m << 1 | x;
                        if (x != hi)
                            break;
                    } while (m < 0x100);
                }
                while (m < 0x100)
                    m = m << 1 | Bit(ref literal[t + m]);
                Put((byte)m);
                left--;
                state =
                    state < 4 ? 0
                    : state < 10 ? state - 3
                    : state - 6;
                continue;
            }
            int len;
            if (Bit(ref rep[state]) == 1)
            { // something from one of the last four places
                if (n == floor)
                    throw new InvalidDataException();
                if (Bit(ref repG0[state]) == 0)
                {
                    if (Bit(ref rep0Long[s]) == 0)
                    {
                        state = state < 7 ? 9 : 11;
                        if (r0 >= n - floor)
                            throw new InvalidDataException();
                        Put(o[n - r0 - 1]);
                        left--;
                        continue;
                    }
                }
                else
                {
                    int d;
                    if (Bit(ref repG1[state]) == 0)
                        d = r1;
                    else
                    {
                        if (Bit(ref repG2[state]) == 0)
                            d = r2;
                        else
                        {
                            d = r3;
                            r3 = r2;
                        }
                        r2 = r1;
                    }
                    r1 = r0;
                    r0 = d;
                }
                len = Length(repLens, pos);
                state = state < 7 ? 8 : 11;
            }
            else
            { // something from a new place
                r3 = r2;
                r2 = r1;
                r1 = r0;
                len = Length(lens, pos);
                state = state < 7 ? 7 : 10;
                int k = Tree(slot[Math.Min(len, 3)], 0, 6);
                if (k < 4)
                    r0 = k;
                else
                {
                    int bits = (k >> 1) - 1;
                    uint d = (uint)(2 | k & 1) << bits;
                    if (k < 14)
                        d += (uint)Back(special, (int)d - k, bits);
                    else
                    {
                        d += (uint)Direct(bits - 4) << 4;
                        d += (uint)Back(align, 0, 4);
                    }
                    if (d == 0xFFFFFFFF)
                    {
                        if (marked)
                            return;
                        throw new InvalidDataException();
                    }
                    if (d > int.MaxValue)
                        throw new InvalidDataException();
                    r0 = (int)d;
                }
            }
            len += 2;
            if (r0 >= n - floor || len > left)
                throw new InvalidDataException();
            for (int i = 0; i < len; i++)
                Put(o[n - r0 - 1]);
            left -= len;
        }
    }
}
