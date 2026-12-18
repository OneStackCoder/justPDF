using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using justPDF.Services;

namespace justPDF.Models;

/// <summary>
/// 页面预览工具（页面排序 / 旋转 / 编辑）中的单页条目：缩略图 + 原始页码。
/// 命名刻意不带 ViewModel 后缀，避免被 ViewLocator 捕获。
/// </summary>
public partial class PdfPageItem : ObservableObject
{
    /// <summary>条目标识（同一文档内递增，拖放排序时定位源/目标）。</summary>
    public int Id { get; }

    /// <summary>原始页码（1-based，保存时映射回源文档页面；空白页为 0）。</summary>
    public int Number { get; }

    /// <summary>是否为插入的空白页（保存时按相邻页面尺寸生成空白页）。</summary>
    public bool IsBlank { get; init; }

    /// <summary>是否为导入的图片条目（JPG 转 PDF：底部标签与放大预览按图片处理）。</summary>
    public bool IsImage { get; init; }

    /// <summary>图片条目的源文件完整路径（JPG 转 PDF：拖动排序后按此顺序合成）。</summary>
    public string? SourcePath { get; set; }

    /// <summary>拆分工具：该页是否被选中提取（缩略图左上角绿勾）。</summary>
    [ObservableProperty]
    private bool _isSelected;

    /// <summary>卡片在当前序列中的位置序号（1-based，随拖动 / 增删 / 重排自动刷新）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LabelText))]
    private int _displayIndex;

    /// <summary>卡片底部标签文案（当前序列中的位置，与“原第 N 页”徽标互补）。</summary>
    public string LabelText => IsImage
        ? Localizer.Format("Page_ImageNumberFormat", DisplayIndex)
        : IsBlank
            ? Localizer.Format("Page_LabelBlankFormat", DisplayIndex)
            : Localizer.Format("Page_NumberFormat", DisplayIndex);

    /// <summary>页码标签（旋转工具缩略图下方 / 编辑器页头上方）。</summary>
    public string NumberText => Localizer.Format("Page_NumberFormat", Number);

    /// <summary>“原第 N 页”徽标文案。</summary>
    public string OriginText => Localizer.Format("Page_OriginFormat", Number);

    /// <summary>旋转工具：该页累计附加旋转角（顺时针，0/90/180/270）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRotated), nameof(RotationText))]
    private int _rotation;

    /// <summary>该页是否有附加旋转（旋转工具徽标显隐）。</summary>
    public bool IsRotated => Rotation != 0;

    /// <summary>“已转 N°”徽标文案。</summary>
    public string RotationText => Localizer.Format("Page_RotatedFormat", Rotation);

    /// <summary>未旋转的原始缩略图 PNG 字节（旋转显示时从原图重新解码，避免画质损失）。</summary>
    public byte[]? SourcePng { get; set; }

    /// <summary>编辑工具：换算系数（PDF pt / 显示像素），用于点击坐标 → 页面坐标。</summary>
    public double PointsPerPixel { get; set; } = 1;

    /// <summary>页面宽度（pt，加水印实时预览的 pt → 显示像素换算基准）。</summary>
    public double PageWidthPt { get; set; }

    /// <summary>页面高度（pt）。</summary>
    public double PageHeightPt { get; set; }

    /// <summary>编辑工具：叠加在该页上的编辑元素（顺序即 Z 序）。</summary>
    public ObservableCollection<PdfEditorElement> Elements { get; } = [];

    [ObservableProperty]
    private Bitmap? _thumbnail;

    public PdfPageItem(int id, int number)
    {
        Id = id;
        Number = number;
    }

    /// <summary>语言切换后刷新各本地化标签（由 ToolPageViewModel 统一调用）。</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(LabelText));
        OnPropertyChanged(nameof(NumberText));
        OnPropertyChanged(nameof(OriginText));
        OnPropertyChanged(nameof(RotationText));
    }
}
