using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text;

namespace MiniLauncher;

/// <summary>「更多」页：关于 / 反馈 / 新功能投票 / 帮助，对应 PCL2 里那一栏。</summary>
internal sealed partial class Ui
{
    private const string AppVersion = "1.4.0";

    private TextBox _ghRepo;
    private Label _ghState;
    private TextBox _fbText;
    private RichTextBox _fbInfo;
    private readonly List<RoundButton> _voteBtns = new();
    private string _votePick;

    private static readonly (string name, string key)[] Votes =
    {
        ("多账号一键切换", "multi-account"),
        ("整合包一键导入", "modpack-import"),
        ("Mod 更新检查", "mod-update"),
        ("皮肤预览与更换", "skin-preview"),
    };

    private static string RepoFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniLauncher", "repo.txt");

    /// <summary>用户自己填的仓库地址；没填就返回空，按钮会提示去填。</summary>
    /// <summary>没填过地址时的默认仓库，反馈 / 投票 / 检查更新直接能用。</summary>
    private const string DefaultRepo = "https://github.com/ZHANG0012-F/MiniLauncher";

    private string Repo
    {
        get
        {
            try
            {
                if (File.Exists(RepoFile))
                {
                    var t = File.ReadAllText(RepoFile).Trim().TrimEnd('/');
                    if (t.Length > 0) return t;
                }
            }
            catch { }
            return DefaultRepo;
        }
    }

    private void SaveRepo(string url)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RepoFile)!);
            File.WriteAllText(RepoFile, url ?? "");
        }
        catch (Exception ex) { Append("保存仓库地址失败：" + ex.Message + "\n"); }
    }

    private bool RequireRepo()
    {
        if (!string.IsNullOrWhiteSpace(Repo)) return true;
        MessageBox.Show(this,
            "先在「关于」里填一下 GitHub 仓库地址（比如 https://github.com/你的名字/MiniLauncher），\n" +
            "填完保存，反馈和投票按钮就能直接跳过去。",
            "还没填仓库地址", MessageBoxButtons.OK, MessageBoxIcon.Information);
        _ghRepo?.Focus();
        return false;
    }

    private void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Append("打不开链接：" + ex.Message + "\n"); }
    }

    private ScrollPanel _moreFlow;

    private Panel BuildMorePage()
    {
        var page = new Panel { Dock = DockStyle.Fill, Padding = new Padding(S(24), S(6), S(24), S(10)), BackColor = Theme.Bg };

        // 用自绘滚动容器，滚轮能滚，但不会冒出来一条白色的系统滚动条
        _moreFlow = new ScrollPanel { Dock = DockStyle.Fill, Gap = S(8) };
        _moreFlow.Controls.Add(BuildAboutCard());
        _moreFlow.Controls.Add(BuildFeedbackCard());
        _moreFlow.Controls.Add(BuildVoteCard());
        _moreFlow.Controls.Add(BuildHelpCard());
        _moreFlow.Resize += (_, _) => _moreFlow.Stack();

        page.Controls.Add(_moreFlow);

        // 右侧细指示条（画在页面层，卡片盖不住它）
        var bar = new Panel { Dock = DockStyle.Right, Width = S(6), BackColor = Theme.Bg };
        bar.Paint += (_, e) =>
        {
            if (!_moreFlow.CanScroll) return;
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int track = bar.ClientSize.Height - S(8);
            int visible = Math.Max(1, _moreFlow.ClientSize.Height);
            int hh = Math.Max(S(40), track * visible / Math.Max(1, _moreFlow.ContentHeight));
            int yy = S(4) + (int)((track - hh) * _moreFlow.Progress);
            using var path = Theme.Round(new Rectangle(S(1), yy, S(3), hh), S(2));
            using var b2 = new SolidBrush(Color.FromArgb(70, 255, 255, 255));
            g.FillPath(b2, path);
        };
        page.Controls.Add(bar);
        void HookWheel(Control c)
        {
            c.MouseWheel += (_, e) => { _moreFlow.ScrollBy(e.Delta); bar.Invalidate(); };
            foreach (Control k in c.Controls) HookWheel(k);
        }
        HookWheel(_moreFlow);
        bar.BringToFront();

        _moreFlow.HandleCreated += (_, _) => _moreFlow.BeginInvoke(new Action(() => _moreFlow.Stack()));
        return page;
    }

    // ---------- 关于 ----------
    private Card BuildAboutCard()
    {
        var card = new Card { Padding = new Padding(0) };

        var logo = new Avatar { Size = new Size(S(40), S(40)), Letter = "M", Tint = Theme.AccentStart };
        var name = new Label { Text = "MiniLauncher", Font = Theme.H2, ForeColor = Theme.Text, AutoSize = true };
        var sub = new Label
        {
            Text = $"第三方 Minecraft 启动器 · v{AppVersion} · .NET {Environment.Version}",
            Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true
        };

        var gh = Theme.Button("GitHub", RoundButton.Style.Normal, S(96), S(30));
        var check = Theme.Button("检查更新", RoundButton.Style.Primary, S(112), S(30));
        gh.Click += (_, _) => { if (RequireRepo()) OpenUrl(Repo); };
        check.Click += (_, _) => CheckUpdate();

        var lRepo = new Label { Text = "仓库", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true };
        _ghRepo = new TextBox
        {
            Text = Repo, Font = Theme.Body, ForeColor = Theme.Text,
            BackColor = Theme.CardHi, BorderStyle = BorderStyle.None
        };
        var box = DarkField(_ghRepo, 0, 0, S(344));
        var save = Theme.Button("保存", RoundButton.Style.Normal, S(64), S(30));
        save.Click += (_, _) =>
        {
            var url = (_ghRepo.Text ?? "").Trim();
            if (url.Length > 0 && !url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = "https://" + url;
            SaveRepo(url);
            Append(url.Length == 0 ? "仓库地址已清空。\n" : "仓库地址已保存：" + url + "\n");
            if (_ghState != null) _ghState.Text = string.IsNullOrWhiteSpace(url) ? "未设置" : "已保存";
        };
        _ghState = new Label
        {
            Text = string.IsNullOrWhiteSpace(Repo) ? "未设置" : "已保存",
            Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true
        };

        card.Controls.Add(logo);
        card.Controls.Add(name);
        card.Controls.Add(sub);
        card.Controls.Add(check);
        card.Controls.Add(gh);
        card.Controls.Add(lRepo);
        card.Controls.Add(box);
        card.Controls.Add(save);
        card.Controls.Add(_ghState);

        void Do()
        {
            int top = S(10);
            logo.Location = new Point(S(20), top);
            name.Location = new Point(S(72), top - S(2));
            sub.Location = new Point(S(72), top + S(28));

            gh.Location = new Point(card.Width - S(20) - gh.Width, top + S(2));
            check.Location = new Point(gh.Left - S(10) - check.Width, top + S(2));

            int rowY = top + S(54);
            box.Width = Math.Max(S(240), card.Width - S(20) * 2 - S(64) - S(8) - S(16) - S(200));
            lRepo.Location = new Point(S(20), rowY + S(7));
            box.Location = new Point(S(58), rowY);
            save.Location = new Point(box.Right + S(8), rowY);
            _ghState.Location = new Point(save.Right + S(12), rowY + S(7));
            card.Height = rowY + S(32) + S(10);
        }
        card.Resize += (_, _) => Do();
        Do();
        return card;
    }

    // ---------- 反馈 ----------
    private Card BuildFeedbackCard()
    {
        var card = new Card { Padding = new Padding(0) };

        var title = new Label { Text = "反馈问题", Font = Theme.H2, ForeColor = Theme.Text, AutoSize = true };
        var desc = new Label
        {
            Text = "写清发生了什么，点按钮会带着环境信息打开 GitHub 的 Issue 页面（网页里再点一次提交）。",
            Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true
        };

        _fbText = new TextBox
        {
            Multiline = true, BorderStyle = BorderStyle.None, BackColor = Theme.CardHi,
            ForeColor = Theme.Text, Font = Theme.Body, ScrollBars = ScrollBars.None
        };
        var box = new Card { Radius = S(8), Fill = Theme.CardHi, Padding = new Padding(S(10), S(8), S(10), S(8)) };
        _fbText.Dock = DockStyle.Fill;
        box.Controls.Add(_fbText);

        var copy = Theme.Button("复制环境信息", RoundButton.Style.Normal, S(118), S(30));
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(EnvInfo()); Append("环境信息已复制到剪贴板。\n"); } catch { }
        };

        var issue = Theme.Button("打开 GitHub 提 Issue", RoundButton.Style.Primary, S(160), S(30));
        issue.Click += (_, _) =>
        {
            if (!RequireRepo()) return;
            var body = (_fbText.Text ?? "").Trim() + "\n\n---\n" + EnvInfo();
            OpenUrl(Repo + "/issues/new?labels=bug&title=" + Uri.EscapeDataString("[反馈] ") +
                    "&body=" + Uri.EscapeDataString(body));
        };

        var hint = new Label
        {
            Text = "反馈内容会直接进 GitHub Issue，能带日志和截图最好。",
            Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true
        };

        card.Controls.Add(title);
        card.Controls.Add(desc);
        card.Controls.Add(box);
        card.Controls.Add(copy);
        card.Controls.Add(issue);
        card.Controls.Add(hint);

        void Do()
        {
            int top = S(10);
            title.Location = new Point(S(20), top);
            int y = top + title.Height + S(4);
            desc.Location = new Point(S(20), y);
            y += desc.Height + S(10);

            int bw = Math.Max(S(320), card.Width - S(40));
            box.Location = new Point(S(20), y);
            box.Size = new Size(bw, S(44));
            y += S(44) + S(8);

            copy.Location = new Point(S(20), y);
            issue.Location = new Point(copy.Right + S(10), y);
            hint.Location = new Point(issue.Right + S(16), y + S(6));
            card.Height = y + S(30) + S(10);
        }
        card.Resize += (_, _) => Do();
        Do();
        return card;
    }

    // ---------- 新功能投票 ----------
    private Card BuildVoteCard()
    {
        var card = new Card { Padding = new Padding(0) };

        var title = new Label { Text = "新功能投票", Font = Theme.H2, ForeColor = Theme.Text, AutoSize = true };
        var desc = new Label
        {
            Text = "下一个版本先做哪个？选一个再去 GitHub 投票，票数最高的先做。",
            Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true
        };

        var chips = new List<RoundButton>();
        foreach (var (name, key) in Votes)
        {
            var b = Theme.Button(name, RoundButton.Style.Normal, S(120), S(30));
            var k = key;
            b.Click += (_, _) =>
            {
                _votePick = k;
                foreach (var other in chips)
                {
                    other.Look = other.Text == name ? RoundButton.Style.Active : RoundButton.Style.Normal;
                    other.Invalidate();
                }
                Append($"已选：{name}。点「去投票」把它投上去。\n");
            };
            chips.Add(b);
            _voteBtns.Add(b);
            card.Controls.Add(b);
        }

        var go = Theme.Button("去投票", RoundButton.Style.Primary, S(96), S(30));
        go.Click += (_, _) =>
        {
            if (!RequireRepo()) return;
            if (MessageBox.Show(this,
                    "是否要打开新功能投票网页？\n如果无法打开该网页，请使用 VPN 改善网络环境。",
                    "新功能投票", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            OpenUrl(Repo + "/issues?q=is%3Aissue+label%3Avote");
            if (!string.IsNullOrEmpty(_votePick))
                Append($"投票页已打开，在里面找到「{_votePick}」那条点赞就行。\n");
        };

        var all = Theme.Button("看已有投票", RoundButton.Style.Normal, S(104), S(30));
        all.Click += (_, _) => { if (RequireRepo()) OpenUrl(Repo + "/issues?q=is%3Aissue+label%3Avote"); };

        card.Controls.Add(title);
        card.Controls.Add(desc);
        card.Controls.Add(go);
        card.Controls.Add(all);

        void Do()
        {
            int top = S(10);
            title.Location = new Point(S(20), top);
            int y = top + title.Height + S(4);
            desc.Location = new Point(S(20), y);
            y += desc.Height + S(10);

            int x = S(20);
            foreach (var b in chips) { b.Location = new Point(x, y); x = b.Right + S(10); }
            y += S(30) + S(10);

            go.Location = new Point(S(20), y);
            all.Location = new Point(go.Right + S(10), y);
            card.Height = y + S(30) + S(10);
        }
        card.Resize += (_, _) => Do();
        Do();
        return card;
    }

    // ---------- 帮助 ----------
    private Card BuildHelpCard()
    {
        var card = new Card { Padding = new Padding(0) };

        var title = new Label { Text = "帮助", Font = Theme.H2, ForeColor = Theme.Text, AutoSize = true };
        var tips = new Label
        {
            Text = "启动不了 → 看控制台红字，多数是缺运行时，点「安装 Java」。\n" +
                   "没声音没纹理 → 这个实例没下资源文件，重装时勾「同时下载资源文件」。\n" +
                   "正版登录失败 → Azure 应用要在「身份验证」里打开「允许公共客户端流」。",
            Font = Theme.Small, ForeColor = Theme.TextDim, AutoSize = true
        };

        var readme = Theme.Button("打开 README", RoundButton.Style.Normal, S(112), S(30));
        readme.Click += (_, _) =>
        {
            var p2 = Path.Combine(AppContext.BaseDirectory, "README.md");
            if (File.Exists(p2)) OpenUrl(p2);
            else if (RequireRepo()) OpenUrl(Repo + "#readme");
            else Append("没找到本地 README。\n");
        };

        var dir = Theme.Button("打开游戏目录", RoundButton.Style.Normal, S(120), S(30));
        dir.Click += (_, _) => OpenMcDir();

        card.Controls.Add(title);
        card.Controls.Add(tips);
        card.Controls.Add(readme);
        card.Controls.Add(dir);

        void Do()
        {
            int top = S(10);
            title.Location = new Point(S(20), top);
            int y = top + title.Height + S(6);
            tips.Location = new Point(S(20), y);
            y += tips.Height + S(10);
            readme.Location = new Point(S(20), y);
            dir.Location = new Point(readme.Right + S(10), y);
            card.Height = y + S(30) + S(10);
        }
        card.Resize += (_, _) => Do();
        Do();
        return card;
    }

    /// <summary>复制 / 贴进 Issue 的环境信息，方便对方定位。</summary>
    public string EnvInfo()
    {
        int verCount = _verCards.Count;
        return new StringBuilder()
            .AppendLine($"MiniLauncher v{AppVersion}")
            .AppendLine($"系统：{Environment.OSVersion}（{(Environment.Is64BitProcess ? "x64" : "x86")}）")
            .AppendLine($"运行时：.NET {Environment.Version}")
            .AppendLine($"游戏目录：{_mcDir}")
            .AppendLine($"版本数：{verCount}　当前选中：{_verSelected ?? "无"}")
            .AppendLine($"内存：{_memMb} MB　Java：{_javaPath ?? "自动"}")
            .AppendLine($"账号：{(Auth.Load() is { } a ? $"{a.Kind} / {a.Name}" : "离线")}")
            .Append($"时间：{DateTime.Now:yyyy-MM-dd HH:mm}")
            .ToString();
    }

    private string _updateUrl;

    /// <summary>拉一次 GitHub Releases 最新 tag，返回 (tag, 页面地址, 错误)。</summary>
    private async Task<(string tag, string url, string err)> FetchLatest()
    {
        var repo = Repo;
        var m = System.Text.RegularExpressions.Regex.Match(repo, @"github\.com/([^/]+)/([^/]+)");
        if (!m.Success) return (null, null, "仓库地址看起来不像 github.com/用户名/仓库名。");

        var api = $"https://api.github.com/repos/{m.Groups[1].Value}/{m.Groups[2].Value.TrimEnd('/')}/releases/latest";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("MiniLauncher/" + AppVersion);
            var json = await http.GetStringAsync(api);
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            string tag = null, url = null;
            if (doc.RootElement.TryGetProperty("tag_name", out var t)) tag = t.GetString();
            if (doc.RootElement.TryGetProperty("html_url", out var h)) url = h.GetString();
            return (tag, url, null);
        }
        catch (Exception ex)
        {
            return (null, null, ex.Message);
        }
    }

    private static bool IsNewer(string tag)
    {
        var latest = (tag ?? "").Trim().TrimStart('v', 'V');
        if (latest.Length == 0) return false;
        // 1.4.0 vs 1.10.0 这种要按数字比，不能按字符串比
        var a = latest.Split('.');
        var b = AppVersion.Split('.');
        for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var x = i < a.Length && int.TryParse(a[i], out var ax) ? ax : 0;
            var y = i < b.Length && int.TryParse(b[i], out var by) ? by : 0;
            if (x != y) return x > y;
        }
        return false;
    }

    /// <summary>启动时静默检查：有新版本只在顶栏挂个药丸，不弹框打断。</summary>
    private void AutoCheckUpdate()
    {
        Task.Run(async () =>
        {
            var (tag, url, err) = await FetchLatest();
            if (err != null || !IsNewer(tag)) return;

            BeginInvoke(new Action(() =>
            {
                _updateUrl = url;
                if (_updatePill != null)
                {
                    _updatePill.Text = "新版本 " + tag;
                    _updatePill.Width = S(150);
                    _updatePill.Left = _updatePill.Parent.Width - _updatePill.Width - S(18);
                    _updatePill.Visible = true;
                    _updatePill.BringToFront();
                }
                Append($"发现新版本 {tag}（当前 v{AppVersion}），点右上角的提示可以直接去下载。\n");
            }));
        });
    }

    /// <summary>「更多」页的手动检查：同样有新版就直接问要不要打开。</summary>
    private void CheckUpdate()
    {
        if (!RequireRepo()) return;
        Append("正在检查更新 ...\n");
        Task.Run(async () =>
        {
            var (tag, url, err) = await FetchLatest();
            BeginInvoke(new Action(() =>
            {
                if (err != null) { Append("检查更新失败：" + err + "\n"); return; }
                Append($"最新发布：{tag ?? "未知"}，当前 v{AppVersion}。\n");
                if (IsNewer(tag))
                {
                    if (MessageBox.Show(this, $"发现新版本 {tag}，现在打开下载页？",
                            "有新版本", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                        OpenUrl(url ?? Repo + "/releases");
                }
                else
                {
                    MessageBox.Show(this, "已经是最新版了。", "检查更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }));
        });
    }
}
