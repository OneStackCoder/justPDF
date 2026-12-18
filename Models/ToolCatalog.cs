namespace justPDF.Models;

/// <summary>
/// 工具目录：集中定义首页展示的全部 PDF 工具（对标 iLovePDF 首页工具集）。
/// 名称与描述由 <see cref="PdfTool"/> 经 Localizer 按工具 Key 解析。
/// </summary>
public static class ToolCatalog
{
    /// <summary>全部工具（首页网格渲染顺序即此列表顺序）。</summary>
    public static readonly IReadOnlyList<PdfTool> Tools =
    [
        // ── 组织 ──────────────────────────────────────────────
        new("merge", ToolCategory.Organize, "#E5322D", ToolIconKind.Path,
            IconPath: "M4 4h6v6H4zM14 4h6v6h-6zM9 14h6v6H9z"),
        new("split", ToolCategory.Organize, "#E8752C", ToolIconKind.Path,
            IconPath: "M9 4h6v6H9zM4 14h6v6H4zM14 14h6v6h-6z"),
        new("organize", ToolCategory.Organize, "#7D4EA3", ToolIconKind.Path,
            IconPath: "M3 5h18v3H3zM3 10.5h12v3H3zM3 16h15v3H3z"),
        new("compress", ToolCategory.Organize, "#4C9A2A", ToolIconKind.Path,
            IconPath: "M11 3h2v7h-2zM7 7h10l-5 5zM4 17h16v2H4z"),
        new("repair", ToolCategory.Organize, "#B02A25", ToolIconKind.Path,
            IconPath: "M13 2 4 14h6l-1 8 9-12h-6z"),

        // ── 优化 ──────────────────────────────────────────────
        new("protect", ToolCategory.Optimize, "#E5322D", ToolIconKind.Path,
            IconPath: "M18 8h-1V6c0-2.76-2.24-5-5-5S7 3.24 7 6v2H6c-1.1 0-2 .9-2 2v10c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V10c0-1.1-.9-2-2-2zm-6 9c-1.1 0-2-.9-2-2s.9-2 2-2 2 .9 2 2-.9 2-2 2zm3.1-9H8.9V6c0-1.71 1.39-3.1 3.1-3.1 1.71 0 3.1 1.39 3.1 3.1v2z"),
        new("unlock", ToolCategory.Optimize, "#36A1C8", ToolIconKind.Path,
            IconPath: "M12 17c1.1 0 2-.9 2-2s-.9-2-2-2-2 .9-2 2 .9 2 2 2zm6-9h-1V6c0-2.76-2.24-5-5-5S7 3.24 7 6h1.9c0-1.71 1.39-3.1 3.1-3.1 1.71 0 3.1 1.39 3.1 3.1v2H6c-1.1 0-2 .9-2 2v10c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V10c0-1.1-.9-2-2-2zm0 12H6V10h12v10z"),
        new("rotate", ToolCategory.Optimize, "#00A88E", ToolIconKind.Path,
            IconPath: "M12 6V3L8 7l4 4V8a4 4 0 1 1-4 4H6a6 6 0 1 0 6-6z"),
        new("watermark", ToolCategory.Optimize, "#2C5F9E", ToolIconKind.Path,
            IconPath: "M12 3c-4 5.5-6 8.5-6 11.5a6 6 0 0 0 12 0C18 11.5 16 8.5 12 3z"),

        // ── 编辑与转换 ────────────────────────────────────────
        new("edit", ToolCategory.Convert, "#E5322D", ToolIconKind.Path,
            IconPath: "M3 17.25V21h3.75L17.81 9.94l-3.75-3.75L3 17.25zM20.71 7.04c.39-.39.39-1.02 0-1.41l-2.34-2.34c-.39-.39-1.02-.39-1.41 0l-1.83 1.83 3.75 3.75 1.83-1.83z"),
        new("pdf-to-word", ToolCategory.Convert, "#2270A6", ToolIconKind.Text, IconText: "W"),
        new("word-to-pdf", ToolCategory.Convert, "#2C5F9E", ToolIconKind.Text, IconText: "PDF"),
        new("pdf-to-ppt", ToolCategory.Convert, "#E8752C", ToolIconKind.Text, IconText: "PPT"),
        new("pdf-to-excel", ToolCategory.Convert, "#4C9A2A", ToolIconKind.Text, IconText: "XLS"),
        new("pdf-to-jpg", ToolCategory.Convert, "#36A1C8", ToolIconKind.Path,
            IconPath: "M21 19V5c0-1.1-.9-2-2-2H5c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h14c1.1 0 2-.9 2-2zM8.5 13.5l2.5 3.01L14.5 12l4.5 6H5l3.5-4.5z"),
        new("jpg-to-pdf", ToolCategory.Convert, "#00A88E", ToolIconKind.Text, IconText: "PDF"),
    ];

    /// <summary>按工具唯一标识查找工具定义，找不到返回 null。</summary>
    public static PdfTool? Find(string key) => Tools.FirstOrDefault(t => t.Key == key);
}
