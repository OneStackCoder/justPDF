using System.IO;
using System.Runtime.InteropServices;
using PdfSharp.Fonts;

namespace justPDF.Services;

/// <summary>
/// PDFsharp 官方包在 Windows 之外没有默认字体解析器（会抛
/// "No appropriate font found … Implement IFontResolver"）。
/// 这里扫描系统字体目录（Linux /usr/share/fonts、Windows Fonts、macOS），
/// 按 family 名匹配字体文件；ttf/otf 优先于 ttc（兼容性更稳）。
/// </summary>
internal sealed class SystemFontResolver : IFontResolver
{
    private static readonly Lazy<SystemFontResolver> _instance = new(() => new SystemFontResolver());
    private static bool _installed;

    /// <summary>family（规范化）→ ttf 文件路径。只索引 .ttf：PDFsharp 不支持 .ttc 集合与 CFF .otf。</summary>
    private readonly Dictionary<string, string> _fontIndex = [];
    private readonly Dictionary<string, byte[]> _cache = [];

    /// <summary>注册全局字体解析器（PDFsharp 只允许设置一次）。</summary>
    public static void Install()
    {
        if (_installed)
            return;
        _installed = true;
        try
        {
            GlobalFontSettings.FontResolver = _instance.Value;
        }
        catch
        {
            // 已被设置过（如测试宿主重复初始化），忽略
        }
    }

    private SystemFontResolver()
    {
        foreach (var dir in FontDirectories())
        foreach (var file in SafeEnumerateFiles(dir))
        {
            if (!Path.GetExtension(file).Equals(".ttf", StringComparison.OrdinalIgnoreCase))
                continue;
            _fontIndex.TryAdd(Normalize(Path.GetFileNameWithoutExtension(file)), file);
        }
    }

    private static IEnumerable<string> FontDirectories()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            if (fonts.Length > 0)
                yield return fonts;
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (win.Length > 0)
                yield return Path.Combine(win, "Fonts");
        }
        else
        {
            yield return "/usr/share/fonts";
            yield return "/usr/local/share/fonts";
            yield return "/System/Library/Fonts";   // macOS
            yield return "/Library/Fonts";
            yield return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".local/share/fonts");
        }
    }

    private static IEnumerable<string> SafeEnumerateFiles(string dir)
    {
        try
        {
            return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories);
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static string Normalize(string s)
        => s.Replace(" ", "").Replace("-", "").Replace("_", "").ToLowerInvariant();

    /// <summary>探测一组候选 family 中第一个系统里实际存在的字体名（优先精确/包含命中 ttf）。</summary>
    public static string? FindFirstAvailable(params string[] familyNames)
    {
        foreach (var family in familyNames)
            if (_instance.Value.HasFont(family))
                return family;
        return null;
    }

    /// <summary>判断系统里是否存在指定 family 的 ttf 字体。</summary>
    public static bool IsAvailable(string familyName)
        => _instance.Value.HasFont(familyName);

    private bool HasFont(string family)
        => ResolvePath(family) is not null;

    /// <summary>
    /// 变体 faceName 前缀：后面直接携带变体字体文件的绝对路径，
    /// 避免 family 与文件名不一致时无法回查。
    /// </summary>
    private const string VariantPrefix = "::variant:";

    public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        if (isBold || isItalic)
        {
            // 优先定位真实的粗体/斜体变体文件
            var variantPath = FindVariantPath(familyName, isBold, isItalic);
            if (variantPath is not null)
                return new FontResolverInfo(VariantPrefix + variantPath);

            // 无变体文件：退回常规体，由 PDFsharp 模拟粗斜体笔画
            return new FontResolverInfo(familyName, mustSimulateBold: isBold, mustSimulateItalic: isItalic);
        }
        return new FontResolverInfo(familyName);
    }

    public byte[]? GetFont(string faceName)
    {
        if (_cache.TryGetValue(faceName, out var cached))
            return cached;

        var path = faceName.StartsWith(VariantPrefix, StringComparison.Ordinal)
            ? faceName[VariantPrefix.Length..]
            : ResolvePath(faceName);
        if (path is null)
            return null;
        var bytes = File.ReadAllBytes(path);
        _cache[faceName] = bytes;
        return bytes;
    }

    /// <summary>按 family 定位粗体/斜体变体文件（如 "DejaVuSans" → DejaVuSansBold.ttf）。</summary>
    private string? FindVariantPath(string familyName, bool isBold, bool isItalic)
    {
        var key = Normalize(familyName);
        // 依次尝试 bolditalic → bold → italic 组合的精确/包含匹配
        if (isBold && isItalic && TryResolve(key + "bolditalic", out var path))
            return path;
        if (isBold && TryResolve(key + "bold", out path))
            return path;
        if (isItalic && TryResolve(key + "italic", out path))
            return path;
        return null;

        bool TryResolve(string candidate, out string? resolved)
        {
            resolved = ResolvePath(candidate);
            return resolved is not null;
        }
    }

    private string? ResolvePath(string faceName)
    {
        var key = Normalize(faceName);
        // 精确命中
        if (_fontIndex.TryGetValue(key, out var path))
            return path;
        // 包含匹配，取文件名最短者（Regular 优先于 Bold/Italic 变体）
        string? bestName = null;
        foreach (var name in _fontIndex.Keys)
        {
            if (!name.Contains(key, StringComparison.Ordinal))
                continue;
            if (bestName is null || name.Length < bestName.Length)
                bestName = name;
        }
        return bestName is null ? null : _fontIndex[bestName];
    }
}
