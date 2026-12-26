using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MiniLauncher;

/// <summary>配色、字体、基础控件。整体对齐 PCL2 的深色风格：冷灰底 + 蓝紫点缀 + 细边框卡片。</summary>
internal static class Theme
{
    // ===== 色板 =====
    public static readonly Color Bg = Color.FromArgb(11, 13, 17);          // 主背景
    public static readonly Color Side = Color.FromArgb(16, 19, 25);        // 侧栏
    public static readonly Color Card = Color.FromArgb(21, 24, 31);        // 卡片
    public static readonly Color CardHi = Color.FromArgb(28, 33, 43);      // 次级块
    public static readonly Color Line = Color.FromArgb(36, 42, 53);        // 描边
    public static readonly Color LineHi = Color.FromArgb(58, 74, 104);     // 悬停描边
    public static readonly Color AccentStart = Color.FromArgb(61, 123, 255);
    public static readonly Color AccentEnd = Color.FromArgb(122, 92, 255);
    public static readonly Color Green = Color.FromArgb(53, 200, 139);
    public static readonly Color Red = Color.FromArgb(255, 90, 110);
    public static readonly Color Text = Color.FromArgb(233, 238, 247);
    public static readonly Color TextDim = Color.FromArgb(178, 188, 204);
    public static readonly Color Muted = Color.FromArgb(126, 135, 154);

    // ===== 字体 =====
    private const string Family = "Microsoft YaHei UI";

    /// <summary>某字体一行的真实高度（跟着 DPI 变），写死像素高度会在大字号下压字。</summary>
    public static int LineH(Font f) => TextRenderer.MeasureText("汉Ag", f, new Size(int.MaxValue, int.MaxValue),
        TextFormatFlags.NoPadding).Height;
    public static readonly Font H1 = new(Family, 17F, FontStyle.Bold);
    public static readonly Font H2 = new(Family, 12F, FontStyle.Bold);
    public static readonly Font Title = new(Family, 10.5F, FontStyle.Bold);
    public static readonly Font Body = new(Family, 9F);
    public static readonly Font Small = new(Family, 8F);
    public static readonly Font Mono = new("Consolas", 8.5F);



    /// <summary>自测时强制指定的缩放系数（模拟 125% / 150% DPI），正常运行留 0。</summary>

    public static float ForceScale;

    public static Color Tint(Color c, int alpha) => Color.FromArgb(alpha, c);

    public static RoundButton Button(string text, RoundButton.Style style = RoundButton.Style.Normal,
                                     int width = 112, int height = 34)
        => new() { Text = text, Caption = text, Width = width, Height = height, Look = style, Font = Body };

    public static GraphicsPath Round(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = radius * 2;
        if (d <= 0 || d > Math.Min(r.Width, r.Height))
        {
            p.AddRectangle(r);
            return p;
        }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    /// <summary>用线条画 16px 小图标，不依赖外部图片。</summary>
    public static void DrawGlyph(Graphics g, Glyph kind, RectangleF r, Color color)
    {
        using var pen = new Pen(color, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float x = r.X, y = r.Y, w = r.Width, h = r.Height;
        switch (kind)
        {
            case Glyph.Grid:
                using (var p2 = Round(new Rectangle((int)x, (int)y, (int)(w * 0.44f), (int)(h * 0.44f)), 2)) g.DrawPath(pen, p2);
                using (var p3 = Round(new Rectangle((int)(x + w * 0.56f), (int)y, (int)(w * 0.44f), (int)(h * 0.44f)), 2)) g.DrawPath(pen, p3);
                using (var p4 = Round(new Rectangle((int)x, (int)(y + h * 0.56f), (int)(w * 0.44f), (int)(h * 0.44f)), 2)) g.DrawPath(pen, p4);
                using (var p5 = Round(new Rectangle((int)(x + w * 0.56f), (int)(y + h * 0.56f), (int)(w * 0.44f), (int)(h * 0.44f)), 2)) g.DrawPath(pen, p5);
                break;

            case Glyph.Download:
                g.DrawLine(pen, x + w / 2, y, x + w / 2, y + h * 0.62f);
                g.DrawLines(pen, new[]
                {
                    new PointF(x + w * 0.24f, y + h * 0.38f),
                    new PointF(x + w / 2, y + h * 0.66f),
                    new PointF(x + w * 0.76f, y + h * 0.38f)
                });
                g.DrawLine(pen, x, y + h, x + w, y + h);
                break;

            case Glyph.User:
                g.DrawEllipse(pen, x + w * 0.31f, y, w * 0.38f, h * 0.38f);
                g.DrawArc(pen, x, y + h * 0.52f, w, h * 0.78f, 180, 180);
                break;

            case Glyph.Play:
                using (var b = new SolidBrush(color))
                {
                    g.FillPolygon(b, new[]
                    {
                        new PointF(x + w * 0.28f, y + h * 0.12f),
                        new PointF(x + w * 0.88f, y + h * 0.5f),
                        new PointF(x + w * 0.28f, y + h * 0.88f)
                    });
                }
                break;

            case Glyph.Refresh:
                g.DrawArc(pen, x, y, w, h, 40, 280);
                g.DrawLines(pen, new[]
                {
                    new PointF(x + w * 0.74f, y + h * 0.04f),
                    new PointF(x + w * 0.95f, y + h * 0.22f),
                    new PointF(x + w * 0.72f, y + h * 0.32f)
                });
                break;

            case Glyph.Folder:
                g.DrawLines(pen, new[]
                {
                    new PointF(x, y + h * 0.28f),
                    new PointF(x, y + h * 0.86f),
                    new PointF(x + w, y + h * 0.86f),
                    new PointF(x + w, y + h * 0.34f),
                    new PointF(x + w * 0.44f, y + h * 0.34f),
                    new PointF(x + w * 0.34f, y + h * 0.14f),
                    new PointF(x, y + h * 0.14f),
                    new PointF(x, y + h * 0.28f)
                });
                break;

            case Glyph.Cup:
                g.DrawRectangle(pen, x, y + h * 0.18f, w * 0.7f, h * 0.62f);
                g.DrawArc(pen, x + w * 0.56f, y + h * 0.32f, w * 0.44f, h * 0.36f, -90, 180);
                break;
        }
    }
}

internal enum Glyph { Grid, Download, User, Play, Refresh, Folder, Cup }

/// <summary>圆角按钮，支持渐变主色、描边次级、选中态和可选左侧图标。</summary>
internal sealed class RoundButton : Button
{
    public enum Style { Normal, Primary, Ghost, Active }

    public Style Look { get; set; } = Style.Normal;
    public string Caption { get; set; } = "";
    public Glyph? Icon { get; set; }

    private bool _hover, _down;

    public RoundButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        ForeColor = Theme.Text;
        BackColor = Theme.Card;
        Font = Theme.Body;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.Round(rect, 8);

        Color text = Theme.Text;
        if (!Enabled)
        {
            using var b0 = new SolidBrush(Theme.CardHi);
            g.FillPath(b0, path);
            text = Color.FromArgb(110, 120, 138);
        }
        else switch (Look)
        {
            case Style.Primary:
                using (var brush = new LinearGradientBrush(
                           new Rectangle(0, 0, Math.Max(2, Width), Math.Max(2, Height)),
                           _hover ? Color.FromArgb(84, 142, 255) : Theme.AccentStart,
                           _hover ? Color.FromArgb(140, 116, 255) : Theme.AccentEnd, 15f))
                    g.FillPath(brush, path);
                text = Color.White;
                break;

            case Style.Active:
                using (var brush = new SolidBrush(Color.FromArgb(38, 52, 78)))
                    g.FillPath(brush, path);
                using (var pen = new Pen(Color.FromArgb(64, 108, 190)))
                    g.DrawPath(pen, path);
                text = Color.FromArgb(160, 198, 255);
                break;

            case Style.Ghost:
                if (_hover)
                {
                    using var bh = new SolidBrush(Color.FromArgb(30, 36, 47));
                    g.FillPath(bh, path);
                }
                text = _hover ? Theme.Text : Theme.TextDim;
                break;

            default:
                using (var brush = new SolidBrush(_down ? Color.FromArgb(24, 29, 38) : _hover ? Color.FromArgb(34, 40, 52) : Theme.CardHi))
                    g.FillPath(brush, path);
                using (var pen = new Pen(_hover ? Theme.LineHi : Theme.Line))
                    g.DrawPath(pen, path);
                break;
        }

        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var label = string.IsNullOrEmpty(Caption) ? Text : Caption;
        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;

        if (Icon.HasValue && Look == Style.Primary)
        {
            var size = TextRenderer.MeasureText(label, Font, new Size(int.MaxValue, Height), flags);
            int gw = 15, gap = 6;
            int total = gw + gap + size.Width;
            float sx = (Width - total) / 2f;
            Theme.DrawGlyph(g, Icon.Value, new RectangleF(sx, Height / 2f - gw / 2f + 1, gw, gw), text);
            TextRenderer.DrawText(g, label, Font, new Rectangle((int)(sx + gw + gap), 0, size.Width + 2, Height), text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
        else
        {
            TextRenderer.DrawText(g, label, Font, new Rectangle(0, 0, Width, Height), text, flags);
        }
    }
}

/// <summary>圆角卡片，带 1px 描边和悬停高亮。</summary>
internal class Card : Panel
{
    public int Radius { get; set; } = 10;
    public Color Fill { get; set; } = Theme.Card;
    public bool HoverBorder { get; set; }
    public bool Selected { get; set; }

    private bool _hover;

    public Card()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Theme.Bg;
    }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        if (e.Control is Label l) l.BackColor = Fill;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), Radius);
        using (var brush = new SolidBrush(Fill)) g.FillPath(brush, path);
        using var pen = new Pen(Selected ? Theme.AccentStart
                                 : _hover && HoverBorder ? Theme.LineHi : Theme.Line,
                                 Selected ? 1.6f : 1f);
        g.DrawPath(pen, path);
        base.OnPaint(e);
    }
}

/// <summary>小标签，淡色底 + 同色字。</summary>
internal sealed class Pill : Control
{
    public Color Tint { get; set; } = Theme.Green;
    public string Caption { get; set; } = "";

    public Pill(string caption, Color tint)
    {
        Caption = caption;
        Tint = tint;
        Font = Theme.Small;
        Height = 21;
        Width = TextRenderer.MeasureText(caption, Font).Width + 18;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Theme.Card;
    }

    public void SetCaption(string caption)
    {
        Caption = caption;
        Width = TextRenderer.MeasureText(caption, Font).Width + 18;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 6);
        using (var brush = new SolidBrush(Color.FromArgb(30, Tint))) g.FillPath(brush, path);
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        TextRenderer.DrawText(g, Caption, Font, new Rectangle(0, 0, Width, Height), Tint,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>竖向列表容器：自己管滚动，不显示系统滚动条（滚轮滚动）。</summary>
internal sealed class ScrollPanel : Panel
{
    private int _off;
    public int Gap { get; set; } = 12;

    public ScrollPanel()
    {
        BackColor = Theme.Bg;
        DoubleBuffered = true;
        TabStop = true;
        SetStyle(ControlStyles.Selectable | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnMouseEnter(EventArgs e) { Focus(); base.OnMouseEnter(e); }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        var max = Math.Max(0, Content + Gap - ClientSize.Height);
        var next = Math.Max(0, Math.Min(max, _off - e.Delta));
        if (next != _off) { _off = next; Stack(); }
        base.OnMouseWheel(e);
    }

    /// <summary>0 顶部，1 底部；不能滚动时返回 0。</summary>
    public double Progress
    {
        get
        {
            var span = Math.Max(0, Content + Gap - ClientSize.Height);
            return span <= 0 ? 0 : (double)_off / span;
        }
    }

    public int ContentHeight => Content + Gap;

    public bool CanScroll => Content + Gap > ClientSize.Height;

    public void ScrollBy(int delta)
    {
        var max = Math.Max(0, Content + Gap - ClientSize.Height);
        var next = Math.Max(0, Math.Min(max, _off - delta));
        if (next != _off) { _off = next; Stack(); Invalidate(); }
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

    private int Content
    {
        get
        {
            int h = 0;
            foreach (Control c in Controls) if (c.Visible) h += c.Height + Gap;
            return h;
        }
    }

    /// <summary>按加入顺序竖向排列，宽度铺满。</summary>
    public void Stack()
    {
        var w = ClientSize.Width;
        int y = -_off;
        foreach (Control c in Controls)
        {
            if (!c.Visible) continue;
            c.Location = new Point(0, y);
            c.Width = w;
            y += c.Height + Gap;
        }
    }

    public void Clear()
    {
        _off = 0;
        Controls.Clear();
    }

    public void Reset()
    {
        _off = 0;
        Stack();
    }
}

/// <summary>侧栏导航项：图标 + 文字，选中时高亮底色 + 左侧竖条。</summary>
internal sealed class NavItem : Control
{
    public string Caption { get; }
    public Glyph Icon { get; }
    public bool Active { get; set; }

    private bool _hover;

    public NavItem(string caption, Glyph icon)
    {
        Caption = caption;
        Icon = icon;
        Height = 40;
        Font = Theme.Body;
        Cursor = Cursors.Hand;
        BackColor = Theme.Side;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);

        Color fg;
        if (Active)
        {
            using var path = Theme.Round(rect, 8);
            using (var b = new LinearGradientBrush(rect, Color.FromArgb(40, 62, 96), Color.FromArgb(30, 36, 50), 0f))
                g.FillPath(b, path);
            using var bar = new SolidBrush(Theme.AccentStart);
            g.FillRectangle(bar, 0, 9, 3, Height - 18);
            fg = Color.FromArgb(196, 216, 255);
        }
        else
        {
            if (_hover)
            {
                using var path = Theme.Round(rect, 8);
                using var b = new SolidBrush(Color.FromArgb(24, 29, 38));
                g.FillPath(b, path);
            }
            fg = _hover ? Theme.Text : Theme.Muted;
        }

        Theme.DrawGlyph(g, Icon, new RectangleF(14, Height / 2f - 8, 16, 16), fg);
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        using var tb = new SolidBrush(fg);
        using var fmt = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap,
            Trimming = StringTrimming.EllipsisCharacter
        };
        g.DrawString(Caption, Active ? Theme.Title : Font, tb, new RectangleF(40, 0, Width - 46, Height), fmt);
    }
}

/// <summary>圆形头像：底色 + 首字母。</summary>
internal sealed class Avatar : Control
{
    public string Letter { get; set; } = "?";
    public Color Tint { get; set; } = Theme.AccentStart;

    public Avatar()
    {
        Size = new Size(68, 68);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var b = new LinearGradientBrush(r, Tint, ControlPaint.Dark(Tint, 0.25f), 45f))
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(r);
            g.FillPath(b, path);
        }
        TextRenderer.DrawText(g, Letter, Theme.H1, r, Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>深色下拉框：系统 ComboBox 在深色底上会露白边，这里自己画，点开弹一个深色列表。</summary>
internal sealed class Select : Control
{
    private readonly List<string> _items = new();
    private int _index = -1;
    private bool _hover;

    public event EventHandler Changed;

    public Select()
    {
        Height = 30;
        Font = Theme.Body;
        Cursor = Cursors.Hand;
        BackColor = Theme.CardHi;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
    }

    public void SetItems(params string[] items)
    {
        _items.Clear();
        _items.AddRange(items);
        _index = _items.Count > 0 ? 0 : -1;
        Invalidate();
    }

    public int SelectedIndex
    {
        get => _index;
        set
        {
            if (value < -1 || value >= _items.Count || value == _index) return;
            _index = value;
            Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public string SelectedItem => _index >= 0 && _index < _items.Count ? _items[_index] : null;
    public string Value => SelectedItem ?? "";

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.Round(rect, 8);
        using (var b = new SolidBrush(Enabled ? Theme.CardHi : Theme.Card)) g.FillPath(b, path);
        using (var pen = new Pen(_hover && Enabled ? Theme.LineHi : Theme.Line)) g.DrawPath(pen, path);

        var fg = Enabled ? Theme.Text : Theme.Muted;
        TextRenderer.DrawText(g, Value, Font, new Rectangle(10, 0, Width - 30, Height), fg,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
            TextFormatFlags.EndEllipsis);

        // 右侧小三角
        var cx = Width - 16;
        var cy = Height / 2;
        using var arrow = new SolidBrush(Enabled ? Theme.Muted : Theme.Line);
        g.FillPolygon(arrow, new[]
        {
            new Point(cx - 4, cy - 2), new Point(cx + 4, cy - 2), new Point(cx, cy + 3)
        });
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (!Enabled || _items.Count == 0) return;
        ShowDrop();
    }

    private void ShowDrop()
    {
        var rowH = 26;
        var h = Math.Min(240, rowH * _items.Count + 4);
        var f = new Form
        {
            FormBorderStyle = FormBorderStyle.None,
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            BackColor = Theme.Line,
            Size = new Size(Width, h),
            TopMost = true
        };
        var lb = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.CardHi,
            ForeColor = Theme.Text,
            Font = Font,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = rowH,
            IntegralHeight = false,
            TabStop = false
        };
        lb.DrawItem += (_, ev) =>
        {
            var sel = (ev.State & DrawItemState.Selected) == DrawItemState.Selected;
            using var b = new SolidBrush(sel ? Color.FromArgb(40, 62, 96) : Theme.CardHi);
            ev.Graphics.FillRectangle(b, ev.Bounds);
            if (ev.Index >= 0 && ev.Index < lb.Items.Count)
            {
                var txt = lb.Items[ev.Index].ToString();
                TextRenderer.DrawText(ev.Graphics, txt, lb.Font,
                    new Rectangle(ev.Bounds.X + 10, ev.Bounds.Y, ev.Bounds.Width - 12, ev.Bounds.Height),
                    sel ? Color.FromArgb(196, 216, 255) : Theme.TextDim,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            }
        };
        foreach (var it in _items) lb.Items.Add(it);
        lb.SelectedIndex = _index;

        lb.Click += (_, _) =>
        {
            if (lb.SelectedIndex >= 0)
            {
                _index = lb.SelectedIndex;
                Invalidate();
                Changed?.Invoke(this, EventArgs.Empty);
            }
            f.Close();
        };

        f.Controls.Add(lb);
        var p = PointToScreen(new Point(0, Height + 2));
        var wa = Screen.FromControl(this).WorkingArea;
        if (p.Y + f.Height > wa.Bottom) p = PointToScreen(new Point(0, -f.Height - 2));
        f.Location = p;
        f.Deactivate += (_, _) => f.Close();
        f.Show(this);
    }
}
