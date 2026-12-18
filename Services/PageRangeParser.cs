namespace justPDF.Services;

/// <summary>
/// 页码范围解析：支持 "1,5,8-10" 形式（逗号/分号/中文逗号分隔，每段为单页或起止页），页码从 1 开始。
/// 解析结果为去重排序的扁平页码集合（拆分 PDF 按页提取）。
/// </summary>
public static class PageRangeParser
{
    /// <summary>严格解析页码文本为去重排序的页码集合；空文本或非法段抛 <see cref="FormatException"/>。</summary>
    public static int[] ParsePages(string text, int pageCount)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new FormatException(Localizer.GetString("Err_EmptyRanges"));

        var pages = new HashSet<int>();
        foreach (var segment in SplitSegments(text))
        {
            var parts = segment.Split('-');
            switch (parts.Length)
            {
                case 1:
                    pages.Add(ParsePage(parts[0], pageCount));
                    break;
                case 2:
                    var from = ParsePage(parts[0], pageCount);
                    var to = ParsePage(parts[1], pageCount);
                    if (to < from)
                        (from, to) = (to, from);
                    for (var page = from; page <= to; page++)
                        pages.Add(page);
                    break;
                default:
                    throw new FormatException(Localizer.Format("Err_BadSegmentFormat", segment));
            }
        }

        if (pages.Count == 0)
            throw new FormatException(Localizer.GetString("Err_EmptyRanges"));
        return pages.OrderBy(page => page).ToArray();
    }

    /// <summary>宽松解析（输入过程中实时同步选中态用）：忽略无法解析 / 越界的段，不抛异常。</summary>
    public static HashSet<int> TryParsePages(string text, int pageCount)
    {
        var pages = new HashSet<int>();
        if (string.IsNullOrWhiteSpace(text))
            return pages;

        foreach (var segment in SplitSegments(text))
        {
            var parts = segment.Split('-');
            if (parts.Length == 1)
            {
                if (int.TryParse(parts[0].Trim(), out var page) && page >= 1 && page <= pageCount)
                    pages.Add(page);
            }
            else if (parts.Length == 2
                     && int.TryParse(parts[0].Trim(), out var from) && from >= 1
                     && int.TryParse(parts[1].Trim(), out var to) && to >= 1)
            {
                if (to < from)
                    (from, to) = (to, from);
                for (var page = from; page <= to; page++)
                    if (page <= pageCount)
                        pages.Add(page);
            }
        }
        return pages;
    }

    private static string[] SplitSegments(string text) =>
        text.Split([',', ';', '，', '；'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static int ParsePage(string token, int pageCount)
    {
        if (!int.TryParse(token.Trim(), out var page) || page < 1)
            throw new FormatException(Localizer.Format("Err_InvalidPageFormat", token));
        if (page > pageCount)
            throw new FormatException(Localizer.Format("Err_PageOutOfRangeCountFormat", page, pageCount));
        return page;
    }
}
