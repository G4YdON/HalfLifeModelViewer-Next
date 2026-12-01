using System.IO;
using System.Text.Json;

namespace HalfLifeModelViewer_Next.Services;

/// <summary>
/// 读写程序目录下的 settings.json。读取失败时回退到默认值；
/// 写入失败以异常形式抛给调用方，由界面提示用户。
/// </summary>
public static class SettingsService
{
    public const string FileName = "settings.json";

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, FileName);

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return AppSettings.Default;
            }

            string json = File.ReadAllText(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json);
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

        string json = JsonSerializer.Serialize(settings.Sanitized(), new JsonSerializerOptions
        {
            WriteIndented = true,
        });
        File.WriteAllText(FilePath, json);
    }
}
