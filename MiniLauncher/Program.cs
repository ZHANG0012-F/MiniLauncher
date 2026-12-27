using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MiniLauncher;

internal static class Program
{
    // WinExe 默认没有控制台，命令行模式下挂到父进程的控制台上，输出照常能看到
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int pid);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint GetConsoleOutputCP();
    private const int AttachParentProcess = -1;

    private static void AttachConsoleIfNeeded()
    {
        try
        {
            if (!AttachConsole(AttachParentProcess)) return;
            // 跟着控制台当前代码页走，cmd 里（936）和 Windows Terminal 里（65001）都不乱码
            try
            {
                var cp = (int)GetConsoleOutputCP();
                Console.OutputEncoding = System.Text.Encoding.GetEncoding(cp > 0 ? cp : 936);
            }
            catch { }
            var stdout = Console.OpenStandardOutput();
            var writer = new StreamWriter(stdout) { AutoFlush = true };
            Console.SetOut(writer);
            var stderr = Console.OpenStandardError();
            Console.SetError(new StreamWriter(stderr) { AutoFlush = true });
        }
        catch { }
    }

    private static int Main(string[] args)
    {
        if (args.Length > 0) AttachConsoleIfNeeded();

        var opt = new Options();

        // 自测用：把界面渲染成图片，便于在无显示器环境里检查排版
        if (args.Length >= 2 && args[0] == "--shot")
        {
            var page = args.Length >= 3 ? int.Parse(args[2]) : 0;
            Ui.Shot(opt.McDir, opt.Player, args[1], page);
            return 0;
        }

        if (args.Length == 0) { Ui.Run(opt.McDir, opt.Player); return 0; }

        if (!opt.Parse(args)) { opt.PrintHelp(); return 1; }

        if (opt.Gui) { Ui.Run(opt.McDir, opt.Player); return 0; }

        // 安装与查询这两条分支不启动游戏
        if (opt.ListMode)
        {
            Installer.ListVersions(opt.Filter);
            return 0;
        }
        if (opt.Install != null)
            return Installer.Install(opt.McDir, opt.Install, opt.WithAssets);
        if (opt.JavaInstall != null)
            return JavaManager.Install(opt.McDir, opt.JavaInstall, opt.Version);
        if (opt.Login)
            return Auth.Login(opt.ClientId);

        try
        {
            // 有存好的正版账号就用它，过期自动续；没有就退回离线模式
            opt.Account = Auth.EnsureFresh(Auth.Load());

            var model = VersionLoader.Load(opt.McDir, opt.Version);
            var cmd = BuildCommand(model, opt);

            var javaMajor = GetJavaMajor(cmd.FileName);
            if (javaMajor > 0 && javaMajor < model.JavaMajor)
            {
                // 低版本是真跑不起来，提示换；高版本直接放行
                Console.WriteLine($"注意：这个版本要求 Java {model.JavaMajor} 起，当前是 Java {javaMajor}（{cmd.FileName}），跑不起来。");
                Console.WriteLine("      用 --java 指定一个更高的 javaw.exe，或先 --java-install。");
                Console.WriteLine();
            }
            else if (javaMajor > model.JavaMajor && javaMajor > 0)
            {
                Console.WriteLine($"用 Java {javaMajor} 跑（版本要求 {model.JavaMajor}，高版本可以用）。\n");
            }

            if (opt.DryRun)
            {
                Console.WriteLine("=== 启动命令（预览，不实际启动）===");
                Console.WriteLine(cmd.FileName);
                foreach (var a in cmd.ArgumentList) Console.WriteLine("  " + (a.Length > 160 ? a[..160] + " ..." : a));
                Console.WriteLine();
                Console.WriteLine($"类路径条目 {model.Libraries.Count(x => x.NativesKey == null)} 个，缺失 " +
                                  $"{model.Libraries.Where(x => x.NativesKey == null).Count(x => !File.Exists(Path.Combine(opt.McDir, "libraries", x.RelPath)))} 个");
                return 0;
            }

            Console.WriteLine($"启动 {model.VersionId}，玩家 {opt.Player} ...");
            var psi = new ProcessStartInfo(cmd.FileName)
            {
                WorkingDirectory = opt.GameDir,
                UseShellExecute = false
            };
            foreach (var a in cmd.ArgumentList) psi.ArgumentList.Add(a);

            var p = Process.Start(psi);
            if (p == null) { Console.WriteLine("进程没有起来，检查 java 路径。"); return 2; }
            Console.WriteLine($"已拉起 java，PID {p.Id}。关闭这个窗口不会结束游戏。");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("启动失败：" + ex.Message);
            return 3;
        }
    }

    internal sealed record LaunchCmd(string FileName, List<string> ArgumentList);

    internal static LaunchCmd BuildCommand(JsonObjectModel m, Options opt)
    {
        var nativesDir = Path.Combine(opt.McDir, "versions", m.VersionId, m.VersionId + "-natives");
        Directory.CreateDirectory(nativesDir);
        var assetsDir = Path.Combine(opt.McDir, "assets");
        var libDir = Path.Combine(opt.McDir, "libraries");

        // 1. 解压 natives
        foreach (var lib in m.Libraries.Where(x => x.NativesKey != null))
        {
            var jar = Path.Combine(libDir, lib.RelPath);
            if (File.Exists(jar)) ExtractNatives(jar, nativesDir);
        }

        // 2. 拼 classpath：先所有普通库，再把版本主 jar 放在最前
        var jarPaths = new List<string>();
        var clientJar = Path.Combine(opt.McDir, "versions", m.VersionId, m.VersionId + ".jar");
        if (File.Exists(clientJar)) jarPaths.Add(clientJar);
        foreach (var lib in m.Libraries.Where(x => x.NativesKey == null))
        {
            var p = Path.Combine(libDir, lib.RelPath);
            if (File.Exists(p)) jarPaths.Add(p);
        }
        var classpath = string.Join(Path.PathSeparator, jarPaths);

        // 3. 占位符
        var acc = opt.Account;
        var uuid = acc?.Uuid ?? OfflineUuid(opt.Player);
        var map = new Dictionary<string, string>
        {
            ["auth_player_name"] = acc?.Name ?? opt.Player,
            ["version_name"] = m.VersionId,
            ["game_directory"] = opt.GameDir,
            ["assets_root"] = assetsDir,
            ["assets_index_name"] = m.AssetIndex ?? "legacy",
            ["auth_uuid"] = acc?.Uuid ?? OfflineUuid(opt.Player),
            ["auth_access_token"] = acc?.AccessToken ?? "0",
            ["user_type"] = acc == null ? "legacy" : acc.Kind == "littleskin" ? "mojang" : "msa",
            ["version_type"] = "release",
            ["natives_directory"] = nativesDir,
            ["launcher_name"] = "MiniLauncher",
            ["launcher_version"] = "1.0",
            ["classpath"] = classpath,
            ["library_directory"] = libDir,
            ["classpath_separator"] = Path.PathSeparator.ToString(),
            ["clientid"] = "0",
            ["auth_xuid"] = "0",
            ["user_properties"] = "{}",
            ["resolution_width"] = "854",
            ["resolution_height"] = "480",
        };

        var list = new List<string> { "-Xmx" + opt.MaxMem + "M", "-Xms" + Math.Min(opt.MaxMem, 512) + "M" };

        // 外置登录：挂 authlib-injector，皮肤和验证都走 LittleSkin
        if (acc?.Kind == "littleskin")
        {
            try
            {
                var jar = LittleSkin.EnsureInjector(opt.McDir, s => Console.WriteLine(s));
                list.Insert(0, $"-javaagent:{jar}={LittleSkin.ApiRoot}");
            }
            catch (Exception ex)
            {
                Console.WriteLine("authlib-injector 准备失败：" + ex.Message);
            }
        }

        // 4. jvm 参数
        foreach (var a in ExpandArgs(m.JvmArgs, map)) list.Add(a);

        // 5. mainClass
        list.Add(m.MainClass ?? "net.minecraft.client.main.Main");

        // 6. game 参数
        if (m.GameArgs.Count > 0)
            foreach (var a in ExpandArgs(m.GameArgs, map)) list.Add(a);
        else if (!string.IsNullOrWhiteSpace(m.LegacyArgs))
            foreach (var a in ExpandLegacy(m.LegacyArgs, map)) list.Add(a);

        return new LaunchCmd(ResolveJava(opt, m), list);
    }

    // 支持 ["字符串"] 和 [{"rules":[...],"value":"字符串或数组"}] 两种形态
    private static IEnumerable<string> ExpandArgs(List<JsonElement> src, Dictionary<string, string> map)
    {
        foreach (var item in src)
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                yield return Replace(item.GetString(), map);
                continue;
            }
            if (item.ValueKind != JsonValueKind.Object) continue;
            if (!Rules.Allow(item)) continue;
            if (!item.TryGetProperty("value", out var val)) continue;

            if (val.ValueKind == JsonValueKind.String)
                yield return Replace(val.GetString(), map);
            else if (val.ValueKind == JsonValueKind.Array)
                foreach (var s in val.EnumerateArray())
                    yield return Replace(s.GetString(), map);
        }
    }

    private static IEnumerable<string> ExpandLegacy(string raw, Dictionary<string, string> map)
        => raw.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => Replace(t, map));

    private static string Replace(string s, Dictionary<string, string> map)
    {
        if (string.IsNullOrEmpty(s) || !s.Contains("${")) return s;
        var sb = new StringBuilder(s);
        foreach (var kv in map) sb.Replace("${" + kv.Key + "}", kv.Value);
        return sb.ToString();
    }

    private static void ExtractNatives(string jar, string target)
    {
        try
        {
            using var zip = ZipFile.OpenRead(jar);
            foreach (var e in zip.Entries)
            {
                if (string.IsNullOrEmpty(e.Name)) continue;
                if (e.FullName.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase)) continue;
                if (!e.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
                    !e.FullName.EndsWith(".so", StringComparison.OrdinalIgnoreCase) &&
                    !e.FullName.EndsWith(".dylib", StringComparison.OrdinalIgnoreCase)) continue;

                var outPath = Path.Combine(target, e.Name);
                if (File.Exists(outPath)) continue;
                e.ExtractToFile(outPath, true);
            }
        }
        catch
        {
            // 解压失败不致命，java 启动时会报缺少 natives，便于定位
        }
    }

    // 离线模式 uuid：和官方一致的 "OfflinePlayer:名字" 的 MD5（带版本位）
    private static string OfflineUuid(string name)
    {
        var md5 = MD5.HashData(Encoding.UTF8.GetBytes("OfflinePlayer:" + name));
        md5[6] = (byte)((md5[6] & 0x0F) | 0x30);
        md5[8] = (byte)((md5[8] & 0x3F) | 0x80);
        var hex = Convert.ToHexString(md5).ToLowerInvariant();
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..]}";
    }

    // java 查找顺序：命令行指定 → 各种 runtime 目录（优先版本号匹配）→ JAVA_HOME → PATH
    internal static string ResolveJava(Options opt, JsonObjectModel m)
    {
        if (!string.IsNullOrWhiteSpace(opt.Java) && File.Exists(opt.Java)) return opt.Java;

        var roots = new[]
        {
            Path.Combine(opt.McDir, "runtime"),                                  // PCL/HMCL 常见位置
            Path.Combine(opt.McDir, "..", "runtime"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                         ".minecraft", "runtime"),                               // 官方启动器
        };

        var found = new List<string>();
        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                found.AddRange(Directory.GetDirectories(root, "bin", SearchOption.AllDirectories)
                                        .Select(b => Path.Combine(b, "javaw.exe"))
                                        .Where(File.Exists));
            }
            catch
            {
                // 权限或符号链接问题，跳过这个目录
            }
        }

        // 1. 版本号完全一致的优先
        var matched = found.FirstOrDefault(f => GetJavaMajor(f) == m.JavaMajor);
        if (matched != null) return matched;

        // 2. 没有一致的就用更高的（新版本 Java 一般能跑老版本游戏），低版本不要
        var higher = found
            .Select(f => (path: f, major: GetJavaMajor(f)))
            .Where(x => x.major > m.JavaMajor)
            .OrderBy(x => x.major)
            .Select(x => x.path)
            .FirstOrDefault();
        if (higher != null) return higher;

        if (found.Count > 0) return found[0];

        var home = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrWhiteSpace(home))
        {
            var exe = Path.Combine(home, "bin", "javaw.exe");
            if (File.Exists(exe)) return exe;
        }

        // 兜底：交给 PATH，能不能跑取决于系统里装的 java 版本
        return found.FirstOrDefault() ?? "javaw.exe";
    }

    // 读 java 大版本号；读不到返回 0
    internal static int GetJavaMajor(string javawPath)
    {
        try
        {
            string probe = javawPath;
            var dir = Path.GetDirectoryName(javawPath);
            if (!string.IsNullOrEmpty(dir))
            {
                var javaExe = Path.Combine(dir, "java.exe");
                if (File.Exists(javaExe)) probe = javaExe;
            }
            else if (javawPath.EndsWith("javaw.exe", StringComparison.OrdinalIgnoreCase))
            {
                probe = "java.exe";   // 来自 PATH 的情况
            }

            var psi = new ProcessStartInfo(probe, "-version")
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

            var match = System.Text.RegularExpressions.Regex.Match(text, "version \"(\\d+)");
            return match.Success ? int.Parse(match.Groups[1].Value) : 0;
        }
        catch
        {
            return 0;
        }
    }

    
}

internal sealed class Options
{
    // 默认就跟官方/PCL2 一样放在 %APPDATA%\.minecraft，目录不存在会自动建
    public string McDir = GameEnv.DefaultMcDir;
    public string Version;
    public string Player = "Steve";
    public string Java;
    public int MaxMem = 4096;
    public bool DryRun;
    public bool ListMode;
    public string Filter;
    public string Install;
    public bool WithAssets;
    public string JavaInstall;
    public bool Login;
    public bool Gui;
    public string ClientId;
    public Account Account;

    public string GameDir => McDir;

    public bool Parse(string[] a)
    {
        for (int i = 0; i < a.Length; i++)
        {
            switch (a[i])
            {
                case "--mc": McDir = a[++i]; break;
                case "--version": Version = a[++i]; break;
                case "--player": Player = a[++i]; break;
                case "--java": Java = a[++i]; break;
                case "--mem": MaxMem = int.Parse(a[++i]); break;
                case "--dry-run": DryRun = true; break;
                case "--list": ListMode = true; break;
                case "--filter": Filter = a[++i]; break;
                case "--install": Install = a[++i]; break;
                case "--assets": WithAssets = true; break;
                case "--java-install": JavaInstall = a[++i]; break;
                case "--login": Login = true; break;
                case "--gui": Gui = true; break;
                case "--client-id": ClientId = a[++i]; break;
                case "-h" or "--help": return false;
                default: Console.WriteLine("未知参数：" + a[i]); return false;
            }
        }
        return Version != null || ListMode || Install != null || JavaInstall != null || Login || Gui;
    }

    public void PrintHelp()
    {
        Console.WriteLine("用法：MiniLauncher <命令> [选项]");
        Console.WriteLine();
        Console.WriteLine("命令（三选一）：");
        Console.WriteLine("  --version <id>   启动一个已安装的版本");
        Console.WriteLine("  --list           查 Mojang 版本清单，可配 --filter release");
        Console.WriteLine("  --install <id>   全新安装一个版本，可配 --assets");
        Console.WriteLine("  --java-install <组件|auto>  装 Java 运行时，auto 按版本 json 自动选");
        Console.WriteLine("  --login         正版登录（设备码），配 --client-id");
        Console.WriteLine();
        Console.WriteLine("通用选项：");
        Console.WriteLine("  --mc        .minecraft 路径，默认 %APPDATA%\\.minecraft（不存在会自动创建）");
        Console.WriteLine("  --player    离线模式玩家名，默认 Steve");
        Console.WriteLine("  --java      指定 javaw.exe，省略则自动找");
        Console.WriteLine("  --mem       最大内存 MB，默认 4096");
        Console.WriteLine("  --dry-run   只打印启动命令，不启动游戏");
        Console.WriteLine();
        Console.WriteLine("例子：");
        Console.WriteLine("  MiniLauncher --list --filter release");
        Console.WriteLine("  MiniLauncher --install 1.20.1 --mc D:\\mc");
        Console.WriteLine("  MiniLauncher --java-install auto --version 1.20.1 --mc D:\\mc");
        Console.WriteLine("  MiniLauncher --version 1.20.1 --dry-run");
    }
}

