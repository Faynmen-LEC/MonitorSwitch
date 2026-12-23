using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;

namespace MonitorSwitch.Core;

/// <summary>
/// 管理员权限检测与提权启动。
/// </summary>
/// <remarks>
/// 普通权限进程的低层键盘钩子收不到管理员权限进程（如 Windows 11 的任务管理器）的输入，
/// 也无法移动这些窗口（UIPI 限制），因此需要以管理员身份运行本程序。
/// </remarks>
internal static class ElevationHelper
{
    internal static bool IsElevated()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>以管理员身份启动当前程序；用户在 UAC 提示中取消时返回 false。</summary>
    internal static bool StartElevated()
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exePath))
        {
            return false;
        }

        try
        {
            using Process? process = Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = true,
                Verb = "runas",
            });

            return process is not null;
        }
        catch (Win32Exception)
        {
            // 用户在 UAC 提示中选择了"否"
            return false;
        }
    }
}
