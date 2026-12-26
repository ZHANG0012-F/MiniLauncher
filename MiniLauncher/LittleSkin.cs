using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MiniLauncher;

/// <summary>LittleSkin 外置登录：抓 authlib-injector、走 Yggdrasil 认证、存 token。</summary>
internal static class LittleSkin
{
    public const string ApiRoot = "https://littleskin.cn/api/yggdrasil";
    private const string InjectorIndex = "https://authlib-injector.yushi.moe/artifact/latest.json";

    private static readonly HttpClient Http = Create();

    private static HttpClient Create()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.Add("User-Agent", "MiniLauncher/1.0");
        c.DefaultRequestHeaders.Add("Accept", "application/json");
        return c;
    }

    public static string InjectorPath(string mcDir)
        => Path.Combine(mcDir, "libraries", "authlib-injector", "authlib-injector.jar");

    /// <summary>确保 authlib-injector.jar 存在，返回路径。已存在就直接返回。</summary>
    public static string EnsureInjector(string mcDir, Action<string> log)
    {
        var dest = InjectorPath(mcDir);
        if (File.Exists(dest) && new FileInfo(dest).Length > 10_000)
        {
            log("authlib-injector 已就位");
            return dest;
        }

        log("下载 authlib-injector ...");
        using var doc = JsonDocument.Parse(Http.GetStringAsync(InjectorIndex).GetAwaiter().GetResult());
        var url = doc.RootElement.GetProperty("download_url").GetString();
        var ver = doc.RootElement.TryGetProperty("version", out var v) ? v.GetString() : "?";

        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        using (var resp = Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
        {
            resp.EnsureSuccessStatusCode();
            using var fs = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None);
            resp.Content.CopyToAsync(fs).GetAwaiter().GetResult();
        }
        log($"authlib-injector {ver} 好了（{new FileInfo(dest).Length / 1024} KB）");
        return dest;
    }

    /// <summary>用户名密码登录，成功后写 account.json。</summary>
    public static Account Login(string username, string password, Action<string> log)
    {
        var clientToken = Guid.NewGuid().ToString("N");

        var body = new
        {
            username,
            password,
            clientToken,
            agent = new { name = "Minecraft", version = 1 },
            requestUser = false
        };

        var (ok, json, err) = PostJson(ApiRoot + "/authserver/authenticate", body);
        if (!ok)
        {
            log("LittleSkin 登录失败：" + Translate(err));
            return null;
        }

        var accessToken = json?["accessToken"]?.GetValue<string>();
        string uuid = null, name = username;
        if (json?["selectedProfile"] is JsonNode sp)
        {
            uuid = sp["id"]?.GetValue<string>();
            name = sp["name"]?.GetValue<string>() ?? username;
        }
        else if (json?["availableProfiles"] is JsonArray arr && arr.Count > 0)
        {
            uuid = arr[0]!["id"]?.GetValue<string>();
            name = arr[0]!["name"]?.GetValue<string>() ?? username;
        }

        if (string.IsNullOrEmpty(accessToken) || string.IsNullOrEmpty(uuid))
        {
            log("登录返回里没有角色，可能这个账号还没创建角色（去 littleskin.cn 建一个）。");
            return null;
        }

        var acc = new Account
        {
            Kind = "littleskin",
            Name = name,
            Uuid = uuid,
            AccessToken = accessToken,
            RefreshToken = clientToken,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(30),
            ClientId = ""
        };

        Auth.Save(acc);
        log($"LittleSkin 登录成功：{name}");
        return acc;
    }

    /// <summary>token 过期用 clientToken 续期。</summary>
    public static Account Refresh(Account acc, Action<string> log)
    {
        if (acc?.Kind != "littleskin") return null;

        var (ok, json, err) = PostJson(ApiRoot + "/authserver/refresh", new
        {
            accessToken = acc.AccessToken,
            clientToken = acc.RefreshToken,
            requestUser = false
        });

        if (!ok)
        {
            log("LittleSkin token 续期失败：" + Translate(err) + "，重新登录一次。");
            return null;
        }

        acc.AccessToken = json?["accessToken"]?.GetValue<string>() ?? acc.AccessToken;
        acc.ExpiresAt = DateTimeOffset.UtcNow.AddDays(30);
        Auth.Save(acc);
        log("LittleSkin token 已续期。");
        return acc;
    }

    private static (bool ok, JsonNode json, string err) PostJson(string url, object body)
    {
        try
        {
            var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var resp = Http.PostAsync(url, content).GetAwaiter().GetResult();
            var text = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();

            JsonNode node = null;
            try { node = JsonNode.Parse(text); } catch { }

            if (resp.IsSuccessStatusCode) return (true, node, null);
            return (false, node, node?["errorMessage"]?.GetValue<string>() ?? ((int)resp.StatusCode).ToString());
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }
    }

    private static string Translate(string err) => err switch
    {
        null => "未知错误",
        var e when e.Contains("Invalid credentials") => "用户名或密码不对",
        var e when e.Contains("account not exists") => "账号不存在",
        var e when e.Contains("ForbiddenOperation") => "被拒绝：账号或密码不对，或者触发了频率限制，等几分钟再试",
        _ => err
    };
}
