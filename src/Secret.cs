// Netbeast - keeps saved sign-ins encrypted. On Windows that's Windows' own protection for your account. Linux has nothing like it built in, so there
// Netbeast encrypts them itself, with a key kept in your desktop's keyring (GNOME Keyring, KWallet...). Without a keyring, the key is a file only you can read.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

static class Secret
{
    public static byte[] Protect(byte[] data)
    {
        return Program.Linux ? Lock(data) : ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
    }

    public static byte[] Unprotect(byte[] data)
    {
        return Program.Linux ? Unlock(data) : ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);
    }

    // ---------- Linux ----------
    // "NBS1", which key (1 the keyring's, 2 the file's), 16 random bytes, the encrypted text (AES-256), and a 32-byte check that nothing was changed
    static readonly byte[] mark = Encoding.ASCII.GetBytes("NBS1");

    static bool Ours(byte[] d)
    {
        return d != null && d.Length >= 4 + 1 + 16 + 16 + 32 && d.Take(4).SequenceEqual(mark);
    }

    static byte[] Part(byte[] key, string what)
    {
        using (var h = new HMACSHA256(key))
            return h.ComputeHash(Encoding.ASCII.GetBytes(what));
    }

    static byte[] Lock(byte[] data)
    {
        byte kind = 1;
        var key = Ring(true);
        if (key == null)
        {
            kind = 2;
            key = FileKey(true);
        }
        using (
            var aes = new RijndaelManaged
            {
                KeySize = 256,
                BlockSize = 128,
                Mode = CipherMode.CBC,
                Padding = PaddingMode.PKCS7,
                Key = Part(key, "text"),
            }
        )
        {
            aes.GenerateIV();
            byte[] text;
            using (var e = aes.CreateEncryptor())
                text = e.TransformFinalBlock(data, 0, data.Length);
            var all = mark.Concat(new[] { kind }).Concat(aes.IV).Concat(text).ToArray();
            using (var h = new HMACSHA256(Part(key, "check")))
                return all.Concat(h.ComputeHash(all)).ToArray();
        }
    }

    static byte[] Unlock(byte[] d)
    {
        if (!Ours(d))
        {
            try
            {
                return ProtectedData.Unprotect(d, null, DataProtectionScope.CurrentUser);
            }
            catch
            {
                return d;
            }
        } // from before 1.4
        var key = d[4] == 1 ? Ring(false) : FileKey(false);
        if (key == null)
            throw new CryptographicException("The keyring didn't give the key.");
        int end = d.Length - 32;
        byte[] sum;
        using (var h = new HMACSHA256(Part(key, "check")))
            sum = h.ComputeHash(d, 0, end);
        int off = 0;
        for (int i = 0; i < 32; i++)
            off |= sum[i] ^ d[end + i];
        if (off != 0)
            throw new CryptographicException("The saved sign-in was changed or belongs to another key.");
        using (
            var aes = new RijndaelManaged
            {
                KeySize = 256,
                BlockSize = 128,
                Mode = CipherMode.CBC,
                Padding = PaddingMode.PKCS7,
                Key = Part(key, "text"),
                IV = d.Skip(5).Take(16).ToArray(),
            }
        )
        using (var x = aes.CreateDecryptor())
            return x.TransformFinalBlock(d, 21, end - 21);
    }

    static readonly object gate = new object();
    static byte[] ring,
        own;
    static bool ringTried,
        ringMade;
    const string Which = "application netbeast purpose sign-ins";

    static byte[] New()
    {
        var b = new byte[32];
        using (var r = new RNGCryptoServiceProvider())
            r.GetBytes(b);
        return b;
    }

    static byte[] Read(string s)
    {
        try
        {
            var b = Convert.FromBase64String((s ?? "").Trim());
            return b.Length == 32 ? b : null;
        }
        catch
        {
            return null;
        }
    }

    // The key in the desktop's keyring, through secret-tool (part of libsecret; Netbeast's AppImage has its own). Asked once each time Netbeast runs
    static byte[] Ring(bool make)
    {
        lock (gate)
        {
            if (!ringTried)
            {
                ringTried = true;
                ring = Read(Tool("lookup " + Which, null));
            }
            if (ring != null || !make || ringMade)
                return ring;
            ringMade = true;
            var k = Convert.ToBase64String(New());
            if (Tool("store --label=\"Netbeast sign-ins\" " + Which, k) != null)
            {
                var back = Tool("lookup " + Which, null);
                if ((back ?? "").Trim() == k)
                    ring = Read(k);
            } // only when it really kept it
            return ring;
        }
    }

    static string Tool(string args, string input)
    {
        var app = Environment.GetEnvironmentVariable("APPDIR");
        var carried = string.IsNullOrEmpty(app) ? "" : Path.Combine(app, "usr/bin/secret-tool");
        foreach (var exe in new[] { "secret-tool", carried })
        {
            if (exe == "")
                continue;
            try
            {
                using (
                    var p = Process.Start(
                        new ProcessStartInfo(exe, args)
                        {
                            UseShellExecute = false,
                            RedirectStandardInput = true,
                            RedirectStandardOutput = true,
                            RedirectStandardError = true,
                        }
                    )
                )
                {
                    p.ErrorDataReceived += delegate { };
                    p.BeginErrorReadLine();
                    if (input != null)
                        p.StandardInput.Write(input);
                    p.StandardInput.Close();
                    var sb = new StringBuilder();
                    p.OutputDataReceived += (o, e) =>
                    {
                        if (e.Data != null)
                            lock (sb)
                                sb.Append(e.Data);
                    };
                    p.BeginOutputReadLine();
                    if (!p.WaitForExit(30000))
                    {
                        Program.Try(p.Kill);
                        return null;
                    } // (a locked keyring asks for its password first)
                    p.WaitForExit();
                    lock (sb)
                        return p.ExitCode == 0 ? sb.ToString() : null;
                }
            }
            catch { } // that one isn't there
        }
        return null;
    }

    // Kept apart from the settings, so a copy of the settings folder doesn't have the key in it
    static string KeyFile
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "netbeast", "sign-ins.key"); }
    }

    static byte[] FileKey(bool make)
    {
        lock (gate)
        {
            if (own != null)
                return own;
            Program.Try(() =>
            {
                if (File.Exists(KeyFile))
                    own = Read(File.ReadAllText(KeyFile));
            });
            if (own != null || !make)
                return own;
            var k = New();
            Directory.CreateDirectory(Path.GetDirectoryName(KeyFile));
            File.WriteAllText(KeyFile, "");
            OnlyMe(KeyFile, false);
            File.WriteAllText(KeyFile, Convert.ToBase64String(k));
            return own = k;
        }
    }

    [DllImport("libc", SetLastError = true)]
    static extern int chmod(string path, uint mode);

    static void OnlyMe(string path, bool folder)
    {
        Program.Try(() => chmod(path, folder ? 448u : 384u));
    } // rwx------ or rw-------

    // At start on Linux: Netbeast's folder is for you alone, and sign-ins saved before 1.4 are encrypted now
    public static void Tidy()
    {
        if (!Program.Linux)
            return;
        OnlyMe(Program.DataDir, true);
        foreach (
            var f in new[]
            {
                "epic-account.dat",
                "gog-account.dat",
                "steam-key.dat",
                "igdb-keys.dat",
                "twitch-stream.dat",
                "stream-accounts.dat",
            }
        )
            Program.Try(() =>
            {
                var path = Path.Combine(Program.DataDir, f);
                if (!File.Exists(path))
                    return;
                OnlyMe(path, false);
                var d = File.ReadAllBytes(path);
                if (d.Length == 0 || Ours(d))
                    return;
                var plain = Unlock(d);
                var safe = Lock(plain);
                if (!Unlock(safe).SequenceEqual(plain))
                    return;
                File.WriteAllBytes(path + ".new", safe);
                OnlyMe(path + ".new", false);
                File.Delete(path);
                File.Move(path + ".new", path);
            });
    }
}
