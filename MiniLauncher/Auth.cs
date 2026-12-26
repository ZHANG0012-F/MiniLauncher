using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MiniLauncher;

/// <summary>正版登录：微软设备码 → XBL → XSTS → Minecraft，token 存本地，过期自动续。</summary>
internal static class Auth
{
    // 微软公共客户端：只走设备码，不收密码
    private const string DeviceCodeUrl = "https://login.microsoftonline.com/consumers/oauth2/v2.0/devicecode";
    private const string TokenUrl = "https://login.microsoftonline.com/consumers/oauth2/v2.0/token";
    private const string Scope = "XboxLive.signin offline_access";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.Add("User-Agent", "MiniLauncher/1.0");
        c.DefaultRequestHeaders.Add("Accept", "application/json");
        return c;
    }

    private static string AccountPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniLauncher", "account.json");

    // ---------------- 登录 ----------------
    public static int Login(string clientId, Action<string, string> onCode = null)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            Console.WriteLine("缺 client_id。去 Azure 门户注册一个应用（免费，两分钟）：");
            Console.WriteLine("  1. portal.azure.com → 应用注册 → 新注册，账户类型选“仅个人 Microsoft 账户”");
            Console.WriteLine("  2. 该应用 → 身份验证 → 允许公共客户端流 → 是");
            Console.WriteLine("  3. 复制“应用程序(客户端) ID”，然后：");
            Console.WriteLine("     MiniLauncher --login --client-id <那串 id>");
            return 1;
        }

        try
        {
            // 1. 设备码
            var dc = PostForm(DeviceCodeUrl, new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["scope"] = Scope
            });
            if (dc == null) return 1;

            var deviceCode = dc["device_code"]!.GetValue<string>();
            var userCode = dc["user_code"]!.GetValue<string>();
            var verifyUri = dc["verification_uri"]!.GetValue<string>();
            var interval = dc["interval"]?.GetValue<int>() ?? 5;
            var expiresIn = dc["expires_in"]?.GetValue<int>() ?? 900;

            Console.WriteLine();
            Console.WriteLine("  浏览器打开： " + verifyUri);
            Console.WriteLine("  输入代码：   " + userCode);
            Console.WriteLine();
            Console.WriteLine($"  等你在网页上登录并同意（{expiresIn / 60} 分钟内有效）...");
            onCode?.Invoke(userCode, verifyUri);
            try { Process.Start(new ProcessStartInfo(verifyUri) { UseShellExecute = true }); } catch { }

            // 2. 轮询换 token
            var ms = PollToken(clientId, deviceCode, interval, expiresIn);
            if (ms == null) return 1;

            // 3. 三跳换票
            var account = ToMinecraft(ms, clientId);
            if (account == null) return 1;

            Save(account);
            Console.WriteLine();
            Console.WriteLine($"登录成功：{account.Name}（{account.Uuid}）");
            Console.WriteLine("已经存好，以后直接 --version 启动就是正版账号。");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("登录失败：" + ex.Message);
            return 1;
        }
    }

    private static JsonNode PollToken(string clientId, string deviceCode, int interval, int expiresIn)
    {
        var deadline = DateTime.UtcNow.AddSeconds(expiresIn);
        while (DateTime.UtcNow < deadline)
        {
            Thread.Sleep(interval * 1000);

            var resp = PostFormWithError(TokenUrl, new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                ["client_id"] = clientId,
                ["device_code"] = deviceCode
            }, out var err);

            if (resp != null) return resp;

            switch (err)
            {
                case "authorization_pending": continue;
                case "slow_down": interval += 5; continue;
                case "authorization_declined":
                    Console.WriteLine("你在网页上拒绝了授权。");
                    return null;
                case "expired_token":
                    Console.WriteLine("代码过期了，重新跑一次 --login。");
                    return null;
                default:
                    Console.WriteLine("换取令牌失败：" + (err ?? "未知错误"));
                    return null;
            }
        }

        Console.WriteLine("等太久了，重新跑一次 --login。");
        return null;
    }

    // 微软 token → XBL → XSTS → Minecraft
    private static Account ToMinecraft(JsonNode ms, string clientId)
    {
        Console.WriteLine("  换 Xbox Live 令牌...");
        var xbl = PostJson("https://user.auth.xboxlive.com/user/authenticate", new JsonObject
        {
            ["Properties"] = new JsonObject
            {
                ["AuthMethod"] = "RPS",
                ["SiteName"] = "user.auth.xboxlive.com",
                ["RpsTicket"] = "d=" + ms["access_token"]!.GetValue<string>()
            },
            ["RelyingParty"] = "http://auth.xboxlive.com",
            ["TokenType"] = "JWT"
        });
        if (xbl == null) { Console.WriteLine("Xbox Live 这一步失败了。"); return null; }

        var xblToken = xbl["Token"]!.GetValue<string>();
        var uhs = xbl["DisplayClaims"]!["xui"]![0]!["uhs"]!.GetValue<string>();

        Console.WriteLine("  换 XSTS 令牌...");
        var xsts = PostJson("https://xsts.auth.xboxlive.com/xsts/authorize", new JsonObject
        {
            ["Properties"] = new JsonObject
            {
                ["SandboxId"] = "RETAIL",
                ["UserTokens"] = new JsonArray(xblToken)
            },
            ["RelyingParty"] = "rp://api.minecraftservices.com/",
            ["TokenType"] = "JWT"
        });
        if (xsts == null)
        {
            Console.WriteLine("XSTS 这一步失败了，常见原因：账号没注册过 Xbox、地区不支持、未成年需家长同意。");
            return null;
        }

        var xstsToken = xsts["Token"]!.GetValue<string>();
        var uhs2 = xsts["DisplayClaims"]!["xui"]![0]!["uhs"]!.GetValue<string>();

        Console.WriteLine("  换 Minecraft 令牌...");
        var mc = PostJson("https://api.minecraftservices.com/authentication/login_with_xbox", new JsonObject
        {
            ["identityToken"] = $"XBL3.0 x={uhs2};{xstsToken}"
        });
        if (mc == null) { Console.WriteLine("Minecraft 登录这一步失败了。"); return null; }

        var mcToken = mc["access_token"]!.GetValue<string>();
        var expiresIn = mc["expires_in"]?.GetValue<int>() ?? 86400;

        // 查档案：没有档案说明这个号没买 Java 版
        var profile = GetProfile(mcToken);
        if (profile == null)
        {
            Console.WriteLine("这个账号没有 Minecraft Java 版档案（没买游戏），换一个号。");
            return null;
        }

        return new Account
        {
            Name = profile.Value.name,
            Uuid = profile.Value.id,
            AccessToken = mcToken,
            RefreshToken = ms["refresh_token"]?.GetValue<string>(),
            ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(expiresIn - 600),
            ClientId = clientId
        };
    }

    private static (string name, string id)? GetProfile(string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.minecraftservices.com/minecraft/profile");
        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        using var resp = Http.Send(req);
        if (!resp.IsSuccessStatusCode) return null;

        using var doc = JsonDocument.Parse(resp.Content.ReadAsStringAsync().GetAwaiter().GetResult());
        return (doc.RootElement.GetProperty("name").GetString(), doc.RootElement.GetProperty("id").GetString());
    }

    // ---------------- 本地账号 ----------------
    public static Account Load()
    {
        try
        {
            if (!File.Exists(AccountPath)) return null;
            return JsonSerializer.Deserialize<Account>(File.ReadAllText(AccountPath));
        }
        catch { return null; }
    }

    public static void Save(Account a)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(AccountPath)!);
        File.WriteAllText(AccountPath, JsonSerializer.Serialize(a, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>拿一个还能用的账号；Minecraft 令牌过期就用 refresh_token 续。</summary>
    public static Account EnsureFresh(Account a)
    {
        if (a == null) return null;

        if (a.Kind == "littleskin")
        {
            if (a.ExpiresAt > DateTimeOffset.UtcNow) return a;
            return LittleSkin.Refresh(a, s => Console.WriteLine(s));
        }

        if (a.ExpiresAt > DateTimeOffset.UtcNow && !string.IsNullOrEmpty(a.AccessToken)) return a;
        if (string.IsNullOrEmpty(a.RefreshToken)) return null;

        Console.WriteLine($"账号令牌过期，用 refresh_token 续一下（{a.Name}）...");
        var ms = PostFormWithError(TokenUrl, new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = a.ClientId,
            ["refresh_token"] = a.RefreshToken,
            ["scope"] = Scope
        }, out var err);

        if (ms == null)
        {
            Console.WriteLine("续期失败：" + (err ?? "未知错误") + "，重新跑 --login。");
            return null;
        }

        var fresh = ToMinecraft(ms, a.ClientId);
        if (fresh == null) return null;
        Save(fresh);
        return fresh;
    }

    // ---------------- HTTP 小工具 ----------------
    private static JsonNode PostForm(string url, Dictionary<string, string> form)
        => PostFormWithError(url, form, out _);

    private static JsonNode PostFormWithError(string url, Dictionary<string, string> form, out string error)
    {
        error = null;
        using var resp = Http.PostAsync(url, new FormUrlEncodedContent(form)).GetAwaiter().GetResult();
        var text = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();

        JsonNode node = null;
        try { node = JsonNode.Parse(text); } catch { }

        if (resp.IsSuccessStatusCode) return node;

        error = node?["error"]?.GetValue<string>() ?? ((int)resp.StatusCode).ToString();
        if (error != "authorization_pending" && error != "slow_down" && error != "authorization_declined")
        {
            var desc = node?["error_description"]?.GetValue<string>();
            if (desc != null && desc.Contains("AADSTS700016"))
                Console.WriteLine("  这个 client_id 微软不认：不是你自己注册的，或者注册时选错了账户类型。");
            else if (desc != null && desc.Contains("AADSTS7000218"))
                Console.WriteLine("  这个应用没开“允许公共客户端流”，去 应用 → 身份验证 里打开。");
            else if (!string.IsNullOrEmpty(desc))
                Console.WriteLine("  服务端说：" + desc.Split('\n')[0]);
        }
        return null;
    }

    private static JsonNode PostJson(string url, JsonObject body)
    {
        using var content = JsonContent.Create(body);
        using var resp = Http.PostAsync(url, content).GetAwaiter().GetResult();
        var text = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();

        JsonNode node = null;
        try { node = JsonNode.Parse(text); } catch { }

        if (resp.IsSuccessStatusCode) return node;

        var xerr = node?["XErr"]?.GetValue<long>();
        if (xerr != null)
        {
            var hint = xerr switch
            {
                2148916233 => "这个微软账号从没注册过 Xbox 账号，先去 xbox.com 建一个",
                2148916235 => "这个账号所在地区不支持 Xbox Live",
                2148916238 => "未成年账号，需要家长在 microsoft.com/family 同意",
                _ => "XErr " + xerr
            };
            Console.WriteLine("  " + hint);
        }
        else
        {
            Console.WriteLine("  HTTP " + (int)resp.StatusCode + "：" + text);
        }
        return null;
    }
}

internal sealed class Account
{
    public string Kind { get; set; } = "msa";   // msa / littleskin
    public string Name { get; set; }
    public string Uuid { get; set; }
    public string AccessToken { get; set; }
    public string RefreshToken { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public string ClientId { get; set; }
}
