using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using justPDF.Services;

namespace justPDF.Models;

/// <summary>工具页中待处理的输入文件。
/// 文件卡片类工具（合并 / PDF 转 Word / Excel / JPG）在卡片上显示首页缩略图与「大小 · 页数」信息。</summary>
public partial class InputFile : ObservableObject
{
    /// <summary>文件完整路径。</summary>
    public string Path { get; }

    /// <summary>文件名（含扩展名）。</summary>
    public string FileName { get; }

    /// <summary>人类可读的文件大小（如 "1.2 MB"）。</summary>
    public string SizeText { get; }

    /// <summary>是否为 PDF 文件（决定卡片能否渲染首页预览与放大预览）。</summary>
    public bool IsPdf => Path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>大写扩展名（不含点，如 "DOCX"；非 PDF 卡片的占位图标标签）。</summary>
    public string Extension
    {
        get
        {
            var ext = System.IO.Path.GetExtension(Path);
            return string.IsNullOrEmpty(ext) ? "?" : ext.TrimStart('.').ToUpperInvariant();
        }
    }

    /// <summary>整档旋转角度（0/90/180/270，顺时针；旋转工具在卡片上直接调整，应用到该文件全部页面）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RotationText))]
    private int _rotation;

    /// <summary>旋转徽标文案（未旋转为空串）。</summary>
    public string RotationText => Rotation == 0 ? string.Empty : $"{Rotation}°";

    /// <summary>页面排序工作区：该文件页面在当前序列中的位置区间（如 "1-8"，随拖动 / 文件移动刷新）。</summary>
    [ObservableProperty]
    private string _pageRangeText = string.Empty;

    /// <summary>首页缩略图（后台异步渲染，渲染前为 null）。</summary>
    [ObservableProperty]
    private Bitmap? _thumbnail;

    /// <summary>文档总页数（后台异步加载，未加载为 0）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InfoText))]
    private int _pageCount;

    /// <summary>卡片底部信息文案（"609.08 KB · 47 页"；页数未加载时仅显示大小）。</summary>
    public string InfoText => PageCount > 0
        ? Localizer.Format("Tool_FileCardInfoFormat", SizeText, PageCount)
        : SizeText;

    public InputFile(string path, string fileName, string sizeText)
    {
        Path = path;
        FileName = fileName;
        SizeText = sizeText;
    }

    /// <summary>从磁盘路径构造并读取文件大小。</summary>
    public static InputFile FromPath(string path)
    {
        var size = 0L;
        try { size = new FileInfo(path).Length; } catch { /* 框架阶段忽略 IO 异常 */ }
        return new InputFile(path, System.IO.Path.GetFileName(path), FormatSize(size));
    }

    /// <summary>语言切换后刷新信息文案（由 ToolPageViewModel 统一调用）。</summary>
    public void RefreshLocalization() => OnPropertyChanged(nameof(InfoText));

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1 << 30 => $"{bytes / (double)(1 << 30):0.##} GB",
        >= 1 << 20 => $"{bytes / (double)(1 << 20):0.##} MB",
        >= 1 << 10 => $"{bytes / (double)(1 << 10):0.##} KB",
        _ => $"{bytes} B",
    };
}
