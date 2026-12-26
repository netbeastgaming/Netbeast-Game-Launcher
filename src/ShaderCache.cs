// Netbeast - shader caches: see how much space the graphics drivers' and Steam's shader caches use, and clear them
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

class ShaderCache
{
    public string Name,
        Detail;
    public List<string> Folders = new List<string>();
    public long Bytes;
    public int Files;
}

static class ShaderCaches
{
    // Every shader cache Netbeast knows about that exists on this PC, biggest first
    public static List<ShaderCache> Find(IEnumerable<Game> games)
    {
        var list = new List<ShaderCache>();
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string low = Path.Combine(Path.GetDirectoryName(local.TrimEnd('\\', '/')) ?? local, "LocalLow");
        string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Action<string, string, string[]> add = (name, detail, folders) =>
        {
            var c = new ShaderCache { Name = name, Detail = detail };
            foreach (var f in folders)
                if (Directory.Exists(f))
                    c.Folders.Add(f);
            if (c.Folders.Count > 0)
                list.Add(c);
        };
        if (!Program.Linux)
        {
            add(
                "NVIDIA DirectX cache",
                "Shaders the NVIDIA driver built for DirectX games",
                new[] { Path.Combine(local, "NVIDIA", "DXCache"), Path.Combine(low, "NVIDIA", "PerDriverVersion", "DXCache") }
            );
            add(
                "NVIDIA OpenGL / Vulkan cache",
                "Shaders the NVIDIA driver built for OpenGL and Vulkan games",
                new[]
                {
                    Path.Combine(local, "NVIDIA", "GLCache"),
                    Path.Combine(low, "NVIDIA", "PerDriverVersion", "GLCache"),
                    Path.Combine(common, "NVIDIA Corporation", "NV_Cache"),
                }
            );
            add(
                "AMD shader cache",
                "Shaders the AMD driver built for DirectX, Vulkan and OpenGL games",
                new[]
                {
                    Path.Combine(local, "AMD", "DxCache"),
                    Path.Combine(local, "AMD", "DxcCache"),
                    Path.Combine(local, "AMD", "VkCache"),
                    Path.Combine(local, "AMD", "GLCache"),
                }
            );
            add("Intel shader cache", "Shaders the Intel driver built", new[] { Path.Combine(low, "Intel", "ShaderCache") });
            add(
                "DirectX shader cache (Windows)",
                "Windows' own cache of compiled DirectX shaders",
                new[] { Path.Combine(local, "D3DSCache") }
            );
        }
        else
        {
            add(
                "Mesa shader cache",
                "Shaders built by the Mesa drivers (AMD and Intel)",
                new[] { Path.Combine(home, ".cache", "mesa_shader_cache"), Path.Combine(home, ".cache", "mesa_shader_cache_db") }
            );
            add("NVIDIA shader cache", "Shaders the NVIDIA driver built", new[] { Path.Combine(home, ".cache", "nvidia", "GLCache") });
        }
        // Steam keeps a cache per game in each library's steamapps/shadercache/<app id>
        foreach (var g in games.Where(x => x.Store == "Steam" && x.Folder != null && x.AppId != null))
        {
            var lib = Path.GetDirectoryName(Path.GetDirectoryName(g.Folder.TrimEnd('\\', '/'))); // ...\steamapps
            if (lib == null)
                continue;
            add("Steam: " + g.Name, "Steam's shader cache for this game", new[] { Path.Combine(lib, "shadercache", g.AppId) });
        }
        foreach (var c in list)
            Measure(c);
        return list.Where(c => c.Bytes > 0).OrderByDescending(c => c.Bytes).ToList();
    }

    public static void Measure(ShaderCache c)
    {
        c.Bytes = 0;
        c.Files = 0;
        foreach (var f in c.Folders)
            Program.Try(() =>
            {
                foreach (var file in new DirectoryInfo(f).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    c.Bytes += file.Length;
                    c.Files++;
                }
            });
    }

    // Deletes the cache's files (the folders stay, so drivers can refill them). Files in use are skipped.
    public static long Clear(ShaderCache c, out int skipped)
    {
        long freed = 0;
        int locked = 0;
        foreach (var f in c.Folders)
        {
            if (!Directory.Exists(f))
                continue;
            List<FileInfo> files;
            try
            {
                files = new DirectoryInfo(f).EnumerateFiles("*", SearchOption.AllDirectories).ToList();
            }
            catch
            {
                continue;
            }
            foreach (var file in files)
            {
                try
                {
                    long n = file.Length;
                    file.Delete();
                    freed += n;
                }
                catch
                {
                    locked++;
                }
            }
            // tidy empty sub-folders, keeping the cache folder itself
            Program.Try(() =>
            {
                foreach (var d in Directory.GetDirectories(f, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length))
                    Program.Try(() =>
                    {
                        if (!Directory.EnumerateFileSystemEntries(d).Any())
                            Directory.Delete(d);
                    });
            });
        }
        skipped = locked;
        return freed;
    }
}
