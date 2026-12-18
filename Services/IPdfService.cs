using justPDF.Models;

namespace justPDF.Services;

/// <summary>页面排序保存载荷：SourcePageNumber 为 1-based 原页码（0 = 插入空白页），
/// RotationDegrees 为顺时针附加旋转角（90 的整数倍）；
/// SourcePath 为该页的来源文件（多文件排序时按来源导入，null = 第一个输入文件）。</summary>
public sealed record ReorderPageSpec(int SourcePageNumber, int RotationDegrees, string? SourcePath = null);

/// <summary>
/// PDF 处理服务：所有工具的底层操作入口。
/// 框架阶段仅定义契约，后续由具体实现（如 QuestPDF / PdfSharp / PDFium 等方案）填充。
/// </summary>
public interface IPdfService
{
    /// <summary>合并多个 PDF 文件为单个文件，返回输出文件路径。</summary>
    Task<string> MergeAsync(IReadOnlyList<string> inputPaths, string outputPath, CancellationToken ct = default);

    /// <summary>按页码集合提取页面：mergeToOne 为 true 时合并为单个文件，否则每页一个文件；
    /// overwriteExisting 为 false 时对已存在文件自动追加 " (n)" 编号；返回生成的文件路径集合。</summary>
    Task<IReadOnlyList<string>> SplitAsync(string inputPath, string outputDirectory, IReadOnlyList<int> pages,
        bool mergeToOne, bool overwriteExisting, CancellationToken ct = default);

    /// <summary>压缩 PDF，返回输出文件路径。</summary>
    Task<string> CompressAsync(string inputPath, string outputPath, CancellationToken ct = default);

    /// <summary>按给定页面规格序列重排 / 旋转 / 插入空白页（空白页尺寸取相邻源页，无源页时 A4）；
    /// 多文件输入时按每页 SourcePath 从对应文档导入，输出为合并文档。返回输出文件路径。</summary>
    Task<string> ReorderPagesAsync(IReadOnlyList<string> inputPaths, string outputPath, IReadOnlyList<ReorderPageSpec> pages,
        CancellationToken ct = default);

    /// <summary>渲染单个页面（1-based 页码）为 PNG 字节（指定宽度，等比高度）。</summary>
    Task<byte[]> RenderPageAsync(string inputPath, int pageNumber, int width, CancellationToken ct = default);

    /// <summary>获取 PDF 页数。</summary>
    Task<int> GetPageCountAsync(string inputPath, CancellationToken ct = default);

    /// <summary>渲染每页缩略图为 PNG（限最大宽度，px），供页面排序预览。</summary>
    Task<IReadOnlyList<byte[]>> RenderThumbnailsAsync(string inputPath, int maxWidth, CancellationToken ct = default);

    /// <summary>旋转指定页面（rotations：1-based 页码 → 顺时针角度，须为 90 的整数倍），返回输出文件路径。</summary>
    Task<string> RotateAsync(string inputPath, string outputPath, IReadOnlyDictionary<int, int> rotations, CancellationToken ct = default);

    /// <summary>获取每页尺寸（pt，已按 /Rotate 折算为显示方向），供编辑器坐标换算。</summary>
    Task<IReadOnlyList<PageDimensions>> GetPageSizesAsync(string inputPath, CancellationToken ct = default);

    /// <summary>将编辑元素（文字 / 图片 / 形状）叠加到对应页面，返回输出文件路径。</summary>
    Task<string> EditAsync(string inputPath, string outputPath, IReadOnlyList<PdfPageEdit> pageEdits, CancellationToken ct = default);

    /// <summary>为 PDF 添加密码保护（allowPrinting / allowCopying 控制打开后的操作权限），返回输出文件路径。</summary>
    Task<string> ProtectAsync(string inputPath, string outputPath, string password,
        bool allowPrinting, bool allowCopying, CancellationToken ct = default);

    /// <summary>移除 PDF 的密码保护，返回输出文件路径。</summary>
    Task<string> UnlockAsync(string inputPath, string outputPath, string password, CancellationToken ct = default);

    /// <summary>为 PDF 添加文字水印（完整样式见 WatermarkStyle），返回输出文件路径。</summary>
    Task<string> WatermarkAsync(string inputPath, string outputPath, WatermarkStyle style, CancellationToken ct = default);

    /// <summary>修复损坏的 PDF（结构重建优先，严重损坏时逐页渲染恢复），返回输出路径与采用的策略。</summary>
    Task<RepairResult> RepairAsync(string inputPath, string outputPath, CancellationToken ct = default);

    /// <summary>将 PDF 页面导出为 JPG 图片（pageNumbers 为 null 时导出全部页，否则仅导出指定页），
    /// overwriteExisting 为 false 时对已存在文件自动追加 " (n)" 编号；返回生成的文件路径集合。</summary>
    Task<IReadOnlyList<string>> ExportImagesAsync(string inputPath, string outputDirectory, IReadOnlyList<int>? pageNumbers = null, bool overwriteExisting = true, CancellationToken ct = default);

    /// <summary>将多张图片（JPG / PNG）合并为 PDF（每图一页，统一按所选尺寸与方向，等比缩放居中），返回输出文件路径。</summary>
    Task<string> ImagesToPdfAsync(IReadOnlyList<string> inputPaths, string outputPath, PageSizeOption pageSize, bool landscape, CancellationToken ct = default);

    /// <summary>将 PDF 转换为 Word 文档（按文本行 / 字号 / 粗体还原段落与标题），返回输出文件路径。</summary>
    Task<string> PdfToWordAsync(string inputPath, string outputPath, CancellationToken ct = default);

    /// <summary>将 Word 文档（.docx）排版渲染为 PDF（段落 / 字体 / 表格 / 图片），返回输出文件路径。</summary>
    Task<string> WordToPdfAsync(string inputPath, string outputPath, CancellationToken ct = default);

    /// <summary>将 PDF 每页转换为幻灯片（按坐标放置文本框），返回输出文件路径。</summary>
    Task<string> PdfToPptAsync(string inputPath, string outputPath, CancellationToken ct = default);

    /// <summary>将 PDF 每页转换为工作表（按列间隙切分单元格），返回输出文件路径。</summary>
    Task<string> PdfToExcelAsync(string inputPath, string outputPath, CancellationToken ct = default);
}
