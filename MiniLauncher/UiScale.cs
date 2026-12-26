namespace MiniLauncher;

internal sealed partial class Ui
{
    /// <summary>
    /// 窗口尺寸一变（含高 DPI 缩放、最大化）就重排两张主卡。
    /// 放在窗体这一层，是因为只有窗体的尺寸是最终值——子控件的 Resize 可能在父容器还没定下来时就触发，
    /// 拿到的 card.Height 是旧的，按钮就会被排到卡片外面看不见。
    /// </summary>
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_homeLeft != null) LayoutHomeLeft(_homeLeft);
        if (_homeRight != null) LayoutHomeRight(_homeRight);
    }

    /// <summary>界面第一次显示完再排一次，防止布局还在异步收敛时算早了。</summary>
    private void LayoutHomeLater()
    {
        BeginInvoke(new Action(() =>
        {
            if (_homeLeft != null) LayoutHomeLeft(_homeLeft);
            if (_homeRight != null) LayoutHomeRight(_homeRight);
        }));
    }
}
