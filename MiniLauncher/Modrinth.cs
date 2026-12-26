using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MiniLauncher;

internal sealed class MrProject
{
    public string Id;
    public string Title;
    public string Description;
    public string Author;
    public long Downloads;
    public string IconUrl;
    public string Type;
    public string Slug;
}

internal sealed class MrVersion
{
    public string Id;
    public string Name;
    public string VersionNumber;
    public string FileName;
    public string Url;
    public string Sha1;
    public long Size;
    public string GameVersions;
    public string Loaders;
    public string DatePublished;
}

/// <summary>Modrinth 公开 API：搜项目、取版本、下载安装。不需要 key。</summary>
internal static class Modrinth
{
    private const string Root = "https://api.modrinth.com/v2";

    private static readonly HttpClient Http = Create();

    private static HttpClient Create()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.Add("User-Agent", "MiniLauncher/1.0 (self-hosted launcher)");
        c.DefaultRequestHeaders.Add("Accept", "application/json");
        return c;
    }

    // ---------------- 搜索 ----------------
    // type: mod / resourcepack / shader ；loader 只对 mod 有意义
    public static List<MrProject> Search(string query, string type, string gameVersion, string loader, int limit = 25)
    {
        var facets = new List<string> { $"[\"project_type:{type}\"]" };
        if (!string.IsNullOrWhiteSpace(gameVersion))
            facets.Add($"[\"versions:{gameVersion.Trim()}\"]");
        if (type == "mod" && !string.IsNullOrWhiteSpace(loader))
            facets.Add($"[\"categories:{loader.Trim()}\"]");

        var facet = "[" + string.Join(",", facets) + "]";
        var url = $"{Root}/search?limit={limit}&index=relevance" +
                  $"&query={Uri.EscapeDataString(query?.Trim() ?? "")}" +
                  $"&facets={Uri.EscapeDataString(facet)}";

        using var doc = JsonDocument.Parse(Get(url));
        var list = new List<MrProject>();

        if (!doc.RootElement.TryGetProperty("hits", out var hits)) return list;
        foreach (var h in hits.EnumerateArray())
        {
            list.Add(new MrProject
            {
                Id = Str(h, "project_id"),
                Slug = Str(h, "slug"),
                Title = Str(h, "title"),
                Description = Str(h, "description"),
                Author = Str(h, "author"),
                Downloads = h.TryGetProperty("downloads", out var d) ? d.GetInt64() : 0,
                IconUrl = Str(h, "icon_url"),
                Type = Str(h, "project_type")
            });
        }
        return list;
    }

    // ---------------- 版本 ----------------
    public static List<MrVersion> Versions(string projectId, string gameVersion, string loader)
    {
        var q = new List<string>();
        if (!string.IsNullOrWhiteSpace(gameVersion))
            q.Add($"game_versions={Uri.EscapeDataString("[\"" + gameVersion.Trim() + "\"]")}");
        if (!string.IsNullOrWhiteSpace(loader))
            q.Add($"loaders={Uri.EscapeDataString("[\"" + loader.Trim() + "\"]")}");

        var url = $"{Root}/project/{projectId}/version" + (q.Count > 0 ? "?" + string.Join("&", q) : "");
        using var doc = JsonDocument.Parse(Get(url));

        var list = new List<MrVersion>();
        foreach (var v in doc.RootElement.EnumerateArray())
        {
            var files = v.TryGetProperty("files", out var f) ? f : default;
            if (files.ValueKind != JsonValueKind.Array) continue;

            JsonElement primary = default;
            foreach (var file in files.EnumerateArray())
            {
                if (primary.ValueKind == JsonValueKind.Undefined) primary = file;
                if (file.TryGetProperty("primary", out var p) && p.GetBoolean()) { primary = file; break; }
            }
            if (primary.ValueKind == JsonValueKind.Undefined) continue;

            list.Add(new MrVersion
            {
                Id = Str(v, "id"),
                Name = Str(v, "name"),
                VersionNumber = Str(v, "version_number"),
                FileName = Str(primary, "filename"),
                Url = Str(primary, "url"),
                Sha1 = primary.TryGetProperty("hashes", out var hs) ? Str(hs, "sha1") : null,
                Size = primary.TryGetProperty("size", out var sz) ? sz.GetInt64() : -1,
                GameVersions = Join(v, "game_versions"),
                Loaders = Join(v, "loaders"),
                DatePublished = Str(v, "date_published")
            });
        }
        return list;
    }

    // ---------------- 安装 ----------------
    // 返回落盘后的完整路径
    public static string Install(MrVersion ver, string targetDir, Action<string> log)
    {
        Directory.CreateDirectory(targetDir);
        var dest = Path.Combine(targetDir, ver.FileName);

        if (File.Exists(dest) && SameFile(dest, ver.Sha1, ver.Size))
        {
            log($"{ver.FileName} 已经在里面了，跳过");
            return dest;
        }

        log($"下载 {ver.FileName}（{FormatSize(ver.Size)}）");
        var tmp = dest + ".part";
        using (var resp = Http.GetAsync(ver.Url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
        {
            resp.EnsureSuccessStatusCode();
            using var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None);
            resp.Content.CopyToAsync(fs).GetAwaiter().GetResult();
        }

        if (!SameFile(tmp, ver.Sha1, ver.Size))
            throw new InvalidDataException("sha1 校验不通过，可能下载被截断");

        File.Move(tmp, dest, true);
        log("装好了：" + dest);
        return dest;
    }

    // 按项目类型决定放哪个目录
    public static string TargetDir(string mcDir, string projectType)
        => projectType switch
        {
            "resourcepack" => Path.Combine(mcDir, "resourcepacks"),
            "shader" => Path.Combine(mcDir, "shaderpacks"),
            _ => Path.Combine(mcDir, "mods")
        };

    public static string FormatSize(long bytes)
        => bytes switch
        {
            < 0 => "未知大小",
            < 1024 => bytes + " B",
            < 1024 * 1024 => (bytes / 1024.0).ToString("F0") + " KB",
            _ => (bytes / 1024.0 / 1024.0).ToString("F1") + " MB"
        };

    // ---------------- 工具 ----------------
    private static string Get(string url)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                using var resp = Http.GetAsync(url).GetAwaiter().GetResult();
                resp.EnsureSuccessStatusCode();
                return resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            }
            catch (Exception) when (attempt < 3)
            {
                Thread.Sleep(400 * attempt);
            }
        }
    }

    private static string Str(JsonElement e, string name)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) &&
           v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string Join(JsonElement e, string name)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var arr) &&
           arr.ValueKind == JsonValueKind.Array
            ? string.Join(", ", arr.EnumerateArray().Select(x => x.GetString()))
            : "";

    private static bool SameFile(string path, string sha1, long size)
    {
        if (!File.Exists(path)) return false;
        var fi = new FileInfo(path);
        if (size > 0 && fi.Length != size) return false;
        if (string.IsNullOrEmpty(sha1)) return true;

        using var fs = File.OpenRead(path);
        using var sha = SHA1.Create();
        return Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant() == sha1.ToLowerInvariant();
    }
}
