namespace justPDF.Services;

/// <summary>
/// 文件选择/保存对话框服务（对 Avalonia StorageProvider 的抽象，便于 ViewModel 脱离 UI 测试）。
/// </summary>
public interface IFilePickerService
{
    /// <summary>弹出多选文件对话框；fileTypes 为扩展名过滤器（如 ".pdf"、".jpg"）。用户取消时返回空集合。</summary>
    Task<IReadOnlyList<string>> PickOpenFilesAsync(string title, params string[] fileTypes);

    /// <summary>弹出单选文件对话框。用户取消时返回 null。</summary>
    Task<string?> PickOpenFileAsync(string title, params string[] fileTypes);

    /// <summary>弹出选择文件夹对话框；startDirectory 指定起始定位目录（如当前输出目录）。用户取消时返回 null。</summary>
    Task<string?> PickFolderAsync(string title, string? startDirectory = null);
}
