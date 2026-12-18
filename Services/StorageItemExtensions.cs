using Avalonia.Platform.Storage;

namespace justPDF.Services;

/// <summary>IStorageItem 路径辅助（Avalonia 12 中 TryGetLocalPath 已由 Path 属性替代）。</summary>
public static class StorageItemExtensions
{
    /// <summary>返回存储项的本地文件路径，非本地 file:// URI 时返回 null。</summary>
    public static string? TryGetLocalPath(this IStorageItem item) =>
        item.Path is { IsFile: true } uri ? uri.LocalPath : null;
}
