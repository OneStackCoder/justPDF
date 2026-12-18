namespace justPDF.Models;

/// <summary>工具分类（对应首页工具网格的分组标题）。</summary>
public enum ToolCategory
{
    /// <summary>组织类：合并、拆分、排序、压缩、修复等。</summary>
    Organize,

    /// <summary>优化类：保护、解锁、旋转、水印等。</summary>
    Optimize,

    /// <summary>编辑与格式转换：编辑 PDF、Office/图片互转等。</summary>
    Convert,
}
