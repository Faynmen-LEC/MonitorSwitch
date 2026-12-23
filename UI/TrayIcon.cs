using System.Windows.Forms;
using MonitorSwitch.Core;
using Icon = System.Drawing.Icon;

namespace MonitorSwitch.UI;

/// <summary>
/// 系统托盘图标与右键菜单。
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _nextItem;
    private readonly ToolStripMenuItem _prevItem;
    private readonly ToolStripMenuItem _hotkeyItem;
    private readonly ToolStripMenuItem _startupItem;
    private readonly ToolStripMenuItem _elevateItem;
    private readonly Icon _icon;

    private bool _suppressEvents;
    private bool _disposed;

    internal TrayIcon()
    {
        _icon = IconFactory.CreateTrayIcon();

        _nextItem = new ToolStripMenuItem("切换到下一个屏幕");
        _nextItem.Click += (_, _) => SwitchRequested?.Invoke(true);

        _prevItem = new ToolStripMenuItem("切换到上一个屏幕");
        _prevItem.Click += (_, _) => SwitchRequested?.Invoke(false);

        _hotkeyItem = new ToolStripMenuItem("启用快捷键") { CheckOnClick = true };
        _hotkeyItem.CheckedChanged += (_, _) =>
        {
            if (!_suppressEvents)
            {
                HotkeyEnabledChanged?.Invoke(_hotkeyItem.Checked);
            }
        };

        _startupItem = new ToolStripMenuItem("开机自动启动") { CheckOnClick = true };
        _startupItem.CheckedChanged += (_, _) =>
        {
            if (!_suppressEvents)
            {
                StartupChanged?.Invoke(_startupItem.Checked);
            }
        };

        var settingsItem = new ToolStripMenuItem("快捷键设置…");
        settingsItem.Click += (_, _) => SettingsRequested?.Invoke();

        _elevateItem = new ToolStripMenuItem("以管理员身份运行");
        _elevateItem.Click += (_, _) => ElevateRequested?.Invoke();

        var exitItem = new ToolStripMenuItem("退出");
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        _menu = new ContextMenuStrip();
        _menu.Items.AddRange(new ToolStripItem[]
        {
            _nextItem,
            _prevItem,
            new ToolStripSeparator(),
            _hotkeyItem,
            _startupItem,
            settingsItem,
            _elevateItem,
            new ToolStripSeparator(),
            exitItem,
        });

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "MonitorSwitch",
            Visible = true,
            ContextMenuStrip = _menu,
        };

        _notifyIcon.DoubleClick += (_, _) => SettingsRequested?.Invoke();
    }

    /// <summary>请求切换窗口：true 为下一个屏幕，false 为上一个屏幕。</summary>
    internal event Action<bool>? SwitchRequested;

    internal event Action<bool>? HotkeyEnabledChanged;

    internal event Action<bool>? StartupChanged;

    internal event Action? SettingsRequested;

    /// <summary>请求以管理员身份重新启动程序。</summary>
    internal event Action? ElevateRequested;

    internal event Action? ExitRequested;

    internal void SetHotkeyEnabled(bool enabled) => SetChecked(_hotkeyItem, enabled);

    internal void SetStartupEnabled(bool enabled) => SetChecked(_startupItem, enabled);

    internal void SetElevated(bool elevated)
    {
        _elevateItem.Text = elevated ? "已以管理员身份运行" : "以管理员身份运行";
        _elevateItem.Enabled = !elevated;
    }

    internal void ShowInfo(string message)
        => _notifyIcon.ShowBalloonTip(2000, "MonitorSwitch", message, ToolTipIcon.Info);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }

    private void SetChecked(ToolStripMenuItem item, bool value)
    {
        if (item.Checked == value)
        {
            return;
        }

        _suppressEvents = true;
        item.Checked = value;
        _suppressEvents = false;
    }
}
