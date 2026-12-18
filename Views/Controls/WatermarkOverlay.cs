using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace justPDF.Views.Controls;

/// <summary>
/// 水印实时预览叠加层：按 <c>PdfService.WatermarkAsync</c> 的导出几何
/// （平铺 32pt / 居中 84pt、-30° 旋转、步进间距、20% 灰）绘制水印文字。
/// 叠加在首页预览图上方，随文字 / 平铺开关变化即时刷新，无需重新渲染 PDF。
/// 布局行为与预览 Image（620×880 内按页面比例等比适配）保持一致以确保完全重合。
/// </summary>
public sealed class WatermarkOverlay : Control
{
    /// <summary>水印文字（空时不绘制）。</summary>
    public static readonly StyledProperty<string> TextProperty =
        AvaloniaProperty.Register<WatermarkOverlay, string>(nameof(Text), string.Empty);

    /// <summary>平铺整页（false 时页面中央单个大水印）。</summary>
    public static readonly StyledProperty<bool> TiledProperty =
        AvaloniaProperty.Register<WatermarkOverlay, bool>(nameof(Tiled), true);

    /// <summary>页面宽度（pt，pt → 显示像素换算基准）。</summary>
    public static readonly StyledProperty<double> PageWidthPtProperty =
        AvaloniaProperty.Register<WatermarkOverlay, double>(nameof(PageWidthPt));

    /// <summary>页面高度（pt）。</summary>
    public static readonly StyledProperty<double> PageHeightPtProperty =
        AvaloniaProperty.Register<WatermarkOverlay, double>(nameof(PageHeightPt));

    /// <summary>显示宽度上限（DIP，主预览与预览 Image 的 MaxWidth 一致）。</summary>
    public static readonly StyledProperty<double> PreviewMaxWidthProperty =
        AvaloniaProperty.Register<WatermarkOverlay, double>(nameof(PreviewMaxWidth), 540);

    /// <summary>显示高度上限（DIP）。</summary>
    public static readonly StyledProperty<double> PreviewMaxHeightProperty =
        AvaloniaProperty.Register<WatermarkOverlay, double>(nameof(PreviewMaxHeight), 770);

    /// <summary>水印字体 family（空 = 自动：按文字内容回退 CJK / 西文字体链）。</summary>
    public static readonly StyledProperty<string?> FontFamilyNameProperty =
        AvaloniaProperty.Register<WatermarkOverlay, string?>(nameof(FontFamilyName));

    /// <summary>不透明度（%，默认 20）。</summary>
    public static readonly StyledProperty<double> OpacityPercentProperty =
        AvaloniaProperty.Register<WatermarkOverlay, double>(nameof(OpacityPercent), 20);

    /// <summary>旋转角（度，默认 -30）。</summary>
    public static readonly StyledProperty<double> RotationDegProperty =
        AvaloniaProperty.Register<WatermarkOverlay, double>(nameof(RotationDeg), -30);

    /// <summary>水印字号（pt；0 = 自动，平铺 32 / 居中 84）。</summary>
    public static readonly StyledProperty<double> FontSizePtProperty =
        AvaloniaProperty.Register<WatermarkOverlay, double>(nameof(FontSizePt));

    /// <summary>水印颜色（默认半透明灰的水色 #808080）。</summary>
    public static readonly StyledProperty<Color> ColorProperty =
        AvaloniaProperty.Register<WatermarkOverlay, Color>(nameof(Color), Color.FromRgb(128, 128, 128));

    /// <summary>加粗。</summary>
    public static readonly StyledProperty<bool> BoldProperty =
        AvaloniaProperty.Register<WatermarkOverlay, bool>(nameof(Bold));

    /// <summary>斜体。</summary>
    public static readonly StyledProperty<bool> ItalicProperty =
        AvaloniaProperty.Register<WatermarkOverlay, bool>(nameof(Italic));

    /// <summary>下划线。</summary>
    public static readonly StyledProperty<bool> UnderlineProperty =
        AvaloniaProperty.Register<WatermarkOverlay, bool>(nameof(Underline));

    static WatermarkOverlay()
    {
        AffectsMeasure<WatermarkOverlay>(PageWidthPtProperty, PageHeightPtProperty,
            PreviewMaxWidthProperty, PreviewMaxHeightProperty);
        AffectsRender<WatermarkOverlay>(TextProperty, TiledProperty, PageWidthPtProperty, PageHeightPtProperty,
            FontFamilyNameProperty, OpacityPercentProperty, RotationDegProperty,
            FontSizePtProperty, ColorProperty, BoldProperty, ItalicProperty, UnderlineProperty);
    }

    public string Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public bool Tiled
    {
        get => GetValue(TiledProperty);
        set => SetValue(TiledProperty, value);
    }

    public double PageWidthPt
    {
        get => GetValue(PageWidthPtProperty);
        set => SetValue(PageWidthPtProperty, value);
    }

    public double PageHeightPt
    {
        get => GetValue(PageHeightPtProperty);
        set => SetValue(PageHeightPtProperty, value);
    }

    public double PreviewMaxWidth
    {
        get => GetValue(PreviewMaxWidthProperty);
        set => SetValue(PreviewMaxWidthProperty, value);
    }

    public double PreviewMaxHeight
    {
        get => GetValue(PreviewMaxHeightProperty);
        set => SetValue(PreviewMaxHeightProperty, value);
    }

    public string? FontFamilyName
    {
        get => GetValue(FontFamilyNameProperty);
        set => SetValue(FontFamilyNameProperty, value);
    }

    public double OpacityPercent
    {
        get => GetValue(OpacityPercentProperty);
        set => SetValue(OpacityPercentProperty, value);
    }

    public double RotationDeg
    {
        get => GetValue(RotationDegProperty);
        set => SetValue(RotationDegProperty, value);
    }

    public double FontSizePt
    {
        get => GetValue(FontSizePtProperty);
        set => SetValue(FontSizePtProperty, value);
    }

    public Color Color
    {
        get => GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    public bool Bold
    {
        get => GetValue(BoldProperty);
        set => SetValue(BoldProperty, value);
    }

    public bool Italic
    {
        get => GetValue(ItalicProperty);
        set => SetValue(ItalicProperty, value);
    }

    public bool Underline
    {
        get => GetValue(UnderlineProperty);
        set => SetValue(UnderlineProperty, value);
    }

    // 以下参数与 PdfService.WatermarkAsync 保持一致
    private const double TiledFontPt = 32, CenterFontPt = 84;
    private const double TiledStepYPt = 130, TiledGapPt = 70;
    // 行高中点近似垂直居中的系数（与 PdfService.DrawCentered 一致）
    private const double CenterYFactor = 0.55;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (PageWidthPt <= 0 || PageHeightPt <= 0)
            return default;

        // 有限约束：按可用区域与上限取小（主预览，与 Image 的 MaxWidth/MaxHeight 行为一致）；
        // 无限约束（ScrollViewer 放大预览）：Width 显式绑定显示宽度时以它为准。
        var limitW = double.IsInfinity(availableSize.Width)
            ? (Width > 0 ? Width : PreviewMaxWidth)
            : Math.Min(availableSize.Width, PreviewMaxWidth);
        var limitH = double.IsInfinity(availableSize.Height)
            ? (Height > 0 ? Height : PreviewMaxHeight)
            : Math.Min(availableSize.Height, PreviewMaxHeight);
        var scale = Math.Min(limitW / PageWidthPt, limitH / PageHeightPt);
        return new Size(PageWidthPt * scale, PageHeightPt * scale);
    }

    public override void Render(DrawingContext context)
    {
        var text = Text;
        if (string.IsNullOrEmpty(text) || PageWidthPt <= 0 || PageHeightPt <= 0 || Bounds.Width <= 0)
            return;

        var scale = Bounds.Width / PageWidthPt;
        var fontPt = FontSizePt > 0 ? FontSizePt : Tiled ? TiledFontPt : CenterFontPt;
        var fontSize = fontPt * scale;
        var alpha = (byte)Math.Clamp((int)Math.Round(255 * OpacityPercent / 100), 0, 255);
        var brush = new SolidColorBrush(new Color(alpha, Color.R, Color.G, Color.B));
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            ResolveTypeface(text, FontFamilyName, Bold, Italic), fontSize, brush);

        if (Tiled)
        {
            // 绕原点整体旋转后平铺（对应 DrawTiled 的 RotateTransform + 双循环；
            // 行距随字号拉大，与导出侧 Math.Max(130, size * 2.5) 一致）
            using (context.PushTransform(new RotateTransform(RotationDeg).Value))
            {
                var stepX = ft.Width + TiledGapPt * scale;
                var stepY = Math.Max(TiledStepYPt, fontPt * 2.5) * scale;
                for (var y = -Bounds.Height; y < Bounds.Height * 2; y += stepY)
                    for (var x = -Bounds.Width; x < Bounds.Width * 2; x += stepX)
                        DrawWithUnderline(context, ft, brush, fontSize, x, y);
            }
        }
        else
        {
            // 绕页面中心旋转后单个居中（对应 DrawCentered 的 RotateAtTransform）
            var cx = Bounds.Width / 2;
            var cy = Bounds.Height / 2;
            using (context.PushTransform(new RotateTransform(RotationDeg, cx, cy).Value))
                DrawWithUnderline(context, ft, brush, fontSize, cx - ft.Width / 2, cy - fontSize * CenterYFactor);
        }
    }

    /// <summary>绘制一处水印文字（含可选下划线：基线下约 0.1em，与导出侧 DrawWatermarkText 对齐）。</summary>
    private void DrawWithUnderline(DrawingContext context, FormattedText ft, ISolidColorBrush brush,
        double fontSize, double x, double y)
    {
        context.DrawText(ft, new Point(x, y));
        if (!Underline)
            return;
        var uy = y + ft.Baseline + fontSize * 0.1;
        var pen = new Pen(brush, Math.Max(0.5, fontSize * 0.06));
        context.DrawLine(pen, new Point(x, uy), new Point(x + ft.Width, uy));
    }

    /// <summary>
    /// 指定字体优先（系统可解析时直接使用，携带粗体 / 斜体样式）；否则按导出侧
    /// （PdfService.ResolveCjkFont / ResolveLatinFont）对应的候选字体链，
    /// 取系统里实际可解析的第一个，避免混合文字缺字形。
    /// </summary>
    private static Typeface ResolveTypeface(string text, string? fontFamily, bool bold, bool italic)
    {
        var style = italic ? FontStyle.Italic : FontStyle.Normal;
        var weight = bold ? FontWeight.Bold : FontWeight.Normal;
        if (!string.IsNullOrEmpty(fontFamily))
        {
            var selected = new Typeface(fontFamily, style, weight);
            if (selected.GlyphTypeface is not null)
                return selected;
        }

        var hasCjk = false;
        foreach (var ch in text)
        {
            if (ch is >= '\u2E80' and <= '\u9FFF' or >= '\uAC00' and <= '\uD7AF'
                or >= '\uF900' and <= '\uFAFF' or >= '\uFF00' and <= '\uFF60')
            {
                hasCjk = true;
                break;
            }
        }

        string[] candidates = hasCjk
            ? ["Microsoft YaHei", "Noto Sans CJK SC", "Noto Sans CJK", "WenQuanYi Micro Hei", "SimHei"]
            : ["DejaVu Sans", "Arial", "Segoe UI", "Helvetica", "Liberation Sans"];
        foreach (var name in candidates)
        {
            var tf = new Typeface(name, style, weight);
            if (tf.GlyphTypeface is not null)
                return tf;
        }
        return new Typeface(Typeface.Default.FontFamily, style, weight);
    }
}
