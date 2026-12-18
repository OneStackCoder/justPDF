namespace justPDF.Models;

using System.ComponentModel;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using justPDF.Services;

/// <summary>工具图标的呈现方式：几何路径或文字缩写。</summary>
public enum ToolIconKind
{
    /// <summary>使用 <see cref="PdfTool.IconPath"/> 中的 Path 数据绘制图标。</summary>
    Path,

    /// <summary>使用 <see cref="PdfTool.IconText"/> 中的文字缩写作为图标（如 "W"、"XLS"）。</summary>
    Text,
}

/// <summary>
/// 描述首页工具网格中的一个 PDF 工具。标题与描述经 Localizer 按工具 Key 本地化，
/// 语言切换时通过 INPC 实时刷新。
/// </summary>
public sealed class PdfTool : INotifyPropertyChanged
{
    /// <summary>工具唯一标识，用于导航与服务路由（如 "merge"）。</summary>
    public string Key { get; }

    /// <summary>所属分类。</summary>
    public ToolCategory Category { get; }

    /// <summary>工具品牌色（iLovePDF 风格的彩色图标底色），如 "#E5322D"。</summary>
    public string ColorHex { get; }

    /// <summary>图标呈现方式。</summary>
    public ToolIconKind IconKind { get; }

    /// <summary>Path 图标数据（24x24 视口），<see cref="ToolIconKind.Path"/> 时有效。</summary>
    public string? IconPath { get; }

    /// <summary>文字缩写图标，<see cref="ToolIconKind.Text"/> 时有效。</summary>
    public string? IconText { get; }

    private IBrush? _brush;

    /// <summary>工具显示名称（随界面语言切换）。</summary>
    public string Title => Localizer.GetString($"Tool_{Key}_Title");

    /// <summary>工具一句话描述（随界面语言切换）。</summary>
    public string Description => Localizer.GetString($"Tool_{Key}_Desc");

    /// <summary>工具品牌色画刷（供 XAML 直接绑定到 Background/Stroke）。</summary>
    public IBrush Brush => _brush ??= new ImmutableSolidColorBrush(Color.Parse(ColorHex));

    public event PropertyChangedEventHandler? PropertyChanged;

    public PdfTool(string key, ToolCategory category, string colorHex, ToolIconKind iconKind,
        string? IconPath = null, string? IconText = null)
    {
        Key = key;
        Category = category;
        ColorHex = colorHex;
        IconKind = iconKind;
        this.IconPath = IconPath;
        this.IconText = IconText;

        Localizer.Instance.LanguageChanged += () =>
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Description)));
        };
    }
}
