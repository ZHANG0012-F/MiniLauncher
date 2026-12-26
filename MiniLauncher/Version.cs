using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

namespace MiniLauncher;

// ============ 规则判定 ============
internal static class Rules
{
    public const string OsName = "windows";
    public const string OsArch = "x86_64";   // 64 位系统固定写这个

    // rules 全为空 → 允许；否则按顺序匹配，最后匹配者胜出
    public static bool Allow(JsonElement lib)
    {
        if (lib.ValueKind != JsonValueKind.Object || !lib.TryGetProperty("rules", out var rules))
            return true;

        bool allowed = false;
        foreach (var r in rules.EnumerateArray())
        {
            if (!Match(r)) continue;
            var action = r.TryGetProperty("action", out var a) ? a.GetString() : "allow";
            allowed = action != "disallow";
        }
        return allowed;
    }

    private static bool Match(JsonElement rule)
    {
        if (rule.TryGetProperty("os", out var os))
        {
            if (os.TryGetProperty("name", out var n) && n.GetString() != OsName) return false;
            if (os.TryGetProperty("arch", out var arch) && arch.GetString() != OsArch) return false;
            // os.version 只影响老版本 XP 规则，这里忽略
        }
        if (rule.TryGetProperty("features", out var feats))
        {
            foreach (var f in feats.EnumerateObject())
                if (f.Value.GetBoolean()) return false;   // 演示模式、自定义分辨率等一律视为不启用
        }
        return true;
    }
}

// ============ 版本 json ============
internal static class VersionLoader
{
    // 沿 inheritsFrom 链把父版本合并进来：父在前，子在后
    public static JsonObjectModel Load(string mcDir, string versionId)
    {
        var chain = new List<JsonElement>();
        var id = versionId;

        while (!string.IsNullOrEmpty(id))
        {
            var file = Path.Combine(mcDir, "versions", id, id + ".json");
            if (!File.Exists(file))
                throw new FileNotFoundException($"找不到版本 json：{file}");

            var doc = JsonDocument.Parse(File.ReadAllText(file));
            chain.Insert(0, doc.RootElement.Clone());

            id = chain[0].TryGetProperty("inheritsFrom", out var inh) ? inh.GetString() : null;
        }

        var model = new JsonObjectModel();
        foreach (var v in chain) model.Merge(v);
        model.VersionId = versionId;
        return model;
    }
}

internal sealed class LibEntry
{
    public string Name;
    public string RelPath;     // libraries 下的相对路径
    public string Url;
    public string Sha1;
    public string NativesKey;  // 非空表示这是 natives 包，键名如 1.20.1-natives
}

internal sealed class JsonObjectModel
{
    public string VersionId;
    public string MainClass;
    public string AssetIndex;
    public string ClientJarUrl;
    public int JavaMajor = 17;
    public readonly List<LibEntry> Libraries = new();
    public readonly List<JsonElement> JvmArgs = new();
    public readonly List<JsonElement> GameArgs = new();
    public string LegacyArgs;

    public void Merge(JsonElement v)
    {
        if (v.TryGetProperty("mainClass", out var mc)) MainClass = mc.GetString();
        if (v.TryGetProperty("assetIndex", out var ai) && ai.TryGetProperty("id", out var aid))
            AssetIndex = aid.GetString();
        else if (v.TryGetProperty("assets", out var a0) && a0.ValueKind == JsonValueKind.String)
            AssetIndex ??= a0.GetString();
        if (v.TryGetProperty("downloads", out var dl) && dl.TryGetProperty("client", out var cl) &&
            cl.TryGetProperty("url", out var u))
            ClientJarUrl = u.GetString();
        if (v.TryGetProperty("javaVersion", out var jv) && jv.TryGetProperty("majorVersion", out var mj))
            JavaMajor = mj.GetInt32();

        if (v.TryGetProperty("libraries", out var libs))
            foreach (var l in libs.EnumerateArray())
            {
                if (!Rules.Allow(l)) continue;
                var e = ParseLib(l);
                if (e == null) continue;
                // 同名库子版本覆盖父版本
                Libraries.RemoveAll(x => x.Name == e.Name);
                Libraries.Add(e);
            }

        if (v.TryGetProperty("arguments", out var args))
        {
            if (args.TryGetProperty("jvm", out var j)) JvmArgs.AddRange(j.EnumerateArray().Select(x => x.Clone()));
            if (args.TryGetProperty("game", out var g)) GameArgs.AddRange(g.EnumerateArray().Select(x => x.Clone()));
        }
        if (v.TryGetProperty("minecraftArguments", out var legacy))
            LegacyArgs = legacy.GetString();
    }

    private static LibEntry ParseLib(JsonElement l)
    {
        var name = l.GetProperty("name").GetString();
        if (!l.TryGetProperty("downloads", out var d)) return null;

        if (d.TryGetProperty("artifact", out var art) && art.TryGetProperty("path", out var p))
            return new LibEntry
            {
                Name = name,
                RelPath = p.GetString(),
                Url = art.TryGetProperty("url", out var au) ? au.GetString() : null,
                Sha1 = art.TryGetProperty("sha1", out var s) ? s.GetString() : null
            };

        // 老版本 natives：classifiers 里挑 windows 那个
        if (d.TryGetProperty("classifiers", out var cls) && l.TryGetProperty("natives", out var nat) &&
            nat.TryGetProperty("windows", out var win))
        {
            var key = win.GetString().Replace("${arch}", "64");
            if (cls.TryGetProperty(key, out var c) && c.TryGetProperty("path", out var cp))
                return new LibEntry
                {
                    Name = name,
                    RelPath = cp.GetString(),
                    Url = c.TryGetProperty("url", out var cu) ? cu.GetString() : null,
                    Sha1 = c.TryGetProperty("sha1", out var cs) ? cs.GetString() : null,
                    NativesKey = Path.GetFileNameWithoutExtension(cp.GetString())
                };
        }
        return null;
    }
}
