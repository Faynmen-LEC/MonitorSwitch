using System.Runtime.InteropServices;

namespace MonitorSwitch.Core;

/// <summary>
/// 低层键盘钩子（WH_KEYBOARD_LL）。Win+方向键属于系统保留快捷键，
/// 只有通过低层钩子吞掉主键，才能避免系统同时触发窗口贴边。
/// </summary>
/// <remarks>
/// 只吞"主键按下"，修饰键与所有松开事件一律放行：吞掉修饰键的 keydown 会让系统
/// 不再产生对应的 keyup，吞掉 keyup 会让系统键盘状态停在"按下"，两者都会导致
/// Win 键永久卡住（后续按键都被当作 Win+xx）。
/// </remarks>
internal sealed class HotkeyHook : IDisposable
{
    /// <summary>
    /// 修饰键自维护状态的有效期。钩子回调内的 GetAsyncKeyState 不可靠（按键被吞掉时
    /// 系统的异步键状态可能尚未更新），因此以钩子事件为准；只有当物理状态已松开、
    /// 且距最后一次事件超过该阈值时，才认定是漏掉 keyup 造成的卡住并清除。
    /// </summary>
    private const long ModifierStaleThresholdMs = 1000;

    private static readonly int[] ModifierVirtualKeys =
    {
        NativeMethods.VK_LWIN,
        NativeMethods.VK_RWIN,
        NativeMethods.VK_CONTROL,
        NativeMethods.VK_LCONTROL,
        NativeMethods.VK_RCONTROL,
        NativeMethods.VK_SHIFT,
        NativeMethods.VK_LSHIFT,
        NativeMethods.VK_RSHIFT,
        NativeMethods.VK_MENU,
        NativeMethods.VK_LMENU,
        NativeMethods.VK_RMENU,
    };

    private readonly NativeMethods.LowLevelKeyboardProc _proc;
    private readonly Action<bool> _onHotkey;

    private IntPtr _hookId;
    private HotkeyBinding? _next;
    private HotkeyBinding? _prev;

    // 自维护的修饰键状态（由钩子事件驱动）
    private bool _win;
    private bool _control;
    private bool _shift;
    private bool _alt;

    // 各修饰键最后一次钩子事件的时间戳
    private long _winEventTick;
    private long _controlEventTick;
    private long _shiftEventTick;
    private long _altEventTick;

    // 已触发且尚未松开的主键，用于忽略按住不放产生的自动重复
    private int _heldVirtualKey;

    // 录制模式
    private bool _recording;
    private Action<int, HotkeyModifiers>? _recordingKeyHandler;
    private Action? _recordingCancelHandler;

    internal HotkeyHook(Action<bool> onHotkey)
    {
        _proc = HookProc;
        _onHotkey = onHotkey;
    }

    /// <summary>用户开关（托盘菜单"启用快捷键"）。</summary>
    internal bool Enabled { get; set; } = true;

    internal bool IsRecording => _recording;

    internal bool IsInstalled => _hookId != IntPtr.Zero;

    private bool IsActive => Enabled;

    internal void Install()
    {
        if (_hookId != IntPtr.Zero)
        {
            return;
        }

        IntPtr module = NativeMethods.GetModuleHandle(null);
        _hookId = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _proc, module, 0);

        if (_hookId == IntPtr.Zero)
        {
            throw new InvalidOperationException($"安装键盘钩子失败（错误码 {Marshal.GetLastWin32Error()}）");
        }
    }

    internal void UpdateBindings(HotkeyBinding? next, HotkeyBinding? prev)
    {
        _next = next;
        _prev = prev;
        _heldVirtualKey = 0;
    }

    /// <summary>
    /// 进入录制模式：由钩子捕获"修饰键 + 主键"并吞掉主键按下。
    /// 不依赖窗口键盘焦点，也不会被系统快捷键打断。
    /// </summary>
    internal void StartRecording(Action<int, HotkeyModifiers> onKey, Action onCancel)
    {
        // 在 UI 线程调用，此处读取物理键盘状态是可靠的，用于初始化修饰键状态
        SyncModifierStateFromSystem();

        _recordingKeyHandler = onKey;
        _recordingCancelHandler = onCancel;
        _recording = true;
        _heldVirtualKey = 0;
    }

    internal void StopRecording()
    {
        _recording = false;
        _recordingKeyHandler = null;
        _recordingCancelHandler = null;
    }

    public void Dispose()
    {
        _recording = false;
        _recordingKeyHandler = null;
        _recordingCancelHandler = null;

        if (_hookId != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0 || _hookId == IntPtr.Zero)
        {
            return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        int message = wParam.ToInt32();
        var data = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);

        // 注入的按键（含本程序合成的 F13）不参与状态维护、匹配与录制
        if ((data.flags & NativeMethods.LLKHF_INJECTED) != 0)
        {
            return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        int virtualKey = (int)data.vkCode;
        bool isDown = message is NativeMethods.WM_KEYDOWN or NativeMethods.WM_SYSKEYDOWN;
        bool isUp = message is NativeMethods.WM_KEYUP or NativeMethods.WM_SYSKEYUP;

        if (isDown || isUp)
        {
            UpdateModifierState(virtualKey, isDown);
        }

        // 录制模式优先于热键匹配
        if (_recording)
        {
            return HandleRecording(nCode, wParam, lParam, isDown, virtualKey);
        }

        if (isUp && virtualKey == _heldVirtualKey)
        {
            _heldVirtualKey = 0;
        }

        if (isDown && IsActive)
        {
            int direction = Match(virtualKey);
            if (direction != 0)
            {
                if (_heldVirtualKey != virtualKey)
                {
                    _heldVirtualKey = virtualKey;
                    NotifyCombinationConsumed(CurrentModifiers());
                    InvokeSafely(() => _onHotkey(direction > 0));
                }

                // 吞掉主键按下：阻止系统贴边
                return (IntPtr)1;
            }
        }

        return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    /// <summary>录制模式下的按键处理：捕获组合键，吞掉主键按下，其余一律放行。</summary>
    private IntPtr HandleRecording(int nCode, IntPtr wParam, IntPtr lParam, bool isDown, int virtualKey)
    {
        // 修饰键与松开事件必须放行，否则会造成 Win 键状态卡住
        if (!isDown || IsModifierVirtualKey(virtualKey))
        {
            return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        if (virtualKey == NativeMethods.VK_ESCAPE)
        {
            Action? cancel = _recordingCancelHandler;
            StopRecording();
            InvokeSafely(cancel);
        }
        else
        {
            HotkeyModifiers modifiers = CurrentModifiers();
            Action<int, HotkeyModifiers>? handler = _recordingKeyHandler;
            StopRecording();
            NotifyCombinationConsumed(modifiers);
            InvokeSafely(() => handler?.Invoke(virtualKey, modifiers));
        }

        // 吞掉主键按下，避免系统贴边
        return (IntPtr)1;
    }

    /// <summary>
    /// 吞掉主键按下后，系统不知道 Win 键期间有组合键，松开 Win 会弹出开始菜单。
    /// 注入一次 F13（物理键盘上不存在，应用通常忽略）让系统认为组合键已被使用。
    /// </summary>
    private static void NotifyCombinationConsumed(HotkeyModifiers modifiers)
    {
        if ((modifiers & HotkeyModifiers.Win) == 0)
        {
            return;
        }

        NativeMethods.keybd_event((byte)NativeMethods.VK_F13, 0, 0, UIntPtr.Zero);
        NativeMethods.keybd_event((byte)NativeMethods.VK_F13, 0, NativeMethods.KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    /// <summary>命中返回 1（下一个屏幕）/ -1（上一个屏幕），未命中返回 0。</summary>
    private int Match(int virtualKey)
    {
        HotkeyModifiers modifiers = CurrentModifiers();

        if (_next is { } next && next.VirtualKey == virtualKey && next.Modifiers == modifiers)
        {
            return 1;
        }

        if (_prev is { } prev && prev.VirtualKey == virtualKey && prev.Modifiers == modifiers)
        {
            return -1;
        }

        return 0;
    }

    /// <summary>
    /// 当前修饰键集合。以钩子事件驱动的自维护状态为准；
    /// 仅当物理状态已松开且事件久远时，才判定为卡住并忽略。
    /// </summary>
    private HotkeyModifiers CurrentModifiers()
    {
        var modifiers = HotkeyModifiers.None;
        long now = Environment.TickCount64;

        if (_win
            && (now - _winEventTick < ModifierStaleThresholdMs
                || IsPhysicallyDown(NativeMethods.VK_LWIN)
                || IsPhysicallyDown(NativeMethods.VK_RWIN)))
        {
            modifiers |= HotkeyModifiers.Win;
        }

        if (_control
            && (now - _controlEventTick < ModifierStaleThresholdMs
                || IsPhysicallyDown(NativeMethods.VK_CONTROL)
                || IsPhysicallyDown(NativeMethods.VK_LCONTROL)
                || IsPhysicallyDown(NativeMethods.VK_RCONTROL)))
        {
            modifiers |= HotkeyModifiers.Control;
        }

        if (_shift
            && (now - _shiftEventTick < ModifierStaleThresholdMs
                || IsPhysicallyDown(NativeMethods.VK_SHIFT)
                || IsPhysicallyDown(NativeMethods.VK_LSHIFT)
                || IsPhysicallyDown(NativeMethods.VK_RSHIFT)))
        {
            modifiers |= HotkeyModifiers.Shift;
        }

        if (_alt
            && (now - _altEventTick < ModifierStaleThresholdMs
                || IsPhysicallyDown(NativeMethods.VK_MENU)
                || IsPhysicallyDown(NativeMethods.VK_LMENU)
                || IsPhysicallyDown(NativeMethods.VK_RMENU)))
        {
            modifiers |= HotkeyModifiers.Alt;
        }

        return modifiers;
    }

    private void UpdateModifierState(int virtualKey, bool isDown)
    {
        long now = Environment.TickCount64;

        switch (virtualKey)
        {
            case NativeMethods.VK_LWIN:
            case NativeMethods.VK_RWIN:
                _win = isDown;
                _winEventTick = now;
                break;
            case NativeMethods.VK_CONTROL:
            case NativeMethods.VK_LCONTROL:
            case NativeMethods.VK_RCONTROL:
                _control = isDown;
                _controlEventTick = now;
                break;
            case NativeMethods.VK_SHIFT:
            case NativeMethods.VK_LSHIFT:
            case NativeMethods.VK_RSHIFT:
                _shift = isDown;
                _shiftEventTick = now;
                break;
            case NativeMethods.VK_MENU:
            case NativeMethods.VK_LMENU:
            case NativeMethods.VK_RMENU:
                _alt = isDown;
                _altEventTick = now;
                break;
        }
    }

    /// <summary>
    /// 用物理键盘状态重置修饰键状态。仅在 UI 线程调用（钩子回调内不可靠）。
    /// </summary>
    private void SyncModifierStateFromSystem()
    {
        long now = Environment.TickCount64;

        _win = IsPhysicallyDown(NativeMethods.VK_LWIN) || IsPhysicallyDown(NativeMethods.VK_RWIN);
        _winEventTick = now;

        _control = IsPhysicallyDown(NativeMethods.VK_CONTROL)
            || IsPhysicallyDown(NativeMethods.VK_LCONTROL)
            || IsPhysicallyDown(NativeMethods.VK_RCONTROL);
        _controlEventTick = now;

        _shift = IsPhysicallyDown(NativeMethods.VK_SHIFT)
            || IsPhysicallyDown(NativeMethods.VK_LSHIFT)
            || IsPhysicallyDown(NativeMethods.VK_RSHIFT);
        _shiftEventTick = now;

        _alt = IsPhysicallyDown(NativeMethods.VK_MENU)
            || IsPhysicallyDown(NativeMethods.VK_LMENU)
            || IsPhysicallyDown(NativeMethods.VK_RMENU);
        _altEventTick = now;
    }

    private static bool IsModifierVirtualKey(int virtualKey)
        => Array.IndexOf(ModifierVirtualKeys, virtualKey) >= 0;

    /// <summary>执行回调并吞掉异常：钩子回调中抛出的异常会导致钩子被系统摘除。</summary>
    private static void InvokeSafely(Action? action)
    {
        try
        {
            action?.Invoke();
        }
        catch (Exception)
        {
            // 忽略
        }
    }

    private static bool IsPhysicallyDown(int virtualKey)
        => (NativeMethods.GetAsyncKeyState(virtualKey) & 0x8000) != 0;
}
