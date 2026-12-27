using System.Text.Json;

namespace MiniLauncher;

/// <summary>
/// 游戏目录（.minecraft）的准备逻辑：第一次启动时把官方那套目录结构一次建好，
/// 这样「安装版本」和「下载资源」可以直接往里写，用户不用自己建文件夹。
/// </summary>
internal static class GameEnv
{
    /// <summary>默认游戏目录：%APPDATA%\.minecraft（和官方启动器、PCL2 同一个）。</summary>
    public static string DefaultMcDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft");

    // 官方启动器 / PCL2 都有的目录；缺了不影响启动，但装模组、装资源时会找不到地方
    private static readonly string[] Dirs =
    {
        ".", "versions", "libraries", "assets", "assets/indexes", "assets/objects",
        "mods", "resourcepacks", "shaderpacks", "saves", "logs",
        "crash-reports", "screenshots", "config"
    };

    /// <summary>把 .minecraft 及常用子目录补齐，返回这次真正新建了哪些（相对路径）。</summary>
    public static List<string> Ensure(string mcDir)
    {
        var created = new List<string>();
        if (string.IsNullOrWhiteSpace(mcDir)) mcDir = DefaultMcDir;

        foreach (var rel in Dirs)
        {
            var p = rel == "." ? mcDir : Path.Combine(mcDir, rel);
            if (Directory.Exists(p)) continue;
            try
            {
                Directory.CreateDirectory(p);
                created.Add(rel == "." ? mcDir : rel);
            }
            catch
            {
                // 权限或路径异常，跳过；真要用的时候会再报一次
            }
        }

        // 版本目录必须有，安装器写 json 之前也依赖它
        try { Directory.CreateDirectory(Path.Combine(mcDir, "versions")); } catch { }

        // options.txt：不覆盖用户已有的设置，只在完全没有时放一份默认的
        var opt = Path.Combine(mcDir, "options.txt");
        if (!File.Exists(opt))
        {
            try
            {
                File.WriteAllText(opt,
                    "version:3955\nrenderDistance:12\nguiScale:0\nfov:0.0\nbypassupscaledepthcheck:true\n");
                created.Add("options.txt");
            }
            catch { }
        }

        // launcher_profiles.json：Forge / 整合包安装器会检查它，官方启动器也靠它记配置
        var profiles = Path.Combine(mcDir, "launcher_profiles.json");
        if (!File.Exists(profiles))
        {
            try
            {
                var doc = new
                {
                    profiles = new { },
                    settings = new { },
                    version = 3
                };
                File.WriteAllText(profiles, JsonSerializer.Serialize(doc,
                    new JsonSerializerOptions { WriteIndented = true }));
                created.Add("launcher_profiles.json");
            }
            catch { }
        }

        return created;
    }

    /// <summary>目录里已经装了哪些版本（有 &lt;id&gt;/&lt;id&gt;.json 才算）。</summary>
    public static List<string> Versions(string mcDir)
    {
        var list = new List<string>();
        var dir = Path.Combine(mcDir, "versions");
        if (!Directory.Exists(dir)) return list;
        foreach (var vd in Directory.GetDirectories(dir))
        {
            var id = Path.GetFileName(vd);
            if (File.Exists(Path.Combine(vd, id + ".json"))) list.Add(id);
        }
        list.Sort(StringComparer.OrdinalIgnoreCase);
        list.Reverse();
        return list;
    }
}
