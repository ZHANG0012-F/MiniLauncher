using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace MiniLauncher;

/// <summary>按版本 json 的 javaVersion.component 从 Mojang 下 Java 运行时，装到 &lt;mc&gt;\runtime\&lt;component&gt;\。</summary>
internal static class JavaManager
{
    // Mojang 的 Java 运行时索引（启动器实际用的就是这份）
    private const string IndexUrl =
        "https://launchermeta.mojang.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json";

    private static readonly HttpClient Http = CreateClient();

    /// <summary>安装版本时顺手补的运行时：Java 17（gamma）和最新的 Java 25（epsilon）。
    /// 索引里目前最高就是 epsilon=25，等 Mojang 上了 26 再加一行即可。</summary>
    internal static readonly string[] Bundled =
    {
        "java-runtime-gamma",   // Java 17
        "java-runtime-epsilon"  // Java 25（Mojang 现在最高的）
    };

    /// <summary>把上面这些运行时补齐（已经装了就跳过）。</summary>
    public static void EnsureBundled(string mcDir)
    {
        foreach (var comp in Bundled)
        {
            var javaw = Path.Combine(mcDir, "runtime", comp, "bin", "javaw.exe");
            if (File.Exists(javaw))
            {
                Console.WriteLine($"Java 运行时已就绪：{comp}（Java {ProbeMajor(javaw)}）");
                continue;
            }
            Console.WriteLine();
            Console.WriteLine($"补装 Java 运行时：{comp}");
            try { Install(mcDir, comp, null); }
            catch (Exception ex) { Console.WriteLine($"补装 {comp} 失败：{ex.Message}"); }
        }
    }

    /// <summary>找一个能用的 javaw：要求的组件没有，就退到已装的更高版本 Java。</summary>
    internal static string ResolveJavaw(string mcDir, string component, int wantMajor)
    {
        var exact = Path.Combine(mcDir, "runtime", component ?? "", "bin", "javaw.exe");
        if (File.Exists(exact)) return exact;

        string best = null;
        int bestMajor = int.MinValue;
        var root = Path.Combine(mcDir, "runtime");
        if (Directory.Exists(root))
            foreach (var d in Directory.GetDirectories(root))
            {
                var javaw = Path.Combine(d, "bin", "javaw.exe");
                if (!File.Exists(javaw)) continue;
                var major = ProbeMajor(javaw);
                if (wantMajor > 0 && major < wantMajor) continue;   // 低了不行
                if (major > bestMajor) { bestMajor = major; best = javaw; }
            }
        return best;
    }

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.Add("User-Agent", "MiniLauncher/1.0");
        return c;
    }

    // ---------------- 入口 ----------------
    /// <param name="component">java-runtime-gamma 之类；auto 表示从版本 json 里读</param>
    /// <param name="versionId">component=auto 时用来定位版本 json</param>
    public static int Install(string mcDir, string component, string versionId)
    {
        var sw = Stopwatch.StartNew();

        if (string.Equals(component, "auto", StringComparison.OrdinalIgnoreCase))
        {
            component = ReadComponentFromVersion(mcDir, versionId);
            if (component == null)
            {
                Console.WriteLine("读不到版本 json 里的 javaVersion.component，直接把运行时名写进 --java-install，例如 java-runtime-gamma。");
                return 1;
            }
            Console.WriteLine($"版本 {versionId} 需要：{component}");
        }

        var platform = Environment.Is64BitOperatingSystem ? "windows-x64" : "windows-x86";

        Console.WriteLine("[1/3] 取运行时索引");
        using var index = FetchJson(IndexUrl);
        if (!index.RootElement.TryGetProperty(platform, out var plat))
        {
            Console.WriteLine($"索引里没有平台 {platform}。");
            return 1;
        }

        if (!plat.TryGetProperty(component, out var entries) || entries.GetArrayLength() == 0)
        {
            Console.WriteLine($"索引里没有 {component}。可用的有：");
            foreach (var p in plat.EnumerateObject())
                Console.WriteLine("  " + p.Name + "  " +
                                  (p.Value.GetArrayLength() > 0 && p.Value[0].TryGetProperty("version", out var v)
                                      ? v.GetProperty("name").GetString() : ""));
            return 1;
        }

        // 同一组件可能有多个版本，取第一个（最新）
        var entry = entries[0];
        var runtimeName = entry.TryGetProperty("version", out var ver) ? ver.GetProperty("name").GetString() : "?";
        var manifestUrl = entry.GetProperty("manifest").GetProperty("url").GetString();
        Console.WriteLine($"      {component}  {runtimeName}");

        var root = Path.Combine(mcDir, "runtime", component);
        Directory.CreateDirectory(root);

        Console.WriteLine("[2/3] 取运行时清单");
        using var manifest = FetchJson(manifestUrl);
        var files = manifest.RootElement.GetProperty("files");

        int total = 0;
        foreach (var f in files.EnumerateObject())
            if (f.Value.TryGetProperty("type", out var t) && t.GetString() == "file") total++;

        Console.WriteLine($"[3/3] 下载 {total} 个文件");
        var gate = new SemaphoreSlim(16);
        var tasks = new List<Task>();
        int ok = 0, skip = 0, fail = 0, done = 0;

        foreach (var f in files.EnumerateObject())
        {
            var rel = f.Value;
            if (!rel.TryGetProperty("type", out var typeEl)) continue;
            var type = typeEl.GetString();

            // 目录和链接自己建，文件走下载
            if (type == "directory" || type == "link")
            {
                var path = Path.Combine(root, f.Name.Replace('/', Path.DirectorySeparatorChar));
                try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); } catch { }
                continue;
            }
            if (type != "file") continue;

            if (!rel.TryGetProperty("downloads", out var dl) ||
                !dl.TryGetProperty("raw", out var raw) ||
                !raw.TryGetProperty("url", out var urlEl))
                continue;   // 只有 lzma 的条目跳过，客户端也能跑

            var dest = Path.Combine(root, f.Name.Replace('/', Path.DirectorySeparatorChar));
            var sha1 = raw.GetProperty("sha1").GetString();
            var size = raw.GetProperty("size").GetInt64();
            var url = urlEl.GetString();
            var executable = rel.TryGetProperty("executable", out var ex) && ex.GetBoolean();

            tasks.Add(Task.Run(async () =>
            {
                await gate.WaitAsync();
                try
                {
                    if (Valid(dest, sha1, size)) { Interlocked.Increment(ref skip); return; }
                    await DownloadAsync(url, dest, sha1, size);
                    if (executable) TrySetExec(dest);
                    Interlocked.Increment(ref ok);
                }
                catch { Interlocked.Increment(ref fail); }
                finally
                {
                    gate.Release();
                    var d = Interlocked.Increment(ref done);
                    if (d % 50 == 0) Console.WriteLine($"      {d}/{total}");
                }
            }));
        }

        Task.WaitAll(tasks.ToArray());
        Console.WriteLine($"      完成 {ok}，已存在跳过 {skip}，失败 {fail}");

        var javaw = Path.Combine(root, "bin", "javaw.exe");
        if (!File.Exists(javaw))
        {
            Console.WriteLine("没拿到 bin\\javaw.exe，安装不完整，重跑一次补齐。");
            return 1;
        }

        sw.Stop();
        Console.WriteLine();
        Console.WriteLine($"装好了：{component}（Java {ProbeMajor(javaw)}），用时 {sw.Elapsed.TotalSeconds:F1} 秒");
        Console.WriteLine($"路径：{javaw}");
        return 0;
    }

    // 从 versions\<id>\<id>.json（或父版本）里找 javaVersion.component
    internal static string ReadComponentFromVersion(string mcDir, string id)
    {
        var dir = Path.Combine(mcDir, "versions", id);
        var path = Path.Combine(dir, id + ".json");
        if (!File.Exists(path))
        {
            Console.WriteLine($"找不到 {path}，先 --install {id}。");
            return null;
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;

        if (root.TryGetProperty("javaVersion", out var jv) && jv.TryGetProperty("component", out var comp))
            return comp.GetString();

        // 继承型 json 里没有就顺着 inheritsFrom 往上找一层
        if (root.TryGetProperty("inheritsFrom", out var inh))
            return ReadComponentFromVersion(mcDir, inh.GetString());

        return null;
    }

    // ---------------- 基础工具 ----------------
    private static JsonDocument FetchJson(string url)
        => JsonDocument.Parse(Http.GetStringAsync(url).GetAwaiter().GetResult());

    private static async Task DownloadAsync(string url, string dest, string sha1, long size)
    {
        if (Valid(dest, sha1, size)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                resp.EnsureSuccessStatusCode();
                await using (var fs = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None))
                    await resp.Content.CopyToAsync(fs);

                if (!Valid(dest, sha1, size))
                    throw new InvalidDataException("sha1 校验不通过");
                return;
            }
            catch when (attempt < 3)
            {
                await Task.Delay(500 * attempt);
            }
        }
    }

    private static bool Valid(string path, string sha1, long size)
    {
        if (!File.Exists(path)) return false;
        var fi = new FileInfo(path);
        if (size > 0 && fi.Length != size) return false;
        if (string.IsNullOrEmpty(sha1)) return true;

        using var fs = File.OpenRead(path);
        using var sha = SHA1.Create();
        return Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant() == sha1.ToLowerInvariant();
    }

    // net6 没有 UnixFileMode，Windows 也不需要执行位，这里留空占位
    private static void TrySetExec(string path) { }

    private static int ProbeMajor(string javaw)
    {
        try
        {
            var dir = Path.GetDirectoryName(javaw)!;
            var java = Path.Combine(dir, "java.exe");
            var psi = new ProcessStartInfo(File.Exists(java) ? java : javaw, "-version")
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return 0;
            var text = p.StandardError.ReadToEnd() + p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            var m = System.Text.RegularExpressions.Regex.Match(text, "version \"(\\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }
        catch { return 0; }
    }
}
