using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using justPDF.Models;
using justPDF.Services;
using SkiaSharp;

namespace justPDF.ViewModels;

/// <summary>
/// 工具操作页 ViewModel：文件选择 / 拖放列表 / 参数输入 / 执行入口。
/// 目录中全部工具均已实现：合并、拆分、页面排序、压缩、加水印、旋转、编辑、
/// 保护 / 解锁、修复、PDF 转 JPG、JPG 转 PDF，以及 PDF → Word / PPT / Excel 与 Word → PDF 转换。
/// </summary>
public partial class ToolPageViewModel : ViewModelBase
{
    private const int ThumbnailWidth = 200;
    private const int EditorPageWidth = 640;
    private const int PreviewRenderWidth = 1000;

    /// <summary>图片页面预览框（JPG 转 PDF 缩略图卡片内最大显示宽 / 高）。</summary>
    private const int ImagePreviewMaxWidth = 236, ImagePreviewMaxHeight = 220;

    private readonly IFilePickerService _filePicker;
    private readonly IPdfService _pdfService;
    private readonly AppSettings _settings;

    public PdfTool Tool { get; }

    public string Title => Tool.Title;

    public string Description => Tool.Description;

    /// <summary>已选文件列表标题（"已选 N 个文件"，随语言 / 数量刷新）。</summary>
    public string FilesHeaderText => Localizer.Format("Tool_SelectedFilesFormat", Files.Count);

    /// <summary>页面排序区标题（"共 N 页 · …"）。</summary>
    public string PageOrganizerHeader => Localizer.Format("Tool_PageOrganizerHeaderFormat", Pages.Count);

    /// <summary>图片排序区标题（"共 N 张 · …"，JPG 转 PDF）。</summary>
    public string ImageOrganizerHeader => Localizer.Format("Tool_ImageOrganizerHeaderFormat", Pages.Count);

    /// <summary>只读预览区标题（通用页面预览）。</summary>
    public string ReadOnlyHeader => Localizer.Format("Tool_ReadOnlyHeaderFormat", Pages.Count);

    /// <summary>加水印文档的总页数（预览仅加载第一页，标题按文档总页数显示）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WatermarkPagesHeader))]
    private int _watermarkPageCount;

    /// <summary>加水印工作区顶栏页数标题（"共 N 页"，N 为文档总页数）。</summary>
    public string WatermarkPagesHeader => Localizer.Format("Tool_WatermarkPagesHeaderFormat", WatermarkPageCount);

    /// <summary>编辑器区标题。</summary>
    public string EditorHeader => Localizer.Format("Tool_EditorHeaderFormat", Pages.Count);

    public string ColorHex => Tool.ColorHex;

    /// <summary>工具品牌色画刷（拖放区虚线框 / 执行按钮背景）。</summary>
    public IBrush Brush => Tool.Brush;

    /// <summary>工具接受的输入文件扩展名（转换类工具后续按需细化）。</summary>
    public IReadOnlyList<string> AcceptedExtensions { get; }

    /// <summary>该工具使用拆分工作区（左页面网格点选 + 右拆分配置面板）。</summary>
    public bool NeedsSplitPages => Tool.Key is "split";

    /// <summary>拆分工具已选择文件：整页切换为「左页面网格 + 右拆分面板」工作区（隐藏拖放区）。</summary>
    public bool NeedsSplitWorkspace => NeedsSplitPages && Files.Count > 0;

    /// <summary>该工具使用加水印工作区（左页面网格 + 右水印面板）。</summary>
    public bool NeedsWatermarkPages => Tool.Key is "watermark";

    /// <summary>加水印工具已选择文件：整页切换为「左页面网格 + 右水印面板」工作区布局（隐藏拖放区）。</summary>
    public bool NeedsWatermarkWorkspace => NeedsWatermarkPages && Files.Count > 0;

    /// <summary>该工具是否展示页面缩略图排序区（页面排序）。</summary>
    public bool NeedsPageOrganizer => Tool.Key is "organize";

    /// <summary>该工具是否展示 PDF 编辑器区（编辑 PDF）。</summary>
    public bool NeedsPdfEditor => Tool.Key is "edit";

    /// <summary>编辑工具已选择文件：整页切换为三栏编辑器布局（隐藏拖放区）。</summary>
    public bool NeedsPdfEditorUI => NeedsPdfEditor && Files.Count > 0;

    /// <summary>该工具使用文件卡片工作区（合并 / 转换类 / 旋转 / 压缩 / 加密 / 解锁 / 修复：每个文件一张首页卡片）。</summary>
    public bool NeedsFileCards => Tool.Key is "merge" or "pdf-to-word" or "pdf-to-excel" or "pdf-to-jpg"
        or "pdf-to-ppt" or "word-to-pdf" or "rotate" or "compress" or "protect" or "unlock" or "repair";

    /// <summary>页面排序工作区（选文件后整页切换）：全部页面展开 + 右侧排列 PDF 文件顺序。</summary>
    public bool NeedsOrganizeWorkspace => Tool.Key is "organize" && Files.Count > 0;

    /// <summary>旋转工具：卡片右上角直接左转 / 右转（整档旋转）。</summary>
    public bool NeedsFileRotationButtons => Tool.Key is "rotate";

    /// <summary>卡片工作区右侧功能侧栏（PDF加密 / 解锁 / 修复）。</summary>
    public bool NeedsSidebar => Tool.Key is "protect" or "unlock" or "repair";

    /// <summary>侧栏显示密码输入框（PDF加密 / 解锁；修复无参数）。</summary>
    public bool NeedsSidebarPassword => Tool.Key is "protect" or "unlock";

    /// <summary>PDF加密工具：密码输入框下方显示确认密码框。</summary>
    public bool NeedsProtectPanel => Tool.Key is "protect";

    /// <summary>侧栏副标题（按工具切换）。</summary>
    public string SidebarSubtitle => Tool.Key switch
    {
        "unlock" => Localizer.GetString("Tool_UnlockSubtitle"),
        "repair" => Localizer.GetString("Tool_RepairSubtitle"),
        _ => Localizer.GetString("Tool_EncryptSubtitle"),
    };

    /// <summary>侧栏密码框占位文本（加密为新密码；解锁为原文档密码）。</summary>
    public string SidebarPasswordPlaceholder => Tool.Key is "unlock"
        ? Localizer.GetString("Tool_PasswordPlaceholder")
        : Localizer.GetString("Tool_PasswordEnter");

    /// <summary>文件卡片工具已选择文件：整页切换为卡片工作区。</summary>
    public bool NeedsFileCardsWorkspace => NeedsFileCards && Files.Count > 0;

    /// <summary>文件卡片工作区顶栏标题（按工具定制操作提示）。</summary>
    public string FileCardsHeader => Tool.Key switch
    {
        "rotate" => Localizer.Format("Tool_FileCardsRotateHeaderFormat", Files.Count),
        _ => Localizer.Format("Tool_FileCardsHeaderFormat", Files.Count),
    };

    /// <summary>显示拖放区（各工作区激活时整页切换，隐藏拖放区）。</summary>
    public bool ShowsDropZone => !NeedsPdfEditorUI && !NeedsWatermarkWorkspace && !NeedsSplitWorkspace
        && !NeedsOrganizeWorkspace && !NeedsJpgWorkspace && !(NeedsFileCards && Files.Count > 0);

    /// <summary>该工具是否展示图片缩略图排序区（JPG 转 PDF：拖动排序 / 预览 / 删除）。</summary>
    public bool NeedsImageOrganizer => Tool.Key is "jpg-to-pdf";

    /// <summary>JPG 转 PDF 已选择图片：整页切换为「左图片预览 + 右功能面板」工作区。</summary>
    public bool NeedsJpgWorkspace => Tool.Key is "jpg-to-pdf" && Files.Count > 0;

    /// <summary>该工具是否需要加载页面缩略图（输入为 PDF 的全部工具；文件卡片工具仅加载各文件首页）。</summary>
    public bool NeedsPagePreviews => Tool.Key is not "word-to-pdf" and not "jpg-to-pdf";

    /// <summary>该工具是否使用通用只读预览面板（有 PDF 输入但没有专用交互面板的工具）。</summary>
    public bool NeedsReadOnlyPreview =>
        NeedsPagePreviews && !NeedsPageOrganizer && !NeedsPdfEditor && !NeedsWatermarkPages
        && !NeedsSplitPages && !NeedsFileCards;

    /// <summary>是否显示已选文件列表（文件卡片工具以卡片网格代替；单文件预览类工具与 JPG 转 PDF 以缩略图代替）。</summary>
    public bool ShowFileList => !NeedsImageOrganizer && !NeedsFileCards && (!NeedsPagePreviews || !SingleFileOnly);

    /// <summary>该工具是否只接受单个输入文件（拆分 / 加水印 / 编辑）。</summary>
    public bool SingleFileOnly => Tool.Key is "split" or "watermark" or "edit";

    [ObservableProperty]
    private ObservableCollection<InputFile> _files = [];

    /// <summary>页面排序工具：已加载的页面集合（顺序即当前排序结果）。</summary>
    [ObservableProperty]
    private ObservableCollection<PdfPageItem> _pages = [];

    /// <summary>页面缩略图渲染中。</summary>
    [ObservableProperty]
    private bool _isLoadingPages;

    /// <summary>要提取的页码文本（如 "1,5,8-10"），拆分工具使用；与缩略图选中态双向同步。</summary>
    [ObservableProperty]
    private string _pageRanges = string.Empty;

    /// <summary>拆分工具：提取模式为「提取所有页面」（false = 「选择页面」手动勾选）。</summary>
    [ObservableProperty]
    private bool _splitExtractAll;

    /// <summary>拆分工具：手动选择页面模式（此时缩略图可点击、页码输入可用）。</summary>
    public bool SplitSelectingPages => !SplitExtractAll;

    /// <summary>拆分工具：将所选页面合并为一个 PDF 文件（不勾选时每页一个文件）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SplitInfoText))]
    private bool _splitMergeToOne;

    /// <summary>拆分工作区顶栏标题（"共 N 页 · 点击缩略图选择要提取的页面"）。</summary>
    public string SplitPagesHeader => Localizer.Format("Tool_SplitPagesHeaderFormat", Pages.Count);

    /// <summary>拆分面板底部信息提示：按提取模式 / 选中页数 / 合并开关动态说明输出结果。</summary>
    public string SplitInfoText
    {
        get
        {
            if (Pages.Count == 0)
                return Localizer.GetString("Tool_SplitInfoEmpty");
            if (SplitExtractAll)
                return SplitMergeToOne
                    ? Localizer.Format("Tool_SplitInfoAllMergeFormat", Pages.Count)
                    : Localizer.Format("Tool_SplitInfoAllSeparateFormat", Pages.Count);

            var selected = Pages.Count(static p => p.IsSelected);
            if (selected == 0)
                return Localizer.GetString("Tool_SplitInfoEmpty");
            return SplitMergeToOne
                ? Localizer.Format("Tool_SplitInfoMergeFormat", selected)
                : Localizer.Format("Tool_SplitInfoSeparateFormat", selected);
        }
    }

    partial void OnSplitExtractAllChanged(bool value)
    {
        OnPropertyChanged(nameof(SplitSelectingPages));
        if (value && Pages.Count > 0)
        {
            // 全部提取模式：所有页自动打勾，页码文本填充完整区间
            foreach (var page in Pages)
                page.IsSelected = true;
            PageRanges = $"1-{Pages.Count}";
        }
        OnPropertyChanged(nameof(SplitInfoText));
    }

    /// <summary>切换提取模式（"all" = 提取所有页面）。</summary>
    [RelayCommand]
    private void SetSplitMode(string? mode) => SplitExtractAll = mode == "all";

    /// <summary>点击缩略图切换该页选中态，并同步页码文本。</summary>
    [RelayCommand]
    private void ToggleSplitPage(PdfPageItem? page)
    {
        if (page is null || SplitExtractAll)
            return;
        page.IsSelected = !page.IsSelected;
        PageRanges = string.Join(",", Pages.Where(p => p.IsSelected).Select(p => p.Number));
    }

    /// <summary>页码文本变化 → 宽松解析并同步缩略图选中态（输入过程中实时刷新绿勾）。</summary>
    partial void OnPageRangesChanged(string value)
    {
        if (!NeedsSplitPages)
            return;
        var selected = PageRangeParser.TryParsePages(value, Pages.Count);
        foreach (var page in Pages)
            page.IsSelected = selected.Contains(page.Number);
        OnPropertyChanged(nameof(SplitInfoText));
    }

    /// <summary>拆分工具加载页面后初始化选中态：全部提取 → 全选并填充区间；选择页面 → 清空上次选择。</summary>
    private void SyncSplitSelectionAfterLoad()
    {
        if (!NeedsSplitPages)
            return;
        if (SplitExtractAll)
        {
            foreach (var page in Pages)
                page.IsSelected = true;
            PageRanges = Pages.Count > 0 ? $"1-{Pages.Count}" : string.Empty;
        }
        else
        {
            PageRanges = string.Empty; // 触发 OnPageRangesChanged → 清空所有选中态
        }
        OnPropertyChanged(nameof(SplitPagesHeader));
        OnPropertyChanged(nameof(SplitInfoText));
    }

    /// <summary>水印文字，加水印工具使用。</summary>
    [ObservableProperty]
    private string _watermarkText = string.Empty;

    /// <summary>水印平铺整页（false 时页面中央单个大水印）。</summary>
    [ObservableProperty]
    private bool _watermarkTiled = true;

    /// <summary>水印字体下拉选中项（首项为"自动"标签；其余为系统字体 family）。</summary>
    [ObservableProperty]
    private string? _selectedWatermarkFont;

    /// <summary>水印不透明度（%，默认 20）。</summary>
    [ObservableProperty]
    private double _watermarkOpacity = 20;

    /// <summary>水印旋转角度选中项（默认 -30°）。</summary>
    [ObservableProperty]
    private WatermarkRotationOption _selectedWatermarkRotation = new(-30);

    /// <summary>水印字号选中项（0 = 自动：平铺 32 / 居中 84pt）。</summary>
    [ObservableProperty]
    private WatermarkFontSizeOption _selectedWatermarkFontSize = new(0);

    /// <summary>水印颜色（默认中性灰）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WatermarkColorBrush))]
    private Color _watermarkColor = Color.FromRgb(128, 128, 128);

    /// <summary>水印颜色画刷（配置面板当前色条显示，对应 PdfEditorElement.TextBrush）。</summary>
    public IBrush WatermarkColorBrush => new SolidColorBrush(WatermarkColor);

    /// <summary>水印加粗。</summary>
    [ObservableProperty]
    private bool _watermarkBold;

    /// <summary>水印斜体。</summary>
    [ObservableProperty]
    private bool _watermarkItalic;

    /// <summary>水印下划线。</summary>
    [ObservableProperty]
    private bool _watermarkUnderline;

    /// <summary>预设色板选色（hex 如 "#E5322D"）。</summary>
    [RelayCommand]
    private void SelectWatermarkColor(string hex) => WatermarkColor = Color.Parse(hex);

    /// <summary>编辑器属性面板选色：写入选中文字元素。</summary>
    [RelayCommand]
    private void SelectEditorColor(string hex)
    {
        if (SelectedElement?.IsText == true)
            SelectedElement.Color = hex;
    }

    /// <summary>编辑器字号下拉选项（常用 pt）。</summary>
    public IReadOnlyList<double> EditorFontSizeOptions { get; } =
        [8, 10, 12, 14, 16, 18, 20, 24, 28, 32, 36, 48, 64, 72, 96];

    /// <summary>编辑器字体下拉选中项（"自动"或系统 family，写透到选中文字元素）。</summary>
    [ObservableProperty]
    private string? _selectedEditorFont;

    /// <summary>编辑器字号下拉选中项（pt，写透到选中文字元素）。</summary>
    [ObservableProperty]
    private double _selectedEditorFontSize = 16;

    partial void OnSelectedEditorFontChanged(string? value)
    {
        // 首项"自动"映射回 null（走默认回退链）
        if (SelectedElement?.IsText == true && WatermarkFontOptions.Count > 0)
            SelectedElement.FontFamily = value == WatermarkFontOptions[0] ? null : value;
    }

    partial void OnSelectedEditorFontSizeChanged(double value)
    {
        if (SelectedElement?.IsText == true)
            SelectedElement.FontSize = value;
    }

    /// <summary>字体下拉选项：首项"自动" + 系统 ttf 字体（与导出侧 SystemFontResolver 对齐）。</summary>
    public IReadOnlyList<string> WatermarkFontOptions { get; private set; } = [];

    /// <summary>系统里是否有可选水印字体（无 ttf 字体时隐藏字体下拉）。</summary>
    public bool HasWatermarkFonts => WatermarkFontOptions.Count > 1;

    /// <summary>旋转角度选项。</summary>
    public IReadOnlyList<WatermarkRotationOption> WatermarkRotationOptions { get; private set; } =
    [
        new(0), new(-30), new(-45), new(-60), new(-90), new(30), new(45), new(60), new(90),
    ];

    /// <summary>字号选项（自动 + 常用字号 pt）。</summary>
    public IReadOnlyList<WatermarkFontSizeOption> WatermarkFontSizeOptions { get; private set; } =
    [
        new(0), new(8), new(10), new(12), new(14), new(16), new(18), new(20), new(24),
        new(28), new(32), new(36), new(40), new(48), new(56), new(64), new(72), new(84), new(96),
    ];

    /// <summary>当前水印字体 family（选中"自动"时为 null，供叠加层与导出使用）。</summary>
    public string? WatermarkFontFamily =>
        SelectedWatermarkFont is { Length: > 0 } f && WatermarkFontOptions.Count > 0 && f != WatermarkFontOptions[0]
            ? f
            : null;

    /// <summary>水印字体候选缓存（Skia 枚举系统 family，过滤出 PDFsharp 可用的 ttf）。</summary>
    private static IReadOnlyList<string>? _watermarkFontCache;

    partial void OnSelectedWatermarkFontChanged(string? value) => OnPropertyChanged(nameof(WatermarkFontFamily));

    private static IReadOnlyList<string> LoadWatermarkFonts()
    {
        try
        {
            var families = SKFontManager.Default.GetFontFamilies()
                .Where(f => !string.IsNullOrWhiteSpace(f) && SystemFontResolver.IsAvailable(f))
                .Distinct()
                .OrderBy(f => f, StringComparer.CurrentCulture)
                .ToList();
            if (families.Count > 0)
                return families;
        }
        catch
        {
            // 字体枚举失败：隐藏字体下拉，走"自动"默认链
        }
        return [];
    }

    /// <summary>重建字体 / 旋转选项（构造与语言切换时调用，"自动"标签与角度文案随之刷新）。</summary>
    private void RefreshWatermarkOptions()
    {
        _watermarkFontCache ??= LoadWatermarkFonts();
        var auto = Localizer.GetString("Tool_WatermarkAutoFont");
        WatermarkFontOptions = [auto, .. _watermarkFontCache];
        if (SelectedWatermarkFont is null || !WatermarkFontOptions.Contains(SelectedWatermarkFont))
            SelectedWatermarkFont = auto;
        OnPropertyChanged(nameof(WatermarkFontOptions));
        OnPropertyChanged(nameof(HasWatermarkFonts));
        OnPropertyChanged(nameof(WatermarkFontFamily));

        var degrees = SelectedWatermarkRotation.Degrees;
        WatermarkRotationOptions = [new(0), new(-30), new(-45), new(-60), new(-90), new(30), new(45), new(60), new(90)];
        SelectedWatermarkRotation = WatermarkRotationOptions.First(o => o.Degrees == degrees);
        OnPropertyChanged(nameof(WatermarkRotationOptions));

        var pt = SelectedWatermarkFontSize.Pt;
        WatermarkFontSizeOptions =
        [
            new(0), new(8), new(10), new(12), new(14), new(16), new(18), new(20), new(24),
            new(28), new(32), new(36), new(40), new(48), new(56), new(64), new(72), new(84), new(96),
        ];
        SelectedWatermarkFontSize = WatermarkFontSizeOptions.First(o => o.Pt == pt);
        OnPropertyChanged(nameof(WatermarkFontSizeOptions));
    }

    /// <summary>密码（PDF加密时为新密码；解锁 PDF 时为原文档密码）。</summary>
    [ObservableProperty]
    private string _pdfPassword = string.Empty;

    /// <summary>PDF加密：确认密码（需与密码一致）。</summary>
    [ObservableProperty]
    private string _pdfPasswordConfirm = string.Empty;

    // ── JPG 转 PDF：页面方向 / 页面大小 ───────────────────

    /// <summary>页面横向（false = 纵向，默认纵向）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPortraitOrientation), nameof(IsLandscapeOrientation))]
    private bool _imageLandscape;

    public bool IsPortraitOrientation => !ImageLandscape;

    public bool IsLandscapeOrientation => ImageLandscape;

    /// <summary>可选页面尺寸目录。</summary>
    public IReadOnlyList<PageSizeOption> PageSizeOptions => PageSizeOption.Catalog;

    /// <summary>当前选中的页面尺寸（默认 A4）。</summary>
    [ObservableProperty]
    private PageSizeOption _selectedPageSize = PageSizeOption.Default;

    /// <summary>JPG 转 PDF：多张图片合并为一个 PDF（默认勾选；不勾选则每图一个 PDF）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(JpgOutputInfoText))]
    private bool _imageMergeToOne = true;

    /// <summary>JPG 转 PDF 右栏输出说明（按图片张数与合并开关动态刷新）。</summary>
    public string JpgOutputInfoText
    {
        get
        {
            var count = Pages.Count > 0 ? Pages.Count : Files.Count;
            if (count <= 1)
                return Localizer.GetString("Tool_JpgInfoSingle");
            return ImageMergeToOne
                ? Localizer.Format("Tool_JpgInfoMergeFormat", count)
                : Localizer.Format("Tool_JpgInfoSeparateFormat", count);
        }
    }

    /// <summary>页面状态提示（执行结果 / 错误信息）。</summary>
    [ObservableProperty]
    private string? _statusText;

    /// <summary>任务执行中（禁用执行按钮）。</summary>
    [ObservableProperty]
    private bool _isBusy;

    // ── 编辑 PDF 状态 ─────────────────────────────────────

    /// <summary>编辑器当前模式（默认选择/移动，其余为一次性放置）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelectMode), nameof(IsTextMode), nameof(IsImageMode),
        nameof(IsRectangleMode), nameof(IsEllipseMode), nameof(EditorModeHint), nameof(EditorGuidance))]
    private PdfEditorMode _editorMode = PdfEditorMode.Select;

    public bool IsSelectMode => EditorMode == PdfEditorMode.Select;

    public bool IsTextMode => EditorMode == PdfEditorMode.Text;

    public bool IsImageMode => EditorMode == PdfEditorMode.Image;

    public bool IsRectangleMode => EditorMode == PdfEditorMode.Rectangle;

    public bool IsEllipseMode => EditorMode == PdfEditorMode.Ellipse;

    /// <summary>当前模式操作提示（工具栏下方展示）。</summary>
    public string EditorModeHint => EditorMode switch
    {
        PdfEditorMode.Text => Localizer.GetString("EditorHint_Text"),
        PdfEditorMode.Image => PendingImageName is null
            ? Localizer.GetString("EditorHint_ImagePick")
            : Localizer.Format("EditorHint_ImageReady", PendingImageName),
        PdfEditorMode.Rectangle => Localizer.GetString("EditorHint_Rectangle"),
        PdfEditorMode.Ellipse => Localizer.GetString("EditorHint_Ellipse"),
        _ => string.Empty,
    };

    /// <summary>文字模式：要插入的文字内容。</summary>
    [ObservableProperty]
    private string _newText = Localizer.GetString("Editor_DefaultText");

    /// <summary>文字模式：字号（pt）。</summary>
    [ObservableProperty]
    private double _newTextFontSize = 16;

    /// <summary>图片模式：待放置图片文件名（提示用）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EditorModeHint))]
    private string? _pendingImageName;

    private Bitmap? _pendingImageBitmap;
    private string? _pendingImagePath;

    /// <summary>当前选中的编辑元素（属性面板绑定）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedElementTitle))]
    private PdfEditorElement? _selectedElement;

    partial void OnSelectedElementChanged(PdfEditorElement? value)
    {
        // 字体 / 字号代理与选中元素同步（写透 partial 会回写同值，无副作用）
        if (value?.IsText == true)
        {
            SelectedEditorFont = value.FontFamily is { Length: > 0 } f && WatermarkFontOptions.Contains(f)
                ? f
                : WatermarkFontOptions.FirstOrDefault();
            SelectedEditorFontSize = value.FontSize;
        }
    }

    /// <summary>属性面板标题（"已选中：文字"，随语言 / 选中项刷新）。</summary>
    public string SelectedElementTitle => SelectedElement is null
        ? string.Empty
        : Localizer.Format("Tool_EditorSelectedFormat", SelectedElement.TypeLabel);

    // ── 编辑 PDF：单页导航 / 缩放（三栏编辑器）──────────────

    /// <summary>编辑器中央视图当前显示的页面。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageIndicator))]
    private PdfPageItem? _currentPage;

    /// <summary>编辑器缩放系数（0.25–3，1 = 100%）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZoomLabel))]
    private double _editorZoom = 1;

    /// <summary>缩放档位（放大 / 缩小按钮按档步进）。</summary>
    private static readonly double[] EditorZoomSteps =
        [0.25, 0.33, 0.5, 0.67, 0.75, 0.9, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5, 3];

    /// <summary>底部页码指示（如 "1 / 47"）。</summary>
    public string PageIndicator => CurrentPage is null
        ? string.Empty
        : $"{Pages.IndexOf(CurrentPage) + 1} / {Pages.Count}";

    /// <summary>缩放百分比标签（如 "125%"）。</summary>
    public string ZoomLabel => $"{Math.Round(EditorZoom * 100)}%";

    /// <summary>已选文件名（编辑器右栏显示；未选为空）。</summary>
    public string? CurrentFileName => Files.Count > 0 ? Files[0].FileName : null;

    /// <summary>右栏引导文案：有模式提示时显示提示，否则显示静态说明。</summary>
    public string EditorGuidance => string.IsNullOrEmpty(EditorModeHint)
        ? Localizer.GetString("Tool_EditorPanelHint")
        : EditorModeHint;

    public bool CanGoToPreviousPage => CurrentPage is not null && Pages.IndexOf(CurrentPage) > 0;

    public bool CanGoToNextPage => CurrentPage is not null && Pages.IndexOf(CurrentPage) < Pages.Count - 1;

    [RelayCommand(CanExecute = nameof(CanGoToPreviousPage))]
    private void GoToPreviousPage()
    {
        var index = Pages.IndexOf(CurrentPage!);
        if (index > 0)
            CurrentPage = Pages[index - 1];
    }

    [RelayCommand(CanExecute = nameof(CanGoToNextPage))]
    private void GoToNextPage()
    {
        var index = Pages.IndexOf(CurrentPage!);
        if (index >= 0 && index < Pages.Count - 1)
            CurrentPage = Pages[index + 1];
    }

    [RelayCommand]
    private void ZoomIn()
    {
        var next = EditorZoomSteps.FirstOrDefault(s => s > EditorZoom + 0.01);
        EditorZoom = next > 0 ? next : EditorZoomSteps[^1];
    }

    [RelayCommand]
    private void ZoomOut()
    {
        var prev = EditorZoomSteps.LastOrDefault(s => s < EditorZoom - 0.01);
        EditorZoom = prev > 0 ? prev : EditorZoomSteps[0];
    }

    /// <summary>设置缩放（"适应宽度"由 code-behind 按视口宽度计算后调用）。</summary>
    public void SetEditorZoom(double zoom) => EditorZoom = Math.Clamp(zoom, 0.25, 3);

    // ── 加水印：左栏预览缩放 ──────────────────────────────

    /// <summary>加水印预览缩放系数（0.25–3，1 = 100%）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WatermarkZoomLabel))]
    private double _watermarkZoom = 1;

    /// <summary>加水印预览缩放百分比标签（如 "125%"）。</summary>
    public string WatermarkZoomLabel => $"{Math.Round(WatermarkZoom * 100)}%";

    [RelayCommand]
    private void ZoomWatermarkIn()
    {
        var next = EditorZoomSteps.FirstOrDefault(s => s > WatermarkZoom + 0.01);
        WatermarkZoom = next > 0 ? next : EditorZoomSteps[^1];
    }

    [RelayCommand]
    private void ZoomWatermarkOut()
    {
        var prev = EditorZoomSteps.LastOrDefault(s => s < WatermarkZoom - 0.01);
        WatermarkZoom = prev > 0 ? prev : EditorZoomSteps[0];
    }

    /// <summary>设置加水印预览缩放（"适应宽度"由 code-behind 按视口宽度计算后调用）。</summary>
    public void SetWatermarkZoom(double zoom) => WatermarkZoom = Math.Clamp(zoom, 0.25, 3);

    partial void OnCurrentPageChanged(PdfPageItem? value)
    {
        OnPropertyChanged(nameof(PageIndicator));
        GoToPreviousPageCommand.NotifyCanExecuteChanged();
        GoToNextPageCommand.NotifyCanExecuteChanged();
    }

    private int _nextPageItemId;
    private int _nextElementId;

    public ToolPageViewModel(PdfTool tool, IFilePickerService filePicker, IPdfService pdfService, AppSettings settings)
    {
        Tool = tool;
        _filePicker = filePicker;
        _pdfService = pdfService;
        _settings = settings;
        AcceptedExtensions = tool.Key switch
        {
            "jpg-to-pdf" => [".jpg", ".jpeg", ".png"],
            "word-to-pdf" => [".docx"], // OpenXML 仅支持新格式 .docx
            _ => [".pdf"],
        };
        Files.CollectionChanged += (_, _) =>
        {
            ExecuteCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(FilesHeaderText));
            OnPropertyChanged(nameof(NeedsPdfEditorUI));
            OnPropertyChanged(nameof(NeedsWatermarkWorkspace));
            OnPropertyChanged(nameof(NeedsSplitWorkspace));
            OnPropertyChanged(nameof(NeedsFileCardsWorkspace));
            OnPropertyChanged(nameof(NeedsOrganizeWorkspace));
            OnPropertyChanged(nameof(NeedsJpgWorkspace));
            OnPropertyChanged(nameof(JpgOutputInfoText));
            OnPropertyChanged(nameof(FileCardsHeader));
            OnPropertyChanged(nameof(ShowsDropZone));
            OnPropertyChanged(nameof(CurrentFileName));
            UpdateFilePageRanges();
        };
        // 任何顺序变化（拖动 / 删除 / 插入 / 重置）后刷新各卡片的位置序号
        Pages.CollectionChanged += (_, _) =>
        {
            for (var i = 0; i < Pages.Count; i++)
                Pages[i].DisplayIndex = i + 1;
            OnPropertyChanged(nameof(PageOrganizerHeader));
            OnPropertyChanged(nameof(ImageOrganizerHeader));
            OnPropertyChanged(nameof(JpgOutputInfoText));
            OnPropertyChanged(nameof(ReadOnlyHeader));
            OnPropertyChanged(nameof(WatermarkPagesHeader));
            OnPropertyChanged(nameof(SplitPagesHeader));
            OnPropertyChanged(nameof(SplitInfoText));
            OnPropertyChanged(nameof(EditorHeader));
            UpdateFilePageRanges();
            // 三栏编辑器：维护当前页（清空 → 无当前页；加载 / 重载 → 定位到首页）
            OnPropertyChanged(nameof(PageIndicator));
            if (NeedsPdfEditor)
            {
                if (Pages.Count == 0)
                    CurrentPage = null;
                else if (CurrentPage is null || !Pages.Contains(CurrentPage))
                    CurrentPage = Pages[0];
                GoToPreviousPageCommand.NotifyCanExecuteChanged();
                GoToNextPageCommand.NotifyCanExecuteChanged();
            }
        };
        Localizer.Instance.LanguageChanged += OnLanguageChanged;
        RefreshPageSizeLabels();
        RefreshWatermarkOptions();
    }

    /// <summary>语言切换后刷新各本地化标题、提示与页面条目标签。</summary>
    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(FilesHeaderText));
        OnPropertyChanged(nameof(PageOrganizerHeader));
        OnPropertyChanged(nameof(ImageOrganizerHeader));
        OnPropertyChanged(nameof(ReadOnlyHeader));
        OnPropertyChanged(nameof(WatermarkPagesHeader));
        OnPropertyChanged(nameof(EditorHeader));
        OnPropertyChanged(nameof(SplitPagesHeader));
        OnPropertyChanged(nameof(SplitInfoText));
        OnPropertyChanged(nameof(FileCardsHeader));
        OnPropertyChanged(nameof(SelectedElementTitle));
        OnPropertyChanged(nameof(EditorModeHint));
        OnPropertyChanged(nameof(EditorGuidance));
        foreach (var page in Pages)
            page.RefreshLocalization();
        foreach (var file in Files)
            file.RefreshLocalization();
        RefreshPageSizeLabels();
        RefreshWatermarkOptions();
    }

    // ── JPG 转 PDF：页面方向 / 页面大小 ───────────────────

    [RelayCommand]
    private void SetImageOrientation(string? orientation) => ImageLandscape = orientation == "landscape";

    partial void OnImageLandscapeChanged(bool value)
    {
        RefreshPageSizeLabels();
        RefreshImagePageThumbnails();
    }

    partial void OnSelectedPageSizeChanged(PageSizeOption value)
    {
        RefreshPageSizeLabels();
        RefreshImagePageThumbnails();
    }

    /// <summary>刷新各尺寸下拉项的显示文案（尺寸随当前方向宽高对调，文案随语言）。</summary>
    private void RefreshPageSizeLabels()
    {
        foreach (var option in PageSizeOptions)
            option.DisplayName = Localizer.Format("Tool_PageSizeDimsFormat", option.Key,
                Math.Round(ImageLandscape ? option.HeightMm : option.WidthMm),
                Math.Round(ImageLandscape ? option.WidthMm : option.HeightMm));
    }

    private int _imagePreviewToken;

    /// <summary>当前页面设置换算为 pt 尺寸（横向时宽高对调）。</summary>
    private (double WidthPt, double HeightPt) ImagePageSizePt()
    {
        var widthMm = ImageLandscape ? SelectedPageSize.HeightMm : SelectedPageSize.WidthMm;
        var heightMm = ImageLandscape ? SelectedPageSize.WidthMm : SelectedPageSize.HeightMm;
        return (widthMm * 72.0 / 25.4, heightMm * 72.0 / 25.4);
    }

    /// <summary>方向 / 页面大小变化后按当前设置重绘图片缩略图（就地替换，保留拖动后的顺序与选中态）。</summary>
    private void RefreshImagePageThumbnails()
    {
        if (!NeedsImageOrganizer)
            return;
        var token = ++_imagePreviewToken;
        var items = Pages.Where(p => p.IsImage && p.SourcePath is not null).ToList();
        if (items.Count == 0)
            return;
        var (pageW, pageH) = ImagePageSizePt();
        _ = Task.Run(async () =>
        {
            foreach (var item in items)
            {
                if (token != _imagePreviewToken)
                    return; // 选项再次变化或重新加载，放弃过期渲染
                var path = item.SourcePath!;
                var bitmap = ComposeImagePageThumbnail(path, pageW, pageH);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (token != _imagePreviewToken)
                        return;
                    item.Thumbnail = bitmap;
                });
            }
        });
    }

    /// <summary>把图片合成为页面预览缩略图：白底页面（当前方向 / 尺寸比例）+ 图片等比缩放居中，2x 渲染。</summary>
    private static Bitmap? ComposeImagePageThumbnail(string path, double pageWidthPt, double pageHeightPt)
        => DecodePng(ComposeImagePageThumbnailPng(path, pageWidthPt, pageHeightPt));

    /// <summary>合成页面预览 PNG 字节（供缩略图与放大预览共用；解码失败返回空数组）。</summary>
    private static byte[] ComposeImagePageThumbnailPng(string path, double pageWidthPt, double pageHeightPt)
    {
        try
        {
            using var source = SKBitmap.Decode(path);
            if (source is null || source.Width == 0)
                return [];
            // 页面等比缩放进卡片显示框（2x 渲染保证清晰度）
            var fit = Math.Min(ImagePreviewMaxWidth * 2.0 / pageWidthPt, ImagePreviewMaxHeight * 2.0 / pageHeightPt);
            var pageW = Math.Max(1, (int)Math.Round(pageWidthPt * fit));
            var pageH = Math.Max(1, (int)Math.Round(pageHeightPt * fit));
            using var surface = SKSurface.Create(new SKImageInfo(pageW, pageH));
            surface.Canvas.Clear(SKColors.White);
            var scale = Math.Min((double)pageW / source.Width, (double)pageH / source.Height);
            var w = source.Width * scale;
            var h = source.Height * scale;
            surface.Canvas.DrawBitmap(source,
                new SKRect((float)((pageW - w) / 2), (float)((pageH - h) / 2), (float)((pageW + w) / 2), (float)((pageH + h) / 2)),
                new SKSamplingOptions(SKFilterMode.Linear));
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }
        catch (Exception)
        {
            return [];
        }
    }

    private bool CanExecute => Files.Count > 0 && !IsBusy;

    /// <summary>
    /// 在设置页配置的输出目录下解析输出文件完整路径：
    /// 目录不存在时自动创建；重名时按设置覆盖或自动追加 " (n)" 编号。
    /// </summary>
    private string ResolveOutputPath(string fileName)
    {
        var directory = _settings.EnsureOutputDirectory();
        var path = Path.Combine(directory, fileName);
        if (_settings.OverwriteExistingOutput)
            return path;

        var stem = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        var n = 1;
        while (File.Exists(path))
            path = Path.Combine(directory, $"{stem} ({n++}){ext}");
        return path;
    }

    /// <summary>本次执行是否已成功产出结果（由 OnOutputCompleted 置位，用于区分成功 / 失败提示）。</summary>
    private bool _operationSucceeded;

    /// <summary>输出完成：按设置自动打开输出文件夹（尽力而为，失败不影响主流程）。</summary>
    private void OnOutputCompleted(string outputPath)
    {
        _operationSucceeded = true;
        if (!_settings.OpenOutputFolderAfterExport)
            return;
        try
        {
            var directory = Directory.Exists(outputPath)
                ? outputPath
                : Path.GetDirectoryName(outputPath) ?? outputPath;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{directory}\"") { UseShellExecute = true });
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                Process.Start("open", directory);
            else
                Process.Start("xdg-open", directory);
        }
        catch (Exception)
        {
            // 文件管理器不可用（如无桌面环境）时忽略
        }
    }

    [RelayCommand]
    private async Task SelectFilesAsync()
    {
        var picked = await _filePicker.PickOpenFilesAsync(Localizer.Format("Picker_SelectFileFormat", Title), [.. AcceptedExtensions]);
        if (SingleFileOnly && picked.Count > 0)
            Files.Clear();
        AddFiles(picked);
    }

    [RelayCommand]
    private void RemoveFile(InputFile? file)
    {
        if (file is null)
            return;
        Files.Remove(file);
        RefreshPreviewAfterFilesChanged();
    }

    [RelayCommand]
    private void ClearFiles()
    {
        Files.Clear();
        StatusText = null;
        RefreshPreviewAfterFilesChanged();
    }

    // ── 页面排序：右侧面板排列 PDF 文件先后 ─────────────────

    /// <summary>旋转工具：卡片整档逆时针旋转 90°（应用到该文件全部页面）。</summary>
    [RelayCommand]
    private void RotateFileLeft(InputFile? file)
    {
        if (file is null)
            return;
        file.Rotation = (file.Rotation + 270) % 360;
    }

    /// <summary>旋转工具：卡片整档顺时针旋转 90°（应用到该文件全部页面）。</summary>
    [RelayCommand]
    private void RotateFileRight(InputFile? file)
    {
        if (file is null)
            return;
        file.Rotation = (file.Rotation + 90) % 360;
    }

    /// <summary>上移文件：整块移动该文件的全部页面（保持页面当前相对顺序）。</summary>
    [RelayCommand]
    private void MoveOrganizeFileUp(InputFile? file)
    {
        if (file is null)
            return;
        var index = Files.IndexOf(file);
        if (index <= 0)
            return;
        Files.Move(index, index - 1);
        ReorderPagesByFiles();
    }

    /// <summary>下移文件：整块移动该文件的全部页面（保持页面当前相对顺序）。</summary>
    [RelayCommand]
    private void MoveOrganizeFileDown(InputFile? file)
    {
        if (file is null)
            return;
        var index = Files.IndexOf(file);
        if (index < 0 || index >= Files.Count - 1)
            return;
        Files.Move(index, index + 1);
        ReorderPagesByFiles();
    }

    /// <summary>按当前文件顺序重排页面：每个文件的页面整块移动，块内保持当前相对顺序。</summary>
    private void ReorderPagesByFiles()
    {
        if (Pages.Count == 0)
            return;
        var ordered = new List<PdfPageItem>();
        foreach (var file in Files)
            ordered.AddRange(Pages.Where(p => p.SourcePath == file.Path));
        // 来源未知的页面（异常场景）保持原相对顺序排在最后
        ordered.AddRange(Pages.Where(p => Files.All(f => f.Path != p.SourcePath)));
        if (ordered.Count == Pages.Count && ordered.SequenceEqual(Pages))
            return;
        Pages.Clear();
        foreach (var page in ordered)
            Pages.Add(page);
    }

    /// <summary>刷新各文件在当前页面序列中的位置区间徽标（如 "1-8"）。</summary>
    private void UpdateFilePageRanges()
    {
        if (Tool.Key != "organize")
            return;
        var first = new Dictionary<string, int>();
        var last = new Dictionary<string, int>();
        for (var i = 0; i < Pages.Count; i++)
        {
            var path = Pages[i].SourcePath;
            if (path is null)
                continue;
            first.TryAdd(path, i + 1);
            last[path] = i + 1;
        }
        foreach (var file in Files)
        {
            if (first.TryGetValue(file.Path, out var start))
                file.PageRangeText = start == last[file.Path] ? $"{start}" : $"{start}-{last[file.Path]}";
            else
                file.PageRangeText = string.Empty;
        }
    }

    /// <summary>文件列表增删后同步预览：仍有文件则整组重渲染，文件清空则清掉页面。</summary>
    private void RefreshPreviewAfterFilesChanged()
    {
        if (!NeedsPagePreviews && !NeedsImageOrganizer && !NeedsFileCards)
            return;
        if (Files.Count == 0)
        {
            Pages.Clear();
            WatermarkPageCount = 0;
            SelectedElement = null;
            if (NeedsSplitPages)
                PageRanges = string.Empty; // 同步清空选中页码（OnPageRangesChanged 清掉残留选中态）
            return;
        }
        _ = LoadPagesAsync();
    }

    [RelayCommand(CanExecute = nameof(CanExecute))]
    private async Task ExecuteAsync()
    {
        _operationSucceeded = false;
        try
        {
            IsBusy = true;
            StatusText = null;
            // 上一次的轻提示随新一次执行清除（同时取消其自动隐藏计时，避免清掉本次新提示）
            _toastCts?.Cancel();
            ToastText = null;
            switch (Tool.Key)
            {
                case "merge":
                    await RunMergeAsync();
                    break;
                case "split":
                    await RunSplitAsync();
                    break;
                case "organize":
                    await RunOrganizeAsync();
                    break;
                case "compress":
                    await RunCompressAsync();
                    break;
                case "watermark":
                    await RunWatermarkAsync();
                    break;
                case "rotate":
                    await RunRotateAsync();
                    break;
                case "edit":
                    await RunEditAsync();
                    break;
                case "pdf-to-word":
                    await RunPdfToWordAsync();
                    break;
                case "word-to-pdf":
                    await RunWordToPdfAsync();
                    break;
                case "pdf-to-ppt":
                    await RunPdfToPptAsync();
                    break;
                case "pdf-to-excel":
                    await RunPdfToExcelAsync();
                    break;
                case "protect":
                    await RunProtectAsync();
                    break;
                case "unlock":
                    await RunUnlockAsync();
                    break;
                case "repair":
                    await RunRepairAsync();
                    break;
                case "pdf-to-jpg":
                    await RunPdfToJpgAsync();
                    break;
                case "jpg-to-pdf":
                    await RunJpgToPdfAsync();
                    break;
                default:
                    StatusText = Localizer.Format("Msg_NotImplemented", Title);
                    break;
            }
        }
        catch (FormatException ex)
        {
            StatusText = Localizer.Format("Msg_ParamError", ex.Message);
        }
        catch (NotImplementedException)
        {
            StatusText = Localizer.Format("Msg_NotImplemented", Title);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[ERROR] Tool '{Tool.Key}' failed with input '{string.Join(", ", Files.Select(f => f.Path))}':\n{ex}");
            StatusText = Localizer.Format("Msg_Failed", ex.Message);
        }
        finally
        {
            IsBusy = false;
            // 执行结束（成功 / 校验未通过 / 异常）统一弹出轻提示，3 秒后自动消失
            if (!string.IsNullOrEmpty(StatusText))
                ShowToast(StatusText, _operationSucceeded);
        }
    }

    partial void OnIsBusyChanged(bool value) => ExecuteCommand.NotifyCanExecuteChanged();

    // ── 合并：多个 PDF → 单个输出文件 ─────────────────────
    private async Task RunMergeAsync()
    {
        if (Files.Count < 2)
        {
            StatusText = Localizer.GetString("Msg_NeedTwoPdfs");
            return;
        }

        var outputPath = ResolveOutputPath("merged.pdf");

        StatusText = Localizer.GetString("Msg_Merging");
        await _pdfService.MergeAsync(Files.Select(f => f.Path).ToList(), outputPath);
        StatusText = Localizer.Format("Msg_Merged", Files.Count, outputPath);
        OnOutputCompleted(outputPath);
    }

    // ── 拆分：按选中页提取（每页一文件，或合并为单个文件）────────
    private async Task RunSplitAsync()
    {
        if (Files.Count != 1)
        {
            StatusText = Localizer.GetString("Msg_SplitSingleOnly");
            return;
        }
        if (IsLoadingPages)
        {
            StatusText = Localizer.GetString("Msg_PagesNotLoaded");
            return;
        }

        int[] pages;
        if (SplitExtractAll)
        {
            pages = Enumerable.Range(1, Pages.Count).ToArray();
        }
        else
        {
            if (string.IsNullOrWhiteSpace(PageRanges))
            {
                StatusText = Localizer.GetString("Msg_SplitNoSelection");
                return;
            }
            // 严格解析：非法段 / 越界页码抛 FormatException，由 ExecuteAsync 统一提示
            pages = PageRangeParser.ParsePages(PageRanges.Trim(), Pages.Count);
        }
        if (pages.Length == 0)
        {
            StatusText = Localizer.GetString("Msg_SplitNoSelection");
            return;
        }

        var outputDir = _settings.EnsureOutputDirectory();

        var input = Files.Single();
        StatusText = Localizer.GetString("Msg_Splitting");
        var outputs = await _pdfService.SplitAsync(input.Path, outputDir, pages, SplitMergeToOne,
            _settings.OverwriteExistingOutput);
        StatusText = SplitMergeToOne
            ? Localizer.Format("Msg_ExtractMergedDone", pages.Length, outputDir)
            : Localizer.Format("Msg_SplitDone", outputs.Count, outputDir);
        OnOutputCompleted(outputDir);
    }

    // ── 页面排序：缩略图网格拖放重排 / 删除 → 保存 ─────────
    private async Task RunOrganizeAsync()
    {
        if (Files.Count == 0)
        {
            StatusText = Localizer.GetString("Msg_SelectPdfFirst");
            return;
        }
        if (Pages.Count == 0)
        {
            StatusText = Localizer.GetString("Msg_KeepOnePage");
            return;
        }

        var baseName = Path.GetFileNameWithoutExtension(Files[0].FileName);
        var outputPath = ResolveOutputPath($"{baseName}-organized.pdf");

        // 多文件时按页面顺序携带来源文件，输出为排序后的合并文档
        var paths = Files.Select(f => f.Path).ToList();
        var pathIndex = paths.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => x.i);
        var specs = Pages.Select(p => new ReorderPageSpec(
            p.Number, p.Rotation,
            p.SourcePath is not null && pathIndex.TryGetValue(p.SourcePath, out var idx) ? paths[idx] : paths[0])).ToList();
        var rotatedCount = Pages.Count(p => p.Rotation != 0);
        var blankCount = Pages.Count(p => p.IsBlank);

        StatusText = Localizer.GetString("Msg_Saving");
        await _pdfService.ReorderPagesAsync(paths, outputPath, specs);
        var details = new List<string>();
        if (rotatedCount > 0)
            details.Add(Localizer.Format("Msg_RotatedDetailFormat", rotatedCount));
        if (blankCount > 0)
            details.Add(Localizer.Format("Msg_BlankDetailFormat", blankCount));
        if (Files.Count > 1)
            details.Add(Localizer.Format("Msg_FilesDetailFormat", Files.Count));
        var suffix = details.Count > 0 ? Localizer.Format("Msg_DetailsSuffixFormat", string.Join(Localizer.Instance.IsChinese ? "，" : ", ", details)) : string.Empty;
        StatusText = Localizer.Format("Msg_OrganizeSaved", specs.Count, suffix, outputPath);
        OnOutputCompleted(outputPath);
    }

    // ── 压缩：无损结构优化 → 大小报告（多文件逐个压缩）───────
    private async Task RunCompressAsync()
    {
        if (Files.Count == 0)
        {
            StatusText = Localizer.GetString("Msg_SelectPdfFirst");
            return;
        }

        if (Files.Count == 1)
        {
            var input = Files.Single();
            var baseName = Path.GetFileNameWithoutExtension(input.FileName);
            var outputPath = ResolveOutputPath($"{baseName}-compressed.pdf");

            StatusText = Localizer.GetString("Msg_Compressing");
            await _pdfService.CompressAsync(input.Path, outputPath);

            var before = new FileInfo(input.Path).Length;
            var after = new FileInfo(outputPath).Length;
            var saved = 1.0 - (double)after / before;
            StatusText = saved > 0.005
                ? Localizer.Format("Msg_CompressDone", DescribeSize(before), DescribeSize(after), saved)
                : Localizer.Format("Msg_CompressNoGain", DescribeSize(before), DescribeSize(after));
            OnOutputCompleted(outputPath);
            return;
        }

        StatusText = Localizer.GetString("Msg_Compressing");
        long totalBefore = 0, totalAfter = 0;
        var zipPath = ResolveOutputPath($"compressed-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        var temps = new List<string>();
        try
        {
            using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            var usedNames = new HashSet<string>();
            foreach (var input in Files)
            {
                var baseName = Path.GetFileNameWithoutExtension(input.FileName);
                var tempPath = Path.Combine(Path.GetTempPath(), $"justpdf-compress-{Guid.NewGuid():N}.pdf");
                temps.Add(tempPath);
                await _pdfService.CompressAsync(input.Path, tempPath);
                totalBefore += new FileInfo(input.Path).Length;
                totalAfter += new FileInfo(tempPath).Length;
                zip.CreateEntryFromFile(tempPath, UniqueEntryName($"{baseName}-compressed.pdf", usedNames),
                    CompressionLevel.Optimal);
            }
        }
        finally
        {
            foreach (var temp in temps)
            {
                try { File.Delete(temp); } catch { /* 临时文件清理失败可忽略 */ }
            }
        }

        var savedAll = Math.Max(0, 1.0 - (double)totalAfter / totalBefore);
        StatusText = Localizer.Format("Msg_CompressZipDone", Files.Count,
            DescribeSize(totalBefore), DescribeSize(totalAfter), savedAll, zipPath);
        OnOutputCompleted(zipPath);
    }

    private static string DescribeSize(long bytes) => bytes >= 1024 * 1024
        ? $"{bytes / (1024.0 * 1024.0):F2} MB"
        : $"{bytes / 1024.0:F0} KB";

    // ── 加水印：文字 → 平铺/居中绘制到每页 ─────────────────
    private async Task RunWatermarkAsync()
    {
        if (Files.Count != 1)
        {
            StatusText = Localizer.GetString("Msg_SelectPdfFirst");
            return;
        }
        if (string.IsNullOrWhiteSpace(WatermarkText))
        {
            StatusText = Localizer.GetString("Msg_EnterWatermark");
            return;
        }

        var input = Files.Single();
        var baseName = Path.GetFileNameWithoutExtension(input.FileName);
        var outputPath = ResolveOutputPath($"{baseName}-watermarked.pdf");

        StatusText = Localizer.GetString("Msg_AddingWatermark");
        var alpha = (byte)Math.Clamp((int)Math.Round(255 * WatermarkOpacity / 100), 0, 255);
        var style = new WatermarkStyle(WatermarkText.Trim(), WatermarkTiled, WatermarkFontFamily,
            SelectedWatermarkFontSize.Pt, alpha, WatermarkColor.R, WatermarkColor.G, WatermarkColor.B,
            SelectedWatermarkRotation.Degrees, WatermarkBold, WatermarkItalic, WatermarkUnderline);
        await _pdfService.WatermarkAsync(input.Path, outputPath, style);
        StatusText = Localizer.Format("Msg_WatermarkDone", outputPath);
        OnOutputCompleted(outputPath);
    }

    // ── PDF → Word：文本层 → docx（段落 / 标题层级；多文件逐个转换）──
    private async Task RunPdfToWordAsync()
    {
        if (Files.Count == 0)
        {
            StatusText = Localizer.GetString("Msg_SelectPdfFirst");
            return;
        }

        if (Files.Count == 1)
        {
            var input = Files.Single();
            var baseName = Path.GetFileNameWithoutExtension(input.FileName);
            var outputPath = ResolveOutputPath($"{baseName}-word.docx");

            StatusText = Localizer.GetString("Msg_ToWord");
            await _pdfService.PdfToWordAsync(input.Path, outputPath);
            StatusText = Localizer.Format("Msg_ToWordDone", outputPath);
            OnOutputCompleted(outputPath);
            return;
        }

        StatusText = Localizer.GetString("Msg_ToWord");
        foreach (var input in Files)
        {
            var baseName = Path.GetFileNameWithoutExtension(input.FileName);
            await _pdfService.PdfToWordAsync(input.Path, ResolveOutputPath($"{baseName}-word.docx"));
        }

        var directory = _settings.EnsureOutputDirectory();
        StatusText = Localizer.Format("Msg_BatchDoneFormat", Files.Count, directory);
        OnOutputCompleted(directory);
    }

    // ── Word → PDF：docx 排版渲染（段落 / 表格 / 图片；多文件逐个转换）──
    private async Task RunWordToPdfAsync()
    {
        if (Files.Count == 0)
        {
            StatusText = Localizer.GetString("Msg_SelectDocx");
            return;
        }
        if (Files.Any(f => !f.Path.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)))
        {
            StatusText = Localizer.GetString("Msg_DocxOnly");
            return;
        }

        if (Files.Count == 1)
        {
            var input = Files.Single();
            var baseName = Path.GetFileNameWithoutExtension(input.FileName);
            var outputPath = ResolveOutputPath($"{baseName}.pdf");

            StatusText = Localizer.GetString("Msg_ToPdf");
            await _pdfService.WordToPdfAsync(input.Path, outputPath);
            StatusText = Localizer.Format("Msg_ToPdfDone", outputPath);
            OnOutputCompleted(outputPath);
            return;
        }

        StatusText = Localizer.GetString("Msg_ToPdf");
        foreach (var input in Files)
        {
            var baseName = Path.GetFileNameWithoutExtension(input.FileName);
            await _pdfService.WordToPdfAsync(input.Path, ResolveOutputPath($"{baseName}.pdf"));
        }

        var directory = _settings.EnsureOutputDirectory();
        StatusText = Localizer.Format("Msg_BatchDoneFormat", Files.Count, directory);
        OnOutputCompleted(directory);
    }

    // ── PDF → PPT：每页 → 幻灯片（坐标放置文本框；多文件逐个转换）──
    private async Task RunPdfToPptAsync()
    {
        if (Files.Count == 0)
        {
            StatusText = Localizer.GetString("Msg_SelectPdfFirst");
            return;
        }

        if (Files.Count == 1)
        {
            var input = Files.Single();
            var baseName = Path.GetFileNameWithoutExtension(input.FileName);
            var outputPath = ResolveOutputPath($"{baseName}-ppt.pptx");

            StatusText = Localizer.GetString("Msg_ToPpt");
            await _pdfService.PdfToPptAsync(input.Path, outputPath);
            StatusText = Localizer.Format("Msg_ToPptDone", outputPath);
            OnOutputCompleted(outputPath);
            return;
        }

        StatusText = Localizer.GetString("Msg_ToPpt");
        foreach (var input in Files)
        {
            var baseName = Path.GetFileNameWithoutExtension(input.FileName);
            await _pdfService.PdfToPptAsync(input.Path, ResolveOutputPath($"{baseName}-ppt.pptx"));
        }

        var directory = _settings.EnsureOutputDirectory();
        StatusText = Localizer.Format("Msg_BatchDoneFormat", Files.Count, directory);
        OnOutputCompleted(directory);
    }

    // ── PDF → Excel：每页 → 工作表（按列间隙切分单元格；多文件逐个转换）──
    private async Task RunPdfToExcelAsync()
    {
        if (Files.Count == 0)
        {
            StatusText = Localizer.GetString("Msg_SelectPdfFirst");
            return;
        }

        if (Files.Count == 1)
        {
            var input = Files.Single();
            var baseName = Path.GetFileNameWithoutExtension(input.FileName);
            var outputPath = ResolveOutputPath($"{baseName}-excel.xlsx");

            StatusText = Localizer.GetString("Msg_ToExcel");
            await _pdfService.PdfToExcelAsync(input.Path, outputPath);
            StatusText = Localizer.Format("Msg_ToExcelDone", outputPath);
            OnOutputCompleted(outputPath);
            return;
        }

        StatusText = Localizer.GetString("Msg_ToExcel");
        foreach (var input in Files)
        {
            var baseName = Path.GetFileNameWithoutExtension(input.FileName);
            await _pdfService.PdfToExcelAsync(input.Path, ResolveOutputPath($"{baseName}-excel.xlsx"));
        }

        var directory = _settings.EnsureOutputDirectory();
        StatusText = Localizer.Format("Msg_BatchDoneFormat", Files.Count, directory);
        OnOutputCompleted(directory);
    }

    // ── PDF加密：设置打开密码（单文件直出 / 多文件打包 ZIP）──────
    private async Task RunProtectAsync()
    {
        if (Files.Count == 0)
        {
            StatusText = Localizer.GetString("Msg_SelectPdfFirst");
            return;
        }
        if (string.IsNullOrEmpty(PdfPassword))
        {
            StatusText = Localizer.GetString("Msg_EnterPassword");
            return;
        }
        if (PdfPassword != PdfPasswordConfirm)
        {
            StatusText = Localizer.GetString("Msg_PasswordMismatch");
            return;
        }

        StatusText = Localizer.GetString("Msg_Protecting");

        // 单文件：直接导出
        if (Files.Count == 1)
        {
            var input = Files.Single();
            var outputPath = ResolveOutputPath(
                $"{Path.GetFileNameWithoutExtension(input.FileName)}-encrypted.pdf");
            await _pdfService.ProtectAsync(input.Path, outputPath, PdfPassword, true, true);
            StatusText = Localizer.Format("Msg_Protected", outputPath);
            OnOutputCompleted(outputPath);
            return;
        }

        // 多文件：全部加密后打包为一个 ZIP
        var zipPath = ResolveOutputPath($"encrypted-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        var temps = new List<string>();
        try
        {
            using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            var usedNames = new HashSet<string>();
            foreach (var input in Files)
            {
                var baseName = Path.GetFileNameWithoutExtension(input.FileName);
                var tempPath = Path.Combine(Path.GetTempPath(), $"justpdf-encrypt-{Guid.NewGuid():N}.pdf");
                temps.Add(tempPath);
                await _pdfService.ProtectAsync(input.Path, tempPath, PdfPassword, true, true);
                zip.CreateEntryFromFile(tempPath, UniqueEntryName($"{baseName}-encrypted.pdf", usedNames),
                    CompressionLevel.Optimal);
            }
        }
        finally
        {
            foreach (var temp in temps)
            {
                try { File.Delete(temp); } catch { /* 临时文件清理失败可忽略 */ }
            }
        }

        StatusText = Localizer.Format("Msg_ProtectZipDone", Files.Count, zipPath);
        OnOutputCompleted(zipPath);
    }

    // ── 解锁 PDF：输入原密码，移除密码保护 ──────────────────────
    private async Task RunUnlockAsync()
    {
        if (Files.Count == 0)
        {
            StatusText = Localizer.GetString("Msg_SelectPdfFirst");
            return;
        }

        StatusText = Localizer.GetString("Msg_Unlocking");

        // 单文件：直接导出（未加密文档由服务内部原样复制）
        if (Files.Count == 1)
        {
            var input = Files.Single();
            var outputPath = ResolveOutputPath(
                $"{Path.GetFileNameWithoutExtension(input.FileName)}-unlocked.pdf");
            await _pdfService.UnlockAsync(input.Path, outputPath, PdfPassword);
            StatusText = Localizer.Format("Msg_Unlocked", outputPath);
            OnOutputCompleted(outputPath);
            return;
        }

        // 多文件：全部解锁后打包为一个 ZIP
        var zipPath = ResolveOutputPath($"unlocked-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        var temps = new List<string>();
        try
        {
            using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            var usedNames = new HashSet<string>();
            foreach (var input in Files)
            {
                var baseName = Path.GetFileNameWithoutExtension(input.FileName);
                var tempPath = Path.Combine(Path.GetTempPath(), $"justpdf-unlock-{Guid.NewGuid():N}.pdf");
                temps.Add(tempPath);
                await _pdfService.UnlockAsync(input.Path, tempPath, PdfPassword);
                zip.CreateEntryFromFile(tempPath, UniqueEntryName($"{baseName}-unlocked.pdf", usedNames),
                    CompressionLevel.Optimal);
            }
        }
        finally
        {
            foreach (var temp in temps)
            {
                try { File.Delete(temp); } catch { /* 临时文件清理失败可忽略 */ }
            }
        }

        StatusText = Localizer.Format("Msg_UnlockZipDone", Files.Count, zipPath);
        OnOutputCompleted(zipPath);
    }

    // ── 修复 PDF：结构重建优先，严重损坏时按页渲染恢复 ────────
    private async Task RunRepairAsync()
    {
        if (Files.Count == 0)
        {
            StatusText = Localizer.GetString("Msg_SelectPdfFirst");
            return;
        }

        StatusText = Localizer.GetString("Msg_Repairing");

        // 单文件：直接导出（按修复策略提示）
        if (Files.Count == 1)
        {
            var input = Files.Single();
            var outputPath = ResolveOutputPath(
                $"{Path.GetFileNameWithoutExtension(input.FileName)}-repaired.pdf");
            var result = await _pdfService.RepairAsync(input.Path, outputPath);
            StatusText = result.Strategy == RepairStrategy.StructuralRebuild
                ? Localizer.Format("Msg_RepairStructureDone", result.OutputPath)
                : Localizer.Format("Msg_RepairRenderDone", result.OutputPath);
            OnOutputCompleted(result.OutputPath);
            return;
        }

        // 多文件：全部修复后打包为一个 ZIP
        var zipPath = ResolveOutputPath($"repaired-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        var temps = new List<string>();
        try
        {
            using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            var usedNames = new HashSet<string>();
            foreach (var input in Files)
            {
                var baseName = Path.GetFileNameWithoutExtension(input.FileName);
                var tempPath = Path.Combine(Path.GetTempPath(), $"justpdf-repair-{Guid.NewGuid():N}.pdf");
                temps.Add(tempPath);
                var result = await _pdfService.RepairAsync(input.Path, tempPath);
                zip.CreateEntryFromFile(result.OutputPath, UniqueEntryName($"{baseName}-repaired.pdf", usedNames),
                    CompressionLevel.Optimal);
            }
        }
        finally
        {
            foreach (var temp in temps)
            {
                try { File.Delete(temp); } catch { /* 临时文件清理失败可忽略 */ }
            }
        }

        StatusText = Localizer.Format("Msg_RepairZipDone", Files.Count, zipPath);
        OnOutputCompleted(zipPath);
    }

    // ── PDF → JPG：逐页渲染为 JPG（多文件逐个导出到各自子文件夹）──
    private async Task RunPdfToJpgAsync()
    {
        if (Files.Count == 0)
        {
            StatusText = Localizer.GetString("Msg_SelectPdfFirst");
            return;
        }

        if (Files.Count == 1)
        {
            var input = Files.Single();
            var baseName = Path.GetFileNameWithoutExtension(input.FileName);
            var outputDir = Path.Combine(_settings.EnsureOutputDirectory(), $"{baseName}-jpg");

            StatusText = Localizer.GetString("Msg_ExportJpg");
            var outputs = await _pdfService.ExportImagesAsync(input.Path, outputDir, null,
                _settings.OverwriteExistingOutput);
            StatusText = Localizer.Format("Msg_ExportJpgDone", outputs.Count, outputDir);
            OnOutputCompleted(outputDir);
            return;
        }

        StatusText = Localizer.GetString("Msg_ExportJpg");
        var root = _settings.EnsureOutputDirectory();
        var totalImages = 0;
        foreach (var input in Files)
        {
            var baseName = Path.GetFileNameWithoutExtension(input.FileName);
            var outputs = await _pdfService.ExportImagesAsync(input.Path, Path.Combine(root, $"{baseName}-jpg"),
                null, _settings.OverwriteExistingOutput);
            totalImages += outputs.Count;
        }

        StatusText = Localizer.Format("Msg_BatchExportJpgDoneFormat", Files.Count, totalImages, root);
        OnOutputCompleted(root);
    }

    // ── JPG 转 PDF：多张图片 → 每图一页（按缩略图当前顺序，A4 自适应方向） ──
    private async Task RunJpgToPdfAsync()
    {
        if (Files.Count == 0 || Pages.Count == 0)
        {
            StatusText = Localizer.GetString("Msg_NeedOneImage");
            return;
        }

        // 输出顺序跟随缩略图网格（拖动排序 / 删除均以 Pages 为准）
        var orderedPaths = Pages.Select(p => p.SourcePath).OfType<string>().ToList();
        if (orderedPaths.Count == 0)
        {
            StatusText = Localizer.GetString("Msg_NeedOneImage");
            return;
        }

        var baseName = Path.GetFileNameWithoutExtension(orderedPaths[0]);
        StatusText = Localizer.GetString("Msg_ImagesToPdf");

        // 合并模式（默认）：全部图片按当前顺序合成一个 PDF；单张图片同样直接输出一个 PDF
        if (ImageMergeToOne || orderedPaths.Count == 1)
        {
            var fileName = orderedPaths.Count == 1 ? $"{baseName}.pdf" : $"{baseName}-images.pdf";
            var outputPath = ResolveOutputPath(fileName);
            await _pdfService.ImagesToPdfAsync(orderedPaths, outputPath, SelectedPageSize, ImageLandscape);
            StatusText = Localizer.Format("Msg_ImagesToPdfDone", orderedPaths.Count, outputPath);
            OnOutputCompleted(outputPath);
            return;
        }

        // 拆分模式：每张图片一个 PDF，多张时全部打包为一个 ZIP
        var zipPath = ResolveOutputPath($"{baseName}-pdfs-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        var temps = new List<string>();
        try
        {
            using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            var usedNames = new HashSet<string>();
            foreach (var source in orderedPaths)
            {
                var tempPath = Path.Combine(Path.GetTempPath(), $"justpdf-img-{Guid.NewGuid():N}.pdf");
                temps.Add(tempPath);
                await _pdfService.ImagesToPdfAsync([source], tempPath, SelectedPageSize, ImageLandscape);
                zip.CreateEntryFromFile(tempPath,
                    UniqueEntryName($"{Path.GetFileNameWithoutExtension(source)}.pdf", usedNames),
                    CompressionLevel.Optimal);
            }
        }
        finally
        {
            foreach (var temp in temps)
            {
                try { File.Delete(temp); } catch { /* 临时文件清理失败可忽略 */ }
            }
        }

        StatusText = Localizer.Format("Msg_ImagesToPdfZipDoneFormat", orderedPaths.Count, zipPath);
        OnOutputCompleted(zipPath);
    }

    // ── 旋转：卡片整档旋转 → 全部页面写入 /Rotate（单文件直接导出；多文件打包为一个 ZIP）──
    private async Task RunRotateAsync()
    {
        if (Files.Count == 0)
        {
            StatusText = Localizer.GetString("Msg_SelectPdfFirst");
            return;
        }

        StatusText = Localizer.GetString("Msg_Saving");

        // 单文件：直接导出
        if (Files.Count == 1)
        {
            var file = Files[0];
            var outputPath = ResolveOutputPath(
                $"{Path.GetFileNameWithoutExtension(file.FileName)}-rotated.pdf");
            if (file.Rotation == 0)
            {
                File.Copy(file.Path, outputPath, overwrite: true);
                StatusText = Localizer.Format("Msg_RotatePassthrough", outputPath);
            }
            else
            {
                var count = file.PageCount > 0
                    ? file.PageCount
                    : await _pdfService.GetPageCountAsync(file.Path);
                var rotations = Enumerable.Range(1, count).ToDictionary(n => n, _ => file.Rotation);
                await _pdfService.RotateAsync(file.Path, outputPath, rotations);
                StatusText = Localizer.Format("Msg_RotateSaved", count, outputPath);
            }
            OnOutputCompleted(outputPath);
            return;
        }

        // 多文件：全部旋转后打包为一个 ZIP
        var zipPath = ResolveOutputPath($"rotated-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        var temps = new List<string>();
        try
        {
            using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            var usedNames = new HashSet<string>();
            foreach (var file in Files)
            {
                var baseName = Path.GetFileNameWithoutExtension(file.FileName);
                if (file.Rotation == 0)
                {
                    // 未旋转的文件原样入包，保证「选择 N 个就导出 N 个」
                    zip.CreateEntryFromFile(file.Path, UniqueEntryName($"{baseName}-rotated.pdf", usedNames),
                        CompressionLevel.Optimal);
                    continue;
                }

                var count = file.PageCount > 0
                    ? file.PageCount
                    : await _pdfService.GetPageCountAsync(file.Path);
                var rotations = Enumerable.Range(1, count).ToDictionary(n => n, _ => file.Rotation);
                var tempPath = Path.Combine(Path.GetTempPath(), $"justpdf-rotate-{Guid.NewGuid():N}.pdf");
                temps.Add(tempPath);
                await _pdfService.RotateAsync(file.Path, tempPath, rotations);
                zip.CreateEntryFromFile(tempPath, UniqueEntryName($"{baseName}-rotated.pdf", usedNames),
                    CompressionLevel.Optimal);
            }
        }
        finally
        {
            foreach (var temp in temps)
            {
                try { File.Delete(temp); } catch { /* 临时文件清理失败可忽略 */ }
            }
        }

        StatusText = Localizer.Format("Msg_RotateZipDone", Files.Count, zipPath);
        OnOutputCompleted(zipPath);
    }

    /// <summary>ZIP 内条目重名时追加「 (n)」序号，避免同名覆盖。</summary>
    private static string UniqueEntryName(string name, HashSet<string> used)
    {
        if (used.Add(name))
            return name;
        var stem = Path.GetFileNameWithoutExtension(name);
        var ext = Path.GetExtension(name);
        for (var i = 1; ; i++)
        {
            var candidate = $"{stem} ({i}){ext}";
            if (used.Add(candidate))
                return candidate;
        }
    }

    // ── 编辑：文字/图片/形状叠加到页面 ─────────────────────
    private async Task RunEditAsync()
    {
        if (Files.Count != 1)
        {
            StatusText = Localizer.GetString("Msg_SelectPdfFirst");
            return;
        }
        if (Pages.All(p => p.Elements.Count == 0))
        {
            StatusText = Localizer.GetString("Msg_NoEditsYet");
            return;
        }

        var input = Files.Single();
        var baseName = Path.GetFileNameWithoutExtension(input.FileName);
        var outputPath = ResolveOutputPath($"{baseName}-edited.pdf");

        // 显示像素 → 页面 pt（每页缩放比例可能不同，按所属页换算）
        var edits = new List<PdfPageEdit>();
        foreach (var page in Pages.Where(p => p.Elements.Count > 0))
        {
            var edit = new PdfPageEdit(page.Number);
            foreach (var element in page.Elements)
            {
                var x = element.X * element.Scale;
                var y = element.Y * element.Scale;
                switch (element.Type)
                {
                    case PdfEditorTool.Text:
                        edit.Texts.Add(new PdfTextElement(
                            x, y, element.Text, element.FontSize,
                            element.FontFamily, element.Color, element.Bold, element.Italic, element.Underline));
                        break;
                    case PdfEditorTool.Image:
                        edit.Images.Add(new PdfImageElement(
                            x, y, element.Width * element.Scale, element.Height * element.Scale,
                            element.ImagePath!));
                        break;
                    case PdfEditorTool.Rectangle:
                        edit.Shapes.Add(new PdfShapeElement(
                            x, y, element.Width * element.Scale, element.Height * element.Scale, IsEllipse: false));
                        break;
                    case PdfEditorTool.Ellipse:
                        edit.Shapes.Add(new PdfShapeElement(
                            x, y, element.Width * element.Scale, element.Height * element.Scale, IsEllipse: true));
                        break;
                }
            }
            edits.Add(edit);
        }

        StatusText = Localizer.GetString("Msg_Saving");
        await _pdfService.EditAsync(input.Path, outputPath, edits);
        var total = edits.Sum(e => e.Texts.Count + e.Images.Count + e.Shapes.Count);
        StatusText = Localizer.Format("Msg_EditorSaved", total, outputPath);
        OnOutputCompleted(outputPath);
    }

    // ── 轻提示（toast）────────────────────────────────────

    /// <summary>轻提示文本（非空时显示悬浮提示，超时自动清除）。</summary>
    [ObservableProperty]
    private string? _toastText;

    /// <summary>当前轻提示是否为成功提示（决定图标：绿勾 / 红叉）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToastIsError))]
    private bool _toastIsSuccess;

    public bool ToastIsError => !ToastIsSuccess;

    private CancellationTokenSource? _toastCts;

    /// <summary>显示轻提示并自动消失（新提示会取代未消失的旧提示）。</summary>
    private void ShowToast(string text, bool isSuccess = true, int milliseconds = 3000)
    {
        ToastIsSuccess = isSuccess;
        ToastText = text;
        _toastCts?.Cancel();
        _toastCts = new CancellationTokenSource();
        _ = AutoHideToastAsync(milliseconds, _toastCts.Token);
    }

    /// <summary>超时清除轻提示；延续在 UI 线程同步上下文，置空安全。</summary>
    private async Task AutoHideToastAsync(int milliseconds, CancellationToken token)
    {
        try
        {
            await Task.Delay(milliseconds, token);
            ToastText = null;
        }
        catch (OperationCanceledException)
        {
            // 已被更新的提示取代，保持新文本
        }
    }

    // ── 页面排序：集合操作（供 UI 拖放 / 删除调用）─────────

    /// <summary>拖放排序：把 sourceId 页移动到 targetId 页的位置。</summary>
    public void MovePage(int sourceId, int targetId)
    {
        var source = Pages.FirstOrDefault(p => p.Id == sourceId);
        var target = Pages.FirstOrDefault(p => p.Id == targetId);
        if (source is null || target is null || ReferenceEquals(source, target))
            return;

        var sourceIndex = Pages.IndexOf(source);
        var targetIndex = Pages.IndexOf(target);
        Pages.RemoveAt(sourceIndex);
        // 往后拖落在目标之后、往前拖落在目标之前，保证每次拖动都有可感知变化
        var insertAt = sourceIndex < targetIndex
            ? Pages.IndexOf(target) + 1
            : Pages.IndexOf(target);
        Pages.Insert(insertAt, source);
    }

    [RelayCommand]
    private void RemovePage(PdfPageItem? page)
    {
        if (page is null)
            return;
        // JPG 转 PDF：图片条目与文件列表保持同步，避免再次加载时已删图片"复活"
        if (page.IsImage && page.SourcePath is not null)
        {
            var file = Files.FirstOrDefault(f => f.Path == page.SourcePath);
            if (file is not null)
                Files.Remove(file);
            // 删除必须可见：避免误触 × 后静默少导一页
            StatusText = Localizer.Format("Msg_ImageRemovedFormat",
                Path.GetFileName(page.SourcePath), Pages.Count - 1);
        }
        Pages.Remove(page);
    }

    [RelayCommand]
    private void ResetOrder()
    {
        // 多文件：先按文件列表顺序、再按各文件内原页码恢复
        var fileRank = Files.Select((f, i) => (f.Path, i)).ToDictionary(x => x.Path, x => x.i);
        var sorted = Pages
            .OrderBy(p => p.SourcePath is not null && fileRank.TryGetValue(p.SourcePath, out var rank) ? rank : int.MaxValue)
            .ThenBy(p => p.Number).ToList();
        if (sorted.SequenceEqual(Pages))
            return;
        Pages.Clear();
        foreach (var page in sorted)
            Pages.Add(page);
    }

    // ── 旋转：集合操作（供旋转按钮调用）───────────────────

    [RelayCommand]
    private void RotatePageLeft(PdfPageItem? page) => RotatePageBy(page, -90);

    [RelayCommand]
    private void RotatePageRight(PdfPageItem? page) => RotatePageBy(page, 90);

    [RelayCommand]
    private void RotateAllPages(string? direction)
    {
        var delta = direction == "left" ? -90 : 90;
        foreach (var page in Pages)
            RotatePageBy(page, delta);
    }

    private void RotatePageBy(PdfPageItem? page, int delta)
    {
        if (page is null)
            return;
        page.Rotation = (page.Rotation + delta + 360) % 360;
        // 从原始 PNG 重新解码旋转，避免连续旋转导致画质损失
        page.Thumbnail = page.Rotation == 0
            ? DecodePng(page.SourcePng ?? [])
            : RotatePng(page.SourcePng, page.Rotation);
    }

    /// <summary>将 PNG 字节顺时针旋转 90/180/270 度并解码为 Bitmap。</summary>
    private static Bitmap? RotatePng(byte[]? png, int degrees)
    {
        if (png is null || png.Length == 0)
            return null;
        using var source = SKBitmap.Decode(png);
        if (source is null)
            return null;

        var radians = degrees * Math.PI / 180.0;
        var cos = Math.Abs(Math.Cos(radians));
        var sin = Math.Abs(Math.Sin(radians));
        var width = (int)Math.Round(source.Width * cos + source.Height * sin);
        var height = (int)Math.Round(source.Width * sin + source.Height * cos);

        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        var canvas = surface.Canvas;
        canvas.Translate(width / 2f, height / 2f);
        canvas.RotateDegrees(degrees);
        canvas.DrawBitmap(source, -source.Width / 2f, -source.Height / 2f,
            new SKSamplingOptions(SKFilterMode.Linear));
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return new Bitmap(new MemoryStream(data.ToArray()));
    }

    // ── 页面排序：放大预览 / 插入空白页 ──────────────────────

    /// <summary>放大预览显示中。</summary>
    [ObservableProperty]
    private bool _isPreviewing;

    /// <summary>放大预览的大图。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewDisplayWidth))]
    private Bitmap? _previewImage;

    /// <summary>放大预览标题。</summary>
    [ObservableProperty]
    private string? _previewTitle;

    /// <summary>放大预览缩放倍率（0.5 – 4）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewDisplayWidth))]
    private double _previewZoom = 1;

    /// <summary>放大预览页宽度（pt，加水印工具的实时水印叠加层换算用）。</summary>
    [ObservableProperty]
    private double _previewPageWidthPt;

    /// <summary>放大预览页高度（pt）。</summary>
    [ObservableProperty]
    private double _previewPageHeightPt;

    /// <summary>预览大图显示宽度（位图宽 × 缩放）。</summary>
    public double PreviewDisplayWidth => PreviewImage is null ? 0 : PreviewImage.Size.Width * PreviewZoom;

    [RelayCommand]
    private async Task PreviewPageAsync(PdfPageItem? page)
    {
        if (page is null)
            return;

        // JPG 转 PDF：图片条目直接从源文件加载放大预览
        if (page.IsImage)
        {
            if (page.SourcePath is null)
                return;
            try
            {
                PreviewZoom = 1;
                PreviewTitle = Path.GetFileName(page.SourcePath);
                PreviewImage = await Task.Run(() => LoadImageBitmap(page.SourcePath, PreviewRenderWidth));
                if (PreviewImage is not null)
                    IsPreviewing = true;
            }
            catch (Exception ex)
            {
                StatusText = Localizer.Format("Msg_PreviewFailed", ex.Message);
            }
            return;
        }

        if (Files.Count == 0)
            return;
        try
        {
            PreviewZoom = 1;
            PreviewPageWidthPt = page.PageWidthPt;
            PreviewPageHeightPt = page.PageHeightPt;
            PreviewTitle = page.IsBlank ? Localizer.GetString("Msg_PreviewBlank") : Localizer.Format("Msg_PreviewPageFormat", page.Number);
            if (page.IsBlank)
            {
                // 空白页：按缩略图宽高比生成纯白大图
                var ratio = page.Thumbnail is not null
                    ? (double)page.Thumbnail.Size.Height / page.Thumbnail.Size.Width
                    : 1.414;
                var png = CreateBlankPng(PreviewRenderWidth,
                    Math.Max(1, (int)Math.Round(PreviewRenderWidth * ratio)));
                PreviewImage = DecodePng(png) ?? page.Thumbnail;
            }
            else
            {
                var png = await _pdfService.RenderPageAsync(Files[0].Path, page.Number, PreviewRenderWidth);
                PreviewImage = DecodePng(png) ?? page.Thumbnail;
            }
            IsPreviewing = true;
        }
        catch (Exception ex)
        {
            StatusText = Localizer.Format("Msg_PreviewFailed", ex.Message);
        }
    }

    /// <summary>文件卡片：放大预览该文件的首页（标题显示文件名）。</summary>
    [RelayCommand]
    private async Task PreviewFileAsync(InputFile? file)
    {
        if (file is null)
            return;
        try
        {
            PreviewZoom = 1;
            PreviewTitle = file.FileName;
            var png = await _pdfService.RenderPageAsync(file.Path, 1, PreviewRenderWidth);
            PreviewImage = DecodePng(png) ?? file.Thumbnail;
            if (PreviewImage is not null)
                IsPreviewing = true;
        }
        catch (Exception ex)
        {
            StatusText = Localizer.Format("Msg_PreviewFailed", ex.Message);
        }
    }

    [RelayCommand]
    private void ClosePreview()
    {
        IsPreviewing = false;
        PreviewImage = null;
        PreviewTitle = null;
    }

    [RelayCommand]
    private void ZoomInPreview() => PreviewZoom = Math.Min(4, PreviewZoom + 0.25);

    [RelayCommand]
    private void ZoomOutPreview() => PreviewZoom = Math.Max(0.5, PreviewZoom - 0.25);

    [RelayCommand]
    private void ResetPreviewZoom() => PreviewZoom = 1;

    [RelayCommand]
    private void InsertBlankPageAfter(PdfPageItem? page)
    {
        if (page is null)
            return;
        var index = Pages.IndexOf(page);
        if (index < 0)
            return;
        // 空白页缩略图：与相邻页同尺寸的纯白图（旋转命令从 SourcePng 重新解码，白色旋转后仍是白色）
        var png = CreateBlankPng(
            (int)(page.Thumbnail?.Size.Width ?? 124),
            (int)(page.Thumbnail?.Size.Height ?? 175));
        Pages.Insert(index + 1, new PdfPageItem(++_nextPageItemId, 0)
        {
            IsBlank = true,
            Thumbnail = DecodePng(png),
            SourcePng = png,
            PointsPerPixel = page.PointsPerPixel,
            SourcePath = page.SourcePath, // 归属插入位置所属文件（文件移动时跟随整块）
        });
        StatusText = Localizer.GetString("Msg_BlankInserted");
    }

    /// <summary>生成指定尺寸的纯白 PNG 字节。</summary>
    private static byte[] CreateBlankPng(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.White);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    // ── 编辑：模式切换 / 元素增删选移（供工具栏与画布调用）───

    [RelayCommand]
    private void SetEditorMode(string? mode)
    {
        EditorMode = mode switch
        {
            "text" => PdfEditorMode.Text,
            "rectangle" => PdfEditorMode.Rectangle,
            "ellipse" => PdfEditorMode.Ellipse,
            _ => PdfEditorMode.Select,
        };
    }

    [RelayCommand]
    private async Task PickEditorImageAsync()
    {
        var picked = await _filePicker.PickOpenFilesAsync(Localizer.GetString("Picker_SelectImage"), [".png", ".jpg", ".jpeg"]);
        if (picked.Count == 0)
            return;
        _pendingImagePath = picked[0];
        _pendingImageBitmap = new Bitmap(picked[0]);
        PendingImageName = Path.GetFileName(picked[0]);
        EditorMode = PdfEditorMode.Image;
    }

    // ── 撤销 / 重做（快照栈：增删 / 清空 / 拖动 / 属性修改全覆盖）──

    private readonly Stack<IReadOnlyList<PdfEditorElement>> _undoStack = new();
    private readonly Stack<IReadOnlyList<PdfEditorElement>> _redoStack = new();
    private IReadOnlyList<PdfEditorElement> _lastSnapshot = [];
    private (PdfEditorElement Element, string MergeKey)? _lastChange;
    private bool _isRestoring;

    /// <summary>存在可撤销的操作。</summary>
    public bool CanUndo => _undoStack.Count > 0;

    /// <summary>存在可重做的操作。</summary>
    public bool CanRedo => _redoStack.Count > 0;

    /// <summary>画布上存在编辑元素（保存按钮可用性）。</summary>
    public bool HasEdits => Pages.Any(p => p.Elements.Count > 0);

    /// <summary>全部页面元素的深拷贝快照。</summary>
    private IReadOnlyList<PdfEditorElement> SnapshotElements() =>
        Pages.SelectMany(p => p.Elements).Select(e => e.Clone()).ToList();

    /// <summary>是否可合并的连续修改（打字 / 拖动 / 缩放各算一步）。</summary>
    private static bool IsMergeable(string mergeKey) =>
        mergeKey is "Position" or "Size" or nameof(PdfEditorElement.Text);

    /// <summary>元素属性变化 → 提交历史（派生属性已在白名单外过滤）。</summary>
    private void OnElementPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isRestoring || sender is not PdfEditorElement element)
            return;
        var key = e.PropertyName switch
        {
            nameof(PdfEditorElement.X) or nameof(PdfEditorElement.Y) => "Position",
            nameof(PdfEditorElement.Width) or nameof(PdfEditorElement.Height) => "Size",
            nameof(PdfEditorElement.Text) or nameof(PdfEditorElement.FontSize)
                or nameof(PdfEditorElement.FontFamily) or nameof(PdfEditorElement.Color)
                or nameof(PdfEditorElement.Bold) or nameof(PdfEditorElement.Italic)
                or nameof(PdfEditorElement.Underline) => e.PropertyName,
            _ => null,
        };
        if (key is not null)
            CommitHistory(element, key);
    }

    /// <summary>提交一次历史：可合并的连续修改（同元素同键）并成一步，新修改清空重做栈。</summary>
    private void CommitHistory(PdfEditorElement? element = null, string? mergeKey = null)
    {
        if (_isRestoring)
            return;
        var merge = element is not null && mergeKey is not null && IsMergeable(mergeKey)
            && _lastChange is { } last && ReferenceEquals(last.Element, element)
            && last.MergeKey == mergeKey;
        if (!merge)
        {
            _undoStack.Push(_lastSnapshot);
            _redoStack.Clear();
        }
        _lastChange = element is not null && mergeKey is not null ? (element, mergeKey) : null;
        _lastSnapshot = SnapshotElements();
        RaiseHistoryStateChanged();
    }

    /// <summary>复位历史（换文件重新加载页面时调用）。</summary>
    private void ResetHistory()
    {
        foreach (var page in Pages)
            foreach (var el in page.Elements)
                el.PropertyChanged -= OnElementPropertyChanged;
        _undoStack.Clear();
        _redoStack.Clear();
        _lastSnapshot = [];
        _lastChange = null;
        RaiseHistoryStateChanged();
    }

    private void RaiseHistoryStateChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(HasEdits));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (_undoStack.Count == 0)
            return;
        _redoStack.Push(SnapshotElements());
        RestoreState(_undoStack.Pop());
        ShowToast(Localizer.GetString("Msg_UndoDone"));
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        if (_redoStack.Count == 0)
            return;
        _undoStack.Push(SnapshotElements());
        RestoreState(_redoStack.Pop());
        ShowToast(Localizer.GetString("Msg_RedoDone"));
    }

    /// <summary>恢复快照：替换全部元素并重挂跟踪（恢复过程不产生新历史）。</summary>
    private void RestoreState(IReadOnlyList<PdfEditorElement> state)
    {
        _isRestoring = true;
        try
        {
            SelectedElement = null;
            foreach (var page in Pages)
            {
                foreach (var el in page.Elements)
                    el.PropertyChanged -= OnElementPropertyChanged;
                page.Elements.Clear();
            }
            foreach (var el in state)
            {
                var page = Pages.FirstOrDefault(p => p.Number == el.PageNumber);
                if (page is null)
                    continue;
                var clone = el.Clone();
                clone.PropertyChanged += OnElementPropertyChanged;
                page.Elements.Add(clone);
            }
            _lastSnapshot = SnapshotElements();
            _lastChange = null;
        }
        finally
        {
            _isRestoring = false;
        }
        RaiseHistoryStateChanged();
    }

    [RelayCommand]
    private void RemoveElement(PdfEditorElement? element)
    {
        if (element is null)
            return;
        var page = Pages.FirstOrDefault(p => p.Number == element.PageNumber);
        if (page is null)
            return;
        element.PropertyChanged -= OnElementPropertyChanged;
        page.Elements.Remove(element);
        if (SelectedElement == element)
            SelectedElement = null;
        CommitHistory();
    }

    [RelayCommand]
    private void RemoveSelectedElement() => RemoveElement(SelectedElement);

    [RelayCommand]
    private void ClearElements()
    {
        foreach (var page in Pages)
        {
            foreach (var el in page.Elements)
                el.PropertyChanged -= OnElementPropertyChanged;
            page.Elements.Clear();
        }
        SelectedElement = null;
        CommitHistory();
    }

    /// <summary>选中元素（供元素 PointerPressed 调用）：单选并同步属性面板。</summary>
    public void SelectElement(PdfEditorElement element)
    {
        _lastChange = null; // 新交互起点：打断连续修改的合并链（如两次拖动分开撤销）
        foreach (var page in Pages)
            foreach (var el in page.Elements)
                el.IsSelected = ReferenceEquals(el, element);
        SelectedElement = element;
    }

    /// <summary>拖动元素到新位置（供元素拖拽调用，自动约束在页面范围内）。</summary>
    public void MoveElement(PdfEditorElement element, double x, double y)
    {
        var page = Pages.FirstOrDefault(p => p.Number == element.PageNumber);
        var pageWidth = page?.Thumbnail?.Size.Width ?? double.MaxValue;
        var pageHeight = page?.Thumbnail?.Size.Height ?? double.MaxValue;
        element.X = Math.Clamp(x, 0, Math.Max(0, pageWidth - element.Width));
        element.Y = Math.Clamp(y, 0, Math.Max(0, pageHeight - element.Height));
    }

    /// <summary>在页面指定位置放置当前模式的元素（供画布 PointerPressed 调用）。</summary>
    public void AddElementAt(PdfPageItem page, Point position)
    {
        PdfEditorElement element;
        switch (EditorMode)
        {
            case PdfEditorMode.Text:
            {
                if (string.IsNullOrWhiteSpace(NewText))
                {
                    StatusText = Localizer.GetString("Msg_TextFirst");
                    return;
                }
                element = new PdfEditorElement(++_nextElementId, page.Number, PdfEditorTool.Text, page.PointsPerPixel)
                {
                    X = position.X,
                    Y = position.Y,
                    Text = NewText.Trim(),
                    FontSize = NewTextFontSize,
                };
                break;
            }
            case PdfEditorMode.Image:
            {
                if (_pendingImageBitmap is null || _pendingImagePath is null)
                {
                    StatusText = Localizer.GetString("Msg_ImageFirst");
                    return;
                }
                var natural = _pendingImageBitmap.Size;
                var width = Math.Min(320, natural.Width);
                element = new PdfEditorElement(++_nextElementId, page.Number, PdfEditorTool.Image, page.PointsPerPixel)
                {
                    X = position.X,
                    Y = position.Y,
                    Width = width,
                    Height = width * natural.Height / natural.Width,
                    Image = _pendingImageBitmap,
                    ImagePath = _pendingImagePath,
                };
                break;
            }
            case PdfEditorMode.Rectangle or PdfEditorMode.Ellipse:
            {
                var type = EditorMode == PdfEditorMode.Rectangle ? PdfEditorTool.Rectangle : PdfEditorTool.Ellipse;
                element = new PdfEditorElement(++_nextElementId, page.Number, type, page.PointsPerPixel)
                {
                    X = position.X,
                    Y = position.Y,
                    Width = 160,
                    Height = 100,
                };
                break;
            }
            default:
                return;
        }

        page.Elements.Add(element);
        element.PropertyChanged += OnElementPropertyChanged;
        CommitHistory();
        EditorMode = PdfEditorMode.Select; // 一次性放置，完成后回到选择模式
        SelectElement(element);
        StatusText = Localizer.Format("Msg_AddedElement", element.TypeLabel);
    }

    private int _loadPagesToken;

    /// <summary>加载页面缩略图（PDF 工具选文件后自动调用；合并工具按文件顺序渲染全部页面）。
    /// JPG 转 PDF 按文件顺序加载图片缩略图；加水印仅渲染第一页作为参考。</summary>
    private async Task LoadPagesAsync()
    {
        var token = ++_loadPagesToken;
        try
        {
            IsLoadingPages = true;
            ResetHistory(); // 旧元素解除订阅 + 清空撤销 / 重做栈
            Pages.Clear();
            SelectedElement = null;
            StatusText = Localizer.GetString("Msg_RenderingPages");

            // JPG 转 PDF：按文件顺序生成"页面合成"缩略图（当前方向 / 尺寸，图片等比居中）
            if (NeedsImageOrganizer)
            {
                _imagePreviewToken++; // 使在途的方向 / 尺寸刷新失效
                var (pageW, pageH) = ImagePageSizePt();
                var imageItems = new List<(string Path, Bitmap? Bitmap)>();
                foreach (var file in Files)
                {
                    var path = file.Path;
                    var bitmap = await Task.Run(() => ComposeImagePageThumbnail(path, pageW, pageH));
                    if (token != _loadPagesToken)
                        return; // 加载期间用户已增删文件
                    imageItems.Add((path, bitmap));
                }

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (token != _loadPagesToken)
                        return;
                    var number = 1;
                    foreach (var (path, bitmap) in imageItems)
                        Pages.Add(new PdfPageItem(++_nextPageItemId, number++)
                        {
                            IsImage = true,
                            Thumbnail = bitmap,
                            SourcePath = path,
                        });
                });

                StatusText = Localizer.Format("Msg_ImagesLoadedFormat", Pages.Count);
                return;
            }

            // 文件卡片工具（合并 / 各转换类）：每个 PDF 仅渲染首页缩略图 + 总页数；
            // 非 PDF 输入（Word 转 PDF 的 docx）无法预览，卡片显示文件类型占位图标；
            // 已加载的文件直接跳过（再次添加文件时只增量渲染新文件）
            if (NeedsFileCards)
            {
                var pending = Files.Where(f => f.IsPdf && (f.Thumbnail is null || f.PageCount == 0)).ToList();
                foreach (var file in pending)
                {
                    var png = await _pdfService.RenderPageAsync(file.Path, 1, ThumbnailWidth);
                    if (token != _loadPagesToken)
                        return; // 渲染期间用户已增删文件
                    var count = await _pdfService.GetPageCountAsync(file.Path);
                    if (token != _loadPagesToken)
                        return;
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        if (token != _loadPagesToken)
                            return;
                        file.Thumbnail = DecodePng(png);
                        file.PageCount = count;
                    });
                }

                StatusText = pending.Count > 0 || NeedsPagePreviews
                    ? Localizer.Format("Msg_FileCardsLoadedFormat", Files.Count)
                    : Localizer.Format("Msg_FilesSelectedFormat", Files.Count);
                return;
            }

            // 加水印：仅渲染第一页作大图实时预览（水印导出时应用于所有页面，
            // 页数标题按文档总页数显示，首页即可代表整版效果）
            if (NeedsWatermarkPages)
            {
                var path = Files[0].Path;
                var firstPng = await _pdfService.RenderPageAsync(path, 1, EditorPageWidth);
                if (token != _loadPagesToken)
                    return;
                var sizes = await _pdfService.GetPageSizesAsync(path);
                if (token != _loadPagesToken)
                    return;
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (token != _loadPagesToken)
                        return;
                    WatermarkPageCount = sizes.Count;
                    Pages.Add(new PdfPageItem(++_nextPageItemId, 1)
                    {
                        Thumbnail = DecodePng(firstPng),
                        SourcePng = firstPng,
                        PageWidthPt = sizes[0].WidthPoints,
                        PageHeightPt = sizes[0].HeightPoints,
                    });
                });
                StatusText = Localizer.GetString("Msg_FirstPageLoaded");
                return;
            }

            // 编辑工具用更宽的画布，方便点击放置与拖动
            var renderWidth = NeedsPdfEditor ? EditorPageWidth : ThumbnailWidth;
            var paths = Files.Select(f => f.Path).ToList();

            // 每项携带来源文件与该文件内的页码（多文件排序：页号相对各自源文件）
            var items = new List<(string Path, int PageNumber, Bitmap? Bitmap, byte[] Png, double PointsPerPixel)>();
            foreach (var path in paths)
            {
                var thumbnails = await _pdfService.RenderThumbnailsAsync(path, renderWidth);
                if (token != _loadPagesToken)
                    return; // 渲染期间用户已增删文件

                // 编辑工具还需页面尺寸（pt）用于点击坐标 → 页面坐标换算
                var sizes = NeedsPdfEditor ? await _pdfService.GetPageSizesAsync(path) : null;
                if (token != _loadPagesToken)
                    return;

                for (var i = 0; i < thumbnails.Count; i++)
                {
                    var bitmap = DecodePng(thumbnails[i]);
                    var pointsPerPixel = 1.0;
                    if (sizes is not null && bitmap is not null)
                        pointsPerPixel = sizes[i].WidthPoints / bitmap.Size.Width;
                    items.Add((path, i + 1, bitmap, thumbnails[i], pointsPerPixel));
                }
            }

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (token != _loadPagesToken)
                    return;
                foreach (var (path, pageNumber, bitmap, png, pointsPerPixel) in items)
                    Pages.Add(new PdfPageItem(++_nextPageItemId, pageNumber)
                    {
                        Thumbnail = bitmap,
                        SourcePng = png,
                        PointsPerPixel = pointsPerPixel,
                        SourcePath = path,
                    });
            });

            // 拆分工具：按提取模式初始化选中态（全选或清空）并刷新顶栏页数
            if (NeedsSplitPages && token == _loadPagesToken)
                SyncSplitSelectionAfterLoad();

            StatusText = NeedsPdfEditor
                ? Localizer.Format("Msg_PagesLoadedEditor", Pages.Count)
                : NeedsPageOrganizer
                    ? Localizer.Format("Msg_PagesLoadedOrganize", Pages.Count)
                    : NeedsSplitPages
                        ? Localizer.Format("Msg_PagesLoadedSplit", Pages.Count)
                        : Localizer.Format("Msg_PagesLoadedFormat", Pages.Count);
        }
        catch (Exception ex)
        {
            StatusText = Localizer.Format("Msg_LoadPagesFailed", ex.Message);
        }
        finally
        {
            IsLoadingPages = false;
        }
    }

    private static Bitmap? DecodePng(byte[] png) => png.Length == 0
        ? null
        : new Bitmap(new MemoryStream(png));

    /// <summary>解码图片文件并等比缩小到指定宽度内（图片缩略图与放大预览共用；解码失败返回 null）。</summary>
    private static Bitmap? LoadImageBitmap(string path, int maxWidth)
    {
        try
        {
            using var source = SKBitmap.Decode(path);
            if (source is null || source.Width == 0)
                return null;
            var width = Math.Min(source.Width, maxWidth);
            var height = (int)Math.Round(source.Height * (double)width / source.Width);
            using var surface = SKSurface.Create(new SKImageInfo(width, height));
            surface.Canvas.DrawBitmap(source, new SKRect(0, 0, width, height),
                new SKSamplingOptions(SKFilterMode.Linear));
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return new Bitmap(new MemoryStream(data.ToArray()));
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>供拖放区 code-behind 调用：批量加入拖入的文件。</summary>
    public void AddFiles(IEnumerable<string> paths)
    {
        if (SingleFileOnly)
            Files.Clear();
        foreach (var path in paths)
            Files.Add(InputFile.FromPath(path));

        // 页面 / 图片预览类工具：选文件后自动加载缩略图（fire-and-forget，状态由 LoadPagesAsync 维护）
        if ((NeedsPagePreviews || NeedsImageOrganizer || NeedsFileCards) && Files.Count > 0)
            _ = LoadPagesAsync();
    }
}
