using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using justPDF.Services;

namespace justPDF.Models;

/// <summary>编辑 PDF 工具可插入的元素类型。</summary>
public enum PdfEditorTool
{
    Text,
    Image,
    Rectangle,
    Ellipse,
}

/// <summary>编辑器当前交互模式（默认选择/移动，其余为一次性放置）。</summary>
public enum PdfEditorMode
{
    Select,
    Text,
    Image,
    Rectangle,
    Ellipse,
}

/// <summary>PDF 页面尺寸（单位：pt，已按 /Rotate 折算为显示方向）。</summary>
public sealed record PageDimensions(double WidthPoints, double HeightPoints);

/// <summary>修复 PDF 实际采用的策略。</summary>
public enum RepairStrategy
{
    /// <summary>结构重建：原页面对象完整复制进全新文档（保留文本层 / 表单 / 注释）。</summary>
    StructuralRebuild,

    /// <summary>视觉恢复：逐页渲染为图片重建文档（严重损坏时保住页面外观，文本不可选中）。</summary>
    VisualRecovery,
}

/// <summary>修复结果：输出文件路径 + 实际采用的修复策略。</summary>
public sealed record RepairResult(string OutputPath, RepairStrategy Strategy);

/// <summary>
/// 水印旋转角度选项（Label 随界面语言刷新："不旋转" / "±N°"）。
/// record 值相等：ComboBox 选中项与默认 -30° 直接匹配。
/// </summary>
public sealed record WatermarkRotationOption(double Degrees)
{
    public string Label => Degrees == 0
        ? Localizer.GetString("Tool_WatermarkNoRotation")
        : $"{Degrees}°";
}

/// <summary>水印字号选项（Pt = 0 表示自动：平铺 32 / 居中 84，Label 随语言刷新）。</summary>
public sealed record WatermarkFontSizeOption(double Pt)
{
    public string Label => Pt == 0
        ? Localizer.GetString("Tool_WatermarkAutoSize")
        : $"{Pt} pt";
}

/// <summary>
/// 水印完整样式参数（工具页 → 导出服务）。
/// Alpha 为 0–255 不透明度；FontSizePt = 0 时自动（平铺 32 / 居中 84）。
/// </summary>
public sealed record WatermarkStyle(
    string Text, bool Tiled, string? FontFamily, double FontSizePt,
    byte Alpha, byte Red, byte Green, byte Blue,
    double RotationDeg, bool Bold, bool Italic, bool Underline)
{
    /// <summary>按参数解析实际字号（自动档随平铺 / 居中布局取 32 / 84pt）。</summary>
    public double ResolveFontSizePt() => FontSizePt > 0 ? FontSizePt : Tiled ? 32 : 84;
}

/// <summary>
/// JPG 转 PDF 的页面尺寸选项（WidthMm / HeightMm 为纵向基准尺寸）。
/// DisplayName 随界面语言与所选方向刷新（如 "A4（210×297 mm）"）。
/// </summary>
public partial class PageSizeOption : ObservableObject
{
    /// <summary>尺寸标识 / 显示名（A4、Letter 等通用名，各语言一致）。</summary>
    public string Key { get; }

    /// <summary>纵向宽度（mm）。</summary>
    public double WidthMm { get; }

    /// <summary>纵向高度（mm）。</summary>
    public double HeightMm { get; }

    /// <summary>下拉框显示文案（含当前方向下的尺寸，随方向 / 语言刷新）。</summary>
    [ObservableProperty]
    private string _displayName = string.Empty;

    public PageSizeOption(string key, double widthMm, double heightMm)
    {
        Key = key;
        WidthMm = widthMm;
        HeightMm = heightMm;
    }

    /// <summary>可选页面尺寸目录（含默认 A4）。</summary>
    public static readonly IReadOnlyList<PageSizeOption> Catalog =
    [
        new("A3", 297, 420),
        new("A4", 210, 297),
        new("A5", 148, 210),
        new("Letter", 215.9, 279.4),
        new("Legal", 215.9, 355.6),
    ];

    /// <summary>默认尺寸（A4）。</summary>
    public static PageSizeOption Default => Catalog[1];
}

// ── 保存载荷（已换算为页面 pt 坐标，原点左上）────────────────

/// <summary>文字元素保存载荷。</summary>
public sealed record PdfTextElement(
    double X, double Y, string Text, double FontSize,
    string? FontFamily = null, string Color = "#1F2328",
    bool Bold = false, bool Italic = false, bool Underline = false);

/// <summary>图片元素保存载荷。</summary>
public sealed record PdfImageElement(double X, double Y, double Width, double Height, string ImagePath);

/// <summary>形状元素保存载荷（矩形 / 椭圆）。</summary>
public sealed record PdfShapeElement(double X, double Y, double Width, double Height, bool IsEllipse);

/// <summary>单页编辑内容：原始页码 + 该页新增的全部元素。</summary>
public sealed class PdfPageEdit(int pageNumber)
{
    public int PageNumber { get; } = pageNumber;

    public List<PdfTextElement> Texts { get; } = [];

    public List<PdfImageElement> Images { get; } = [];

    public List<PdfShapeElement> Shapes { get; } = [];
}

/// <summary>
/// 编辑 PDF 工具中的可交互元素。
/// 位置 / 尺寸均为编辑画布显示像素（与页面缩略图 1:1），
/// 保存时经 Scale（PDF pt / 显示像素）换算回页面坐标。
/// 命名刻意不带 ViewModel 后缀，避免被 ViewLocator 捕获。
/// </summary>
public partial class PdfEditorElement : ObservableObject
{
    public int Id { get; }

    /// <summary>所属原始页码（1-based）。</summary>
    public int PageNumber { get; }

    public PdfEditorTool Type { get; }

    /// <summary>换算系数：PDF pt / 显示像素（创建时按所属页面设置）。</summary>
    public double Scale { get; }

    /// <summary>左上角 X（显示像素）。</summary>
    [ObservableProperty]
    private double _x;

    /// <summary>左上角 Y（显示像素）。</summary>
    [ObservableProperty]
    private double _y;

    /// <summary>宽度（显示像素，图片 / 形状）。</summary>
    [ObservableProperty]
    private double _width;

    /// <summary>高度（显示像素，图片 / 形状）。</summary>
    [ObservableProperty]
    private double _height;

    /// <summary>文字内容。</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>字号（pt，保存时直接使用）。</summary>
    [ObservableProperty]
    private double _fontSize = 16;

    /// <summary>字体 family（null = 自动回退链）。</summary>
    [ObservableProperty]
    private string? _fontFamily;

    /// <summary>文字颜色（hex 如 "#1F2328"，与色板一致）。</summary>
    [ObservableProperty]
    private string _color = "#1F2328";

    /// <summary>加粗。</summary>
    [ObservableProperty]
    private bool _bold;

    /// <summary>斜体。</summary>
    [ObservableProperty]
    private bool _italic;

    /// <summary>下划线。</summary>
    [ObservableProperty]
    private bool _underline;

    /// <summary>字号显示值（显示像素 = pt / Scale）。</summary>
    [ObservableProperty]
    private double _displayFontSize = 16;

    [ObservableProperty]
    private bool _isSelected;

    /// <summary>图片预览（Image 元素）。</summary>
    [ObservableProperty]
    private Bitmap? _image;

    /// <summary>图片源文件路径（保存时嵌入 PDF）。</summary>
    public string? ImagePath { get; init; }

    public bool IsText => Type == PdfEditorTool.Text;

    public bool IsImage => Type == PdfEditorTool.Image;

    public bool IsRectangle => Type == PdfEditorTool.Rectangle;

    public bool IsEllipse => Type == PdfEditorTool.Ellipse;

    public bool IsShape => Type is PdfEditorTool.Rectangle or PdfEditorTool.Ellipse;

    /// <summary>尺寸可调（图片 / 形状）：右栏属性面板显隐。</summary>
    public bool IsResizable => IsImage || IsShape;

    /// <summary>叠加层定位边距（X/Y → 左上偏移，ItemsPanel 为 Grid 时配合左上对齐使用）。</summary>
    public Thickness Margin => new(X, Y, 0, 0);

    /// <summary>文字画笔（画布叠加层与属性面板色条共用）。</summary>
    public IBrush TextBrush => Brush.Parse(string.IsNullOrWhiteSpace(Color) ? "#1F2328" : Color);

    /// <summary>画布文字粗细。</summary>
    public FontWeight TextWeight => Bold ? FontWeight.Bold : FontWeight.Normal;

    /// <summary>画布文字倾斜。</summary>
    public FontStyle TextFontStyle => Italic ? FontStyle.Italic : FontStyle.Normal;

    /// <summary>画布文字字体（null 跟随系统默认）。</summary>
    public FontFamily? TextFontFamily => FontFamily is { Length: > 0 } f ? new FontFamily(f) : null;

    /// <summary>画布文字下划线。</summary>
    public TextDecorationCollection? TextDecorations => Underline
        ? Avalonia.Media.TextDecorations.Underline
        : null;

    /// <summary>属性面板显示的类型名（随界面语言切换）。</summary>
    public string TypeLabel => Type switch
    {
        PdfEditorTool.Text => Localizer.GetString("Editor_TypeText"),
        PdfEditorTool.Image => Localizer.GetString("Editor_TypeImage"),
        PdfEditorTool.Rectangle => Localizer.GetString("Editor_TypeRectangle"),
        PdfEditorTool.Ellipse => Localizer.GetString("Editor_TypeEllipse"),
        _ => Localizer.GetString("Editor_TypeElement"),
    };

    public PdfEditorElement(int id, int pageNumber, PdfEditorTool type, double scale)
    {
        Id = id;
        PageNumber = pageNumber;
        Type = type;
        Scale = scale > 0 ? scale : 1;
        _displayFontSize = Math.Max(1, _fontSize / Scale);
    }

    partial void OnFontSizeChanged(double value) => DisplayFontSize = Math.Max(1, value / Scale);

    partial void OnFontFamilyChanged(string? value) => OnPropertyChanged(nameof(TextFontFamily));

    partial void OnColorChanged(string value) => OnPropertyChanged(nameof(TextBrush));

    partial void OnBoldChanged(bool value) => OnPropertyChanged(nameof(TextWeight));

    partial void OnItalicChanged(bool value) => OnPropertyChanged(nameof(TextFontStyle));

    partial void OnUnderlineChanged(bool value) => OnPropertyChanged(nameof(TextDecorations));

    partial void OnXChanged(double value) => OnPropertyChanged(nameof(Margin));

    partial void OnYChanged(double value) => OnPropertyChanged(nameof(Margin));

    /// <summary>深拷贝（撤销 / 重做快照用；Image 位图为只读，共享引用即可）。</summary>
    public PdfEditorElement Clone() => new(Id, PageNumber, Type, Scale)
    {
        X = X,
        Y = Y,
        Width = Width,
        Height = Height,
        Text = Text,
        FontSize = FontSize,
        FontFamily = FontFamily,
        Color = Color,
        Bold = Bold,
        Italic = Italic,
        Underline = Underline,
        Image = Image,
        ImagePath = ImagePath,
    };
}
