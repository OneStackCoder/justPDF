using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PdfEncryptor = iTextSharp.text.pdf.PdfEncryptor;
using PdfWriter = iTextSharp.text.pdf.PdfWriter;
using justPDF.Models;
using PDFtoImage;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace justPDF.Services;

/// <summary>
/// IPdfService 的 PDFsharp + PDFtoImage + iTextSharp(LGPLv2) 实现
/// （当前完成：合并、拆分、压缩、页面排序、页数与缩略图、旋转、编辑叠加、页面尺寸、水印，
/// 密码保护 / 解锁（iTextSharp 加密）、修复（结构重建 / 渲染恢复）、PDF 转 JPG，
/// 以及 PDF ↔ Word / PPT / Excel 转换——目录中全部工具均已实现）。
/// </summary>
public sealed partial class PdfService : IPdfService
{
    static PdfService()
    {
        // PDFsharp 官方包在 Windows 之外无默认字体解析，注册系统字体扫描器
        SystemFontResolver.Install();
    }

    /// <summary>
    /// 用 PDFsharp 打开 PDF；若交叉引用表损坏（startxref/xref 偏移错误等，
    /// PDFsharp 零容忍会抛 PdfReaderException；PDFium/PdfPig/主流阅读器通常能自动重建），
    /// 退用容错性极强的 iTextSharp 将文档结构重建到内存流后再交给 PDFsharp 打开。
    /// 注意：重建路径返回的文档依赖内存流，调用方 using 释放文档即可；
    /// MemoryStream 仅持有托管字节，不显式释放也会随 GC 回收。
    /// </summary>
    private static PdfSharp.Pdf.PdfDocument OpenWithRepair(string path, PdfDocumentOpenMode mode)
    {
        try
        {
            return PdfReader.Open(path, mode);
        }
        catch (PdfReaderException original)
        {
            // 兜底被触发时打控制台：哪个文件、PDFsharp 报了什么（首行），便于现场排查
            Console.WriteLine($"[justPDF] PDFsharp 直接打开失败，转 iText 结构重建: {path} | {original.Message.Split('\n')[0]}");
            try
            {
                var buffer = new MemoryStream();
                using (var reader = new iTextSharp.text.pdf.PdfReader(path))
                {
                    var document = new iTextSharp.text.Document();
                    var copy = new iTextSharp.text.pdf.PdfCopy(document, buffer);
                    document.Open();
                    for (var i = 1; i <= reader.NumberOfPages; i++)
                        copy.AddPage(copy.GetImportedPage(reader, i));
                    document.Close();
                }
                buffer.Position = 0;
                return PdfReader.Open(buffer, mode);
            }
            catch
            {
                // 加密（无密码）、非 PDF、严重损坏等重建无望的情况，保留 PDFsharp 的原始报错
                throw original;
            }
        }
    }

    public Task<string> MergeAsync(IReadOnlyList<string> inputPaths, string outputPath, CancellationToken ct = default)
    {
        if (inputPaths.Count == 0)
            throw new ArgumentException(Localizer.GetString("Err_NeedOnePdf"), nameof(inputPaths));

        return Task.Run(() =>
        {
            using var dest = new PdfDocument();
            foreach (var path in inputPaths)
            {
                // Import 模式专用于跨文档复制页面
                using var src = OpenWithRepair(path, PdfDocumentOpenMode.Import);
                foreach (var page in src.Pages)
                    dest.AddPage(page);
            }
            dest.Save(outputPath);
            return outputPath;
        }, ct);
    }

    public Task<IReadOnlyList<string>> SplitAsync(string inputPath, string outputDirectory, IReadOnlyList<int> pages,
        bool mergeToOne, bool overwriteExisting, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            using var src = OpenWithRepair(inputPath, PdfDocumentOpenMode.Import);

            var baseName = Path.GetFileNameWithoutExtension(inputPath);
            if (mergeToOne)
            {
                using var merged = new PdfDocument();
                foreach (var pageNumber in pages)
                    merged.AddPage(src.Pages[pageNumber - 1]);
                var mergedPath = Path.Combine(outputDirectory, $"{baseName}_extracted.pdf");
                if (!overwriteExisting)
                    mergedPath = ResolveUniquePath(mergedPath);
                merged.Save(mergedPath);
                return (IReadOnlyList<string>)[mergedPath];
            }

            var results = new List<string>(pages.Count);
            foreach (var pageNumber in pages)
            {
                using var dest = new PdfDocument();
                dest.AddPage(src.Pages[pageNumber - 1]);
                var fullPath = Path.Combine(outputDirectory, $"{baseName}_p{pageNumber}.pdf");
                if (!overwriteExisting)
                    fullPath = ResolveUniquePath(fullPath);
                dest.Save(fullPath);
                results.Add(fullPath);
            }
            return (IReadOnlyList<string>)results;
        }, ct);
    }

    /// <summary>重名时自动追加 " (n)" 编号（与设置页「覆盖已存在的输出文件」关闭时的行为一致）。</summary>
    private static string ResolveUniquePath(string path)
    {
        if (!File.Exists(path))
            return path;
        var directory = Path.GetDirectoryName(path) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        var n = 1;
        string candidate;
        do
            candidate = Path.Combine(directory, $"{stem} ({n++}){ext}");
        while (File.Exists(candidate));
        return candidate;
    }

    // ── 以下工具待实现阶段补充 ─────────────────────────────
    public Task<string> CompressAsync(string inputPath, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            // 无损结构优化：以 Import 模式重写文档（重建交叉引用表、压缩未压缩的内容流）。
            // 不对图像降质重编码，因此对已深度压缩的扫描件提升有限。
            using var src = OpenWithRepair(inputPath, PdfDocumentOpenMode.Import);
            using var dest = new PdfDocument();
            dest.Options.CompressContentStreams = true;
            foreach (var page in src.Pages)
                dest.AddPage(page);
            dest.Save(outputPath);
            return outputPath;
        }, ct);
    }

    public Task<string> ReorderPagesAsync(IReadOnlyList<string> inputPaths, string outputPath,
        IReadOnlyList<ReorderPageSpec> pages, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            if (inputPaths.Count == 0)
                throw new ArgumentException(Localizer.GetString("Msg_SelectPdfFirst"), nameof(inputPaths));
            if (pages.Count == 0)
                throw new ArgumentException(Localizer.GetString("Err_KeepOnePage"), nameof(pages));

            var sources = new List<PdfSharp.Pdf.PdfDocument>(inputPaths.Count);
            try
            {
                foreach (var inputPath in inputPaths)
                    sources.Add(OpenWithRepair(inputPath, PdfDocumentOpenMode.Import));

                // 每页的来源文档：spec.SourcePath 优先，未指定 / 未知时回退第一个输入
                PdfSharp.Pdf.PdfDocument DocFor(ReorderPageSpec spec)
                {
                    var index = spec.SourcePath is null ? 0 : ((IList<string>)inputPaths).IndexOf(spec.SourcePath);
                    return sources[index < 0 ? 0 : index];
                }

                foreach (var spec in pages)
                {
                    if (spec.SourcePageNumber != 0)
                    {
                        var src = DocFor(spec);
                        if (spec.SourcePageNumber < 1 || spec.SourcePageNumber > src.PageCount)
                            throw new ArgumentOutOfRangeException(
                                nameof(pages), Localizer.Format("Err_PageOutOfRangeFormat", spec.SourcePageNumber, src.PageCount));
                    }
                }

                using var dest = new PdfDocument();
                dest.Options.CompressContentStreams = true;
                for (var i = 0; i < pages.Count; i++)
                {
                    var spec = pages[i];
                    if (spec.SourcePageNumber == 0)
                    {
                        // 空白页：尺寸取最近的相邻源页（优先左侧），全部为空白页时 A4
                        var page = dest.AddPage();
                        var reference = FindBlankSizeSource(pages, DocFor, i);
                        if (reference is null)
                        {
                            page.Width = XUnit.FromPoint(A4WidthPt);
                            page.Height = XUnit.FromPoint(A4HeightPt);
                        }
                        else
                        {
                            page.Width = reference.Value.Width;
                            page.Height = reference.Value.Height;
                        }
                        if (spec.RotationDegrees != 0)
                            page.Rotate = ((page.Rotate + spec.RotationDegrees) % 360 + 360) % 360;
                    }
                    else
                    {
                        var src = DocFor(spec);
                        var page = dest.AddPage(src.Pages[spec.SourcePageNumber - 1]);
                        // 与页面原 /Rotate 累加并归一化
                        if (spec.RotationDegrees != 0)
                            page.Rotate = ((page.Rotate + spec.RotationDegrees) % 360 + 360) % 360;
                    }
                }
                dest.Save(outputPath);
                return outputPath;
            }
            finally
            {
                foreach (var source in sources)
                    source.Dispose();
            }
        }, ct);
    }

    /// <summary>空白页尺寸参考：从位置 index 向左再向右找最近的源页；全为空白页时返回 null。</summary>
    private static (XUnit Width, XUnit Height)? FindBlankSizeSource(
        IReadOnlyList<ReorderPageSpec> pages, Func<ReorderPageSpec, PdfSharp.Pdf.PdfDocument> resolve, int index)
    {
        for (var i = index - 1; i >= 0; i--)
            if (pages[i].SourcePageNumber != 0)
            {
                var p = resolve(pages[i]).Pages[pages[i].SourcePageNumber - 1];
                return (p.Width, p.Height);
            }
        for (var i = index + 1; i < pages.Count; i++)
            if (pages[i].SourcePageNumber != 0)
            {
                var p = resolve(pages[i]).Pages[pages[i].SourcePageNumber - 1];
                return (p.Width, p.Height);
            }
        return null;
    }

    public async Task<byte[]> RenderPageAsync(string inputPath, int pageNumber, int width, CancellationToken ct = default)
    {
        if (pageNumber < 1)
            throw new ArgumentOutOfRangeException(nameof(pageNumber), Localizer.GetString("Err_PageOneBased"));
        var pdfBytes = await File.ReadAllBytesAsync(inputPath, ct);
        var options = new RenderOptions
        {
            Dpi = 72,
            Width = width,
            WithAspectRatio = true,
            // PDFtoImage 默认不渲染注释层：显式开启，使高亮 / 批注 / 签名 / 表单与其他阅读器一致
            WithAnnotations = true,
            WithFormFill = true,
        };
        await foreach (var bitmap in Conversion.ToImagesAsync(pdfBytes, new[] { pageNumber - 1 }, null, options, ct))
        {
            using var owned = bitmap;
            using var data = owned.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }
        throw new InvalidOperationException(Localizer.Format("Err_PageMissingFormat", pageNumber));
    }

    public Task<int> GetPageCountAsync(string inputPath, CancellationToken ct = default)
        => Task.Run(() =>
        {
            using var src = OpenWithRepair(inputPath, PdfDocumentOpenMode.Import);
            return src.PageCount;
        }, ct);

    public Task<IReadOnlyList<byte[]>> RenderThumbnailsAsync(string inputPath, int maxWidth, CancellationToken ct = default)
    {
        return Task.Run(async () =>
        {
            var pdfBytes = await File.ReadAllBytesAsync(inputPath, ct);
            var options = new RenderOptions
            {
                Dpi = 72,
                Width = maxWidth,
                WithAspectRatio = true,
                // 缩略图同样开启注释层（高亮 / 批注 / 签名 / 表单），避免预览与源文件观感不一致
                WithAnnotations = true,
                WithFormFill = true,
            };

            var results = new List<byte[]>();
            await foreach (var bitmap in Conversion.ToImagesAsync(pdfBytes, null, options, ct))
            {
                using var owned = bitmap;
                using var data = owned.Encode(SKEncodedImageFormat.Png, 100);
                results.Add(data.ToArray());
            }
            return (IReadOnlyList<byte[]>)results;
        }, ct);
    }

    public Task<string> RotateAsync(string inputPath, string outputPath, IReadOnlyDictionary<int, int> rotations, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            if (rotations.Count == 0)
                throw new ArgumentException(Localizer.GetString("Err_NoRotation"), nameof(rotations));

            using var src = OpenWithRepair(inputPath, PdfDocumentOpenMode.Modify);
            foreach (var (pageNumber, degrees) in rotations)
            {
                if (pageNumber < 1 || pageNumber > src.PageCount)
                    throw new ArgumentOutOfRangeException(
                        nameof(rotations), Localizer.Format("Err_PageOutOfRangeFormat", pageNumber, src.PageCount));
                if (degrees % 90 != 0)
                    throw new ArgumentException(Localizer.GetString("Err_RotationStep"), nameof(rotations));

                // 在页面原有 /Rotate 基础上累加，归一化到 0-359
                var page = src.Pages[pageNumber - 1];
                page.Rotate = ((page.Rotate + degrees) % 360 + 360) % 360;
            }
            src.Save(outputPath);
            return outputPath;
        }, ct);
    }

    public Task<IReadOnlyList<PageDimensions>> GetPageSizesAsync(string inputPath, CancellationToken ct = default)
        => Task.Run<IReadOnlyList<PageDimensions>>(() =>
        {
            using var src = OpenWithRepair(inputPath, PdfDocumentOpenMode.Import);
            var sizes = new List<PageDimensions>(src.PageCount);
            foreach (var page in src.Pages)
            {
                // 与渲染方向一致：/Rotate 为 90/270 时宽高对调
                var rotated = Math.Abs(page.Rotate % 180) == 90;
                sizes.Add(rotated
                    ? new PageDimensions(page.Height.Point, page.Width.Point)
                    : new PageDimensions(page.Width.Point, page.Height.Point));
            }
            return sizes;
        }, ct);

    public Task<string> EditAsync(string inputPath, string outputPath, IReadOnlyList<PdfPageEdit> pageEdits, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            if (pageEdits.Count == 0)
                throw new ArgumentException(Localizer.GetString("Err_NoEdits"), nameof(pageEdits));

            using var src = OpenWithRepair(inputPath, PdfDocumentOpenMode.Modify);
            foreach (var edit in pageEdits)
            {
                if (edit.PageNumber < 1 || edit.PageNumber > src.PageCount)
                    throw new ArgumentOutOfRangeException(
                        nameof(pageEdits), Localizer.Format("Err_PageOutOfRangeFormat", edit.PageNumber, src.PageCount));
                if (edit.Texts.Count + edit.Images.Count + edit.Shapes.Count == 0)
                    continue;

                var page = src.Pages[edit.PageNumber - 1];
                // Append：在原内容之上叠加
                using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);

                foreach (var text in edit.Texts)
                {
                    if (string.IsNullOrWhiteSpace(text.Text))
                        continue;
                    var color = ParseHexColor(text.Color);
                    // 选定字体仅在确实包含 CJK 字形时才用于中文段（与加水印一致）
                    var cjkFamily = text.FontFamily is not null && SupportsCjk(text.FontFamily) ? text.FontFamily : null;
                    DrawText(gfx, text.Text, text.FontSize, new XSolidBrush(color),
                        text.X, text.Y, text.FontFamily, cjkFamily, text.Bold, text.Italic);
                    if (text.Underline)
                    {
                        // 与加水印一致：整行一条线，基线下方约 1.02em，粗细随字号
                        var width = MeasureText(gfx, text.Text, text.FontSize, text.FontFamily, cjkFamily, text.Bold, text.Italic);
                        gfx.DrawLine(new XPen(color, Math.Max(0.5, text.FontSize * 0.06)),
                            text.X, text.Y + text.FontSize * 1.02, text.X + width, text.Y + text.FontSize * 1.02);
                    }
                }

                foreach (var image in edit.Images)
                {
                    using var xImage = XImage.FromFile(image.ImagePath);
                    gfx.DrawImage(xImage, image.X, image.Y, image.Width, image.Height);
                }

                foreach (var shape in edit.Shapes)
                {
                    var pen = new XPen(XColors.Black, 1.5);
                    if (shape.IsEllipse)
                        gfx.DrawEllipse(pen, shape.X, shape.Y, shape.Width, shape.Height);
                    else
                        gfx.DrawRectangle(pen, shape.X, shape.Y, shape.Width, shape.Height);
                }
            }
            src.Save(outputPath);
            return outputPath;
        }, ct);
    }

    /// <summary>解析 "#RRGGBB" 色板 hex；非法值回退黑色。</summary>
    private static XColor ParseHexColor(string? hex)
    {
        if (hex is { Length: 7 } && hex[0] == '#'
            && byte.TryParse(hex.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber, null, out var r)
            && byte.TryParse(hex.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber, null, out var g)
            && byte.TryParse(hex.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber, null, out var b))
            return XColor.FromArgb(r, g, b);
        return XColors.Black;
    }

    public Task<string> ProtectAsync(string inputPath, string outputPath, string password,
        bool allowPrinting, bool allowCopying, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            if (string.IsNullOrEmpty(password))
                throw new ArgumentException(Localizer.GetString("Err_EmptyPassword"), nameof(password));

            var permissions = 0;
            if (allowPrinting)
                permissions |= PdfWriter.ALLOW_PRINTING;
            if (allowCopying)
                permissions |= PdfWriter.ALLOW_COPY;

            var reader = OpenPdfReader(inputPath, password);
            try
            {
                using var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write);
                var passwordBytes = System.Text.Encoding.UTF8.GetBytes(password);
                // 用户密码与所有者密码一致（打开即需密码）；RC4-128 兼容性最好
                PdfEncryptor.Encrypt(reader, output, passwordBytes, passwordBytes, permissions, true);
            }
            finally
            {
                reader.Close();
            }
            return outputPath;
        }, ct);
    }

    public Task<string> UnlockAsync(string inputPath, string outputPath, string password, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var reader = OpenPdfReader(inputPath, password);
            try
            {
                // 未加密文档：直接复制即可（重写反而可能丢失表单等特性）
                if (!reader.IsEncrypted())
                {
                    reader.Close();
                    File.Copy(inputPath, outputPath, overwrite: true);
                    return outputPath;
                }

                using var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write);
                // PdfStamper 不调用 SetEncryption → 输出真正的未加密文档
                var stamper = new iTextSharp.text.pdf.PdfStamper(reader, output);
                stamper.Close();
            }
            finally
            {
                reader.Close();
            }
            return outputPath;
        }, ct);
    }

    /// <summary>打开 PDF：加密文档需提供正确密码（user 或 owner 密码均可），错误时抛出友好提示。</summary>
    private static iTextSharp.text.pdf.PdfReader OpenPdfReader(string inputPath, string password)
    {
        try
        {
            return string.IsNullOrEmpty(password)
                ? new iTextSharp.text.pdf.PdfReader(inputPath)
                : new iTextSharp.text.pdf.PdfReader(inputPath, System.Text.Encoding.UTF8.GetBytes(password));
        }
        catch (iTextSharp.text.pdf.BadPasswordException)
        {
            throw new InvalidOperationException(Localizer.GetString("Err_WrongPassword"));
        }
    }

    public Task<string> WatermarkAsync(string inputPath, string outputPath, WatermarkStyle style, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(style.Text))
            throw new ArgumentException(Localizer.GetString("Err_EmptyWatermark"), nameof(style));

        return Task.Run(() =>
        {
            using var src = OpenWithRepair(inputPath, PdfDocumentOpenMode.Modify);
            var size = style.ResolveFontSizePt();
            var color = XColor.FromArgb(style.Alpha, style.Red, style.Green, style.Blue);
            var brush = new XSolidBrush(color);
            // 下划线：与文字同色，粗细随字号
            var pen = new XPen(color, Math.Max(0.5, size * 0.06));
            // 选定字体仅在确实包含 CJK 字形时才用于中文段（否则中文段走默认 CJK 回退链）
            var cjkFamily = style.FontFamily is not null && SupportsCjk(style.FontFamily) ? style.FontFamily : null;

            foreach (var page in src.Pages)
            {
                // Append：在原内容之上叠加（水印常规做法）
                using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
                if (style.Tiled)
                    DrawTiled(gfx, style, size, brush, pen, page.Width.Point, page.Height.Point, cjkFamily);
                else
                    DrawCentered(gfx, style, size, brush, pen, page.Width.Point, page.Height.Point, cjkFamily);
            }
            src.Save(outputPath);
            return outputPath;
        }, ct);
    }

    /// <summary>探测字体是否包含 CJK 字形（用 Skia 查字形，避免中文水印渲染为方框）。</summary>
    private static bool SupportsCjk(string fontFamily)
    {
        try
        {
            using var typeface = SKTypeface.FromFamilyName(fontFamily);
            return typeface is not null && typeface.GetGlyphs(new[] { '水' })[0] != 0;
        }
        catch
        {
            return false;
        }
    }

    private static void DrawTiled(XGraphics gfx, WatermarkStyle style, double size, XBrush brush, XPen pen,
        double pageW, double pageH, string? cjkFamily)
    {
        gfx.RotateTransform(style.RotationDeg);
        var textW = MeasureText(gfx, style.Text, size, style.FontFamily, cjkFamily, style.Bold, style.Italic);
        var stepX = textW + 70;
        // 行距随字号拉大，避免大字号平铺时上下行叠压（小字号保持原 130pt）
        var stepY = Math.Max(130, size * 2.5);
        // 旋转后的坐标系覆盖整页需要外扩绘制范围
        for (double y = -pageH; y < pageH * 2; y += stepY)
            for (double x = -pageW; x < pageW * 2; x += stepX)
                DrawWatermarkText(gfx, style, size, brush, pen, x, y, textW, cjkFamily);
    }

    private static void DrawCentered(XGraphics gfx, WatermarkStyle style, double size, XBrush brush, XPen pen,
        double pageW, double pageH, string? cjkFamily)
    {
        gfx.RotateAtTransform(style.RotationDeg, new XPoint(pageW / 2, pageH / 2));
        var textW = MeasureText(gfx, style.Text, size, style.FontFamily, cjkFamily, style.Bold, style.Italic);
        // TopLeft 定位下以行高中点近似垂直居中
        DrawWatermarkText(gfx, style, size, brush, pen, pageW / 2 - textW / 2, pageH / 2 - size * 0.55, textW, cjkFamily);
    }

    /// <summary>绘制一处水印文字（含可选下划线：整行一条线，基线下方约 0.1em）。</summary>
    private static void DrawWatermarkText(XGraphics gfx, WatermarkStyle style, double size, XBrush brush, XPen pen,
        double x, double y, double textW, string? cjkFamily)
    {
        DrawText(gfx, style.Text, size, brush, x, y, style.FontFamily, cjkFamily, style.Bold, style.Italic);
        if (style.Underline)
            gfx.DrawLine(pen, x, y + size * 1.02, x + textW, y + size * 1.02);
    }

    /// <summary>
    /// 按脚本切分的文本 run（CJK / 其他），用于混合文字（如 "justPDF 冒烟测试"）分字体绘制。
    /// </summary>
    private sealed record TextRun(bool IsCjk, string Text);

    private static IEnumerable<TextRun> SplitByScript(string text)
    {
        var builder = new System.Text.StringBuilder();
        bool? current = null;
        foreach (var ch in text)
        {
            var isCjk = IsCjkChar(ch);
            if (current is not null && isCjk != current.Value && builder.Length > 0)
            {
                yield return new(current.Value, builder.ToString());
                builder.Clear();
            }
            current = isCjk;
            builder.Append(ch);
        }
        if (current is not null && builder.Length > 0)
            yield return new(current.Value, builder.ToString());
    }

    private static bool IsCjkChar(char c) => c is
        >= '\u2E80' and <= '\u9FFF' or    // CJK 部首 / 注音 / 假名 / 谚文兼容 / 汉字
        >= '\uAC00' and <= '\uD7AF' or    // 谚文音节
        >= '\uD800' and <= '\uDFFF' or    // 代理项（扩展汉字区）
        >= '\uF900' and <= '\uFAFF' or    // CJK 兼容表意
        >= '\uFE30' and <= '\uFE4F' or    // CJK 兼容形式
        >= '\uFF00' and <= '\uFF60';      // 全角形式（，。！等）

    /// <summary>绘制一行文本：CJK 段用中文字体、其余段用西文字体，宽度自动衔接。</summary>
    private static void DrawText(XGraphics gfx, string text, double size, XBrush brush, double x, double y,
        string? latinFamily = null, string? cjkFamily = null, bool bold = false, bool italic = false)
    {
        foreach (var run in SplitByScript(text))
        {
            var font = run.IsCjk
                ? ResolveCjkFont(size, cjkFamily, bold, italic)
                : ResolveLatinFont(size, latinFamily, bold, italic);
            // TopLeft 以左上角定位（与编辑器叠加层一致）；超宽矩形避免意外换行
            gfx.DrawString(run.Text, font, brush, new XRect(x, y, 10000, 10000), XStringFormats.TopLeft);
            x += gfx.MeasureString(run.Text, font).Width;
        }
    }

    private static double MeasureText(XGraphics gfx, string text, double size,
        string? latinFamily = null, string? cjkFamily = null, bool bold = false, bool italic = false)
    {
        var width = 0.0;
        foreach (var run in SplitByScript(text))
        {
            var font = run.IsCjk
                ? ResolveCjkFont(size, cjkFamily, bold, italic)
                : ResolveLatinFont(size, latinFamily, bold, italic);
            width += gfx.MeasureString(run.Text, font).Width;
        }
        return width;
    }

    /// <summary>
    /// 跨平台 CJK 字体：按系统实际安装情况选字体
    /// （Windows 雅黑/黑体 → Linux Noto/文泉驿/Droid → 通用 DejaVu）。
    /// family 为文档声明的字体名，系统存在时优先使用。
    /// </summary>
    private static XFont ResolveCjkFont(double size, string? family = null, bool bold = false, bool italic = false)
    {
        var resolved = family is not null && SystemFontResolver.IsAvailable(family)
            ? family
            : SystemFontResolver.FindFirstAvailable(
                "Microsoft YaHei", "Noto Sans CJK SC", "Noto Sans CJK", "WenQuanYi Micro Hei",
                "Droid Sans Fallback", "SimHei", "DejaVu Sans")
              ?? throw new InvalidOperationException(Localizer.GetString("Err_NoFont"));
        return new XFont(resolved, size, ToStyle(bold, italic));
    }

    /// <summary>西文字体（DejaVu Sans 不含 CJK、Droid Fallback 不含拉丁字母，混合文本需分字体绘制）。</summary>
    private static XFont ResolveLatinFont(double size, string? family = null, bool bold = false, bool italic = false)
    {
        var resolved = family is not null && SystemFontResolver.IsAvailable(family)
            ? family
            : SystemFontResolver.FindFirstAvailable(
                "DejaVu Sans", "Arial", "Segoe UI", "Helvetica", "Liberation Sans", "Ubuntu", "Tahoma")
              ?? "DejaVu Sans";
        return new XFont(resolved, size, ToStyle(bold, italic));
    }

    private static XFontStyleEx ToStyle(bool bold, bool italic) => (bold, italic) switch
    {
        (true, true) => XFontStyleEx.BoldItalic,
        (true, false) => XFontStyleEx.Bold,
        (false, true) => XFontStyleEx.Italic,
        _ => XFontStyleEx.Regular,
    };

    // ── 修复 PDF / PDF 转 JPG ─────────────────────────────

    /// <summary>JPG 导出与渲染恢复共用的渲染 DPI（150 兼顾清晰度与体积）。</summary>
    private const int ExportDpi = 150;

    public Task<RepairResult> RepairAsync(string inputPath, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            // 策略一：结构重建 —— 原页面对象完整复制进全新文档（重建交叉引用表），保留文本层 / 表单 / 注释。
            var structuralError = (Exception?)null;
            try
            {
                RepairByRebuild(inputPath, outputPath);
                return new RepairResult(outputPath, RepairStrategy.StructuralRebuild);
            }
            catch (iTextSharp.text.pdf.BadPasswordException)
            {
                throw new InvalidOperationException(Localizer.GetString("Err_PdfEncryptedRepair"));
            }
            catch (Exception ex)
            {
                structuralError = ex;
            }

            // 策略二：视觉恢复 —— 结构已无法解析时，用容错性极强的 PDFium 逐页渲染为图片重建文档。
            try
            {
                RepairByRender(inputPath, outputPath, ct).GetAwaiter().GetResult();
                return new RepairResult(outputPath, RepairStrategy.VisualRecovery);
            }
            catch (Exception renderError)
            {
                throw new InvalidOperationException(
                    Localizer.Format("Err_RepairFailed", structuralError.Message, renderError.Message));
            }
        }, ct);
    }

    /// <summary>结构重建：iTextSharp 读取原文件（可容忍交叉引用表损坏）逐页复制到全新文档。</summary>
    private static void RepairByRebuild(string inputPath, string outputPath)
    {
        var reader = new iTextSharp.text.pdf.PdfReader(inputPath);
        try
        {
            var document = new iTextSharp.text.Document();
            using var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write);
            var copy = new iTextSharp.text.pdf.PdfCopy(document, output);
            document.Open();
            for (var i = 1; i <= reader.NumberOfPages; i++)
                copy.AddPage(copy.GetImportedPage(reader, i));
            document.Close();
        }
        finally
        {
            reader.Close();
        }
    }

    /// <summary>视觉恢复：PDFium 逐页渲染为 JPEG，按渲染尺寸重建纯图片 PDF。</summary>
    private static async Task RepairByRender(string inputPath, string outputPath, CancellationToken ct)
    {
        var pdfBytes = await File.ReadAllBytesAsync(inputPath, ct);
        // 视觉重建同样保留注释层（高亮 / 批注 / 签名 / 表单），避免修复后观感与源文件不一致
        var options = new RenderOptions
        {
            Dpi = ExportDpi,
            WithAnnotations = true,
            WithFormFill = true,
        };

        using var dest = new PdfDocument();
        // PDFsharp 要求 XImage 的源流在文档保存前保持打开，保存后再统一释放
        var streams = new List<MemoryStream>();
        try
        {
            await foreach (var bitmap in Conversion.ToImagesAsync(pdfBytes, null, options, ct))
            {
                using var owned = bitmap;
                using var data = owned.Encode(SKEncodedImageFormat.Jpeg, 90);
                var stream = new MemoryStream(data.ToArray());
                streams.Add(stream);
                var image = XImage.FromStream(stream);

                var page = dest.AddPage();
                page.Width = XUnit.FromPoint(owned.Width * 72.0 / ExportDpi);
                page.Height = XUnit.FromPoint(owned.Height * 72.0 / ExportDpi);
                using var gfx = XGraphics.FromPdfPage(page);
                gfx.DrawImage(image, 0, 0, page.Width.Point, page.Height.Point);
            }

            if (dest.PageCount == 0)
                throw new InvalidOperationException(Localizer.GetString("Err_RenderNoPages"));
            dest.Save(outputPath);
        }
        finally
        {
            foreach (var stream in streams)
                stream.Dispose();
        }
    }

    public Task<IReadOnlyList<string>> ExportImagesAsync(string inputPath, string outputDirectory, IReadOnlyList<int>? pageNumbers = null, bool overwriteExisting = true, CancellationToken ct = default)
    {
        return Task.Run(async () =>
        {
            Directory.CreateDirectory(outputDirectory);
            var pdfBytes = await File.ReadAllBytesAsync(inputPath, ct);
            // 导出的图片保留注释层（高亮 / 批注 / 签名 / 表单），与其他阅读器看到的一致
            var options = new RenderOptions
            {
                Dpi = ExportDpi,
                WithAnnotations = true,
                WithFormFill = true,
            };
            // 仅导出指定页（PDF 转 JPG 预览中删除的页面跳过）；null 表示全部导出
            var wanted = pageNumbers is { Count: > 0 } ? pageNumbers.ToHashSet() : null;

            var baseName = Path.GetFileNameWithoutExtension(inputPath);
            var results = new List<string>();
            var pageNumber = 0;
            await foreach (var bitmap in Conversion.ToImagesAsync(pdfBytes, null, options, ct))
            {
                using var owned = bitmap;
                pageNumber++;
                if (wanted is not null && !wanted.Contains(pageNumber))
                    continue;
                using var data = owned.Encode(SKEncodedImageFormat.Jpeg, 90);
                var path = Path.Combine(outputDirectory, $"{baseName}-page-{pageNumber:D2}.jpg");
                if (!overwriteExisting)
                    path = ResolveUniquePath(path);
                await File.WriteAllBytesAsync(path, data.ToArray(), ct);
                results.Add(path);
            }
            return (IReadOnlyList<string>)results;
        }, ct);
    }

    // ── JPG 转 PDF ────────────────────────────────────────

    /// <summary>mm → pt 换算系数。</summary>
    private const double MmPerInch = 25.4, PointsPerInch = 72;

    /// <summary>A4 页面宽 / 高（pt，页面排序全空白页兜底用）。</summary>
    private const double A4WidthPt = 595.28, A4HeightPt = 841.88;

    public Task<string> ImagesToPdfAsync(IReadOnlyList<string> inputPaths, string outputPath,
        PageSizeOption pageSize, bool landscape, CancellationToken ct = default)
    {
        if (inputPaths.Count == 0)
            throw new ArgumentException(Localizer.GetString("Err_NeedOneImage"), nameof(inputPaths));

        return Task.Run(() =>
        {
            // 统一页面尺寸：所选尺寸 + 方向（横向时宽高对调），不再跟随单张图片宽高比
            var pageWidthPt = (landscape ? pageSize.HeightMm : pageSize.WidthMm) * PointsPerInch / MmPerInch;
            var pageHeightPt = (landscape ? pageSize.WidthMm : pageSize.HeightMm) * PointsPerInch / MmPerInch;

            using var dest = new PdfDocument();
            foreach (var path in inputPaths)
            {
                using var image = XImage.FromFile(path);
                var page = dest.AddPage();
                page.Width = XUnit.FromPoint(pageWidthPt);
                page.Height = XUnit.FromPoint(pageHeightPt);

                using var gfx = XGraphics.FromPdfPage(page);
                // 等比缩放至整页内最大尺寸并居中
                var scale = Math.Min(page.Width.Point / image.PointWidth, page.Height.Point / image.PointHeight);
                var w = image.PointWidth * scale;
                var h = image.PointHeight * scale;
                gfx.DrawImage(image, (page.Width.Point - w) / 2, (page.Height.Point - h) / 2, w, h);
            }
            dest.Save(outputPath);
            return outputPath;
        }, ct);
    }
}
