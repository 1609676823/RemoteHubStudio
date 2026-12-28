using RemoteHubStudio.Application;
using RemoteHubStudio.Localization;

namespace RemoteHubStudio.UI.Controls;

/// <summary>A single toolbar item so the four movement commands never wrap apart.
/// / 四个移动命令始终作为一个整体排列，窄屏只显示图标。</summary>
public sealed class ReorderButtons : Panel
{
    private const int LabelWidth = 372;
    private const int IconWidth = 152;
    private readonly ToolTip _toolTip = new();
    private readonly AntdUI.Button[] _buttons;
    private bool _compact;

    internal event Action<OrderMove>? MoveRequested;

    public ReorderButtons()
    {
        _buttons =
        [
            CreateButton(OrderMove.ToTop, "_moveToTopButton", "VerticalAlignTopOutlined", L.Get("Order.ToTop")),
            CreateButton(OrderMove.Up, "_moveUpButton", "ArrowUpOutlined", L.Get("Order.Up")),
            CreateButton(OrderMove.Down, "_moveDownButton", "ArrowDownOutlined", L.Get("Order.Down")),
            CreateButton(OrderMove.ToBottom, "_moveToBottomButton", "VerticalAlignBottomOutlined", L.Get("Order.ToBottom"))
        ];
        Controls.AddRange(_buttons);
        Size = new Size(LabelWidth, 36);
    }

    private AntdUI.Button CreateButton(OrderMove move, string name, string icon, string label)
    {
        AntdUI.Button button = new()
        {
            Name = name,
            AccessibleName = label,
            Text = label,
            IconSvg = icon,
            IconRatio = 0.9F,
            BorderWidth = 1F,
            Radius = 8,
            JoinMode = move switch
            {
                OrderMove.ToTop => AntdUI.TJoinMode.Left,
                OrderMove.ToBottom => AntdUI.TJoinMode.Right,
                _ => AntdUI.TJoinMode.LR
            },
            Enabled = false
        };
        button.Click += (_, _) => MoveRequested?.Invoke(move);
        return button;
    }

    internal void SetScope(string description)
    {
        foreach (AntdUI.Button button in _buttons)
        {
            button.AccessibleDescription = description;
            _toolTip.SetToolTip(button, $"{button.AccessibleName} · {description}");
        }
    }

    internal void SetAvailability(bool canMoveUp, bool canMoveDown)
    {
        _buttons[0].Enabled = _buttons[1].Enabled = canMoveUp;
        _buttons[2].Enabled = _buttons[3].Enabled = canMoveDown;
    }

    internal void FitToWidth(int availableWidth)
    {
        _compact = availableWidth < LogicalToDeviceUnits(LabelWidth);
        Width = LogicalToDeviceUnits(_compact ? IconWidth : LabelWidth);
        foreach (AntdUI.Button button in _buttons)
        {
            button.Text = _compact ? string.Empty : button.AccessibleName;
        }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Controls.Count != 4) return;

        // Reflow after WinForms has scaled the children; leave more space for the end labels.
        // / 在 WinForms 缩放子控件后重新布局；有文字时为两端的长标签留出更多空间。
        int edge = _compact ? Width / 4 : Width * 29 / 100;
        _buttons[0].SetBounds(0, 0, edge, Height);
        _buttons[1].SetBounds(edge, 0, Width / 2 - edge, Height);
        _buttons[2].SetBounds(Width / 2, 0, Width - Width / 2 - edge, Height);
        _buttons[3].SetBounds(Width - edge, 0, edge, Height);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _toolTip.Dispose();
        base.Dispose(disposing);
    }
}
