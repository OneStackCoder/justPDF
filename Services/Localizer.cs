using System.ComponentModel;
using System.Globalization;

namespace justPDF.Services;

/// <summary>
/// 界面本地化：zh-CN / en 双语字符串表（单一来源），支持运行时切换。
/// 默认语言跟随本机系统语言（中文系统 → 简体中文，其余 → 英语）。
/// XAML 通过 {Binding [Key], Source={x:Static services:Localizer.Instance}} 引用；
/// 代码通过 Localizer.Instance.GetString / Format 引用。
/// </summary>
public sealed class Localizer : INotifyPropertyChanged
{
    public const string SystemLanguage = "system";
    public const string Chinese = "zh-CN";
    public const string English = "en";

    /// <summary>全局实例（进程内单例）。</summary>
    public static Localizer Instance { get; } = new();

    private Localizer() { }

    /// <summary>索引器变化通知（通知所有 {Binding [Key]} 绑定刷新）。</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>语言已切换（VM 借此刷新各计算属性）。</summary>
    public event Action? LanguageChanged;

    /// <summary>当前界面语言（"zh-CN" / "en"）。</summary>
    public string Language { get; private set; } = ResolveSystemLanguage();

    public bool IsChinese => Language == Chinese;

    public string this[string key] => GetString(key);

    /// <summary>启动时初始化（应用持久化的语言偏好，不触发切换事件）。</summary>
    public void Initialize(string preference) => Language = Resolve(preference);

    /// <summary>切换语言；解析结果与当前一致时不触发事件。</summary>
    public void SetLanguage(string preference)
    {
        var resolved = Resolve(preference);
        if (resolved == Language)
            return;

        Language = resolved;
        // 通知名必须是 "Item"（索引器 this[string] 的 CLR 属性名）：
        // Avalonia 的 ReflectionIndexerNode.ShouldUpdate 会用 GetDeclaredProperty(PropertyName)
        // 反射查找并要求该属性带索引参数，WPF 式 "Item[]" 在 Avalonia 中不生效。
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item"));
        LanguageChanged?.Invoke();
    }

    // ── 静态便捷访问（C# 侧统一经此取词，等价于 Instance 上的调用）──

    public static string GetString(string key)
        => Strings.TryGetValue(key, out var entry) ? (Instance.IsChinese ? entry.Zh : entry.En) : key;

    public static string Format(string key, params object?[] args)
        => args.Length == 0 ? GetString(key) : string.Format(CultureInfo.CurrentCulture, GetString(key), args);

    private static string Resolve(string preference)
        => preference is Chinese or English ? preference : ResolveSystemLanguage();

    private static string ResolveSystemLanguage()
        => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            ? Chinese
            : English;

    // ── 双语字符串表 ─────────────────────────────────────────
    private static readonly Dictionary<string, (string Zh, string En)> Strings = new()
    {
        // 通用 / 导航
        ["App_Title"] = ("justPDF — 免费好用的 PDF 工具箱", "justPDF — Free & Easy PDF Toolkit"),
        ["Nav_BackHome"] = ("返回首页", "Back to home"),
        ["Nav_BackTools"] = ("← 返回工具列表", "← Back to tools"),
        ["Nav_Settings"] = ("设置", "Settings"),

        // 首页
        ["Home_SearchPlaceholder"] = ("搜索工具…", "Search tools…"),
        ["Home_NoResultsTitle"] = ("没有找到匹配的工具", "No matching tools found"),
        ["Home_NoResultsHint"] = ("换个关键词试试，或清空搜索框查看全部工具", "Try a different keyword, or clear the search box to see all tools"),

        // 工具目录（标题 / 描述）
        ["Tool_merge_Title"] = ("合并 PDF", "Merge PDF"),
        ["Tool_merge_Desc"] = ("轻松合并多个 PDF 文件", "Easily merge multiple PDF files into one"),
        ["Tool_split_Title"] = ("拆分 PDF", "Split PDF"),
        ["Tool_split_Desc"] = ("将 PDF 页面拆分为多个文档", "Split PDF pages into multiple documents"),
        ["Tool_organize_Title"] = ("页面排序", "Organize pages"),
        ["Tool_organize_Desc"] = ("删除、旋转、重排 PDF 页面", "Delete, rotate and reorder PDF pages"),
        ["Tool_compress_Title"] = ("压缩 PDF", "Compress PDF"),
        ["Tool_compress_Desc"] = ("在保证质量的前提下压缩 PDF", "Compress PDF while keeping the quality"),
        ["Tool_repair_Title"] = ("修复 PDF", "Repair PDF"),
        ["Tool_repair_Desc"] = ("修复损坏或无法打开的 PDF", "Repair damaged or unopenable PDFs"),
        ["Tool_protect_Title"] = ("PDF加密", "Encrypt PDF"),
        ["Tool_protect_Desc"] = ("用密码加密 PDF 文件", "Encrypt PDF files with a password"),
        ["Tool_unlock_Title"] = ("解锁 PDF", "Unlock PDF"),
        ["Tool_unlock_Desc"] = ("移除 PDF 的密码保护", "Remove password protection from PDFs"),
        ["Tool_rotate_Title"] = ("旋转 PDF", "Rotate PDF"),
        ["Tool_rotate_Desc"] = ("旋转并保存 PDF 页面", "Rotate and save PDF pages"),
        ["Tool_watermark_Title"] = ("PDF 加水印", "Watermark PDF"),
        ["Tool_watermark_Desc"] = ("为 PDF 页面添加水印", "Add watermarks to PDF pages"),
        ["Tool_edit_Title"] = ("编辑 PDF", "Edit PDF"),
        ["Tool_edit_Desc"] = ("为 PDF 添加文字、图片和形状", "Add text, images and shapes to PDFs"),
        ["Tool_pdf-to-word_Title"] = ("PDF 转 Word", "PDF to Word"),
        ["Tool_pdf-to-word_Desc"] = ("将 PDF 转换为可编辑的 Word 文档", "Convert PDFs to editable Word documents"),
        ["Tool_word-to-pdf_Title"] = ("Word 转 PDF", "Word to PDF"),
        ["Tool_word-to-pdf_Desc"] = ("将 Word 文档转换为 PDF", "Convert Word documents to PDF"),
        ["Tool_pdf-to-ppt_Title"] = ("PDF 转 PowerPoint", "PDF to PowerPoint"),
        ["Tool_pdf-to-ppt_Desc"] = ("将 PDF 转为可编辑的 PPT", "Convert PDFs to editable PowerPoint decks"),
        ["Tool_pdf-to-excel_Title"] = ("PDF 转 Excel", "PDF to Excel"),
        ["Tool_pdf-to-excel_Desc"] = ("将表格从 PDF 提取到 Excel", "Extract tables from PDF into Excel"),
        ["Tool_pdf-to-jpg_Title"] = ("PDF 转 JPG", "PDF to JPG"),
        ["Tool_pdf-to-jpg_Desc"] = ("将 PDF 页面保存为 JPG 图片", "Save PDF pages as JPG images"),
        ["Tool_jpg-to-pdf_Title"] = ("JPG 转 PDF", "JPG to PDF"),
        ["Tool_jpg-to-pdf_Desc"] = ("将图片合并为 PDF 文件", "Combine images into a PDF file"),

        // 设置页
        ["Settings_Title"] = ("设置", "Settings"),
        ["Settings_Theme"] = ("主题", "Theme"),
        ["Settings_Theme_System"] = ("跟随系统", "System"),
        ["Settings_Theme_Light"] = ("浅色", "Light"),
        ["Settings_Theme_Dark"] = ("深色", "Dark"),
        ["Settings_Language"] = ("语言", "Language"),
        ["Settings_Language_System"] = ("跟随系统", "System"),
        ["Settings_Language_Zh"] = ("简体中文", "简体中文"),
        ["Settings_Language_En"] = ("English", "English"),
        ["Settings_OutputDir"] = ("输出目录", "Output folder"),
        ["Settings_OutputDirHint"] = ("工具处理完成后，文件将直接保存到该目录", "Files are saved directly to this folder after processing"),
        ["Settings_Browse"] = ("浏览…", "Browse…"),
        ["Settings_ResetOutput"] = ("恢复默认（文档目录）", "Reset to default (Documents)"),
        ["Settings_AutoOpen"] = ("导出完成后自动打开输出文件夹", "Open the output folder after export"),
        ["Settings_Overwrite"] = ("覆盖已存在的输出文件（关闭时自动追加编号）", "Overwrite existing output files (uncheck to auto-number)"),
        ["Settings_WebsiteLink"] = ("官网链接", "Website link"),
        ["Settings_WebsiteOpenFailed"] = ("未能打开浏览器，请手动复制下方链接访问官网：", "Couldn't open a browser. Copy the link below to visit the website:"),
        ["Settings_CopyLink"] = ("复制链接", "Copy link"),
        ["Settings_Copied"] = ("已复制", "Copied"),
        ["Settings_Status_ThemeApplied"] = ("主题已切换：{0}", "Theme changed: {0}"),
        ["Settings_Status_LanguageApplied"] = ("语言已切换：{0}", "Language changed: {0}"),
        ["Settings_Status_OutputDirUpdated"] = ("输出目录已更新 → {0}", "Output folder updated → {0}"),
        ["Settings_Status_OutputDirReset"] = ("输出目录已恢复默认（文档目录）→ {0}", "Output folder reset to default (Documents) → {0}"),
        ["Picker_SelectOutputDir"] = ("选择输出目录", "Choose an output folder"),

        // 工具页静态文案
        ["Tool_DropHere"] = ("将文件拖放到此处", "Drag & drop files here"),
        ["Tool_Or"] = ("或", "or"),
        ["Tool_SelectFiles"] = ("选择文件", "Select files"),
        ["Tool_SelectedFilesFormat"] = ("已选 {0} 个文件", "{0} files selected"),
        ["Tool_Clear"] = ("清空", "Clear"),
        ["Tool_RemoveFile"] = ("移除该文件", "Remove this file"),
        ["Tool_SplitExtractMode"] = ("提取模式", "Extract mode"),
        ["Tool_SplitExtractAll"] = ("提取所有页面", "Extract all pages"),
        ["Tool_SplitSelectPages"] = ("选择页面", "Select pages"),
        ["Tool_SplitPagesToExtract"] = ("要提取的页面", "Pages to extract"),
        ["Tool_SplitPagesPlaceholder"] = ("如：1,3,5-8（也可直接点击左侧缩略图选择）", "e.g. 1,3,5-8 (or click the thumbnails on the left)"),
        ["Tool_SplitMergeHint"] = ("将所选页面合并为一个 PDF 文件", "Merge the selected pages into one PDF file"),
        ["Tool_SplitInfoEmpty"] = ("点击左侧缩略图或输入页码，选择要提取的页面。", "Click the thumbnails or type page numbers to choose pages."),
        ["Tool_SplitInfoSeparateFormat"] = ("所选页面将各自导出为单独的 PDF 文件，共 {0} 个。", "The selected pages will become separate PDF files — {0} in total."),
        ["Tool_SplitInfoMergeFormat"] = ("所选 {0} 页将合并为一个 PDF 文件。", "The {0} selected pages will be merged into one PDF file."),
        ["Tool_SplitInfoAllSeparateFormat"] = ("全部 {0} 页将各自导出为单独的 PDF 文件。", "All {0} pages will become separate PDF files."),
        ["Tool_SplitInfoAllMergeFormat"] = ("全部 {0} 页将合并为一个 PDF 文件。", "All {0} pages will be merged into one PDF file."),
        ["Tool_SplitPagesHeaderFormat"] = ("共 {0} 页 · 点击缩略图选择要提取的页面（绿色勾为已选）",
            "{0} pages · Click thumbnails to choose pages (green check = selected)"),
        ["Tool_TooltipSelectPage"] = ("选中 / 取消选中该页", "Select / deselect this page"),
        ["Tool_WatermarkText"] = ("水印文字", "Watermark text"),
        ["Tool_WatermarkPlaceholder"] = ("如：内部资料 · 请勿外传", "e.g. CONFIDENTIAL · DO NOT DISTRIBUTE"),
        ["Tool_WatermarkTiled"] = ("平铺整页", "Tile across the page"),
        ["Tool_WatermarkTiledHint"] = ("（不勾选时在页面中央放置单个大水印）", "(unchecked: one large watermark at page center)"),
        ["Tool_WatermarkFont"] = ("字体", "Font"),
        ["Tool_WatermarkAutoFont"] = ("自动", "Auto"),
        ["Tool_WatermarkOpacity"] = ("不透明度", "Opacity"),
        ["Tool_WatermarkRotation"] = ("旋转", "Rotation"),
        ["Tool_WatermarkNoRotation"] = ("不旋转", "No rotation"),
        ["Tool_WatermarkAutoSize"] = ("自动", "Auto"),
        ["Tool_WatermarkFontSize"] = ("字号", "Font size"),
        ["Tool_TooltipBold"] = ("加粗", "Bold"),
        ["Tool_TooltipItalic"] = ("斜体", "Italic"),
        ["Tool_TooltipUnderline"] = ("下划线", "Underline"),
        ["Tool_TooltipColor"] = ("颜色", "Color"),
        ["Tool_PasswordPlaceholder"] = ("输入原文档密码", "Enter the current password"),
        ["Tool_EncryptSubtitle"] = ("设置密码来保护你的 PDF 文件", "Set a password to protect your PDF files"),
        ["Tool_UnlockSubtitle"] = ("输入原文档密码，解除 PDF 的打开密码", "Enter the current password to remove the open password"),
        ["Tool_RepairSubtitle"] = ("修复受损或无法正常打开的 PDF 文件", "Repair damaged or unopenable PDF files"),
        ["Tool_PasswordEnter"] = ("输入密码", "Enter password"),
        ["Tool_PasswordConfirm"] = ("再次输入密码", "Re-enter password"),
        ["Tool_TooltipShowPassword"] = ("显示 / 隐藏密码", "Show / hide password"),
        ["Msg_PasswordMismatch"] = ("两次输入的密码不一致", "The two passwords do not match"),
        ["Msg_ProtectZipDone"] = ("已加密 {0} 个 PDF，打包 → {1}", "Encrypted {0} PDFs, packaged → {1}"),
        ["Msg_UnlockZipDone"] = ("已解锁 {0} 个 PDF，打包 → {1}", "Unlocked {0} PDFs, packaged → {1}"),
        ["Msg_RepairZipDone"] = ("已修复 {0} 个 PDF，打包 → {1}", "Repaired {0} PDFs, packaged → {1}"),
        ["Tool_PageOrientation"] = ("页面方向", "Page orientation"),
        ["Tool_Portrait"] = ("纵向", "Portrait"),
        ["Tool_Landscape"] = ("横向", "Landscape"),
        ["Tool_PageSize"] = ("页面大小", "Page size"),
        ["Tool_PageSizeDimsFormat"] = ("{0}（{1}×{2} mm）", "{0} ({1}×{2} mm)"),
        ["Tool_ImageMergeHint"] = ("多个图片合并成一个 PDF", "Merge images into one PDF"),
        ["Tool_JpgInfoSingle"] = ("将导出 1 个 PDF 文件。", "Will export 1 PDF file."),
        ["Tool_JpgInfoMergeFormat"] = ("{0} 张图片将按当前顺序合并为 1 个 PDF。",
            "The {0} images will be merged into one PDF in the current order."),
        ["Tool_JpgInfoSeparateFormat"] = ("{0} 张图片将各自导出为 1 个 PDF，并打包为 ZIP。",
            "The {0} images will each become a PDF and be packaged into a ZIP."),
        ["Tool_RotateAllLeft"] = ("↺ 全部左转", "↺ Rotate all left"),
        ["Tool_RotateAllRight"] = ("↻ 全部右转", "↻ Rotate all right"),
        ["Tool_TooltipRotateAllLeft"] = ("所有页面逆时针旋转 90°", "Rotate all pages 90° counterclockwise"),
        ["Tool_TooltipRotateAllRight"] = ("所有页面顺时针旋转 90°", "Rotate all pages 90° clockwise"),
        ["Tool_ResetOrder"] = ("恢复原顺序", "Restore original order"),
        ["Tool_PageOrganizerHeaderFormat"] = ("共 {0} 页 · 拖动缩略图排序，右上角按钮预览 / 旋转 / 删除，＋ 插入空白页",
            "{0} pages · Drag thumbnails to reorder · Top-right buttons: preview / rotate / delete · ＋ inserts a blank page"),
        ["Tool_ImageOrganizerHeaderFormat"] = ("共 {0} 张图片 · 拖动缩略图调整顺序，右上角按钮预览 / 删除",
            "{0} images · Drag thumbnails to reorder · Top-right buttons: preview / delete"),
        ["Tool_FileCardsHeaderFormat"] = ("已选 {0} 个文件 · 卡片显示各文件首页，右上角按钮可放大预览 / 删除，右侧 ＋ 继续添加",
            "{0} files selected · Cards show first pages · Top-right buttons: preview / delete · ＋ adds more"),
        ["Tool_FileCardsRotateHeaderFormat"] = ("已选 {0} 个文件 · 卡片右上角可预览 / 左转 / 右转 / 删除，旋转应用于整个文件，右侧 ＋ 继续添加",
            "{0} files selected · Top-right buttons: preview / rotate left / rotate right / delete · Rotation applies to the whole file · ＋ adds more"),
        ["Tool_FileCardInfoFormat"] = ("{0} · {1} 页", "{0} · {1} pages"),
        ["Tool_TooltipAddFiles"] = ("添加 PDF 文件", "Add PDF files"),
        ["Tool_TooltipAddImages"] = ("添加图片", "Add images"),
        ["Tool_OrganizeFilesTitle"] = ("排列 PDF 文件", "Arrange PDF Files"),
        ["Tool_TooltipMoveUp"] = ("上移（调整该文件页面的整体位置）", "Move up (reposition this file's pages)"),
        ["Tool_TooltipMoveDown"] = ("下移（调整该文件页面的整体位置）", "Move down (reposition this file's pages)"),
        ["Tool_WatermarkPagesHeaderFormat"] = ("共 {0} 页 · 左侧预览随右侧配置实时刷新，水印将应用到所有页面",
            "{0} pages · Preview updates live with the settings · the watermark applies to every page"),
        ["Tool_ReadOnlyHeaderFormat"] = ("共 {0} 页 · 页面预览", "{0} pages · Page preview"),
        ["Tool_EditorHeaderFormat"] = ("共 {0} 页 · 元素叠加在页面之上，保存后生效", "{0} pages · Elements overlay the pages and apply on save"),
        ["Tool_TooltipPreview"] = ("放大预览", "Zoom in to preview"),
        ["Tool_TooltipRotateLeft"] = ("逆时针旋转 90°", "Rotate 90° counterclockwise"),
        ["Tool_TooltipRotateRight"] = ("顺时针旋转 90°", "Rotate 90° clockwise"),
        ["Tool_TooltipDeletePage"] = ("删除该页", "Delete this page"),
        ["Tool_TooltipDeleteFile"] = ("删除该文件", "Delete this file"),
        ["Tool_TooltipInsertBlank"] = ("在此页后插入空白页", "Insert a blank page after this one"),
        ["Tool_EditorInsertLabel"] = ("插入：", "Insert:"),
        ["Tool_EditorText"] = ("文字", "Text"),
        ["Tool_EditorTextTooltip"] = ("点击页面放置文字", "Click a page to place text"),
        ["Tool_EditorImage"] = ("图片", "Image"),
        ["Tool_EditorImageTooltip"] = ("选择图片文件后点击页面放置", "Pick an image file, then click a page to place it"),
        ["Tool_EditorRectangle"] = ("矩形", "Rectangle"),
        ["Tool_EditorRectangleTooltip"] = ("点击页面放置矩形", "Click a page to place a rectangle"),
        ["Tool_EditorEllipse"] = ("椭圆", "Ellipse"),
        ["Tool_EditorEllipseTooltip"] = ("点击页面放置椭圆", "Click a page to place an ellipse"),
        ["Tool_EditorTextPlaceholder"] = ("要插入的文字，如：本页为示例页", "Text to insert, e.g. Sample page"),
        ["Tool_EditorSelectedFormat"] = ("已选中：{0}", "Selected: {0}"),
        ["Tool_EditorDeleteElement"] = ("删除该元素", "Delete element"),
        ["Tool_EditorTextContent"] = ("文字内容", "Text content"),
        ["Tool_EditorFontSize"] = ("字号（pt）", "Font size (pt)"),
        ["Tool_EditorWidth"] = ("宽", "W"),
        ["Tool_EditorHeight"] = ("高", "H"),
        ["Tool_EditorClearAll"] = ("清空全部编辑", "Clear all edits"),
        ["Tool_EditorPanelHint"] = ("使用上方工具栏添加文字、图片或形状，点击页面放置，拖动调整位置。", "Use the toolbar above to add text, images, or shapes. Click the page to place, drag to reposition."),
        ["Tool_EditorSave"] = ("保存更改", "Save changes"),
        ["Tool_EditorChangeFile"] = ("重新选择文件", "Choose another file"),
        ["Tool_EditorSelectMode"] = ("选择 / 移动", "Select / move"),
        ["Tool_EditorLoading"] = ("正在载入页面…", "Loading pages…"),
        ["Tool_TooltipPrevPage"] = ("上一页", "Previous page"),
        ["Tool_TooltipNextPage"] = ("下一页", "Next page"),
        ["Tool_TooltipFitWidth"] = ("适应宽度", "Fit width"),
        ["Tool_Close"] = ("关闭", "Close"),
        ["Tool_ZoomOut"] = ("缩小", "Zoom out"),
        ["Tool_ZoomIn"] = ("放大", "Zoom in"),
        ["Tool_ResetZoom"] = ("重置 100%", "Reset 100%"),

        // 页面条目 / 编辑器元素
        ["Page_NumberFormat"] = ("第 {0} 页", "Page {0}"),
        ["Page_ImageNumberFormat"] = ("第 {0} 张", "Image {0}"),
        ["Page_LabelBlankFormat"] = ("第 {0} 页 · 空白", "Page {0} · blank"),
        ["Page_OriginFormat"] = ("原第 {0} 页", "Origin: page {0}"),
        ["Page_RotatedFormat"] = ("已转 {0}°", "Rotated {0}°"),
        ["Page_Blank"] = ("空白页", "Blank page"),
        ["Editor_TypeText"] = ("文字", "text"),
        ["Editor_TypeImage"] = ("图片", "image"),
        ["Editor_TypeRectangle"] = ("矩形", "rectangle"),
        ["Editor_TypeEllipse"] = ("椭圆", "ellipse"),
        ["Editor_TypeElement"] = ("元素", "element"),

        // 工具页消息 / 提示
        ["Msg_NotImplemented"] = ("「{0}」尚未实现 —— 敬请期待", "\u201C{0}\u201D is not implemented yet — coming soon"),
        ["Msg_ParamError"] = ("参数错误：{0}", "Invalid parameters: {0}"),
        ["Msg_Failed"] = ("处理失败：{0}", "Operation failed: {0}"),
        ["Msg_NeedTwoPdfs"] = ("合并至少需要选择 2 个 PDF 文件", "Merge needs at least 2 PDF files"),
        ["Msg_Merging"] = ("正在合并…", "Merging…"),
        ["Msg_Merged"] = ("已合并 {0} 个文件 → {1}", "Merged {0} files → {1}"),
        ["Msg_SplitSingleOnly"] = ("拆分仅支持单个 PDF 文件，请先移除多余文件", "Split supports a single PDF only — remove the extra files first"),
        ["Msg_SplitNoSelection"] = ("请先选择要提取的页面：点击左侧缩略图或输入页码", "Select the pages to extract first — click the thumbnails or type page numbers"),
        ["Msg_Splitting"] = ("正在拆分…", "Splitting…"),
        ["Msg_SplitDone"] = ("已拆分为 {0} 个文件 → {1}", "Split into {0} files → {1}"),
        ["Msg_ExtractMergedDone"] = ("已提取 {0} 页合并为一个 PDF → {1}", "Extracted {0} pages into one PDF → {1}"),
        ["Msg_PagesLoadedSplit"] = ("已加载 {0} 页 · 点击缩略图选择要提取的页面（绿色勾为已选）",
            "Loaded {0} pages · Click thumbnails to choose pages (green check = selected)"),
        ["Msg_SelectPdfFirst"] = ("请先选择一个 PDF 文件", "Select a PDF file first"),
        ["Msg_KeepOnePage"] = ("请至少保留一页（可点击缩略图右上角 × 删除页面）", "Keep at least one page (delete pages via the × button on each thumbnail)"),
        ["Msg_Saving"] = ("正在保存…", "Saving…"),
        ["Msg_RotatedDetailFormat"] = ("旋转 {0} 页", "rotated {0} pages"),
        ["Msg_BlankDetailFormat"] = ("插入空白页 {0} 页", "inserted {0} blank pages"),
        ["Msg_OrganizeSaved"] = ("已按新顺序保存 {0} 页{1} → {2}", "Saved {0} pages in the new order{1} → {2}"),
        ["Msg_Compressing"] = ("正在压缩…", "Compressing…"),
        ["Msg_CompressDone"] = ("压缩完成：{0} → {1}（减小 {2:P0}）", "Compressed: {0} → {1} ({2:P0} smaller)"),
        ["Msg_CompressZipDone"] = ("已压缩 {0} 个 PDF：{1} → {2}（减小 {3:P0}），打包 → {4}", "Compressed {0} PDFs: {1} → {2} ({3:P0} smaller), packaged → {4}"),
        ["Msg_CompressNoGain"] = ("已完成：{0} → {1}（该文件已高度压缩，提升有限）", "Done: {0} → {1} (already well compressed, little further gain)"),
        ["Msg_EnterWatermark"] = ("请输入水印文字", "Enter the watermark text first"),
        ["Msg_AddingWatermark"] = ("正在添加水印…", "Adding watermark…"),
        ["Msg_WatermarkDone"] = ("已为 PDF 添加水印 → {0}", "Watermark added → {0}"),
        ["Msg_ToWord"] = ("正在转换为 Word…", "Converting to Word…"),
        ["Msg_ToWordDone"] = ("已转换为 Word 文档 → {0}", "Converted to Word → {0}"),
        ["Msg_SelectDocx"] = ("请先选择一个 Word 文档（.docx）", "Select a Word document (.docx) first"),
        ["Msg_DocxOnly"] = ("仅支持新格式 .docx（.doc 老格式请先用 Word 另存为 .docx）", "Only the newer .docx format is supported (re-save legacy .doc as .docx in Word first)"),
        ["Msg_ToPdf"] = ("正在转换为 PDF…", "Converting to PDF…"),
        ["Msg_ToPdfDone"] = ("已转换为 PDF → {0}", "Converted to PDF → {0}"),
        ["Msg_ToPpt"] = ("正在转换为 PPT…", "Converting to PowerPoint…"),
        ["Msg_ToPptDone"] = ("已转换为 PPT → {0}", "Converted to PowerPoint → {0}"),
        ["Msg_ToExcel"] = ("正在转换为 Excel…", "Converting to Excel…"),
        ["Msg_ToExcelDone"] = ("已转换为 Excel → {0}", "Converted to Excel → {0}"),
        ["Msg_EnterPassword"] = ("请输入保护密码", "Enter the protection password first"),
        ["Msg_Protecting"] = ("正在加密 PDF…", "Encrypting PDF…"),
        ["Msg_Protected"] = ("已加密 PDF（打开需密码）→ {0}", "PDF encrypted (password required to open) → {0}"),
        ["Msg_Unlocking"] = ("正在解锁 PDF…", "Unlocking PDF…"),
        ["Msg_Unlocked"] = ("已移除密码保护 → {0}", "Password protection removed → {0}"),
        ["Msg_Repairing"] = ("正在修复…", "Repairing…"),
        ["Msg_RepairStructureDone"] = ("已重建文档结构（保留文本 / 表单）→ {0}", "Document structure rebuilt (text / forms preserved) → {0}"),
        ["Msg_RepairRenderDone"] = ("结构损坏严重：已按页面渲染恢复（文本不可选中）→ {0}", "Severe structural damage: recovered by rendering pages (text is not selectable) → {0}"),
        ["Msg_ExportJpg"] = ("正在导出 JPG…", "Exporting JPG…"),
        ["Msg_ExportJpgDone"] = ("已导出 {0} 页为 JPG → {1}", "Exported {0} pages as JPG → {1}"),
        ["Msg_NeedOneImage"] = ("请至少选择一张图片", "Select at least one image"),
        ["Msg_ImagesLoadedFormat"] = ("已加载 {0} 张图片 · 拖动缩略图调整顺序，右上角按钮可预览 / 删除",
            "Loaded {0} images · Drag thumbnails to reorder · Top-right buttons: preview / delete"),
        ["Msg_ImagesToPdf"] = ("正在合并为 PDF…", "Combining into PDF…"),
        ["Msg_ImagesToPdfDone"] = ("已将 {0} 张图片合并为 PDF → {1}", "Combined {0} images into a PDF → {1}"),
        ["Msg_ImagesToPdfZipDoneFormat"] = ("已导出 {0} 个 PDF，打包 → {1}", "Exported {0} PDFs, packaged → {1}"),
        ["Msg_ImageRemovedFormat"] = ("已移除图片 {0} · 剩余 {1} 张", "Removed image {0} · {1} remaining"),
        ["Msg_FileCardsLoadedFormat"] = ("已加载 {0} 个文件的首页预览", "Loaded first-page previews for {0} files"),
        ["Msg_FilesSelectedFormat"] = ("已选择 {0} 个文件", "{0} files selected"),
        ["Msg_BatchDoneFormat"] = ("已处理 {0} 个文件 → {1}", "Processed {0} files → {1}"),
        ["Msg_BatchExportJpgDoneFormat"] = ("已从 {0} 个 PDF 导出 {1} 张图片 → {2}", "Exported {1} images from {0} PDFs → {2}"),
        ["Msg_PagesNotLoaded"] = ("页面尚未加载完成，请稍候再试", "Pages are still loading — try again in a moment"),
        ["Msg_RotateSaved"] = ("已旋转 {0} 页 → {1}", "Rotated {0} pages → {1}"),
        ["Msg_RotatePassthrough"] = ("该文件未设置旋转，已原样复制 → {0}", "No rotation set — file copied as-is → {0}"),
        ["Msg_RotateZipDone"] = ("已处理 {0} 个 PDF，打包 → {1}", "Processed {0} PDFs, packaged → {1}"),
        ["Msg_NoEditsYet"] = ("尚未添加任何编辑内容：请选择上方工具后点击页面放置", "No edits yet — pick a tool above, then click a page to place it"),
        ["Msg_EditorSaved"] = ("已保存 {0} 处编辑 → {1}", "Saved {0} edits → {1}"),
        ["Msg_UndoDone"] = ("已撤销", "Undone"),
        ["Msg_RedoDone"] = ("已重做", "Redone"),
        ["Tool_TooltipUndo"] = ("撤销 (Ctrl+Z)", "Undo (Ctrl+Z)"),
        ["Tool_TooltipRedo"] = ("重做 (Ctrl+Y)", "Redo (Ctrl+Y)"),
        ["Msg_PreviewBlank"] = ("空白页预览", "Blank page preview"),
        ["Msg_PreviewPageFormat"] = ("第 {0} 页预览", "Page {0} preview"),
        ["Msg_PreviewFailed"] = ("加载预览失败：{0}", "Failed to load preview: {0}"),
        ["Msg_BlankInserted"] = ("已插入空白页（可拖动调整位置）", "Blank page inserted (drag to reposition)"),
        ["Msg_TextFirst"] = ("请先在上方输入要插入的文字", "Type the text to insert above first"),
        ["Msg_ImageFirst"] = ("请先选择要插入的图片", "Pick the image to insert first"),
        ["Msg_AddedElement"] = ("已添加{0}：可拖动调整位置，选中后在下方编辑内容", "{0} added: drag to reposition; select it to edit the content below"),
        ["Msg_RenderingPages"] = ("正在渲染页面预览…", "Rendering page previews…"),
        ["Msg_PagesLoadedEditor"] = ("已加载 {0} 页 · 选择上方工具后点击页面放置元素，拖动调整位置", "Loaded {0} pages · Pick a tool above, then click a page to place elements; drag to reposition"),
        ["Msg_PagesLoadedOrganize"] = ("已加载 {0} 页 · 拖动缩略图排序，点击 × 删除，右侧可调整文件顺序", "Loaded {0} pages · Drag thumbnails to reorder, × to delete; arrange files on the right"),
        ["Msg_FilesDetailFormat"] = ("来自 {0} 个文件", "from {0} files"),
        ["Msg_PagesLoadedFormat"] = ("已加载 {0} 页", "Loaded {0} pages"),
        ["Msg_FirstPageLoaded"] = ("已加载首页预览 · 水印将应用到所有页面", "First page preview loaded · the watermark applies to every page"),
        ["Msg_LoadPagesFailed"] = ("加载页面失败：{0}", "Failed to load pages: {0}"),
        ["Msg_DetailsSuffixFormat"] = ("（{0}）", " ({0})"),
        ["Picker_SelectFileFormat"] = ("选择文件 · {0}", "Select files · {0}"),
        ["Picker_SelectImage"] = ("选择要插入的图片", "Choose an image to insert"),
        ["Editor_DefaultText"] = ("新文字", "New text"),
        ["EditorHint_Text"] = ("文字模式：点击页面任意位置放置文字", "Text mode: click anywhere on a page to place text"),
        ["EditorHint_ImagePick"] = ("请先选择要插入的图片", "Pick the image to insert first"),
        ["EditorHint_ImageReady"] = ("图片已就绪（{0}）：点击页面放置图片", "Image ready ({0}): click a page to place it"),
        ["EditorHint_Rectangle"] = ("矩形模式：点击页面放置矩形", "Rectangle mode: click a page to place a rectangle"),
        ["EditorHint_Ellipse"] = ("椭圆模式：点击页面放置椭圆", "Ellipse mode: click a page to place an ellipse"),

        // 服务层错误消息
        ["Err_EmptyRanges"] = ("请输入页码范围", "Enter page ranges"),
        ["Err_BadSegmentFormat"] = ("无法解析页码范围「{0}」", "Cannot parse the page range \u201C{0}\u201D"),
        ["Err_InvalidPageFormat"] = ("无效页码「{0}」（页码从 1 开始）", "Invalid page number \u201C{0}\u201D (pages start at 1)"),
        ["Err_NeedOnePdf"] = ("请至少选择一个 PDF 文件", "Select at least one PDF file"),
        ["Err_KeepOnePage"] = ("至少需要保留一页", "At least one page must remain"),
        ["Err_PageOutOfRangeFormat"] = ("页码 {0} 超出范围（1-{1}）", "Page {0} is out of range (1-{1})"),
        ["Err_PageOutOfRangeCountFormat"] = ("页码 {0} 超出范围（文档共 {1} 页）", "Page {0} is out of range (the document has {1} pages)"),
        ["Err_PageOneBased"] = ("页码从 1 开始", "Page numbers start at 1"),
        ["Err_PageMissingFormat"] = ("页码 {0} 不存在", "Page {0} does not exist"),
        ["Err_NoRotation"] = ("请先旋转至少一页", "Rotate at least one page first"),
        ["Err_RotationStep"] = ("旋转角度必须是 90 的整数倍", "Rotation must be a multiple of 90°"),
        ["Err_NoEdits"] = ("没有需要应用的编辑内容", "There are no edits to apply"),
        ["Err_EmptyPassword"] = ("密码不能为空", "The password cannot be empty"),
        ["Err_WrongPassword"] = ("密码错误，无法打开该 PDF", "Wrong password — cannot open this PDF"),
        ["Err_EmptyWatermark"] = ("请输入水印文字", "Enter the watermark text"),
        ["Err_NoFont"] = ("系统中未找到可用字体，无法绘制中文文字", "No usable system font was found to draw CJK text"),
        ["Err_PdfEncryptedRepair"] = ("该 PDF 已加密，请先用「解锁 PDF」移除密码后再修复", "This PDF is encrypted — remove its password with \u201CUnlock PDF\u201D first"),
        ["Err_RepairFailed"] = ("无法修复该文件：{0}（尝试渲染恢复也失败：{1}）", "Cannot repair this file: {0} (render-based recovery also failed: {1})"),
        ["Err_RenderNoPages"] = ("渲染未能恢复任何页面", "Rendering could not recover any pages"),
        ["Err_NeedOneImage"] = ("请至少选择一张图片", "Select at least one image"),
        ["Err_NoExtractableText"] = ("PDF 中没有可提取的文本内容", "The PDF has no extractable text content"),
        ["Err_BadWordMainPart"] = ("无效的 Word 文档：缺少主文档部件", "Invalid Word document: missing the main document part"),
        ["Err_BadWordElement"] = ("无效的 Word 文档：缺少文档元素", "Invalid Word document: missing the document element"),
        ["Err_BadWordBody"] = ("无效的 Word 文档：缺少文档主体", "Invalid Word document: missing the document body"),
        ["Conv_SheetNameFormat"] = ("第{0}页", "Page {0}"),
    };
}
