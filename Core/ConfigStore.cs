using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MonitorSwitch.Core;

/// <summary>
/// 持久化配置（%APPDATA%\MonitorSwitch\config.json）。开机自启状态以注册表为准，不存这里。
/// </summary>
internal sealed class AppConfig
{
    [JsonPropertyName("next")]
    public HotkeyConfig Next { get; set; } = HotkeyBinding.DefaultNext.ToConfig();

    [JsonPropertyName("prev")]
    public HotkeyConfig Prev { get; set; } = HotkeyBinding.DefaultPrev.ToConfig();

    [JsonPropertyName("hotkeysEnabled")]
    public bool HotkeysEnabled { get; set; } = true;
}

internal static class ConfigStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    internal static string ConfigDirectory
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MonitorSwitch");

    internal static string ConfigPath => Path.Combine(ConfigDirectory, "config.json");

    /// <summary>读取配置；文件缺失或损坏时返回默认值。</summary>
    internal static AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                string json = File.ReadAllText(ConfigPath);
                return JsonSerializer.Deserialize<AppConfig>(json, SerializerOptions) ?? new AppConfig();
            }
        }
        catch (Exception)
        {
            // 配置损坏时回退默认值
        }

        return new AppConfig();
    }

    internal static void Save(AppConfig config)
    {
        Directory.CreateDirectory(ConfigDirectory);

        string tempPath = ConfigPath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(config, SerializerOptions));
        File.Move(tempPath, ConfigPath, overwrite: true);
    }
}
