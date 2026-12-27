using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Text;

namespace MiniLauncher;

/// <summary>界面：左侧导航 + 顶部横幅 + 卡片列表 + 底部控制台。</summary>
internal sealed partial class Ui : Form
{
    private const int NavW = 216;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowScrollBar(IntPtr hWnd, int wBar, bool bShow);

    /// <summary>隐藏 AutoScroll 面板自带的浅色滚动条（滚轮照常能滚）。</summary>
    private static void HideBar(Control scrollable)
    {
        if (scrollable.IsHandleCreated) ShowScrollBar(scrollable.Handle, 1, false);
        else scrollable.HandleCreated += (_, _) => ShowScrollBar(scrollable.Handle, 1, false);
    }

    /// <summary>设计稿按 96 DPI（1000×660）画。运行时再摆位置、设尺寸都要乘这个系数，
    /// 否则 125% / 150% 缩放下容器被整体放大、间距却还是设计值，按钮和文字就会摞在一起。</summary>
    private float DpiK => Theme.ForceScale > 0f ? Theme.ForceScale : DeviceDpi / 96f;
    private int S(int v) => (int)Math.Round(v * DpiK);

    private readonly string _mcDir;
    private readonly string _player;

    private readonly Panel _host = new() { Dock = DockStyle.Fill, BackColor = Theme.Bg };
    private readonly Panel[] _pages = new Panel[5];
    private readonly NavItem[] _navItems = new NavItem[5];
    private readonly RichTextBox _log = new();
    private readonly ProgressBar _bar = new();
    private readonly List<Control> _busy = new();
    private readonly TopBar _top = new();
    private RoundButton _updatePill;      // 顶栏右上角「有新版本」药丸，自动检测到才显示

    // 启动页
    private Label _homeAccName, _homeAccKind, _homeVerName, _homePlaySub, _homeDetail;
    private Pill _homePillJava, _homePillJar, _homePillRun;
    private RoundButton _bigPlay, _btnPick, _btnCfg, _btnHomeRefresh, _btnHomeJava, _btnHomeOpen, _btnHomeGo;
    private Avatar _homeAvatar;
    private Card _homeDetailCard, _homeLeft, _homeRight;
    private Avatar _accAvatar;
    private RoundButton _segMs, _segOff;
    private int _memMb = 4096;
    private string _javaPath;

    // 版本页
    private ScrollPanel _verFlow;
    private readonly List<(Card card, string id)> _verCards = new();
    private string _verSelected;
    private Label _verCount;

    // 下载页
    private ScrollPanel _dlFlow;
    private DownloadEmpty _dlEmpty;
    private readonly List<MrProject> _dlHits = new();
    private TextBox _dlSearch;
    private ComboBox _dlType;
    private TextBox _dlGame;
    private Select _dlLoader;
    private Label _dlStatus;
    private RoundButton _tbMod, _tbRp, _tbShader;

    // 账号页
    private Label _accName, _accKind;
    private TextBox _accClientId, _lsUser, _lsPass;

    public Ui(string mcDir, string player)
    {
        _mcDir = mcDir;
        _player = player;

        Text = "MiniLauncher";
        AutoScaleMode = AutoScaleMode.None;   // 不再让 WinForms 自动缩放，全部尺寸走 S()（设计值 × DpiK）
        ClientSize = new Size(S(1000), S(660));
        MinimumSize = new Size(920, 600);
        StartPosition = FormStartPosition.CenterScreen;
        Font = Theme.Body;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;

        BuildShell();
        LoadSettings();
        Console.SetOut(new LogWriter(Append));

        Shown += (_, _) =>
        {
            EnsureGameEnv();
            RefreshVersions();
            RefreshAccount();
            SeedDownloadDefaults();
            LayoutHomeLater();
            Append("就绪。左边切页，双击卡片直接启动。\n");
            AutoCheckUpdate();
        };
    }

    // ================= 外壳 =================
    private void BuildShell()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Bg };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 136));

        root.Controls.Add(BuildHeader(), 0, 0);
        root.Controls.Add(BuildMain(), 0, 1);
        root.Controls.Add(BuildConsole(), 0, 2);
        Controls.Add(root);

        _pages[0] = BuildHomePage();
        _pages[1] = BuildDownloadPage();
        _pages[2] = BuildAccountPage();
        _pages[3] = BuildVersionPage();

        _pages[4] = BuildMorePage();
        ShowPage(0);
    }

    /// <summary>顶部条：像 PCL2 那样一条横栏，logo + 启动/下载/账号/版本。</summary>
    private Control BuildHeader()
    {
        var head = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Side };
        head.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Line);
            e.Graphics.DrawLine(pen, 0, head.Height - 1, head.Width, head.Height - 1);
        };

        // 角标直接用嵌入的程序图标，和 exe / 快捷方式上的保持一致
        var mark = new PictureBox
        {
            Size = new Size(S(30), S(30)),
            Location = new Point(S(16), S(11)),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Theme.Side
        };
        var logo = LoadLogo();
        if (logo != null) mark.Image = logo;
        else
        {
            mark.Dispose();
            mark = null;
        }

        Control markCtl = mark ?? (Control)new Label
        {
            Text = "M",
            Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold),
            ForeColor = Color.White,
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(S(30), S(30)),
            Location = new Point(S(16), S(11)),
            BackColor = Theme.AccentStart
        };
        var brand = new Label
        {
            Text = "MiniLauncher",
            Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold),
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new Point(S(54), S(17))
        };


        // 自动检测到新版本时才出现的提示，点一下打开下载页
        _updatePill = Theme.Button("发现新版本", RoundButton.Style.Normal, S(132), S(30));
        _updatePill.Visible = false;
        _updatePill.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _updatePill.Click += (_, _) => OpenUrl(_updateUrl ?? Repo + "/releases");
        head.Controls.Add(_updatePill);
        head.Resize += (_, _) =>
        {
            if (_updatePill == null) return;
            _updatePill.SetBounds(head.Width - _updatePill.Width - S(18), S(11), _updatePill.Width, S(30));
        };

        var nav = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Side,
            Padding = new Padding(S(196), S(8), 0, 0)
        };
        string[] items = { "启动", "下载", "账号", "版本", "更多" };
        Glyph[] glyphs = { Glyph.Play, Glyph.Download, Glyph.User, Glyph.Grid, Glyph.Cup };
        for (int i = 0; i < items.Length; i++)
        {
            var b = new NavItem(items[i], glyphs[i]) { Width = 108, Height = 36, Margin = new Padding(0, 0, 6, 0) };
            var idx = i;
            b.Click += (_, _) => ShowPage(idx);
            nav.Controls.Add(b);
            _navItems[i] = b;
        }
        head.Controls.Add(nav);
        head.Controls.Add(markCtl);
        head.Controls.Add(brand);
        return head;
    }

    /// <summary>把嵌入的 icon-256.png 读成 Image，用作顶栏角标。</summary>
    private static Image LoadLogo()
    {
        try
        {
            using var s = typeof(Ui).Assembly.GetManifestResourceStream("MiniLauncher.Assets.icon-256.png");
            if (s == null) return null;
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            ms.Position = 0;
            return Image.FromStream(ms);
        }
        catch { return null; }
    }

    private Control BuildSidebar()
    {
        var side = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Theme.Side, ColumnCount = 1, RowCount = 3 };
        side.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
        side.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        side.RowStyles.Add(new RowStyle(SizeType.Absolute, 98));

        // 顶部标识
        var logo = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Side };
        var mark = new Label
        {
            Text = "M",
            Font = new Font("Microsoft YaHei UI", 14F, FontStyle.Bold),
            ForeColor = Color.White,
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(36, 36),
            Location = new Point(20, 30),
            BackColor = Theme.AccentStart
        };
        var name = new Label
        {
            Text = "MiniLauncher",
            Font = new Font("Microsoft YaHei UI", 10.5F, FontStyle.Bold),
            ForeColor = Theme.Text,
            AutoSize = false,
            Width = NavW - 72,
            Height = 20,
            Location = new Point(66, 30)
        };
        var sub = new Label
        {
            Text = "第三方启动器",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            AutoSize = false,
            Width = NavW - 72,
            Height = 16,
            Location = new Point(66, 50)
        };
        logo.Controls.Add(mark);
        logo.Controls.Add(name);
        logo.Controls.Add(sub);

        // 导航
        var nav = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(12, 4, 12, 0),
            BackColor = Theme.Side
        };
        string[] items = { "版本管理", "下载中心", "账号" };
        Glyph[] glyphs = { Glyph.Grid, Glyph.Download, Glyph.User };
        for (int i = 0; i < items.Length; i++)
        {
            var b = new NavItem(items[i], glyphs[i]) { Width = NavW - 24, Margin = new Padding(0, 0, 0, 4) };
            var idx = i;
            b.Click += (_, _) => ShowPage(idx);
            nav.Controls.Add(b);
            _navItems[i] = b;
        }

        // 底部账号
        var acc = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 10, 14, 16) };
        var chip = new Card { Dock = DockStyle.Fill, Radius = 10, Fill = Theme.Card, Cursor = Cursors.Hand };
        var accName = new Label
        {
            Name = "accName",
            Text = "离线模式",
            Font = Theme.Body,
            ForeColor = Theme.Text,
            AutoSize = false,
            Height = 20,
            Dock = DockStyle.Top,
            TextAlign = ContentAlignment.MiddleLeft
        };
        var accKind = new Label
        {
            Name = "accKind",
            Text = "未登录",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            AutoSize = false,
            Height = 18,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        chip.Controls.Add(accKind);
        chip.Controls.Add(accName);
        chip.Padding = new Padding(12, 10, 12, 6);
        chip.Click += (_, _) => ShowPage(2);
        acc.Controls.Add(chip);

        side.Controls.Add(logo, 0, 0);
        side.Controls.Add(nav, 0, 1);
        side.Controls.Add(acc, 0, 2);
        return side;
    }

    private Control BuildMain()
    {
        var main = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Bg };
        main.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _top.Dock = DockStyle.Fill;
        main.Controls.Add(_top, 0, 0);
        main.Controls.Add(_host, 0, 1);
        return main;
    }

    private Control BuildConsole()
    {
        var logWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 4, 24, 16), BackColor = Theme.Bg };
        var logCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(14, 8, 14, 8) };
        var logTitle = new Label
        {
            Text = "控制台",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            Dock = DockStyle.Top,
            Height = 20
        };
        _log.Dock = DockStyle.Fill;
        _log.ReadOnly = true;
        _log.BackColor = Theme.Card;
        _log.ForeColor = Color.FromArgb(198, 206, 220);
        _log.BorderStyle = BorderStyle.None;
        _log.Font = Theme.Mono;
        _log.WordWrap = true;
        _log.ScrollBars = RichTextBoxScrollBars.None;

        _bar.Dock = DockStyle.Bottom;
        _bar.Height = 4;
        _bar.Style = ProgressBarStyle.Marquee;
        _bar.MarqueeAnimationSpeed = 0;
        _bar.Visible = false;

        logCard.Controls.Add(_log);
        logCard.Controls.Add(logTitle);
        logCard.Controls.Add(_bar);
        logWrap.Controls.Add(logCard);
        return logWrap;
    }

    private void ShowPage(int index)
    {
        _host.Controls.Clear();
        _host.Controls.Add(_pages[index]);
        for (int i = 0; i < _navItems.Length; i++)
        {
            if (_navItems[i] == null) continue;
            _navItems[i].Active = i == index;
            _navItems[i].Invalidate();
        }

        (_top.Title, _top.Sub, _top.Right) = index switch
        {
            0 => ("启动", "选好版本，点一下开始", ""),
            1 => ("下载中心", "模组 / 资源包 / 光影，数据来自 Modrinth，直接装进当前游戏目录", ""),
            2 => ("账号", "微软正版或 LittleSkin 外置登录，登录后启动自动带上", ""),
            3 => ("版本选择", "双击卡片启动，缺什么按「安装」补齐", _verCount?.Text ?? ""),
            _ => ("更多", "关于 / 反馈 / 新功能投票 / 帮助（滚轮往下翻）", "")
        };
        _top.Invalidate();

        if (index == 0) RefreshHome();
    }

    // ================= 游戏目录 =================
    /// <summary>第一次启动就把 .minecraft 建好；一个版本都没有的话自动装个最新正式版。</summary>
    private void EnsureGameEnv()
    {
        if (NoAutoEnv) return;
        var created = GameEnv.Ensure(_mcDir);
        if (created.Count > 0)
        {
            Append($"游戏目录已准备：{_mcDir}\n");
            var show = created.Where(x => x != _mcDir).Take(8).ToList();
            if (show.Count > 0) Append("  新建：" + string.Join("、", show) +
                                       (created.Count > show.Count + 1 ? " 等" : "") + "\n");
        }
        AutoInstallFirstVersion();
    }

    private bool _autoInstalling;
    internal static bool NoAutoEnv;   // 自测截图时不建目录、不下载任何东西

    /// <summary>没有任何版本时后台装最新正式版，装完自动选中。</summary>
    private void AutoInstallFirstVersion()
    {
        if (NoAutoEnv) return;
        if (_autoInstalling) return;
        if (GameEnv.Versions(_mcDir).Count > 0) return;

        _autoInstalling = true;
        Append("还没有安装任何版本，正在准备最新正式版…（首次会下载约 100MB，可关掉窗口取消）\n");
        Busy(true, "准备游戏环境：下载最新正式版");

        Task.Run(() =>
        {
            string id = null;
            int code = 1;
            try
            {
                id = Installer.LatestRelease();
                if (id == null) { Append("版本清单里没有找到正式版。\n"); return; }
                Append($"开始安装 {id}（只装客户端，资源文件可在之后再补）。\n");
                code = Installer.Install(_mcDir, id, false);
            }
            catch (Exception ex)
            {
                Append("自动安装失败：" + ex.Message + "\n");
            }
            finally
            {
                _autoInstalling = false;
            }

            BeginInvoke(new Action(() =>
            {
                Busy(false);
                RefreshVersions();
                SeedDownloadDefaults();
                if (code == 0)
                {
                    Append($"{id} 装好了，已自动选中，点「启动游戏」就能开。\n");
                    Append("提示：想有声音和纹理，去「下载」页装资源文件，或重新安装时勾上「同时下载资源文件」。\n");
                }
                else
                {
                    Append("自动安装没有成功，可以去「版本」页点「安装版本」手动装一个。\n");
                }
            }));
        });
    }

    // ================= 设置 =================
    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniLauncher", "settings.json");

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(SettingsPath));
            var r = doc.RootElement;
            if (r.TryGetProperty("mem", out var m)) _memMb = Math.Max(512, m.GetInt32());
            if (r.TryGetProperty("java", out var j)) _javaPath = j.GetString();
        }
        catch { }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath,
                System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    ["mem"] = _memMb,
                    ["java"] = _javaPath ?? ""
                }));
        }
        catch (Exception ex) { Append("保存设置失败：" + ex.Message + "\n"); }
    }

    private void VersionSettings()
    {
        var f = new Form
        {
            Text = "版本设置",
            ClientSize = new Size(520, 226),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = Theme.Bg,
            ForeColor = Theme.Text,
            Font = Theme.Body
        };

        var l1 = new Label { Text = "最大内存（MB）", ForeColor = Theme.Muted, Font = Theme.Small, AutoSize = true, Location = new Point(24, 20) };
        var memBox = new TextBox
        {
            Text = _memMb.ToString(),
            Font = Theme.Body,
            BackColor = Theme.CardHi,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.None
        };
        var memWrap = DarkField(memBox, 24, 42, 200);

        var l2 = new Label { Text = "Java 路径（留空自动找）", ForeColor = Theme.Muted, Font = Theme.Small, AutoSize = true, Location = new Point(24, 88) };
        var javaBox = new TextBox
        {
            Text = _javaPath ?? "",
            Font = Theme.Body,
            BackColor = Theme.CardHi,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.None
        };
        var javaWrap = DarkField(javaBox, 24, 110, 380);
        var browse = Theme.Button("浏览", RoundButton.Style.Normal, 76, 30);
        browse.Location = new Point(414, 110);
        browse.Click += (_, _) =>
        {
            using var ofd = new OpenFileDialog { Filter = "javaw|javaw.exe|所有文件|*.*" };
            if (ofd.ShowDialog(f) == DialogResult.OK) javaBox.Text = ofd.FileName;
        };

        var ok = Theme.Button("保存", RoundButton.Style.Primary, 96, 34);
        ok.Location = new Point(300, 168);
        ok.DialogResult = DialogResult.OK;
        var no = Theme.Button("取消", RoundButton.Style.Normal, 84, 34);
        no.Location = new Point(404, 168);
        no.DialogResult = DialogResult.Cancel;

        f.Controls.AddRange(new Control[] { l1, memWrap, l2, javaWrap, browse, ok, no });
        f.AcceptButton = ok;
        f.CancelButton = no;

        if (f.ShowDialog(this) != DialogResult.OK) return;

        if (int.TryParse(memBox.Text.Trim(), out var mb)) _memMb = Math.Max(512, Math.Min(65536, mb));
        _javaPath = string.IsNullOrWhiteSpace(javaBox.Text) ? null : javaBox.Text.Trim();
        SaveSettings();
        Append($"设置已保存：内存 {_memMb} MB，Java {_javaPath ?? "自动找"}。\n");
        RefreshHome();
    }

    // ================= 启动页（PCL2 那种左右两卡） =================
    private Panel BuildHomePage()
    {
        var page = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 6, 24, 10), BackColor = Theme.Bg };

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Theme.Bg };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 372));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // ---------- 左卡：账号 + 启动 ----------
        var left = new Card { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 0), Padding = new Padding(0) };

        var seg = new Card { Radius = 9, Fill = Theme.CardHi, Height = 34, Width = 168 };
        var bMs = Theme.Button("正版", RoundButton.Style.Active, 80, 30);
        var bOff = Theme.Button("离线", RoundButton.Style.Ghost, 80, 30);
        bMs.BackColor = bOff.BackColor = Theme.CardHi;
        bMs.Location = new Point(2, 2);
        bOff.Location = new Point(84, 2);
        bMs.Click += (_, _) => LoginMicrosoftFlow();
        bOff.Click += (_, _) => { Append("现在是离线模式，玩家名 " + _player + "。\n"); };
        _segMs = bMs; _segOff = bOff;
        seg.Controls.Add(bMs);
        seg.Controls.Add(bOff);

        // 头像
        var avatar = new Avatar { Size = new Size(68, 68), Location = new Point(22, 72) };
        _homeAvatar = avatar;

        _homeAccName = new Label
        {
            Text = "离线模式",
            Font = Theme.H1,
            ForeColor = Theme.Text,
            AutoSize = false,
            Height = Theme.LineH(Theme.H1) + 6,
            Width = 220,
            Location = new Point(104, 74)
        };
        _homeAccKind = new Label
        {
            Text = "玩家名 " + _player,
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            AutoSize = false,
            Height = Theme.LineH(Theme.Small) + 6,
            Width = 230,
            Location = new Point(104, 112)
        };
        var accBtn = Theme.Button("管理账号", RoundButton.Style.Normal, 100, 30);
        accBtn.Location = new Point(104, 140);
        accBtn.Click += (_, _) => ShowPage(2);

        // 启动
        var play = Theme.Button("启动游戏", RoundButton.Style.Primary, 300, 54);
        play.Location = new Point(22, 196);
        play.Icon = Glyph.Play;
        play.Click += (_, _) => Launch();
        _bigPlay = play;

        _homePlaySub = new Label
        {
            Text = "还没选版本",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            AutoSize = false,
            Height = 18,
            Width = 300,
            Location = new Point(22, 256),
            TextAlign = ContentAlignment.MiddleCenter,
        };

        var pick = Theme.Button("版本选择", RoundButton.Style.Normal, 146, 34);
        pick.Location = new Point(22, 284);
        pick.Click += (_, _) => ShowPage(3);
        var cfg = Theme.Button("版本设置", RoundButton.Style.Normal, 146, 34);
        cfg.Location = new Point(176, 284);
        cfg.Click += (_, _) => VersionSettings();
        _btnPick = pick;
        _btnCfg = cfg;

        left.Controls.Add(seg);
        left.Controls.Add(avatar);
        left.Controls.Add(_homeAccName);
        left.Controls.Add(_homeAccKind);
        left.Controls.Add(accBtn);
        left.Controls.Add(play);
        left.Controls.Add(_homePlaySub);
        left.Controls.Add(pick);
        left.Controls.Add(cfg);
        left.Resize += (_, _) => LayoutHomeLeft(left);

        _homeLeft = left;

        // ---------- 右卡：版本信息 ----------
        var right = new Card { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0) };

        var rTitle = new Label
        {
            Text = "当前版本",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            AutoSize = true,
            Location = new Point(22, 18)
        };
        _homeVerName = new Label
        {
            Text = "—",
            Font = Theme.H1,
            ForeColor = Theme.Text,
            AutoSize = false,
            Height = 32,
            Width = 400,
            Location = new Point(22, 38)
        };
        var rState = new Panel { Location = new Point(22, 76), Size = new Size(460, 26), BackColor = Theme.Card };
        _homePillJava = new Pill("Java ?", Theme.AccentStart);
        _homePillJar = new Pill("客户端 ?", Theme.Green);
        _homePillRun = new Pill("运行时 ?", Theme.Muted);
        _homePillJava.Location = new Point(0, 0);
        _homePillJar.Location = new Point(84, 0);
        _homePillRun.Location = new Point(180, 0);
        rState.Controls.Add(_homePillJava);
        rState.Controls.Add(_homePillJar);
        rState.Controls.Add(_homePillRun);

        _homeDetail = new Label
        {
            Text = "",
            Font = Theme.Body,
            ForeColor = Theme.TextDim,
            AutoSize = false,
            Dock = DockStyle.Fill
        };
        var detailCard = new Card
        {
            Radius = 8,
            Fill = Theme.CardHi,
            Location = new Point(22, 114),
            Size = new Size(480, 130),
            Padding = new Padding(14, 12, 14, 12)
        };
        detailCard.Controls.Add(_homeDetail);
        _homeDetailCard = detailCard;

        var bRefresh = Theme.Button("刷新版本", RoundButton.Style.Normal, 88, 34);
        bRefresh.Location = new Point(22, 250);
        bRefresh.Icon = Glyph.Refresh;
        bRefresh.Click += (_, _) => { RefreshVersions(); RefreshHome(); };

        var bJava = Theme.Button("安装 Java", RoundButton.Style.Normal, 96, 34);
        bJava.Location = new Point(120, 250);
        bJava.Click += (_, _) => InstallJava();

        var bOpen = Theme.Button("打开目录", RoundButton.Style.Normal, 96, 34);
        bOpen.Location = new Point(226, 250);
        bOpen.Icon = Glyph.Folder;
        bOpen.Click += (_, _) => OpenMcDir();

        var bGo = Theme.Button("启动游戏", RoundButton.Style.Primary, 108, 34);
        bGo.Location = new Point(400, 250);
        bGo.Click += (_, _) => Launch();

        _btnHomeRefresh = bRefresh;
        _btnHomeJava = bJava;
        _btnHomeOpen = bOpen;
        _btnHomeGo = bGo;

        right.Controls.Add(rTitle);
        right.Controls.Add(_homeVerName);
        right.Controls.Add(rState);
        right.Controls.Add(detailCard);
        right.Controls.Add(bRefresh);
        right.Controls.Add(bJava);
        right.Controls.Add(bOpen);
        right.Controls.Add(bGo);
        right.Resize += (_, _) => LayoutHomeRight(right);

        _homeRight = right;

        grid.Controls.Add(left, 0, 0);
        grid.Controls.Add(right, 1, 0);
        page.Controls.Add(grid);
        return page;
    }

    /// <summary>胶囊按实际宽度排，换了字体或 DPI 也不会互相压住。</summary>
    private void LayoutHomePills()
    {
        if (_homePillJava == null) return;
        int x = 0;
        foreach (var p in new[] { _homePillJava, _homePillJar, _homePillRun })
        {
            p.Location = new Point(x, 0);
            x += p.Width + S(8);
        }
    }

    private void LayoutHomeLeft(Card card)
    {
        if (_homePlaySub == null || card.Height < S(200)) return;

        int w = card.Width - S(44);

        // 从「管理账号」下面开始，一块一块往下排；只用固定的设计间距，
        // 不再根据卡片高度反推——那样在缩放/布局时序不稳时会把按钮排到卡片外面。
        int block = S(54) + S(8) + S(18) + S(12) + S(34);
        int y = card.Height - S(18) - block;
        if (y > S(258)) y = S(258);
        if (y < S(172)) y = S(172);

        _bigPlay.SetBounds(S(22), y, w, S(54));
        y += S(54) + S(8);

        _homePlaySub.SetBounds(S(22), y, w, S(18));
        y += S(18) + S(12);

        int half = (w - S(12)) / 2;
        _btnPick.SetBounds(S(22), y, half, S(34));
        _btnCfg.SetBounds(S(22) + half + S(12), y, half, S(34));
    }

    private void LayoutHomeRight(Card card)
    {
        if (card.Height < S(200)) return;

        int w = card.Width - S(44);
        _homeVerName.Width = w;
        _homeDetailCard.Width = w;

        int by = card.Height - S(18) - S(34);
        if (by > S(300)) by = S(300);
        if (by < S(200)) by = S(200);

        _btnHomeRefresh.SetBounds(S(22), by, S(88), S(34));
        _btnHomeJava.SetBounds(S(22) + S(98), by, S(96), S(34));
        _btnHomeOpen.SetBounds(S(22) + S(202), by, S(96), S(34));
        _btnHomeGo.SetBounds(card.Width - S(22) - S(108), by, S(108), S(34));
    }

    private void RefreshHome()
    {
        if (_homeAccName == null) return;

        var acc = Auth.Load();
        var who = acc == null ? _player : acc.Name;
        _homeAccName.Text = acc == null ? "离线模式" : acc.Name;
        if (_segMs != null)
        {
            _segMs.Look = acc == null ? RoundButton.Style.Ghost : RoundButton.Style.Active;
            _segOff.Look = acc == null ? RoundButton.Style.Active : RoundButton.Style.Ghost;
            _segMs.Invalidate(); _segOff.Invalidate();
        }
        _homeAccName.ForeColor = acc == null ? Theme.Text : Theme.Green;
        _homeAccKind.Text = acc == null
            ? "玩家名 " + _player
            : (acc.Kind == "littleskin" ? "LittleSkin 外置登录" : "微软正版");
        if (_homeAvatar != null)
        {
            _homeAvatar.Letter = string.IsNullOrEmpty(who) ? "?" : who[..1].ToUpperInvariant();
            _homeAvatar.Tint = acc == null ? Theme.Muted : Theme.AccentStart;
            _homeAvatar.Invalidate();
        }

        var id = _verSelected;
        if (id == null)
        {
            _homeVerName.Text = "还没有选中版本";
            _homePillJava.SetCaption("Java ?");
            _homePillJar.SetCaption("客户端 ?");
            _homePillRun.SetCaption("运行时 ?");
            _homeDetail.Text = "去「版本」页选一个，或先安装一个版本。";
            _homePlaySub.Text = "还没选版本";
            return;
        }

        _homeVerName.Text = id;
        _homePlaySub.Text = id;

        int major = 0;
        int libs = 0;
        string assetIndex = "";
        try
        {
            var model = VersionLoader.Load(_mcDir, id);
            major = model.JavaMajor;
            libs = model.Libraries?.Count ?? 0;
            assetIndex = model.AssetIndex ?? "";
        }
        catch { }

        var component = JavaManager.ReadComponentFromVersion(_mcDir, id);
        var hasJar = File.Exists(Path.Combine(_mcDir, "versions", id, id + ".jar"));
        var javaw = component == null ? null : JavaManager.ResolveJavaw(_mcDir, component, major);

        _homePillJava.SetCaption(major > 0 ? $"Java {major}" : "Java ?");
        _homePillJar.SetCaption(hasJar ? "客户端已装" : "缺客户端");
        _homePillJar.Tint = hasJar ? Theme.Green : Theme.Red;
        _homePillRun.SetCaption(javaw == null ? "缺运行时" : "运行时就绪");
        _homePillRun.Tint = javaw == null ? Theme.Red : Theme.Green;
        LayoutHomePills();

        var lines = new List<string>
        {
            "游戏目录：" + _mcDir,
            "库文件：" + libs + " 个" + (string.IsNullOrEmpty(assetIndex) ? "" : "　资源索引：" + assetIndex),
            "Java： " + (javaw == null ? "没找到，点「安装 Java」" : $"Java {Program.GetJavaMajor(javaw)}（{component}）"),
        };
        if (javaw != null)
        {
            var jm = Program.GetJavaMajor(javaw);
            if (jm > major && major > 0) lines.Add($"提示：用的是 Java {jm} 跑要求 Java {major} 的版本，正常可用。");
        }
        lines.Add("内存： " + _memMb + " MB　（在「版本设置」里改）");
        _homeDetail.Text = string.Join(Environment.NewLine, lines);

        if (_homeLeft != null) LayoutHomeLeft(_homeLeft);
        if (_homeRight != null) LayoutHomeRight(_homeRight);
    }

    private static Control FindControlByName(Control root, string name)
    {
        foreach (Control c in root.Controls)
        {
            if (c.Name == name) return c;
            var hit = FindControlByName(c, name);
            if (hit != null) return hit;
        }
        return null;
    }

    // ================= 版本页 =================
    private Panel BuildVersionPage()
    {
        var page = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 6, 24, 10), BackColor = Theme.Bg };

        var bar = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Theme.Bg };
        var flow = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 760, WrapContents = false, BackColor = Theme.Bg };
        flow.Controls.Add(ToolbarButton("启动游戏", Launch, true, 108, Glyph.Play));
        flow.Controls.Add(ToolbarButton("刷新", RefreshVersions, false, 78, Glyph.Refresh));
        flow.Controls.Add(ToolbarButton("安装版本", InstallVersion, false, 96));
        flow.Controls.Add(ToolbarButton("安装 Java", InstallJava, false, 96));
        flow.Controls.Add(ToolbarButton("打开目录", OpenMcDir, false, 100, Glyph.Folder));
        bar.Controls.Add(flow);

        _verCount = new Label
        {
            Dock = DockStyle.Right,
            Width = 200,
            TextAlign = ContentAlignment.MiddleRight,
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            Text = ""
        };

        _verFlow = new ScrollPanel { Dock = DockStyle.Fill, Gap = 10 };
        _verFlow.Resize += (_, _) => LayoutVersionCards();

        page.Controls.Add(_verFlow);
        page.Controls.Add(bar);
        return page;
    }

    private RoundButton ToolbarButton(string text, Action act, bool primary, int width, Glyph? icon = null)
    {
        var b = Theme.Button(text, primary ? RoundButton.Style.Primary : RoundButton.Style.Normal, width, 34);
        b.Icon = icon;
        b.BackColor = Theme.Bg;
        b.Margin = new Padding(0, 6, 8, 0);
        b.Click += (_, _) => act();
        _busy.Add(b);
        return b;
    }

    private void RefreshVersions()
    {
        if (_verFlow == null) return;
        _verFlow.SuspendLayout();
        var prevSel = _verSelected;
        _verFlow.Clear();
        _verCards.Clear();
        _verSelected = null;

        var dir = Path.Combine(_mcDir, "versions");
        if (!Directory.Exists(dir))
        {
            Append($"没有版本目录：{dir}\n");
            _verFlow.ResumeLayout();
            return;
        }

        foreach (var vd in Directory.GetDirectories(dir).OrderByDescending(x => x))
        {
            var id = Path.GetFileName(vd);
            if (!File.Exists(Path.Combine(vd, id + ".json"))) continue;

            var major = 0;
            try { major = VersionLoader.Load(_mcDir, id).JavaMajor; } catch { }

            var component = JavaManager.ReadComponentFromVersion(_mcDir, id);
            var hasJar = File.Exists(Path.Combine(vd, id + ".jar"));
            var javaOk = component != null && JavaManager.ResolveJavaw(_mcDir, component, major) != null;

            _verFlow.Controls.Add(BuildVersionCard(id, major, hasJar, component, javaOk));
        }

        // 保持上次选中的版本，没有就选第一个
        var pickCard = _verCards.FirstOrDefault(x => x.id == prevSel);
        if (pickCard.card == null && _verCards.Count > 0) pickCard = _verCards[0];
        if (pickCard.card != null) { _verSelected = pickCard.id; pickCard.card.Selected = true; pickCard.card.Invalidate(); }
        _verFlow.ResumeLayout();
        _verFlow.Reset();
        _verCount.Text = $"共 {_verCards.Count} 个版本";
        if (_top != null) { _top.Right = _verCount.Text; _top.Invalidate(); }
        Append($"版本列表已刷新，共 {_verCards.Count} 个。\n");
        RefreshHome();
    }

    private void LayoutVersionCards()
    {
        if (_verFlow == null) return;
        _verFlow.Stack();
    }

    private Control BuildVersionCard(string id, int major, bool hasJar, string component, bool javaOk)
    {
        var card = new Card
        {
            Width = S(460),
            Height = S(96),
            Margin = new Padding(0, 0, 0, S(12)),
            HoverBorder = true,
            Padding = new Padding(S(18), S(14), S(18), S(12))
        };

        var name = new Label
        {
            Text = id,
            Font = Theme.Title,
            ForeColor = Theme.Text,
            BackColor = Theme.Card,
            AutoSize = false,
            Height = S(24),
            Width = S(340),
            Location = new Point(S(18), S(10))
        };

        var pJava = new Pill(major > 0 ? $"Java {major}" : "Java ?", Theme.AccentStart) { Location = new Point(S(18), S(42)) };
        var pJar = new Pill(hasJar ? "客户端已装" : "缺客户端", hasJar ? Theme.Green : Theme.Red) { Location = new Point(S(18) + pJava.Width + S(8), S(42)) };
        var pRun = new Pill(component == null ? "运行时未知" : javaOk ? "运行时就绪" : "缺运行时",
                            component == null ? Theme.Muted : javaOk ? Theme.Green : Theme.Red)
        { Location = new Point(S(18) + pJava.Width + pJar.Width + S(16), S(42)) };

        var hint = new Label
        {
            Text = component == null ? "按版本 json 判断不了要哪版 Java" : javaOk ? component : "点「安装 Java」补上 " + component,
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            BackColor = Theme.Card,
            AutoSize = false,
            Height = Theme.LineH(Theme.Small) + 4,
            Width = S(380),
            Location = new Point(S(18), S(70))
        };

        var go = Theme.Button("启动", RoundButton.Style.Primary, 80, 32);
        go.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        go.Location = new Point(card.Width - S(98), S(30));
        go.Click += (_, _) =>
        {
            _verSelected = id;
            Launch();
        };
        card.Resize += (_, _) => go.Location = new Point(card.Width - S(98), S(30));

        card.Controls.Add(name);
        card.Controls.Add(pJava);
        card.Controls.Add(pJar);
        card.Controls.Add(pRun);
        card.Controls.Add(hint);
        card.Controls.Add(go);

        void Select()
        {
            _verSelected = id;
            foreach (var (c, _) in _verCards) { c.Selected = false; c.Invalidate(); }
            card.Selected = true;
            card.Invalidate();
        }

        card.Click += (_, _) => Select();
        name.Click += (_, _) => Select();
        card.DoubleClick += (_, _) => { Select(); Launch(); };

        _verCards.Add((card, id));
        if (_verCards.Count == 1) Select();
        return card;
    }

    private string FindRuntime(string component)
    {
        var cands = new[]
        {
            Path.Combine(_mcDir, "runtime", component, "bin", "javaw.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                         ".minecraft", "runtime", component, "bin", "javaw.exe")
        };
        return cands.FirstOrDefault(File.Exists);
    }

    // ================= 下载页 =================
    private Panel BuildDownloadPage()
    {
        var page = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 6, 24, 10), BackColor = Theme.Bg };

        var wrap = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Bg };
        wrap.RowStyles.Add(new RowStyle(SizeType.Absolute, S(120)));
        wrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        wrap.RowStyles.Add(new RowStyle(SizeType.Absolute, S(52)));

        // 搜索条
        var searchCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(S(18), S(14), S(18), S(12)), Margin = new Padding(0, 0, 0, S(12)) };

        _dlSearch = new TextBox
        {
            Font = Theme.Body,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.CardHi,
            ForeColor = Theme.Text,
            Location = new Point(S(30), S(24)),
            Width = S(300)
        };
        _dlSearch.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) DoSearch(); };

        var searchBox = new Card { Radius = S(8), Fill = Theme.CardHi, Height = S(34), Location = new Point(S(18), S(22)) };
        searchBox.Controls.Add(_dlSearch);
        var ph = new Label
        {
            Text = "搜索模组 / 资源包 / 光影，例如 sodium、iris",
            Font = Theme.Small,
            ForeColor = Color.FromArgb(104, 114, 132),
            AutoSize = true,
            Location = new Point(S(10), S(9)),
            BackColor = Theme.CardHi
        };
        searchBox.Controls.Add(ph);
        ph.BringToFront();
        _dlSearch.TextChanged += (_, _) => ph.Visible = _dlSearch.Text.Length == 0;
        _dlSearch.Enter += (_, _) => ph.Visible = _dlSearch.Text.Length == 0;

        // 类型分段
        var seg = new Card { Radius = S(9), Fill = Theme.CardHi, Height = S(34), Width = S(246) };
        _tbMod = Theme.Button("模组", RoundButton.Style.Active, S(78), S(30));
        _tbRp = Theme.Button("资源包", RoundButton.Style.Ghost, S(80), S(30));
        _tbShader = Theme.Button("光影", RoundButton.Style.Ghost, S(72), S(30));
        _tbMod.BackColor = _tbRp.BackColor = _tbShader.BackColor = Theme.CardHi;
        _tbMod.Location = new Point(S(2), S(2));
        _tbRp.Location = new Point(S(82), S(2));
        _tbShader.Location = new Point(S(164), S(2));
        _tbMod.Click += (_, _) => PickType(0);
        _tbRp.Click += (_, _) => PickType(1);
        _tbShader.Click += (_, _) => PickType(2);
        seg.Controls.Add(_tbMod);
        seg.Controls.Add(_tbRp);
        seg.Controls.Add(_tbShader);

        _dlGame = new TextBox
        {
            Font = Theme.Body,
            BackColor = Theme.CardHi,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.None
        };
        var gameWrap = DarkField(_dlGame, S(386), S(70), S(120));
        _dlLoader = new Select();
        _dlLoader.SetItems("不限", "fabric", "forge", "neoforge", "quilt");
        _dlLoader.Location = new Point(S(566), S(70));
        _dlLoader.Width = S(112);

        var go = Theme.Button("搜索", RoundButton.Style.Primary, S(88), S(34));
        go.Click += (_, _) => DoSearch();
        var lSearch = Label2("搜索", 0, 0);
        var lType = Label2("类型", 0, 0);
        var lGame = Label2("游戏版本", 0, 0);
        var lLoader = Label2("加载器", 0, 0);

        searchCard.Controls.Add(searchBox);
        searchCard.Controls.Add(lSearch);
        searchCard.Controls.Add(seg);
        searchCard.Controls.Add(lType);
        searchCard.Controls.Add(gameWrap);
        searchCard.Controls.Add(lGame);
        searchCard.Controls.Add(_dlLoader);
        searchCard.Controls.Add(lLoader);
        searchCard.Controls.Add(go);

        void LayoutSearch()
        {
            int w = searchCard.Width;
            go.Location = new Point(w - S(18) - S(88), S(22));
            int boxW = Math.Max(S(240), w - S(18) - S(18) - S(88) - S(16));
            searchBox.Width = boxW;
            _dlSearch.Width = boxW - S(24);
            lSearch.Location = new Point(S(18), S(2));

            // 第二行按控件实际宽度顺排，避免高 DPI 下标签被输入框压住
            lType.Location = new Point(S(18), S(76));
            seg.Location = new Point(lType.Right + S(10), S(70));
            lGame.Location = new Point(seg.Right + S(20), S(76));
            gameWrap.Location = new Point(lGame.Right + S(8), S(70));
            lLoader.Location = new Point(gameWrap.Right + S(20), S(76));
            _dlLoader.Location = new Point(lLoader.Right + S(8), S(70));
        }
        searchCard.Resize += (_, _) => LayoutSearch();

        _dlFlow = new ScrollPanel { Dock = DockStyle.Fill, Gap = 10 };
        _dlFlow.Resize += (_, _) => ResizeCards();

        _dlEmpty = new DownloadEmpty(S) { Height = S(220) };
        _dlFlow.Controls.Add(_dlEmpty);

        // 底部
        var foot = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, BackColor = Theme.Bg, Padding = new Padding(0, 8, 0, 0) };
        foot.Controls.Add(ToolbarButton("导入本地文件", ImportLocal, false, 132, Glyph.Folder));
        _dlStatus = new Label
        {
            Text = "搜到 0 个结果",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            AutoSize = true,
            Margin = new Padding(10, 12, 0, 0)
        };
        foot.Controls.Add(_dlStatus);

        wrap.Controls.Add(searchCard, 0, 0);
        wrap.Controls.Add(_dlFlow, 0, 1);
        wrap.Controls.Add(foot, 0, 2);
        page.Controls.Add(wrap);
        return page;
    }

    private void ResizeCards()
    {
        if (_dlEmpty != null)
        {
            _dlEmpty.Height = S(230);
            // 宽度跟着面板走，文字居中换行；写死宽度在高 DPI 下会被右边切掉
            _dlEmpty.Width = Math.Max(S(320), _dlFlow.ClientSize.Width - _dlFlow.Padding.Horizontal - S(10));
        }
        _dlFlow.Stack();
    }

    private static Label Label2(string text, int x, int y) => new()
    {
        Text = text,
        Font = Theme.Small,
        ForeColor = Theme.Muted,
        AutoSize = true,
        Margin = new Padding(0, y + 8, 8, 0)
    };

    /// <summary>深色输入框外壳：圆角深底 + 1px 描边，里面塞 TextBox。</summary>
    private static Card DarkField(Control inner, int x, int y, int w)
    {
        var wrap = new Card
        {
            Radius = 8,
            Fill = Theme.CardHi,
            Location = new Point(x, y),
            Size = new Size(w, 30),
            Padding = new Padding(9, 0, 9, 0)
        };
        if (inner is TextBox tb)
        {
            tb.BorderStyle = BorderStyle.None;
            tb.BackColor = Theme.CardHi;
            tb.ForeColor = Theme.Text;
            tb.Font = Theme.Body;
        }
        inner.Dock = DockStyle.Fill;
        wrap.Controls.Add(inner);
        return wrap;
    }

    private static ComboBox Combo(int width, bool editable = false)
    {
        var c = new ComboBox
        {
            Width = width,
            Font = Theme.Body,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.CardHi,
            ForeColor = Theme.Text,
            DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList,
            Margin = new Padding(0, 24, 12, 0)
        };
        return c;
    }

    private void PickType(int i)
    {
        _tbMod.Look = i == 0 ? RoundButton.Style.Active : RoundButton.Style.Ghost;
        _tbRp.Look = i == 1 ? RoundButton.Style.Active : RoundButton.Style.Ghost;
        _tbShader.Look = i == 2 ? RoundButton.Style.Active : RoundButton.Style.Ghost;
        _tbMod.Invalidate(); _tbRp.Invalidate(); _tbShader.Invalidate();
        _dlLoader.Enabled = i == 0;
    }

    private string CurrentType => _tbRp.Look == RoundButton.Style.Active ? "resourcepack"
                                : _tbShader.Look == RoundButton.Style.Active ? "shader" : "mod";

    private void SeedDownloadDefaults()
    {
        
        var dir = Path.Combine(_mcDir, "versions");
        string best = null;

        if (Directory.Exists(dir))
            foreach (var id in Directory.GetDirectories(dir).Select(Path.GetFileName).OrderByDescending(x => x))
            {
                
                if (best == null && System.Text.RegularExpressions.Regex.IsMatch(id, @"^\d+\.\d+(\.\d+)?$"))
                    best = id;
            }

        if (best == null)
        {
            var any = Directory.Exists(dir)
                ? Directory.GetDirectories(dir).Select(Path.GetFileName)
                    .Select(StripVersion)
                    .FirstOrDefault(v => System.Text.RegularExpressions.Regex.IsMatch(v ?? "", @"^\d+\.\d+(\.\d+)?$"))
                : null;
            best = any;
        }

        if (best != null) _dlGame.Text = best;
        else _dlGame.Text = "1.20.1";
    }

    private void DoSearch()
    {
        var type = CurrentType;
        var loader = type == "mod" && _dlLoader.SelectedIndex > 0 ? _dlLoader.SelectedItem?.ToString() : null;
        var game = StripVersion((_dlGame.Text ?? "").Trim());
        var query = _dlSearch.Text ?? "";

        Busy(true, $"搜索：{(string.IsNullOrWhiteSpace(query) ? "热门" : query)}　版本 {game}");
        Task.Run(() =>
        {
            try
            {
                var hits = Modrinth.Search(query, type, game, loader);
                BeginInvoke(new Action(() =>
                {
                    RenderResults(hits);
                    Busy(false);
                    Append($"搜到 {hits.Count} 个结果。\n");
                }));
            }
            catch (Exception ex)
            {
                BeginInvoke(new Action(() => { Busy(false); Append("搜索失败：" + ex.Message + "\n"); }));
            }
        });
    }

    private void RenderResults(List<MrProject> hits)
    {
        _dlHits.Clear();
        _dlHits.AddRange(hits);
        _dlFlow.SuspendLayout();
        _dlFlow.Clear();
        _dlEmpty = null;

        foreach (var p in hits)
        {
            var card = new Card
            {
                Height = S(96),
                Width = Math.Max(S(420), _dlFlow.ClientSize.Width - S(26)),
                Margin = new Padding(0, 0, 0, S(10)),
                Padding = new Padding(S(18), S(14), S(16), S(12)),
                HoverBorder = true
            };

            var title = new Label
            {
                Text = p.Title,
                Font = Theme.Title,
                ForeColor = Theme.Text,
                AutoSize = false,
                Height = S(22),
                Width = card.Width - S(200),
                Location = new Point(S(18), S(14))
            };
            var meta = new Label
            {
                Text = $"{p.Author ?? "未知作者"}　·　下载 {(p.Downloads > 1_000_000 ? (p.Downloads / 1_000_000.0).ToString("F1") + "M" : p.Downloads / 1000 + "K")}",
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                AutoSize = false,
                Height = S(18),
                Width = card.Width - S(200),
                Location = new Point(S(18), S(38))
            };
            var desc = new Label
            {
                Text = p.Description ?? "",
                Font = Theme.Small,
                ForeColor = Color.FromArgb(158, 168, 186),
                BackColor = Theme.Card,
                AutoSize = false,
                Height = S(20),
                Width = card.Width - S(200),
                Location = new Point(S(18), S(58))
            };

            var install = Theme.Button("安装", RoundButton.Style.Primary, 78, 32);
            install.Location = new Point(card.Width - S(96), S(32));
            var project = p;
            install.Click += (_, _) => InstallProject(project);
            card.DoubleClick += (_, _) => InstallProject(project);

            card.Controls.Add(title);
            card.Controls.Add(meta);
            card.Controls.Add(desc);
            card.Controls.Add(install);
            _dlFlow.Controls.Add(card);
        }

        _dlFlow.ResumeLayout();
        _dlFlow.Reset();
        _dlStatus.Text = $"搜到 {hits.Count} 个结果";
    }

    private void InstallProject(MrProject p)
    {
        var type = p.Type is "resourcepack" or "shader" ? p.Type : CurrentType;
        var loader = type == "mod" && _dlLoader.SelectedIndex > 0 ? _dlLoader.SelectedItem?.ToString() : null;
        var game = StripVersion((_dlGame.Text ?? "").Trim());
        var target = Modrinth.TargetDir(_mcDir, type);

        Busy(true, $"准备安装 {p.Title} ...");
        Task.Run(() =>
        {
            try
            {
                var vers = Modrinth.Versions(p.Id, game, loader);
                if (vers.Count == 0)
                {
                    BeginInvoke(new Action(() =>
                    {
                        Busy(false);
                        Append($"没有匹配的版本（游戏版本 {game}，加载器 {loader ?? "不限"}）。\n");
                    }));
                    return;
                }

                var path = Modrinth.Install(vers[0], target, s => Console.WriteLine(s));
                BeginInvoke(new Action(() =>
                {
                    Busy(false);
                    Append($"版本 {vers[0].VersionNumber} → {path}\n");
                    _dlStatus.Text = "已装：" + Path.GetFileName(path);
                }));
            }
            catch (Exception ex)
            {
                BeginInvoke(new Action(() => { Busy(false); Append("安装失败：" + ex.Message + "\n"); }));
            }
        });
    }

    private static string StripVersion(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return raw;
        var m = System.Text.RegularExpressions.Regex.Match(raw, @"\d+\.\d+(\.\d+)?");
        return m.Success ? m.Value : raw;
    }

    private void ImportLocal()
    {
        var type = CurrentType;
        var target = Modrinth.TargetDir(_mcDir, type);
        using var dlg = new OpenFileDialog
        {
            Title = "选要导入的包（.jar / .zip）",
            Filter = "模组或资源包|*.jar;*.zip|所有文件|*.*",
            Multiselect = true
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        Directory.CreateDirectory(target);
        foreach (var src in dlg.FileNames)
        {
            var dest = Path.Combine(target, Path.GetFileName(src));
            File.Copy(src, dest, true);
            Append("已导入：" + dest + "\n");
        }
        _dlStatus.Text = $"导入 {dlg.FileNames.Length} 个文件";
    }

    // ================= 账号页 =================
    /// <summary>把输入框塞进一个深色圆角底，去掉 WinForms 默认的亮边框。</summary>
    private static Card Field(TextBox tb, int x, int y, int width)
    {
        var box = new Card { Radius = 8, Fill = Theme.CardHi, Height = 34, Width = width, Location = new Point(x, y) };
        tb.BorderStyle = BorderStyle.None;
        tb.BackColor = Theme.CardHi;
        tb.ForeColor = Theme.Text;
        tb.Font = Theme.Body;
        tb.Location = new Point(10, 7);
        tb.Width = width - 20;
        box.Controls.Add(tb);
        return box;
    }

    private Panel BuildAccountPage()
    {
        // 页面可能比可视区高（小窗口时），用 AutoScroll 兜住，滚轮可以滚，不裁内容
        var page = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(24, 6, 24, 10),
            BackColor = Theme.Bg,
            AutoScroll = true
        };

        var wrap = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 376,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Bg
        };
        wrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
        wrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 132));
        wrap.RowStyles.Add(new RowStyle(SizeType.Absolute, 152));

        // 当前账号
        var c1 = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0, 0, 0, 12) };
        var avatar = new Avatar { Size = new Size(48, 48), Location = new Point(20, 20), Letter = "?" };
        _accAvatar = avatar;

        _accName = new Label
        {
            Text = "未登录",
            Font = Theme.H1,
            ForeColor = Theme.Text,
            AutoSize = false,
            Height = Theme.LineH(Theme.H1) + 6,
            Width = 420,
            Location = new Point(84, 18)
        };
        _accKind = new Label
        {
            Text = "离线模式启动，玩家名 " + _player,
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            AutoSize = false,
            Height = Theme.LineH(Theme.Small) + 6,
            Width = 460,
            Location = new Point(84, 50)
        };
        var logout = Theme.Button("退出登录", RoundButton.Style.Normal, 100, 34);
        logout.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        logout.Location = new Point(c1.Width - 120, 34);
        logout.Click += (_, _) => Logout();

        c1.Controls.Add(avatar);
        c1.Controls.Add(_accName);
        c1.Controls.Add(_accKind);
        c1.Controls.Add(logout);
        c1.Resize += (_, _) => logout.Location = new Point(c1.Width - 122, 34);

        // 微软
        var c2 = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0, 0, 0, 12) };
        var t2 = new Label { Text = "微软正版登录", Font = Theme.H2, ForeColor = Theme.Text, AutoSize = true, Location = new Point(20, 16) };
        var d2 = new Label
        {
            Text = "设备码登录，密码只在微软官方页面输入，程序不接触。需要先注册一个 Azure 应用的客户端 ID。",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            AutoSize = false,
            Height = 18,
            Width = 720,
            Location = new Point(20, 44)
        };
        _accClientId = new TextBox();
        var savedId = ReadClientId();
        if (!string.IsNullOrEmpty(savedId)) _accClientId.Text = savedId;
        var idBox = Field(_accClientId, 20, 74, 360);
        var loginMs = Theme.Button("开始登录", RoundButton.Style.Primary, 110, 34);
        loginMs.Location = new Point(392, 74);
        loginMs.Click += (_, _) => LoginMicrosoft(_accClientId.Text);

        var help = Theme.Button("怎么注册？", RoundButton.Style.Ghost, 100, 34);
        help.Location = new Point(512, 74);
        help.Click += (_, _) => MessageBox.Show(this,
            "1. 打开 portal.azure.com → 应用注册 → 新注册\n" +
            "2. 账户类型选「仅此组织目录中的账户」，重定向 URI 留空\n" +
            "3. 进入应用 → 身份验证 → 高级设置 → 「允许公共客户端流」选“是”并保存\n" +
            "4. 概览页复制「应用程序(客户端) ID」，填到左边",
            "注册客户端 ID", MessageBoxButtons.OK, MessageBoxIcon.Information);

        c2.Controls.Add(t2);
        c2.Controls.Add(d2);
        c2.Controls.Add(idBox);
        c2.Controls.Add(loginMs);
        c2.Controls.Add(help);

        // LittleSkin
        var c3 = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 16) };
        var t3 = new Label { Text = "LittleSkin 外置登录", Font = Theme.H2, ForeColor = Theme.Text, AutoSize = true, Location = new Point(20, 16) };
        var d3 = new Label
        {
            Text = "验证走 littleskin.cn；启动时自动带上 authlib-injector。账号需先在网站建好角色。",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            AutoSize = false,
            Height = 18,
            Width = 660,
            Location = new Point(20, 40)
        };
        _lsUser = new TextBox();
        _lsPass = new TextBox { UseSystemPasswordChar = true };
        var userBox = Field(_lsUser, 20, 86, 200);
        var passBox = Field(_lsPass, 232, 86, 200);
        var loginLs = Theme.Button("登录", RoundButton.Style.Primary, 96, 34);
        loginLs.Location = new Point(446, 86);
        loginLs.Click += (_, _) => LoginLittleSkin(_lsUser.Text, _lsPass.Text);

        var tipUser = new Label { Text = "邮箱 / 用户名", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(20, 66) };
        var tipPass = new Label { Text = "密码", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(232, 66) };

        c3.Controls.Add(t3);
        c3.Controls.Add(d3);
        c3.Controls.Add(tipUser);
        c3.Controls.Add(userBox);
        c3.Controls.Add(tipPass);
        c3.Controls.Add(passBox);
        c3.Controls.Add(loginLs);

        wrap.Controls.Add(c1, 0, 0);
        wrap.Controls.Add(c2, 0, 1);
        wrap.Controls.Add(c3, 0, 2);
        page.Controls.Add(wrap);
        HideBar(page);
        return page;
    }

    private void RefreshAccount()
    {
        var acc = Auth.Load();

        var chip = Controls.Find("accName", true).FirstOrDefault() as Label;
        var chipKind = Controls.Find("accKind", true).FirstOrDefault() as Label;
        if (chip != null) chip.Text = acc?.Name ?? "离线模式";
        if (chipKind != null) chipKind.Text = acc == null ? "未登录" : acc.Kind == "littleskin" ? "LittleSkin" : "微软正版";

        if (_accName != null)
        {
            _accName.Text = acc?.Name ?? "未登录";
            _accName.ForeColor = acc == null ? Theme.Text : Theme.Green;
            _accKind.Text = acc == null
                ? "离线模式启动，玩家名 " + _player
                : acc.Kind == "littleskin" ? "LittleSkin 外置登录 · " + acc.Uuid : "微软正版 · " + acc.Uuid;
        }

        RefreshHome();
    }

    /// <summary>PCL 那样一步登录：已经存了 client_id 就直接弹验证码登录框；没存过就先要一次。</summary>
    private void LoginMicrosoftFlow()
    {
        var acc = Auth.Load();
        if (acc != null && acc.Kind != "littleskin")
        {
            Append($"{acc.Name} 已经是登录状态，不用再登。要换号先「退出登录」。\n");
            return;
        }

        var id = ReadClientId();
        if (string.IsNullOrWhiteSpace(id))
        {
            id = AskClientId();
            if (string.IsNullOrWhiteSpace(id)) return;
        }
        LoginMicrosoft(id);
    }

    /// <summary>第一次登录时问一下 Azure 客户端 ID（只问一次，之后记住）。</summary>
    private string AskClientId()
    {
        var f = new Form
        {
            Text = "登录微软账号",
            ClientSize = new Size(520, 258),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = Theme.Bg,
            ForeColor = Theme.Text,
            Font = Theme.Body
        };
        var t1 = new Label
        {
            Text = "第一次登录要填一次 Azure 应用的客户端 ID，之后不用再填。",
            Font = Theme.Body,
            ForeColor = Theme.Text,
            AutoSize = false,
            Width = 472,
            Height = Theme.LineH(Theme.Body) + 6,
            Location = new Point(24, 18)
        };
        var t2 = new Label
        {
            Text = "自己注册一个（免费，两分钟），步骤点下面按钮看：",
            Font = Theme.Small,
            ForeColor = Theme.Muted,
            AutoSize = false,
            Width = 472,
            Height = Theme.LineH(Theme.Small) + 6,
            Location = new Point(24, 44)
        };
        var box = new TextBox
        {
            Font = Theme.Body,
            BackColor = Theme.CardHi,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.None
        };
        var wrap = DarkField(box, 24, 72, 472);

        var help = Theme.Button("怎么注册？", RoundButton.Style.Ghost, 100, 32);
        help.Location = new Point(24, 118);
        help.Click += (_, _) => MessageBox.Show(f,
            "1. 打开 portal.azure.com → 应用注册 → 新注册\n" +
            "2. 账户类型选「仅此组织目录中的账户」，重定向 URI 留空\n" +
            "3. 进应用 → 身份验证 → 高级设置 → 「允许公共客户端流」选“是”并保存\n" +
            "4. 概览页复制「应用程序(客户端) ID」填到上面",
            "注册客户端 ID", MessageBoxButtons.OK, MessageBoxIcon.Information);

        var ok = Theme.Button("开始登录", RoundButton.Style.Primary, 108, 34);
        ok.Location = new Point(276, 200);
        ok.DialogResult = DialogResult.OK;
        var no = Theme.Button("取消", RoundButton.Style.Normal, 84, 34);
        no.Location = new Point(392, 200);
        no.DialogResult = DialogResult.Cancel;

        f.Controls.AddRange(new Control[] { t1, t2, wrap, help, ok, no });
        f.AcceptButton = ok;
        f.CancelButton = no;

        if (f.ShowDialog(this) != DialogResult.OK) return null;
        var v = box.Text.Trim();
        if (string.IsNullOrWhiteSpace(v)) return null;
        WriteClientId(v);
        return v;
    }

    private void LoginMicrosoft(string clientId)
    {
        if (string.IsNullOrWhiteSpace(clientId)) { Append("先填客户端 ID。\n"); return; }
        WriteClientId(clientId.Trim());

        Busy(true, "微软登录：浏览器里输代码授权");

        // 像 PCL2 那样弹一个自己的框，把验证码大字显示出来，可以复制 / 重开网页
        CodeDialog dlg = null;
        BeginInvoke(new Action(() =>
        {
            var f = new Form
            {
                Text = "登录 Minecraft",
                ClientSize = new Size(460, 240),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = Theme.Bg,
                ForeColor = Theme.Text,
                Font = Theme.Body
            };
            var tip = new Label
            {
                Text = "登录网页会自动打开，在网页里输入下面这串代码（已自动复制）：",
                ForeColor = Theme.TextDim,
                AutoSize = false,
                Width = 420,
                Height = 40,
                Location = new Point(20, 16)
            };
            var codeBox = new TextBox
            {
                Text = "正在向微软要代码 ...",
                Font = new Font("Consolas", 18F, FontStyle.Bold),
                ForeColor = Theme.AccentStart,
                BackColor = Theme.CardHi,
                BorderStyle = BorderStyle.None,
                ReadOnly = true,
                TextAlign = HorizontalAlignment.Center,
                Dock = DockStyle.Fill
            };
            var codeWrap = DarkField(codeBox, 20, 62, 420);
            codeWrap.Height = 52;

            var hint = new Label
            {
                Text = "等你在网页上同意，这个窗口会自己关掉。",
                ForeColor = Theme.Muted,
                Font = Theme.Small,
                AutoSize = false,
                Width = 420,
                Height = 20,
                Location = new Point(20, 126)
            };

            var reopen = Theme.Button("重新打开网页", RoundButton.Style.Normal, 118, 34);
            reopen.Location = new Point(20, 168);
            var copy = Theme.Button("复制代码", RoundButton.Style.Primary, 100, 34);
            copy.Location = new Point(146, 168);
            var cancel = Theme.Button("取消", RoundButton.Style.Normal, 84, 34);
            cancel.Location = new Point(254, 168);

            var codeText = "";
            var uriText = "";
            reopen.Click += (_, _) =>
            {
                if (!string.IsNullOrEmpty(uriText))
                    try { Process.Start(new ProcessStartInfo(uriText) { UseShellExecute = true }); } catch { }
            };
            copy.Click += (_, _) =>
            {
                if (string.IsNullOrEmpty(codeText)) return;
                try { Clipboard.SetText(codeText); Append("验证码已复制：" + codeText + "\n"); } catch { }
            };
            cancel.Click += (_, _) => f.Close();

            f.Controls.AddRange(new Control[] { tip, codeWrap, hint, reopen, copy, cancel });
            f.CancelButton = cancel;

            dlg = new CodeDialog(f, (code, uri) =>
            {
                codeText = code;
                uriText = uri;
                codeBox.Text = code;
                try { Clipboard.SetText(code); } catch { }
            }, () => { try { f.Close(); } catch { } });

            f.Show(this);
        }));

        Task.Run(() =>
        {
            int code = Auth.Login(clientId.Trim(), (user, uri) =>
            {
                try { BeginInvoke(new Action(() => dlg?.ShowCode?.Invoke(user, uri))); } catch { }
            });
            BeginInvoke(new Action(() =>
            {
                Busy(false);
                dlg?.Close2?.Invoke();
                RefreshAccount();
                if (code != 0) Append("微软登录没成功，看上面的提示。\n");
            }));
        });
    }

    /// <summary>登录框的小包装：主线程更新验证码，登录结束时关掉。</summary>
    private sealed class CodeDialog
    {
        public Action<string, string> ShowCode;
        public Action Close2;

        public CodeDialog(Form f, Action<string, string> showCode, Action close)
        {
            ShowCode = showCode;
            Close2 = close;
        }
    }

    private void LoginLittleSkin(string user, string pass)
    {
        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pass))
        {
            Append("LittleSkin 要填用户名和密码。\n");
            return;
        }

        Busy(true, "LittleSkin 登录中 ...");
        Task.Run(() =>
        {
            Account acc = null;
            try
            {
                LittleSkin.EnsureInjector(_mcDir, s => Console.WriteLine(s));
                acc = LittleSkin.Login(user.Trim(), pass, s => Console.WriteLine(s));
            }
            catch (Exception ex)
            {
                Console.WriteLine("LittleSkin 异常：" + ex.Message);
            }

            BeginInvoke(new Action(() =>
            {
                Busy(false);
                _lsPass.Text = "";
                RefreshAccount();
                if (acc != null) Append("之后启动会自动带外置登录参数。\n");
            }));
        });
    }

    private void Logout()
    {
        try
        {
            File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                                     "MiniLauncher", "account.json"));
            Append("已退出登录。\n");
        }
        catch (Exception ex) { Append("删除账号失败：" + ex.Message + "\n"); }
        RefreshAccount();
    }

    private static string ClientIdPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniLauncher", "clientid.txt");

    private static string ReadClientId()
    {
        try { return File.Exists(ClientIdPath) ? File.ReadAllText(ClientIdPath).Trim() : null; } catch { return null; }
    }

    private static void WriteClientId(string id)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ClientIdPath)!);
            File.WriteAllText(ClientIdPath, id);
        }
        catch { }
    }

    // ================= 动作 =================
    private void InstallVersion()
    {
        using var f = new Form
        {
            Text = "安装版本",
            ClientSize = new Size(480, 200),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = Theme.Bg,
            ForeColor = Theme.Text,
            Font = Theme.Body
        };
        var l = new Label { Text = "版本 ID（和 Mojang 清单一致，比如 1.20.1）", Left = 20, Top = 18, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small };
        var t = new TextBox { Left = 20, Top = 42, Width = 440, Text = "1.20.1", BackColor = Theme.CardHi, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
        var cb = new CheckBox { Text = "同时下载资源文件（约 500MB，不下没有声音和纹理）", Left = 20, Top = 80, Width = 440, ForeColor = Theme.Text };
        var ok = Theme.Button("开始安装", RoundButton.Style.Primary, 104, 34);
        ok.Left = 240; ok.Top = 120; ok.DialogResult = DialogResult.OK;
        var no = Theme.Button("取消", RoundButton.Style.Normal, 84, 34);
        no.Left = 356; no.Top = 120; no.DialogResult = DialogResult.Cancel;
        f.Controls.AddRange(new Control[] { l, t, cb, ok, no });
        f.AcceptButton = ok;
        f.CancelButton = no;

        if (f.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(t.Text)) return;

        var id = t.Text.Trim();
        var assets = cb.Checked;
        Busy(true, $"安装 {id} ...");
        Task.Run(() =>
        {
            int code = Installer.Install(_mcDir, id, assets);
            BeginInvoke(new Action(() =>
            {
                Busy(false);
                RefreshVersions();
                SeedDownloadDefaults();
                if (code != 0) Append("安装没成功，看上面的日志。\n");
            }));
        });
    }

    private void InstallJava()
    {
        var id = _verSelected;
        if (id == null) { Append("先点一张版本卡片选中它。\n"); return; }

        var component = JavaManager.ReadComponentFromVersion(_mcDir, id) ?? "java-runtime-gamma";
        Busy(true, $"安装 Java：{component}");
        Task.Run(() =>
        {
            int code = JavaManager.Install(_mcDir, component, id);
            BeginInvoke(new Action(() =>
            {
                Busy(false);
                RefreshVersions();
                if (code != 0) Append("Java 没装成，看上面的日志。\n");
            }));
        });
    }

    private void OpenMcDir()
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + _mcDir + "\"") { UseShellExecute = true }); }
        catch (Exception ex) { Append("打不开目录：" + ex.Message + "\n"); }
    }

    private void Launch()
    {
        var id = _verSelected;
        if (id == null) { Append("先点一张版本卡片选中它。\n"); return; }

        try
        {
            var opt = new Options { McDir = _mcDir, Version = id, Player = _player, MaxMem = _memMb, Java = _javaPath };
            opt.Account = Auth.EnsureFresh(Auth.Load());

            var model = VersionLoader.Load(_mcDir, id);
            var cmd = Program.BuildCommand(model, opt);

            var major = Program.GetJavaMajor(cmd.FileName);
            if (major > 0 && major < model.JavaMajor)
            {
                Append($"注意：{id} 要 Java {model.JavaMajor} 起，现在是 {major}。\n");
                if (MessageBox.Show(this, $"这个版本要 Java {model.JavaMajor} 起，当前是 {major}，起不来。\n先装 Java？",
                                    "Java 版本太低", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    InstallJava();
                    return;
                }
            }

            // 缺 assets 提醒
            var indexPath = Path.Combine(_mcDir, "assets", "indexes", (model.AssetIndex ?? "") + ".json");
            if (!File.Exists(indexPath))
                Append("提示：这个实例没有资源文件，游戏能开但没声音没纹理。\n");

            var psi = new ProcessStartInfo(cmd.FileName)
            {
                WorkingDirectory = _mcDir,
                UseShellExecute = false
            };
            foreach (var a in cmd.ArgumentList) psi.ArgumentList.Add(a);

            var p = Process.Start(psi);
            var who = opt.Account == null ? "离线 " + _player : opt.Account.Name;
            Append(p == null ? "进程没起来，检查 java 路径。\n" : $"已启动 {id}（{who}），PID {p.Id}。\n");
        }
        catch (Exception ex)
        {
            Append("启动失败：" + ex.Message + "\n");
        }
    }

    private void Busy(bool on, string note = null)
    {
        _bar.Visible = on;
        _bar.MarqueeAnimationSpeed = on ? 30 : 0;
        foreach (var c in _busy) c.Enabled = !on;
        if (!string.IsNullOrEmpty(note)) Append("\n" + note + "\n");
    }

    private void Append(string text)
    {
        if (string.IsNullOrEmpty(text) || _log.IsDisposed) return;
        if (_log.InvokeRequired)
        {
            try { _log.BeginInvoke(new Action(() => Append(text))); } catch { }
            return;
        }
        _log.AppendText(text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine));
        _log.SelectionStart = _log.TextLength;
        _log.ScrollToCaret();
    }

    // ================= 入口 =================
    public static void Run(string mcDir, string player)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try { Application.SetHighDpiMode(HighDpiMode.SystemAware); } catch { }
        Application.Run(new Ui(mcDir, player));
    }

    /// <summary>把某个页面渲染成 PNG，用来在命令行下检查排版。</summary>
    public static void Shot(string mcDir, string player, string path, int page)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try { Application.SetHighDpiMode(HighDpiMode.SystemAware); } catch { }

        // 先定缩放比再建窗体，保证构造时 S() 用的就是目标 DPI
        var sc = Environment.GetEnvironmentVariable("ML_SHOT_SCALE");
        if (float.TryParse(sc, out var sf) && sf > 0.5f) Theme.ForceScale = sf;
        NoAutoEnv = true;   // 截图只画界面：不建 .minecraft、不自动装版本

        var ui = new Ui(mcDir, player)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-20000, -20000),
            ShowInTaskbar = false,
            Opacity = 0
        };
        ui.Show();
        Application.DoEvents();
        ui.RefreshVersions();
        ui.RefreshAccount();
        ui.SeedDownloadDefaults();
        ui.ShowPage(page);
        Application.DoEvents();
        Application.DoEvents();

        System.Threading.Thread.Sleep(200);
        Application.DoEvents();

        // 只画客户区里的根面板，避免把窗口边框和标题栏也画进来
        var root = ui.Controls[0];
        using var bmp = new Bitmap(root.Width, root.Height);
        root.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        ui.Close();
    }

    /// <summary>顶部标题栏：页面标题 + 副标题 + 右侧计数。</summary>
    private sealed class TopBar : Control
    {
        public string Title = "";
        public string Sub = "";
        public string Right = "";

        public TopBar()
        {
            Dock = DockStyle.Fill;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using (var line = new Pen(Theme.Line))
                g.DrawLine(line, 24, Height - 1, Width - 24, Height - 1);

            TextRenderer.DrawText(g, Title, Theme.H1, new Rectangle(24, 14, Width - 48, 30), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, Sub, Theme.Small, new Rectangle(25, 44, Width - 48, 20), Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            if (!string.IsNullOrEmpty(Right))
            {
                var w = TextRenderer.MeasureText(Right, Theme.Small).Width + 22;
                var box = new Rectangle(Width - 24 - w, 20, w, 24);
                using var path = Theme.Round(box, 7);
                using (var b = new SolidBrush(Theme.CardHi)) g.FillPath(b, path);
                using var pen = new Pen(Theme.Line);
                g.DrawPath(pen, path);
                TextRenderer.DrawText(g, Right, Theme.Small, box, Theme.TextDim,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }

    /// <summary>下载页没有结果时的空状态：一个下载图标 + 两行说明，宽度跟着面板走。</summary>
    private sealed class DownloadEmpty : Control    {
        private readonly Func<int, int> _s;

        public DownloadEmpty(Func<int, int> scale)
        {
            _s = scale;
            DoubleBuffered = true;
            BackColor = Theme.Bg;
            Font = Theme.Body;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            int s(int v) => _s(v);
            int cx = Width / 2;

            // 圆形底 + 下载箭头，画在正中偏上
            int r = s(30);
            var circle = new Rectangle(cx - r, s(22), r * 2, r * 2);
            using (var b = new SolidBrush(Theme.CardHi)) g.FillEllipse(b, circle);
            using (var pen = new Pen(Theme.Line, Math.Max(1f, s(1))))
                g.DrawEllipse(pen, circle);

            using (var pen = new Pen(Color.FromArgb(126, 140, 162), Math.Max(2f, s(2)))
                   { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                int top = circle.Top + s(10), bot = circle.Bottom - s(10);
                g.DrawLine(pen, cx, top, cx, bot - s(6));
                g.DrawLine(pen, cx - s(7), bot - s(13), cx, bot - s(6));
                g.DrawLine(pen, cx + s(7), bot - s(13), cx, bot - s(6));
            }

            var titleBox = new Rectangle(s(16), circle.Bottom + s(16), Width - s(32), s(26));
            TextRenderer.DrawText(g, "上面填关键词，然后按「搜索」", new Font(Theme.Body.FontFamily, Theme.Body.Size + 1.5f, FontStyle.Bold),
                titleBox, Theme.TextDim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPrefix);

            var subBox = new Rectangle(s(24), titleBox.Bottom + s(8), Width - s(48), s(48));
            TextRenderer.DrawText(g, "模组装进 mods，资源包装进 resourcepacks，光影装进 shaderpacks",
                Theme.Small, subBox, Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }
    private sealed class LogWriter : TextWriter
    {
        private readonly Action<string> _sink;
        public LogWriter(Action<string> sink) => _sink = sink;
        public override Encoding Encoding => Encoding.UTF8;
        public override void Write(char value) => _sink(value.ToString());
        public override void Write(string value) => _sink(value);
        public override void WriteLine(string value) => _sink(value + "\n");
    }
}
