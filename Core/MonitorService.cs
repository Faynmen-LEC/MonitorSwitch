using System.Runtime.InteropServices;

namespace MonitorSwitch.Core;

/// <summary>
/// 一个物理屏幕及其工作区信息。
/// </summary>
internal sealed class MonitorInfo
{
    internal MonitorInfo(IntPtr handle, NativeMethods.RECT bounds, NativeMethods.RECT workArea, string deviceName)
    {
        Handle = handle;
        Bounds = bounds;
        WorkArea = workArea;
        DeviceName = deviceName;
        DeviceNumber = ParseDeviceNumber(deviceName);
    }

    internal IntPtr Handle { get; }

    /// <summary>屏幕完整区域（物理像素）。</summary>
    internal NativeMethods.RECT Bounds { get; }

    /// <summary>去掉任务栏等工作区（物理像素）。</summary>
    internal NativeMethods.RECT WorkArea { get; }

    internal string DeviceName { get; }

    /// <summary>从 \\.\DISPLAYn 解析出的编号，解析失败时为 int.MaxValue。</summary>
    internal int DeviceNumber { get; }

    private static int ParseDeviceNumber(string deviceName)
    {
        if (string.IsNullOrEmpty(deviceName))
        {
            return int.MaxValue;
        }

        int i = deviceName.Length - 1;
        while (i >= 0 && char.IsDigit(deviceName[i]))
        {
            i--;
        }

        if (i == deviceName.Length - 1)
        {
            return int.MaxValue;
        }

        return int.TryParse(deviceName.AsSpan(i + 1), out int number) ? number : int.MaxValue;
    }
}

/// <summary>
/// 屏幕枚举与"下一个 / 上一个"屏幕计算。顺序遵循系统枚举顺序（即显示设置中的编号）。
/// </summary>
internal static class MonitorService
{
    /// <summary>当前屏幕数量。</summary>
    internal static int Count => GetMonitors().Count;

    internal static List<MonitorInfo> GetMonitors()
    {
        var list = new List<MonitorInfo>();

        bool Callback(IntPtr hMonitor, IntPtr hdcMonitor, ref NativeMethods.RECT lprcMonitor, IntPtr lParam)
        {
            var info = new NativeMethods.MONITORINFOEX
            {
                cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>(),
                szDevice = string.Empty,
            };

            if (NativeMethods.GetMonitorInfo(hMonitor, ref info))
            {
                list.Add(new MonitorInfo(hMonitor, info.rcMonitor, info.rcWork, info.szDevice));
            }

            return true;
        }

        NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, Callback, IntPtr.Zero);

        // 设备名可解析时按编号排序，否则保持系统枚举顺序（OrderBy 为稳定排序）。
        return list.OrderBy(m => m.DeviceNumber).ToList();
    }

    /// <summary>
    /// 取窗口所在屏幕与目标屏幕；屏幕数量不足 2 时返回 false。
    /// </summary>
    internal static bool TryGetTarget(IntPtr hwnd, bool forward, out MonitorInfo source, out MonitorInfo target)
    {
        source = null!;
        target = null!;

        List<MonitorInfo> monitors = GetMonitors();
        if (monitors.Count < 2)
        {
            return false;
        }

        IntPtr current = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        int index = monitors.FindIndex(m => m.Handle == current);
        if (index < 0)
        {
            index = 0;
        }

        int count = monitors.Count;
        int targetIndex = forward ? (index + 1) % count : (index - 1 + count) % count;

        source = monitors[index];
        target = monitors[targetIndex];
        return true;
    }
}
