using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace justPDF.Services;

/// <summary>IFilePickerService 的 Avalonia 实现（基于窗口 StorageProvider）。</summary>
public sealed class FilePickerService : IFilePickerService
{
    public async Task<IReadOnlyList<string>> PickOpenFilesAsync(string title, params string[] fileTypes)
    {
        var provider = GetStorageProvider();
        if (provider is null) return [];

        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = true,
            FileTypeFilter = BuildFilters(fileTypes),
        });
        return files.Select(f => f.TryGetLocalPath()).Where(p => p is not null).Cast<string>().ToList();
    }

    public async Task<string?> PickOpenFileAsync(string title, params string[] fileTypes)
    {
        var provider = GetStorageProvider();
        if (provider is null) return null;

        var file = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = BuildFilters(fileTypes),
        });
        return file.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> PickFolderAsync(string title, string? startDirectory = null)
    {
        var provider = GetStorageProvider();
        if (provider is null)
            return null;

        // Avalonia 12 的 IStorageItem 不允许用户代码实现（无 BclStorageFolder），
        // 起始目录须经官方 API 从路径换取 IStorageFolder
        IStorageFolder? startLocation = null;
        if (startDirectory is not null && Directory.Exists(startDirectory))
            startLocation = await provider.TryGetFolderFromPathAsync(
                new Uri(System.IO.Path.GetFullPath(startDirectory)));

        var folders = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = startLocation,
        });
        return folders.FirstOrDefault()?.TryGetLocalPath();
    }

    private static IStorageProvider? GetStorageProvider() =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
            ?.MainWindow?.StorageProvider;

    private static IReadOnlyList<FilePickerFileType> BuildFilters(string[] fileTypes)
    {
        if (fileTypes.Length == 0) return [];
        var name = string.Join(" / ", fileTypes).ToUpperInvariant();
        return [new FilePickerFileType(name) { Patterns = fileTypes.Select(t => $"*{t}").ToArray() }];
    }
}
