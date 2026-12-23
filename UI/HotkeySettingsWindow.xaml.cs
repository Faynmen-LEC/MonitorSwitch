using System.Windows;
using System.Windows.Input;
using MonitorSwitch.Core;
using TextBox = System.Windows.Controls.TextBox;

namespace MonitorSwitch.UI;

/// <summary>
/// 快捷键设置窗口：录制并校验"上一个屏幕 / 下一个屏幕"两个快捷键。
/// 录制由全局键盘钩子捕获，不依赖窗口键盘焦点。
/// </summary>
public partial class HotkeySettingsWindow : Window
{
    private const int PrevTarget = 0;
    private const int NextTarget = 1;
    private const string RecordingHint = "请按下组合键…";

    private readonly HotkeyHook? _hook;

    private HotkeyBinding _prev;
    private HotkeyBinding _next;
    private int _recordingTarget = -1;

    internal HotkeySettingsWindow(HotkeyBinding prev, HotkeyBinding next, HotkeyHook? hook)
    {
        InitializeComponent();

        _prev = prev;
        _next = next;
        _hook = hook;

        RefreshTexts();
    }

    /// <summary>保存时触发：上一个屏幕快捷键、下一个屏幕快捷键。</summary>
    internal event Action<HotkeyBinding, HotkeyBinding>? Saved;

    protected override void OnClosed(EventArgs e)
    {
        _hook?.StopRecording();
        _recordingTarget = -1;

        base.OnClosed(e);
    }

    private void PrevRecordButton_Click(object sender, RoutedEventArgs e) => StartRecording(PrevTarget);

    private void NextRecordButton_Click(object sender, RoutedEventArgs e) => StartRecording(NextTarget);

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        StopRecording();

        _prev = HotkeyBinding.DefaultPrev;
        _next = HotkeyBinding.DefaultNext;

        ClearError();
        RefreshTexts();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        StopRecording();
        Close();
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        StopRecording();

        if (!_prev.IsValid || !_next.IsValid)
        {
            ShowError("快捷键无效，请重新录制");
            return;
        }

        if (_prev == _next)
        {
            ShowError("两个快捷键不能相同");
            return;
        }

        Saved?.Invoke(_prev, _next);
        Close();
    }

    private void StartRecording(int target)
    {
        if (_hook is null || !_hook.IsInstalled)
        {
            ShowError("全局键盘钩子不可用，无法录制快捷键");
            return;
        }

        StopRecording();

        _recordingTarget = target;
        ClearError();

        TextBox textBox = target == PrevTarget ? PrevHotkeyText : NextHotkeyText;
        textBox.Text = RecordingHint;

        _hook.StartRecording(OnKeyRecorded, OnRecordingCancelled);
    }

    private void StopRecording()
    {
        if (_recordingTarget < 0)
        {
            return;
        }

        _recordingTarget = -1;
        _hook?.StopRecording();
        RefreshTexts();
    }

    /// <summary>钩子录制回调：virtualKey 为主键虚拟键码，modifiers 为当前修饰键集合。</summary>
    private void OnKeyRecorded(int virtualKey, HotkeyModifiers modifiers)
    {
        int target = _recordingTarget;
        _recordingTarget = -1;

        if (target < 0)
        {
            return;
        }

        Key key = KeyInterop.KeyFromVirtualKey(virtualKey);

        if (key == Key.None)
        {
            ShowError("不支持的按键，请重新录制");
            RefreshTexts();
            return;
        }

        if (modifiers == HotkeyModifiers.None)
        {
            ShowError("快捷键必须包含至少一个修饰键（Ctrl / Alt / Shift / Win）");
            RefreshTexts();
            return;
        }

        var binding = new HotkeyBinding(modifiers, key);

        if (target == PrevTarget)
        {
            _prev = binding;
        }
        else
        {
            _next = binding;
        }

        ClearError();
        RefreshTexts();
    }

    private void OnRecordingCancelled()
    {
        _recordingTarget = -1;
        RefreshTexts();
    }

    private void RefreshTexts()
    {
        PrevHotkeyText.Text = _prev.DisplayName;
        NextHotkeyText.Text = _next.DisplayName;
    }

    private void ShowError(string message) => ErrorText.Text = message;

    private void ClearError() => ErrorText.Text = string.Empty;
}
