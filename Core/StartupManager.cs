using Microsoft.Win32;

namespace MonitorSwitch.Core;

/// <summary>
/// 开机自启：当前用户注册表 Run 项（不需要管理员权限）。
/// </summary>
internal static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "MonitorSwitch";

    internal static bool IsEnabled()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value);
    }

    internal static void Enable()
    {
        string exePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("无法确定当前可执行文件路径");

        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true)
            ?? throw new InvalidOperationException("无法打开注册表 Run 项");

        key.SetValue(ValueName, $"\"{exePath}\"", RegistryValueKind.String);
    }

    internal static void Disable()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
