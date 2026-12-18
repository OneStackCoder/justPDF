using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using PdfSharp.Drawing;
using ShapeCrawler;
using ShapeCrawler.Presentations;
using UglyToad.PdfPig;
using A = DocumentFormat.OpenXml.Drawing;
using WP = DocumentFormat.OpenXml.Drawing.Wordprocessing;

namespace justPDF.Services;

/// <summary>
/// IPdfService 的格式转换实现（partial）：
/// PDF → Word / PPT / Excel 基于 PdfPig 提取文本层后由 OpenXML / ShapeCrawler / ClosedXML 生成；
/// Word → PDF 使用自研排版（PDFsharp 绘制，复用主文件的混合脚本字体工具链）。
/// </summary>
public sealed partial class PdfService
{
    // ── 共用：PDF 文本层提取（PdfPig） ─────────────────────────────

    /// <summary>提取出的词（坐标：X/EndX/Top 为 top-down pt，Baseline 为 PDF 底朝上 pt）。</summary>
    private sealed record PdfWordData(double X, double EndX, double Top, double Baseline, double FontSize,
        bool Bold, string FontName, string Text);

    /// <summary>按基线聚类出的文本行（Top 为 top-down pt，Baseline 为底朝上 pt）。</summary>
    private sealed record PdfLineData(double X, double EndX, double Top, double Baseline, double FontSize,
        bool Bold, string FontName, IReadOnlyList<PdfWordData> Words);

    private sealed record PdfPageData(double Width, double Height, List<PdfLineData> Lines);

    /// <summary>提取每页文本：词 → 按基线聚类成行（行内按 X 排序）。</summary>
    private static List<PdfPageData> ExtractPdfPages(string inputPath)
    {
        using var doc = PdfDocument.Open(inputPath);
        var pages = new List<PdfPageData>();
        foreach (var page in doc.GetPages())
        {
            var words = new List<PdfWordData>();
            foreach (var word in page.GetWords())
            {
                if (word.Text.Length == 0 || word.Letters.Count == 0)
                    continue;
                var letter = word.Letters[0];
                var box = word.BoundingBox;
                // PointSize 才是以 pt 计的字号；异常时退回包围盒高度
                var size = letter.PointSize > 0.01 ? letter.PointSize : box.Height;
                words.Add(new PdfWordData(
                    box.Left, box.Right,
                    page.Height - box.Top,
                    letter.StartBaseLine.Y,
                    size,
                    IsBoldFontName(letter.FontName),
                    CleanFontName(letter.FontName),
                    word.Text));
            }

            // 按 baseline 底朝上排序（值大者在上），近基线者归入同一行
            var sorted = words.OrderByDescending(w => w.Baseline).ThenBy(w => w.X).ToList();
            var lines = new List<PdfLineData>();
            var current = new List<PdfWordData>();
            double refBaseline = 0;
            foreach (var word in sorted)
            {
                if (current.Count > 0 && Math.Abs(word.Baseline - refBaseline) <= Math.Max(1.5, word.FontSize * 0.35))
                {
                    current.Add(word);
                }
                else
                {
                    if (current.Count > 0)
                        lines.Add(BuildLine(current));
                    current = [word];
                    refBaseline = word.Baseline;
                }
            }
            if (current.Count > 0)
                lines.Add(BuildLine(current));

            pages.Add(new PdfPageData(page.Width, page.Height, lines));
        }
        return pages;
    }

    private static PdfLineData BuildLine(List<PdfWordData> words)
    {
        words.Sort((a, b) => a.X.CompareTo(b.X));
        // 行主字号取众数（容忍行内混排的少量异常值）
        var fontSize = words.GroupBy(w => Math.Round(w.FontSize, 1))
            .OrderByDescending(g => g.Count()).First().Key;
        var bold = words.Count(w => w.Bold) * 2 > words.Count;
        return new PdfLineData(
            words.Min(w => w.X),
            words.Max(w => w.EndX),
            words.Min(w => w.Top),
            words.Average(w => w.Baseline),
            fontSize,
            bold,
            words[0].FontName,
            words);
    }

    private static bool IsBoldFontName(string? fontName)
        => fontName?.Contains("Bold", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>清洗子集字体名前缀（如 "ABCDEF+SimSun" → "SimSun"）。</summary>
    private static string CleanFontName(string? fontName)
    {
        if (string.IsNullOrEmpty(fontName))
            return string.Empty;
        var plus = fontName.IndexOf('+');
        return plus >= 0 ? fontName[(plus + 1)..] : fontName;
    }

    /// <summary>组行文本：词间 X 间隙明显偏大时补空格（避免中文词间被强插空格）。</summary>
    private static string JoinWords(IReadOnlyList<PdfWordData> words)
    {
        var builder = new StringBuilder();
        PdfWordData? prev = null;
        foreach (var word in words)
        {
            if (prev is not null && word.X - prev.EndX > Math.Max(1.0, word.FontSize * 0.28))
                builder.Append(' ');
            builder.Append(word.Text);
            prev = word;
        }
        return builder.ToString();
    }

    // ── PDF → Word（OpenXML） ─────────────────────────────

    public Task<string> PdfToWordAsync(string inputPath, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var pages = ExtractPdfPages(inputPath);
            if (pages.Count == 0)
                throw new InvalidOperationException(Localizer.GetString("Err_NoExtractableText"));

            // 正文字号 = 全文档行字号众数，据此识别标题层级
            var bodySize = pages.SelectMany(p => p.Lines)
                .GroupBy(l => Math.Round(l.FontSize, 1))
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                .FirstOrDefault()?.Key ?? 10.0;

            using var doc = WordprocessingDocument.Create(outputPath, WordprocessingDocumentType.Document);
            var main = doc.AddMainDocumentPart();
            var document = new Document(new Body());
            main.Document = document;
            var body = document.Body!;

            for (var p = 0; p < pages.Count; p++)
            {
                if (p > 0)
                    body.Append(new Paragraph(new Run(new Break { Type = BreakValues.Page })));

                PdfLineData? prev = null;
                foreach (var line in pages[p].Lines)
                {
                    var text = JoinWords(line.Words);
                    if (text.Length == 0)
                        continue;

                    // 与上一行垂直间隙明显偏大 → 段落分隔
                    if (prev is not null && prev.Baseline - line.Baseline > line.FontSize * 1.8)
                        body.Append(new Paragraph());

                    var isH1 = line.FontSize >= bodySize * 1.8;
                    var isH2 = !isH1 && line.FontSize >= bodySize * 1.5;
                    var runProps = new RunProperties(
                        new FontSize { Val = ((int)Math.Round(line.FontSize * 2)).ToString() }); // 半点
                    if (line.Bold || isH1 || isH2)
                        runProps.Bold = new Bold();
                    if (line.FontName.Length > 0)
                        runProps.RunFonts = new RunFonts
                        {
                            Ascii = line.FontName,
                            HighAnsi = line.FontName,
                            EastAsia = line.FontName,
                        };

                    body.Append(new Paragraph(
                        new Run(runProps, new Text(text) { Space = SpaceProcessingModeValues.Preserve })));
                    prev = line;
                }
            }
            main.Document.Save();
            return outputPath;
        }, ct);
    }

    // ── Word → PDF（自研排版 + PDFsharp 绘制） ─────────────────────────────

    private enum WordAlignment { Left, Center, Right }

    /// <summary>排版词单元：CJK 逐字可断行，西文按空格切词（空格并入词尾）。</summary>
    private sealed record TextUnit(string Text, double Size, bool Bold, bool Italic,
        string? LatinFamily, string? CjkFamily, bool IsLineBreak = false);

    private sealed record ParagraphContent(List<TextUnit> Units,
        List<(MemoryStream Stream, double WidthPt, double HeightPt)> Images,
        double BaseSize, bool PageBreak);

    public Task<string> WordToPdfAsync(string inputPath, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            using var wordDoc = WordprocessingDocument.Open(inputPath, false);
            var mainPart = wordDoc.MainDocumentPart
                ?? throw new InvalidOperationException(Localizer.GetString("Err_BadWordMainPart"));
            var wordDocument = mainPart.Document
                ?? throw new InvalidOperationException(Localizer.GetString("Err_BadWordElement"));
            var body = wordDocument.Body
                ?? throw new InvalidOperationException(Localizer.GetString("Err_BadWordBody"));

            var (pageW, pageH, marL, marR, marT, marB) = ReadPageSetup(body);
            using var pdf = new PdfSharp.Pdf.PdfDocument();
            var writer = new WordPdfWriter(pdf, pageW, pageH, marL, marR, marT, marB);
            writer.NewPage();

            foreach (var element in body.ChildElements)
            {
                ct.ThrowIfCancellationRequested();
                switch (element)
                {
                    case Paragraph paragraph:
                        RenderWordParagraph(writer, mainPart, paragraph);
                        break;
                    case Table table:
                        RenderWordTable(writer, table);
                        break;
                }
            }
            pdf.Save(outputPath);
            return outputPath;
        }, ct);
    }

    /// <summary>读取节属性里的页面尺寸与页边距（twips → pt），缺省 A4 + 1 英寸边距。</summary>
    private static (double PageW, double PageH, double MarL, double MarR, double MarT, double MarB)
        ReadPageSetup(Body body)
    {
        double pageW = 595.3, pageH = 841.9;
        double marL = 72, marR = 72, marT = 72, marB = 72;
        var sectPr = body.Descendants<SectionProperties>().FirstOrDefault();
        if (sectPr is null)
            return (pageW, pageH, marL, marR, marT, marB);

        if (sectPr.GetFirstChild<PageSize>() is { } size && size.Width is { } w && size.Height is { } h)
        {
            pageW = w / 20.0;
            pageH = h / 20.0;
        }
        if (sectPr.GetFirstChild<PageMargin>() is { } margin)
        {
            marL = (margin.Left ?? 1440) / 20.0;
            marR = (margin.Right ?? 1440) / 20.0;
            marT = (margin.Top ?? 1440) / 20.0;
            marB = (margin.Bottom ?? 1440) / 20.0;
        }
        return (pageW, pageH, marL, marR, marT, marB);
    }

    /// <summary>渲染一个段落：收集 run 文字与图片 → 贪心断行 → 逐行绘制。</summary>
    private static void RenderWordParagraph(WordPdfWriter writer, MainDocumentPart mainPart, Paragraph p)
    {
        var content = CollectContent(mainPart, p);
        if (content.PageBreak)
            writer.NewPage();

        // 图片各占一行（居中），文本随后
        foreach (var image in content.Images)
            writer.DrawImage(image.Stream, image.WidthPt, image.HeightPt);

        var jc = p.ParagraphProperties?.Justification?.Val?.Value;
        var alignment = WordAlignment.Left;
        if (jc == JustificationValues.Center)
            alignment = WordAlignment.Center;
        else if (jc == JustificationValues.Right || jc == JustificationValues.End)
            alignment = WordAlignment.Right;

        var lines = writer.LayoutUnits(content.Units, writer.ContentWidth);
        if (lines.Count == 0)
        {
            // 空段落：保留一行默认高度作为段间距
            writer.EnsureSpace(11 * 1.3);
            writer.Advance(11 * 1.3);
            return;
        }

        foreach (var line in lines)
        {
            var lineH = (line.Count > 0 ? line.Max(u => u.Size) : content.BaseSize) * 1.3;
            writer.EnsureSpace(lineH);
            writer.DrawTextLine(line, lineH, alignment, writer.MarginLeft, writer.ContentWidth, writer.Y);
            writer.Advance(lineH);
        }
        writer.Advance(content.BaseSize * 0.35); // 段后间距
    }

    /// <summary>收集段落 inline 内容：文字 run（含字体/字号/粗斜体）、换行、图片。</summary>
    private static ParagraphContent CollectContent(MainDocumentPart mainPart, Paragraph p)
    {
        var units = new List<TextUnit>();
        var images = new List<(MemoryStream Stream, double WidthPt, double HeightPt)>();
        var pageBreak = false;
        var baseSize = HeadingSize(p) ?? 11.0;

        foreach (var run in p.Descendants<Run>())
        {
            var rPr = run.RunProperties;
            var bold = rPr?.Bold is { } b && IsOn(b.Val);
            var italic = rPr?.Italic is { } i && IsOn(i.Val);
            // run 显式字号优先于标题样式字号
            var size = ParseHalfPoints(rPr?.FontSize) is { } runSize && runSize > 0 ? runSize : baseSize;
            var ascii = rPr?.RunFonts?.Ascii?.Value;
            var eastAsia = rPr?.RunFonts?.EastAsia?.Value;

            foreach (var child in run.ChildElements)
            {
                switch (child)
                {
                    case Text t:
                        AppendText(units, t.Text, size, bold, italic, ascii, eastAsia);
                        break;
                    case Break br:
                        if (br.Type?.Value == BreakValues.Page)
                            pageBreak = true;
                        else
                            units.Add(new TextUnit("\n", size, false, false, null, null, IsLineBreak: true));
                        break;
                    case TabChar:
                        AppendText(units, "    ", size, bold, italic, ascii, eastAsia);
                        break;
                    case Drawing drawing when mainPart is not null:
                        var extent = drawing.Descendants<WP.Extent>().FirstOrDefault();
                        var wPt = (extent?.Cx?.Value ?? 0) / 12700.0;
                        var hPt = (extent?.Cy?.Value ?? 0) / 12700.0;
                        foreach (var stream in LoadImageStreams(mainPart, drawing))
                            images.Add((stream, wPt, hPt));
                        break;
                }
            }
        }

        // 段落若是标题，补齐单元字号（Heading 段落通常无显式 run 字号）
        var baseRunSize = units.Count > 0 ? units.Max(u => u.Size) : 0;
        if (baseRunSize == 0)
            baseRunSize = baseSize;
        return new ParagraphContent(units, images, baseRunSize, pageBreak);
    }

    /// <summary>解析 w:sz（半点）为 pt；无效或缺失返回 null。</summary>
    private static double? ParseHalfPoints(FontSize? fontSize)
    {
        var raw = fontSize?.Val?.InnerText;
        return double.TryParse(raw, out var halfPoints) ? halfPoints / 2.0 : null;
    }

    /// <summary>OnOff 值判定：元素缺 Val 视为开，Val=false 才为关。</summary>
    private static bool IsOn(OnOffValue? value)
        => value is null || (bool?)value != false;

    /// <summary>标题样式的默认字号（无 styles.xml 依赖的直接格式）；非标题返回 null。</summary>
    private static double? HeadingSize(Paragraph p)
        => p.ParagraphProperties?.ParagraphStyleId?.Val?.Value switch
        {
            "Title" => 26,
            "Heading1" => 22,
            "Heading2" => 17,
            "Heading3" => 14,
            "Heading4" => 12,
            "Heading5" => 11,
            "Heading6" => 10,
            _ => null,
        };

    /// <summary>把文本切成排版词单元：CJK 逐字、西文按空格（空格并入词尾）。</summary>
    private static void AppendText(List<TextUnit> units, string text, double size, bool bold, bool italic,
        string? latinFamily, string? cjkFamily)
    {
        foreach (var run in SplitByScript(text))
        {
            if (run.IsCjk)
            {
                foreach (var ch in run.Text)
                    units.Add(new TextUnit(ch.ToString(), size, bold, italic, latinFamily, cjkFamily));
            }
            else
            {
                var parts = run.Text.Split(' ');
                for (var i = 0; i < parts.Length; i++)
                {
                    var token = i < parts.Length - 1 ? parts[i] + " " : parts[i];
                    if (token.Length > 0)
                        units.Add(new TextUnit(token, size, bold, italic, latinFamily, cjkFamily));
                }
            }
        }
    }

    /// <summary>加载段落图片：blip 引用 → 关系部件 → MemoryStream（生命周期需覆盖 pdf.Save）。</summary>
    private static List<MemoryStream> LoadImageStreams(MainDocumentPart mainPart, Drawing drawing)
    {
        var streams = new List<MemoryStream>();
        foreach (var blip in drawing.Descendants<A.Blip>())
        {
            var relId = blip.Embed?.Value;
            if (string.IsNullOrEmpty(relId))
                continue;
            var pair = mainPart.Parts.FirstOrDefault(e => e.RelationshipId == relId);
            if (pair.OpenXmlPart is null)
                continue;
            try
            {
                var ms = new MemoryStream();
                using (var source = pair.OpenXmlPart.GetStream())
                    source.CopyTo(ms);
                ms.Position = 0;
                streams.Add(ms);
            }
            catch (IOException)
            {
                // 单张图片损坏不影响其余内容
            }
        }
        return streams;
    }

    /// <summary>渲染表格：按 tblGrid 列宽画网格线，逐格排版文字（整行不跨页）。</summary>
    private static void RenderWordTable(WordPdfWriter writer, Table table)
    {
        var rows = table.Elements<TableRow>().ToList();
        if (rows.Count == 0)
            return;

        // 列宽（twips → pt），无效时按列数均分内容宽度
        var widths = table.TableGrid?.Elements<GridColumn>()
            .Select(c => double.TryParse(c.Width?.InnerText, out var twips) ? twips / 20.0 : 0)
            .ToList() ?? [];
        var columnCount = Math.Max(widths.Count, rows.Max(r => r.Elements<TableCell>().Count()));
        if (widths.Count == 0 || widths.Any(w => w <= 0) || widths.Count != columnCount)
            widths = Enumerable.Repeat(writer.ContentWidth / Math.Max(1, columnCount), columnCount).ToList();

        var total = widths.Sum();
        if (total > writer.ContentWidth && total > 0)
        {
            // 超宽表格等比缩放至内容区
            var scale = writer.ContentWidth / total;
            for (var i = 0; i < widths.Count; i++)
                widths[i] *= scale;
        }

        foreach (var row in rows)
        {
            var cells = row.Elements<TableCell>().ToList();

            // 先按列宽布局每个 cell 的文字行
            var cellLines = new List<List<List<TextUnit>>>();
            for (var c = 0; c < cells.Count; c++)
            {
                var cellWidth = c < widths.Count ? widths[c] : 0;
                var units = CollectCellUnits(cells[c]);
                cellLines.Add(writer.LayoutUnits(units, Math.Max(10, cellWidth - 6)));
            }

            // 行内最大字号决定行高
            var rowSize = cellLines.SelectMany(l => l).SelectMany(line => line)
                .Select(u => u.Size).DefaultIfEmpty(10).Max();
            var lineHeight = rowSize * 1.3;
            var lineCount = cellLines.Count > 0 ? cellLines.Max(l => l.Count) : 1;
            var rowHeight = Math.Max(1, lineCount) * lineHeight + 6;

            writer.EnsureSpace(rowHeight);
            var x = writer.MarginLeft;
            for (var c = 0; c < cells.Count; c++)
            {
                var cellWidth = c < widths.Count ? widths[c] : 0;
                writer.DrawCellBorder(x, writer.Y, cellWidth, rowHeight);

                var y = writer.Y + 3;
                foreach (var line in cellLines[c])
                {
                    writer.DrawTextLine(line, lineHeight, WordAlignment.Left, x + 3, Math.Max(0, cellWidth - 6), y);
                    y += lineHeight;
                }
                x += cellWidth;
            }
            writer.Advance(rowHeight);
        }
        writer.Advance(6);
    }

    /// <summary>收集单元格文字（段落间以换行分隔；忽略单元格内图片）。</summary>
    private static List<TextUnit> CollectCellUnits(TableCell cell)
    {
        var units = new List<TextUnit>();
        foreach (var para in cell.Elements<Paragraph>())
        {
            if (units.Count > 0)
                units.Add(new TextUnit("\n", 10, false, false, null, null, IsLineBreak: true));
            units.AddRange(CollectContent(null!, para).Units);
        }
        return units;
    }

    /// <summary>Word → PDF 的页面状态管理：自动分页 + 文本行 / 图片 / 单元格绘制。</summary>
    private sealed class WordPdfWriter(
        PdfSharp.Pdf.PdfDocument pdf, double pageW, double pageH,
        double marL, double marR, double marT, double marB)
    {
        private XGraphics? _gfx;
        private double _y;

        public double Y => _y;
        public double MarginLeft => marL;
        public double ContentWidth => pageW - marL - marR;

        public void NewPage()
        {
            _gfx?.Dispose();
            var page = pdf.AddPage();
            page.Width = XUnit.FromPoint(pageW);
            page.Height = XUnit.FromPoint(pageH);
            _gfx = XGraphics.FromPdfPage(page);
            _y = marT;
        }

        public void EnsureSpace(double height)
        {
            if (_y + height > pageH - marB)
                NewPage();
        }

        public void Advance(double height) => _y += height;

        public double MeasureUnit(TextUnit unit)
            => MeasureText(_gfx!, unit.Text, unit.Size, unit.LatinFamily, unit.CjkFamily, unit.Bold, unit.Italic);

        /// <summary>绘制一行文本（不推进 y，由调用方管理行进）。</summary>
        public void DrawTextLine(IReadOnlyList<TextUnit> units, double lineHeight, WordAlignment alignment,
            double x, double width, double y)
        {
            if (units.Count == 0)
                return;
            var lineWidth = units.Sum(MeasureUnit);
            var startX = alignment switch
            {
                WordAlignment.Center => x + (width - lineWidth) / 2,
                WordAlignment.Right => x + width - lineWidth,
                _ => x,
            };
            foreach (var unit in units)
            {
                // 行内垂直居中（TopLeft 定位以 em 顶为基准）
                var yOffset = Math.Max(0, (lineHeight - unit.Size * 1.15) / 2);
                DrawText(_gfx!, unit.Text, unit.Size, XBrushes.Black, startX, y + yOffset,
                    unit.LatinFamily, unit.CjkFamily, unit.Bold, unit.Italic);
                startX += MeasureUnit(unit);
            }
        }

        /// <summary>贪心断行：返回行列表（空行以空列表表示）。CJK 逐字可断，西文整词换行。</summary>
        public List<List<TextUnit>> LayoutUnits(IEnumerable<TextUnit> units, double maxWidth)
        {
            var lines = new List<List<TextUnit>>();
            var line = new List<TextUnit>();
            var width = 0.0;
            foreach (var unit in units)
            {
                if (unit.IsLineBreak)
                {
                    lines.Add(line);
                    line = [];
                    width = 0;
                    continue;
                }
                var w = MeasureUnit(unit);
                if (width > 0 && width + w > maxWidth)
                {
                    lines.Add(line);
                    line = [];
                    width = 0;
                }
                if (width == 0 && unit.Text.Trim().Length == 0)
                    continue; // 丢弃行首空格
                line.Add(unit);
                width += w;
            }
            if (line.Count > 0 || lines.Count == 0)
                lines.Add(line);
            return lines;
        }

        public void DrawImage(MemoryStream stream, double widthPt, double heightPt)
        {
            var image = XImage.FromStream(stream);
            if (widthPt <= 0 || heightPt <= 0)
            {
                widthPt = image.PointWidth;
                heightPt = image.PointHeight;
            }
            var scale = Math.Min(1.0, ContentWidth / Math.Max(widthPt, 1));
            var w = widthPt * scale;
            var h = heightPt * scale;
            EnsureSpace(h + 6);
            _gfx!.DrawImage(image, marL + (ContentWidth - w) / 2, _y + 2, w, h);
            _y += h + 6;
            // XImage 交由 pdf.Save 时读取，此处不 Dispose
        }

        public void DrawCellBorder(double x, double y, double w, double h)
            => _gfx!.DrawRectangle(XPens.Black, x, y, w, h);
    }

    // ── PDF → PPT（ShapeCrawler） ─────────────────────────────

    public Task<string> PdfToPptAsync(string inputPath, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var pages = ExtractPdfPages(inputPath);
            if (pages.Count == 0)
                throw new InvalidOperationException(Localizer.GetString("Err_NoExtractableText"));

            // 幻灯片尺寸取第一页（pt 1:1 映射，保持原始版面）
            var baseW = pages[0].Width;
            var baseH = pages[0].Height;

            using var pres = new Presentation(draft =>
            {
                foreach (var page in pages)
                {
                    // 多页尺寸不一致时按第一页等比缩放
                    var sx = baseW / page.Width;
                    var sy = baseH / page.Height;
                    var scale = Math.Min(sx, sy);
                    draft.Slide(slide =>
                    {
                        foreach (var line in page.Lines)
                        {
                            var text = JoinWords(line.Words);
                            if (text.Length == 0)
                                continue;
                            var x = (int)Math.Round(line.X * sx);
                            var y = (int)Math.Round(line.Top * sy);
                            var w = (int)Math.Round(Math.Max(line.EndX - line.X, line.FontSize * 2) * sx) + 16;
                            var h = (int)Math.Round(line.FontSize * 1.8 * sy);
                            var size = Math.Max(6, (int)Math.Round(line.FontSize * scale));
                            slide.TextShape(tb =>
                            {
                                tb.X(x);
                                tb.Y(y);
                                tb.Width(w);
                                tb.Height(h);
                                tb.TextBox(text);
                                tb.Font(f =>
                                {
                                    f.Size(size);
                                    if (line.Bold)
                                        f.Bold();
                                });
                            });
                        }
                    });
                }
            });
            pres.SlideWidth = (decimal)Math.Round(baseW);
            pres.SlideHeight = (decimal)Math.Round(baseH);
            pres.Save(outputPath);
            return outputPath;
        }, ct);
    }

    // ── PDF → Excel（ClosedXML） ─────────────────────────────

    public Task<string> PdfToExcelAsync(string inputPath, string outputPath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var pages = ExtractPdfPages(inputPath);
            using var workbook = new XLWorkbook();
            for (var p = 0; p < pages.Count; p++)
            {
                var sheet = workbook.Worksheets.Add(Localizer.Format("Conv_SheetNameFormat", p + 1));
                var row = 1;
                foreach (var line in pages[p].Lines)
                {
                    if (line.Words.Count == 0)
                        continue;
                    var col = 1;
                    var cursor = line.Words[0].X;
                    foreach (var word in line.Words)
                    {
                        // 词间隙明显偏大 → 视作列分隔
                        if (word.X - cursor > Math.Max(8, word.FontSize * 0.9))
                            col++;
                        var cell = sheet.Cell(row, col);
                        var existing = cell.GetString();
                        cell.Value = existing.Length == 0 ? word.Text : $"{existing} {word.Text}";
                        cell.Style.Font.FontSize = Math.Round(line.FontSize, 1);
                        if (line.Bold)
                            cell.Style.Font.Bold = true;
                        cursor = word.EndX;
                    }
                    row++;
                }
            }
            workbook.SaveAs(outputPath);
            return outputPath;
        }, ct);
    }
}
