using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HalfLifeModelViewer.GUI.Services;

/// <summary>
/// 读写程序目录下的 settings.json。读取失败时回退到默认值；
/// 写入失败以异常形式抛给调用方，由界面提示用户。
/// </summary>
public static class SettingsService
{
    public const string FileName = "settings.json";

    /// <summary>
    /// 进程内缓存。启动路径上 Program.Main、App 构造函数都要读设置，这里读一次文件就够；
    /// 保存时同步更新缓存，之后再用到的仍是刚保存的值。
    /// </summary>
    private static AppSettings? _cached;

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, FileName);

    public static AppSettings Load() => _cached ??= LoadFromDisk();

    private static AppSettings LoadFromDisk()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return AppSettings.Default;
            }

            string json = File.ReadAllText(FilePath);
            var settings = JsonSerializer.Deserialize(json, SettingsJsonContext.Default.AppSettings);
            return (settings ?? AppSettings.Default).Sanitized();
        }
        catch (Exception)
        {
            return AppSettings.Default;
        }
    }

    public static void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        AppSettings sanitized = settings.Sanitized();
        string json = JsonSerializer.Serialize(sanitized, SettingsJsonContext.Default.AppSettings);
        File.WriteAllText(FilePath, json);
        _cached = sanitized;
    }
}

/// <summary>settings.json 的 System.Text.Json 源生成上下文；Native AOT 下不依赖反射序列化。</summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal partial class SettingsJsonContext : JsonSerializerContext
{
}
