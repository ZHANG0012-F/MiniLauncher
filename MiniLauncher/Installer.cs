using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace MiniLauncher;

/// <summary>版本清单查询与全新安装：json、client jar、libraries、（可选）assets，逐文件 sha1 校验。</summary>
internal static class Installer
{
    private const string ManifestUrl = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.Add("User-Agent", "MiniLauncher/1.0");
        return c;
    }

    // ---------------- 版本清单 ----------------
    public static void ListVersions(string keyword)
    {
        using var doc = FetchJson(ManifestUrl);
        var versions = doc.RootElement.GetProperty("versions");

        Console.WriteLine($"{"版本 id",-22}{"类型",-10}{"发布时间"}");
        int shown = 0;
        foreach (var v in versions.EnumerateArray())
        {
            var id = v.GetProperty("id").GetString();
            var type = v.GetProperty("type").GetString();
            var time = v.GetProperty("releaseTime").GetString();

            // filter 写类型名（release / snapshot）就按类型筛，写别的就当版本号关键词
            if (!string.IsNullOrEmpty(keyword))
            {
                bool byType = keyword is "release" or "snapshot" or "old_beta" or "old_alpha";
                if (byType)
                {
                    if (type != keyword) continue;
                }
                else if (!id.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            Console.WriteLine($"{id,-22}{type,-10}{time}");
            if (++shown >= 40) break;
        }
        Console.WriteLine();
        Console.WriteLine($"共显示 {shown} 条。--filter release 只看正式版，--filter 1.20 按版本号筛。");
    }

    /// <summary>清单里最新的正式版 id（.minecraft 空着时用来自动装一个能跑的版本）。</summary>
    public static string LatestRelease()
    {
        using var doc = FetchJson(ManifestUrl);
        foreach (var v in doc.RootElement.GetProperty("versions").EnumerateArray())
            if (v.GetProperty("type").GetString() == "release")
                return v.GetProperty("id").GetString();
        return null;
    }

    private static string FindVersionUrl(string id)    {
        using var doc = FetchJson(ManifestUrl);
        foreach (var v in doc.RootElement.GetProperty("versions").EnumerateArray())
            if (v.GetProperty("id").GetString() == id)
                return v.GetProperty("url").GetString();
        return null;
    }

    // ---------------- 安装 ----------------
    public static int Install(string mcDir, string id, bool withAssets)
    {
        var sw = Stopwatch.StartNew();

        var versionUrl = FindVersionUrl(id);
        if (versionUrl == null)
        {
            Console.WriteLine($"清单里没有版本 {id}，先跑 --list 看看有哪些。");
            return 1;
        }

        var versionDir = Path.Combine(mcDir, "versions", id);
        Directory.CreateDirectory(versionDir);

        // 1. 版本 json
        var jsonPath = Path.Combine(versionDir, id + ".json");
        Console.WriteLine("[1/4] 版本 json");
        Download(versionUrl, jsonPath);
        var raw = File.ReadAllText(jsonPath);

        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;

        // 2. client jar
        Console.WriteLine("[2/4] client jar");
        if (root.GetProperty("downloads").TryGetProperty("client", out var client))
            Download(client.GetProperty("url").GetString(),
                     Path.Combine(versionDir, id + ".jar"),
                     client.GetProperty("sha1").GetString(),
                     client.GetProperty("size").GetInt64());
        else
            Console.WriteLine("      这个版本没有 client jar（继承型版本），跳过。");

        // 3. libraries
        Console.WriteLine("[3/4] libraries");
        var tasks = new List<Task>();
        var gate = new SemaphoreSlim(16);
        int ok = 0, skip = 0, fail = 0;

        if (root.TryGetProperty("libraries", out var libs))
        {
            foreach (var lib in libs.EnumerateArray())
            {
                if (!Rules.Allow(lib)) continue;
                if (!lib.TryGetProperty("downloads", out var dl)) continue;

                foreach (var key in new[] { "artifact", "classifiers" })
                {
                    if (key == "artifact")
                    {
                        if (!dl.TryGetProperty("artifact", out var art)) continue;
                        Schedule(art);
                    }
                    else
                    {
                        if (!dl.TryGetProperty("classifiers", out var cls)) continue;
                        foreach (var c in cls.EnumerateObject()) Schedule(c.Value);
                    }
                }
            }
        }

        Task.WaitAll(tasks.ToArray());
        Console.WriteLine($"      完成 {ok}，已存在跳过 {skip}，失败 {fail}");

        // 4. assets
        Console.WriteLine("[4/4] assets");
        if (withAssets && root.TryGetProperty("assetIndex", out var ai) &&
            ai.TryGetProperty("url", out var aiUrl))
        {
            var indexId = ai.GetProperty("id").GetString();
            var indexPath = Path.Combine(mcDir, "assets", "indexes", indexId + ".json");
            Download(aiUrl.GetString(), indexPath, ai.TryGetProperty("sha1", out var ais) ? ais.GetString() : null);

            using var index = JsonDocument.Parse(File.ReadAllText(indexPath));
            var objects = index.RootElement.GetProperty("objects");
            Console.WriteLine($"      资源对象 {objects.EnumerateObject().Count()} 个，文件多，慢慢等");

            int n = 0;
            foreach (var obj in objects.EnumerateObject())
            {
                var hash = obj.Value.GetProperty("hash").GetString();
                var size = obj.Value.GetProperty("size").GetInt64();
                var dest = Path.Combine(mcDir, "assets", "objects", hash[..2], hash);
                n++;

                tasks.Add(Task.Run(async () =>
                {
                    await gate.WaitAsync();
                    try
                    {
                        if (Valid(dest, hash, size)) { Interlocked.Increment(ref skip); return; }
                        await DownloadAsync("https://resources.download.minecraft.net/" + hash[..2] + "/" + hash, dest, hash, size);
                        Interlocked.Increment(ref ok);
                    }
                    catch { Interlocked.Increment(ref fail); }
                    finally { gate.Release(); }
                    if (n % 200 == 0) Console.WriteLine($"      {n}/{objects.EnumerateObject().Count()}");
                }));
            }
            Task.WaitAll(tasks.ToArray());
            Console.WriteLine($"      完成 {ok}，跳过 {skip}，失败 {fail}");
        }
        else if (withAssets)
        {
            Console.WriteLine("      这个版本没有 assetIndex，跳过。");
        }
        else
        {
            Console.WriteLine("      跳过（加 --assets 才会下，约 500MB）。");
        }

        sw.Stop();
        Console.WriteLine();
        Console.WriteLine($"装好了：{id}，用时 {sw.Elapsed.TotalSeconds:F1} 秒");
        Console.WriteLine($"启动命令：MiniLauncher --version \"{id}\" --mc \"{mcDir}\"");

        // 顺手看一眼 Java：runtime 里没有对应组件就补一句
        if (root.TryGetProperty("javaVersion", out var jv) && jv.TryGetProperty("component", out var comp))
        {
            var compName = comp.GetString();
            var javaw = Path.Combine(mcDir, "runtime", compName, "bin", "javaw.exe");
            if (!File.Exists(javaw))
                Console.WriteLine($"这个版本要 Java {jv.GetProperty("majorVersion").GetInt32()}（{compName}），下面一起补。");
        }

        // Java 17 和最新版（现在索引里是 25）一起装上，省得下次再单独下
        JavaManager.EnsureBundled(mcDir);
        return 0;

        // 局部函数：排队下载一个 artifacts 条目
        void Schedule(JsonElement art)
        {
            if (!art.TryGetProperty("path", out var p) || !art.TryGetProperty("url", out var u)) return;
            var dest = Path.Combine(mcDir, "libraries", p.GetString().Replace('/', Path.DirectorySeparatorChar));
            var sha1 = art.TryGetProperty("sha1", out var s) ? s.GetString() : null;
            var size = art.TryGetProperty("size", out var sz) ? sz.GetInt64() : -1;

            tasks.Add(Task.Run(async () =>
            {
                await gate.WaitAsync();
                try
                {
                    if (Valid(dest, sha1, size)) { Interlocked.Increment(ref skip); return; }
                    await DownloadAsync(u.GetString(), dest, sha1, size);
                    Interlocked.Increment(ref ok);
                }
                catch { Interlocked.Increment(ref fail); }
                finally { gate.Release(); }
            }));
        }
    }

    // ---------------- 基础工具 ----------------
    private static JsonDocument FetchJson(string url)
    {
        var text = Http.GetStringAsync(url).GetAwaiter().GetResult();
        return JsonDocument.Parse(text);
    }

    private static void Download(string url, string dest, string sha1 = null, long size = -1)
    {
        try
        {
            DownloadAsync(url, dest, sha1, size).GetAwaiter().GetResult();
            Console.WriteLine("      ok  " + Path.GetFileName(dest));
        }
        catch (Exception ex)
        {
            Console.WriteLine("      失败 " + Path.GetFileName(dest) + "：" + ex.Message);
            throw;
        }
    }

    private static async Task DownloadAsync(string url, string dest, string sha1, long size)
    {
        if (Valid(dest, sha1, size)) return;

        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);

        // 三次重试，防止半途断流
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

    // 已存在且 sha1、大小都对，就不重复下
    private static bool Valid(string path, string sha1, long size)
    {
        if (!File.Exists(path)) return false;
        var fi = new FileInfo(path);
        if (size > 0 && fi.Length != size) return false;
        if (string.IsNullOrEmpty(sha1)) return true;

        using var fs = File.OpenRead(path);
        using var sha = SHA1.Create();
        var hash = Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant();
        return hash == sha1.ToLowerInvariant();
    }
}
