using System.Threading;
using MonitorSwitch.Core;
using MonitorSwitch.UI;

namespace MonitorSwitch;

/// <summary>
/// 应用入口：单实例、装配托盘 / 热键 / 配置，并在退出时清理资源。
/// </summary>
public partial class App : System.Windows.Application
{
    private Mutex? _mutex;
    private System.Windows.Window? _ownerWindow;
    private TrayIcon? _tray;
    private HotkeyHook? _hook;
    private HotkeySettingsWindow? _settingsWindow;

    private AppConfig _config = new();
    private HotkeyBinding _next = HotkeyBinding.DefaultNext;
    private HotkeyBinding _prev = HotkeyBinding.DefaultPrev;

    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);

        if (!TryAcquireSingleInstance(out _mutex))
        {
            Shutdown();
            return;
        }

        _config = ConfigStore.Load();
        ResolveBindings();
        _ownerWindow = CreateOwnerWindow();

        _hook = new HotkeyHook(OnHotkeyTriggered) { Enabled = _config.HotkeysEnabled };
        _hook.UpdateBindings(_next, _prev);

        try
        {
            _hook.Install();
        }
        catch (Exception ex)
        {
            ShowWarning($"全局快捷键注册失败：{ex.Message}");
        }

        _tray = new TrayIcon();
        _tray.SwitchRequested += MoveWindow;
        _tray.HotkeyEnabledChanged += OnHotkeyEnabledChanged;
        _tray.StartupChanged += OnStartupChanged;
        _tray.SettingsRequested += ShowSettings;
        _tray.ElevateRequested += RestartAsAdministrator;
        _tray.ExitRequested += ExitApplication;

        _tray.SetHotkeyEnabled(_config.HotkeysEnabled);
        _tray.SetStartupEnabled(StartupManager.IsEnabled());
        _tray.SetElevated(ElevationHelper.IsElevated());
    }

    protected override void OnExit(System.Windows.ExitEventArgs e)
    {
        _hook?.Dispose();
        _hook = null;

        _tray?.Dispose();
        _tray = null;

        _ownerWindow?.Close();
        _ownerWindow = null;

        ReleaseSingleInstance();

        base.OnExit(e);
    }

    private void ReleaseSingleInstance()
    {
        if (_mutex is null)
        {
            return;
        }

        try
        {
            _mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // 互斥量不属于当前线程时忽略
        }

        _mutex.Dispose();
        _mutex = null;
    }

    /// <summary>
    /// 以管理员身份重新启动程序：先释放单实例互斥量，再启动管理员实例并退出当前实例。
    /// </summary>
    private void RestartAsAdministrator()
    {
        ReleaseSingleInstance();

        if (!ElevationHelper.StartElevated())
        {
            // 用户取消 UAC：重新获取互斥量，继续以普通权限运行
            if (!TryAcquireSingleInstance(out _mutex))
            {
                ExitApplication();
                return;
            }

            _tray?.ShowInfo("已取消以管理员身份运行");
            return;
        }

        ExitApplication();
    }

    private static bool TryAcquireSingleInstance(out Mutex? mutex)
    {
        mutex = null;

        try
        {
            mutex = new Mutex(true, @"Global\MonitorSwitch", out bool createdNew);
            if (createdNew)
            {
                return true;
            }
        }
        catch (UnauthorizedAccessException)
        {
            mutex = new Mutex(true, @"Local\MonitorSwitch", out bool createdNew);
            if (createdNew)
            {
                return true;
            }
        }

        mutex?.Dispose();
        mutex = null;
        return false;
    }

    /// <summary>创建一个不可见的窗口，作为设置窗口的 Owner。</summary>
    private static System.Windows.Window CreateOwnerWindow()
    {
        var window = new System.Windows.Window
        {
            Width = 1,
            Height = 1,
            Left = -32000,
            Top = -32000,
            WindowStyle = System.Windows.WindowStyle.None,
            WindowStartupLocation = System.Windows.WindowStartupLocation.Manual,
            ShowInTaskbar = false,
            ShowActivated = false,
        };

        window.Show();
        window.Hide();
        return window;
    }

    private void ResolveBindings()
    {
        _next = HotkeyBinding.TryFromConfig(_config.Next, out HotkeyBinding? next) && next is not null
            ? next
            : HotkeyBinding.DefaultNext;

        _prev = HotkeyBinding.TryFromConfig(_config.Prev, out HotkeyBinding? prev) && prev is not null
            ? prev
            : HotkeyBinding.DefaultPrev;

        if (_next == _prev)
        {
            _next = HotkeyBinding.DefaultNext;
            _prev = HotkeyBinding.DefaultPrev;
        }
    }

    private void OnHotkeyTriggered(bool forward)
    {
        // 钩子回调必须尽快返回，窗口移动投递到 UI 线程执行
        Dispatcher.BeginInvoke(() => MoveWindow(forward));
    }

    private void MoveWindow(bool forward)
    {
        MoveResult result = WindowMover.MoveForegroundWindow(forward);

        if (result == MoveResult.SingleMonitor)
        {
            _tray?.ShowInfo("仅检测到一个屏幕，功能不可用");
        }
    }

    private void OnHotkeyEnabledChanged(bool enabled)
    {
        _config.HotkeysEnabled = enabled;

        if (_hook is not null)
        {
            _hook.Enabled = enabled;
        }

        try
        {
            ConfigStore.Save(_config);
        }
        catch (Exception ex)
        {
            ShowWarning($"保存配置失败：{ex.Message}");
        }

        _tray?.SetHotkeyEnabled(enabled);
    }

    private void OnStartupChanged(bool enabled)
    {
        try
        {
            if (enabled)
            {
                StartupManager.Enable();
            }
            else
            {
                StartupManager.Disable();
            }
        }
        catch (Exception ex)
        {
            ShowWarning($"设置开机自启失败：{ex.Message}");
        }

        // 以注册表实际状态为准回写菜单勾选
        _tray?.SetStartupEnabled(StartupManager.IsEnabled());
    }

    private void ShowSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        var window = new HotkeySettingsWindow(_prev, _next, _hook)
        {
            Owner = _ownerWindow,
            Icon = IconFactory.CreateWindowIcon(),
        };

        window.Saved += (prev, next) =>
        {
            _prev = prev;
            _next = next;
            _config.Prev = prev.ToConfig();
            _config.Next = next.ToConfig();

            try
            {
                ConfigStore.Save(_config);
            }
            catch (Exception ex)
            {
                ShowWarning($"保存配置失败：{ex.Message}");
            }

            _hook?.UpdateBindings(_next, _prev);
            _tray?.ShowInfo($"快捷键已更新：上一个 {prev.DisplayName}，下一个 {next.DisplayName}");
        };

        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_settingsWindow, window))
            {
                _settingsWindow = null;
            }
        };

        // Owner 窗口是隐藏的，需要显式激活以确保设置窗口可见
        window.Loaded += (_, _) => window.Activate();

        _settingsWindow = window;
        window.ShowDialog();
    }

    private void ExitApplication()
    {
        _hook?.Dispose();
        _hook = null;

        _tray?.Dispose();
        _tray = null;

        Shutdown();
    }

    private static void ShowWarning(string message)
        => System.Windows.MessageBox.Show(
            message,
            "MonitorSwitch",
            System.Windows.MessageBoxButton.OK,
            System.Windows.MessageBoxImage.Warning);
}
