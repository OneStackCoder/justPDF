using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace justPDF.Services;

/// <summary>
/// 应用设置：输出目录与输出行为选项，JSON 持久化到用户配置目录
/// （Linux ~/.config/justPDF、Windows %APPDATA%\justPDF、macOS ~/Library/Application Support/justPDF）。
/// </summary>
public sealed class AppSettings
{
    /// <summary>全局设置实例（进程内单例；修改后调用 <see cref="Save"/> 持久化）。</summary>
    public static AppSettings Current { get; } = Load();

    private static string SettingsFilePath
    {
        get
        {
            // 正常环境：XDG 标准配置目录。snap 沙箱重定向 HOME 后该值可能为空
            // （Path.Combine 会退化成相对路径、把配置写进任意工作目录），此时回退
            // HOME/.config——沙箱内即 $SNAP_USER_DATA/.config（真实 home 的 .config
            // 属 dot 目录被 home 接口禁止访问，无法与桌面版共用，只能隔离存储）。
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrWhiteSpace(appData))
            {
                var home = Environment.GetEnvironmentVariable("HOME")
                           ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                appData = string.IsNullOrEmpty(home)
                    ? AppContext.BaseDirectory
                    : Path.Combine(home, ".config");
            }
            return Path.Combine(appData, "justPDF", "settings.json");
        }
    }

    /// <summary>默认输出目录：用户文档目录；沙箱环境（如 snap 重定向 HOME）下
    /// XDG 文档目录探测为空时，回退真实主目录下的 Documents，保证非空。</summary>
    public static string DefaultOutputDirectory
    {
        get
        {
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrEmpty(docs))
                return docs;
            var realHome = Environment.GetEnvironmentVariable("SNAP_REAL_HOME");
            if (!string.IsNullOrEmpty(realHome))
                return Path.Combine(realHome, "Documents");
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return string.IsNullOrEmpty(home) ? AppContext.BaseDirectory : Path.Combine(home, "Documents");
        }
    }

    /// <summary>工具输出目录。</summary>
    public string OutputDirectory { get; set; } = DefaultOutputDirectory;

    /// <summary>导出完成后自动打开输出文件夹。</summary>
    public bool OpenOutputFolderAfterExport { get; set; } = true;

    /// <summary>覆盖已存在的输出文件（false 时自动追加 " (n)" 编号）。</summary>
    public bool OverwriteExistingOutput { get; set; }

    /// <summary>主题：0 跟随系统 / 1 浅色 / 2 深色。</summary>
    public int ThemeIndex { get; set; }

    /// <summary>界面语言："system"（跟随本机）/ "zh-CN" / "en"。</summary>
    public string Language { get; set; } = "system";

    /// <summary>取得输出目录并确保存在；空值或不可用时回退默认文档目录。</summary>
    public string EnsureOutputDirectory()
    {
        if (string.IsNullOrWhiteSpace(OutputDirectory))
            OutputDirectory = DefaultOutputDirectory;
        try
        {
            if (!Directory.Exists(OutputDirectory))
                Directory.CreateDirectory(OutputDirectory);
            return OutputDirectory;
        }
        catch (IOException)
        {
            return DefaultOutputDirectory;
        }
        catch (UnauthorizedAccessException)
        {
            return DefaultOutputDirectory;
        }
    }

    /// <summary>立即保存设置到磁盘（失败静默：设置写不进去不影响功能使用）。</summary>
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsFilePath)!);
            File.WriteAllText(SettingsFilePath,
                JsonSerializer.Serialize(this, AppSettingsJsonContext.Default.AppSettings));
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
                return JsonSerializer.Deserialize(
                    File.ReadAllText(SettingsFilePath), AppSettingsJsonContext.Default.AppSettings)
                    ?? new AppSettings();
        }
        catch (JsonException)
        {
            // 配置文件损坏：回退默认值
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
            // 配置路径无权限（如沙箱限制）：回退默认值，绝不能让应用启动崩溃
        }
        return new AppSettings();
    }
}

/// <summary>AppSettings 的源生成 JSON 上下文（NativeAOT / 裁剪安全，无运行时代码生成）。</summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class AppSettingsJsonContext : JsonSerializerContext;
