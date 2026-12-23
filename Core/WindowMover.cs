using System.Runtime.InteropServices;
using System.Text;

namespace MonitorSwitch.Core;

internal enum MoveResult
{
    /// <summary>窗口已移动到目标屏幕。</summary>
    Moved,

    /// <summary>没有前台窗口。</summary>
    NoWindow,

    /// <summary>窗口不适合移动（桌面、任务栏、本程序窗口、已最小化）。</summary>
    Unsupported,

    /// <summary>只有一个屏幕，功能不可用。</summary>
    SingleMonitor,

    /// <summary>系统调用失败（例如目标窗口以管理员权限运行）。</summary>
    Failed,
}

/// <summary>
/// 把当前前台窗口移动到下一个 / 上一个屏幕。
/// </summary>
internal static class WindowMover
{
    private const int FullScreenTolerance = 2;

    private static readonly HashSet<string> SkippedClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow",
    };

    private static readonly uint CurrentProcessId = (uint)Environment.ProcessId;

    internal static MoveResult MoveForegroundWindow(bool forward)
    {
        IntPtr hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd))
        {
            return MoveResult.NoWindow;
        }

        if (IsSkipped(hwnd))
        {
            return MoveResult.Unsupported;
        }

        if (!MonitorService.TryGetTarget(hwnd, forward, out MonitorInfo source, out MonitorInfo target))
        {
            return MoveResult.SingleMonitor;
        }

        var placement = new NativeMethods.WINDOWPLACEMENT
        {
            length = Marshal.SizeOf<NativeMethods.WINDOWPLACEMENT>(),
        };

        bool hasPlacement = NativeMethods.GetWindowPlacement(hwnd, ref placement);
        bool isMaximized = hasPlacement && placement.showCmd == NativeMethods.SW_MAXIMIZE;

        if (!NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT rect))
        {
            return MoveResult.Failed;
        }

        bool coversScreen = Covers(rect, source.Bounds);
        bool moved;

        if (isMaximized)
        {
            moved = MoveMaximized(hwnd, placement, source, target, coversScreen);
        }
        else if (coversScreen)
        {
            // 无边框全屏：铺满目标屏幕
            moved = PlaceAt(hwnd, target.Bounds);
        }
        else if (Covers(rect, source.WorkArea))
        {
            // 铺满工作区：铺满目标屏幕工作区
            moved = PlaceAt(hwnd, target.WorkArea);
        }
        else
        {
            (int x, int y, int width, int height) = Scale(rect, source.Bounds, target.Bounds);
            moved = PlaceAt(hwnd, x, y, width, height);
        }

        if (!moved)
        {
            return MoveResult.Failed;
        }

        // 移动过程中焦点可能丢失，尽量恢复
        if (NativeMethods.GetForegroundWindow() != hwnd)
        {
            NativeMethods.SetForegroundWindow(hwnd);
        }

        return MoveResult.Moved;
    }

    private static bool MoveMaximized(
        IntPtr hwnd,
        NativeMethods.WINDOWPLACEMENT placement,
        MonitorInfo source,
        MonitorInfo target,
        bool coversScreen)
    {
        // 最大化窗口直接 SetWindowPos 无效，必须 还原 -> 移动 -> 最大化
        NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);

        if (coversScreen)
        {
            // 全屏（覆盖整屏）窗口：还原后直接铺满目标屏幕，保持全屏观感
            return PlaceAt(hwnd, target.Bounds);
        }

        if (!NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT restored))
        {
            restored = placement.rcNormalPosition;
        }

        (int x, int y, int width, int height) = Scale(restored, source.Bounds, target.Bounds);
        bool moved = PlaceAt(hwnd, x, y, width, height);
        NativeMethods.ShowWindow(hwnd, NativeMethods.SW_MAXIMIZE);
        return moved;
    }

    /// <summary>
    /// 按统一系数等比换算窗口大小与位置。
    /// </summary>
    private static (int X, int Y, int Width, int Height) Scale(
        NativeMethods.RECT rect,
        NativeMethods.RECT source,
        NativeMethods.RECT target)
    {
        double scale = Math.Min((double)target.Width / source.Width, (double)target.Height / source.Height);

        int width = Math.Max(1, (int)Math.Round(rect.Width * scale));
        int height = Math.Max(1, (int)Math.Round(rect.Height * scale));
        int x = target.Left + (int)Math.Round((rect.Left - source.Left) * scale);
        int y = target.Top + (int)Math.Round((rect.Top - source.Top) * scale);

        // 仅当窗口完全落在目标屏幕之外时才拉回边界，否则严格保持等比位置
        if (x + width <= target.Left)
        {
            x = target.Left;
        }
        else if (x >= target.Right)
        {
            x = target.Right - width;
        }

        if (y + height <= target.Top)
        {
            y = target.Top;
        }
        else if (y >= target.Bottom)
        {
            y = target.Bottom - height;
        }

        return (x, y, width, height);
    }

    private static bool PlaceAt(IntPtr hwnd, NativeMethods.RECT area)
        => PlaceAt(hwnd, area.Left, area.Top, area.Width, area.Height);

    private static bool PlaceAt(IntPtr hwnd, int x, int y, int width, int height)
        => NativeMethods.SetWindowPos(
            hwnd,
            IntPtr.Zero,
            x,
            y,
            width,
            height,
            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);

    private static bool Covers(NativeMethods.RECT rect, NativeMethods.RECT area)
        => Math.Abs(rect.Left - area.Left) <= FullScreenTolerance
            && Math.Abs(rect.Top - area.Top) <= FullScreenTolerance
            && Math.Abs(rect.Right - area.Right) <= FullScreenTolerance
            && Math.Abs(rect.Bottom - area.Bottom) <= FullScreenTolerance;

    private static bool IsSkipped(IntPtr hwnd)
    {
        if (NativeMethods.IsIconic(hwnd))
        {
            return true;
        }

        NativeMethods.GetWindowThreadProcessId(hwnd, out uint processId);
        if (processId == CurrentProcessId)
        {
            return true;
        }

        var className = new StringBuilder(256);
        NativeMethods.GetClassName(hwnd, className, className.Capacity);
        return SkippedClasses.Contains(className.ToString());
    }
}
