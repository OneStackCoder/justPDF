using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using justPDF.Models;
using justPDF.Services;
using justPDF.ViewModels;

namespace justPDF.Views.Pages;

/// <summary>
/// 页内拖放排序：进程内格式直接传页条目 Id（与文件拖放区分）。
/// </summary>
public partial class ToolPage : UserControl
{
    /// <summary>页内拖放排序的条目 Id 格式（public 供 UI 测试注入 Drop 事件复用）。</summary>
    public static readonly DataFormat<string> PageIdFormat =
        DataFormat.CreateInProcessFormat<string>("justpdf-page-id");

    public ToolPage()
    {
        InitializeComponent();
    }

    /// <summary>PDF加密侧栏：切换密码明文 / 密文显示（眼睛按钮，Tag 指向对应输入框）。</summary>
    public void OnProtectPasswordEyeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: TextBox box })
            box.PasswordChar = box.PasswordChar == '\0' ? '●' : '\0';
    }

    // ── 编辑器撤销 / 重做快捷键兜底 ────────────────────────
    // Grid.KeyBindings 仅在焦点位于编辑器内时生效；焦点为空（刚加载就点画布）
    // 或落在编辑器外（导航栏等）时收不到按键。挂到 TopLevel 上兜底，
    // 仅在编辑器激活时接管未被处理的 Ctrl+Z / Ctrl+Y / Ctrl+Shift+Z。

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is { } topLevel)
            topLevel.AddHandler(KeyDownEvent, OnTopLevelKeyDown);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } topLevel)
            topLevel.RemoveHandler(KeyDownEvent, OnTopLevelKeyDown);
        base.OnDetachedFromVisualTree(e);
    }

    private void OnTopLevelKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not ToolPageViewModel vm || !vm.NeedsPdfEditorUI
            || !e.KeyModifiers.HasFlag(KeyModifiers.Control))
            return;
        switch (e.Key)
        {
            case Key.Z when !e.KeyModifiers.HasFlag(KeyModifiers.Shift):
                if (vm.UndoCommand.CanExecute(null))
                {
                    vm.UndoCommand.Execute(null);
                    e.Handled = true;
                }
                break;
            case Key.Y:
            case Key.Z when e.KeyModifiers.HasFlag(KeyModifiers.Shift):
                if (vm.RedoCommand.CanExecute(null))
                {
                    vm.RedoCommand.Execute(null);
                    e.Handled = true;
                }
                break;
        }
    }

    // ── 加水印：字体 / 字号下拉按钮（选中项后立即收起 Flyout）──

    private void CloseWatermarkFontFlyout(object? sender, SelectionChangedEventArgs e) =>
        (Resources["WatermarkFontFlyout"] as Flyout)?.Hide();

    private void CloseWatermarkFontSizeFlyout(object? sender, SelectionChangedEventArgs e) =>
        (Resources["WatermarkFontSizeFlyout"] as Flyout)?.Hide();

    // 编辑器属性面板：字体 / 字号下拉（选中项写透到当前文字元素后立即收起）

    private void CloseEditorFontFlyout(object? sender, SelectionChangedEventArgs e) =>
        (Resources["EditorFontFlyout"] as Flyout)?.Hide();

    private void CloseEditorFontSizeFlyout(object? sender, SelectionChangedEventArgs e) =>
        (Resources["EditorFontSizeFlyout"] as Flyout)?.Hide();

    // 拖放区基础设施：允许复制效果并高亮
    private void OnDropZoneDragOver(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
    }

    private void OnDropZoneDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not ToolPageViewModel vm)
            return;

        var paths = e.DataTransfer.TryGetFiles()
            ?.Select(f => f.TryGetLocalPath())
            .OfType<string>() ?? [];
        vm.AddFiles(paths);
    }

    // ── 页面排序：缩略图拖放重排 ───────────────────────────

    private async void OnPagePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // 删除按钮内点击不启动拖放
        if (e.Source is Button)
            return;
        if (sender is not Border { DataContext: PdfPageItem item })
            return;
        if (!e.GetCurrentPoint((Avalonia.Visual)sender).Properties.IsLeftButtonPressed)
            return;

        e.Handled = true;
        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.Create(PageIdFormat, item.Id.ToString()));
        await DragDrop.DoDragDropAsync(e, transfer, DragDropEffects.Move);
    }

    private void OnPageDragOver(object? sender, DragEventArgs e)
    {
        if (!e.DataTransfer.Contains(PageIdFormat))
            return;
        e.Handled = true;
        e.DragEffects = DragDropEffects.Move;
        if (sender is Border { DataContext: PdfPageItem } border)
            border.Classes.Set("drop-target", true);
    }

    private void OnPageDragLeave(object? sender, DragEventArgs e)
    {
        if (sender is Border border)
            border.Classes.Set("drop-target", false);
    }

    private void OnPageDrop(object? sender, DragEventArgs e)
    {
        if (sender is Border border)
            border.Classes.Set("drop-target", false);

        if (!e.DataTransfer.Contains(PageIdFormat))
            return;
        if (sender is not Border { DataContext: PdfPageItem target })
            return;
        if (DataContext is not ToolPageViewModel vm)
            return;

        e.Handled = true;
        // Id 从 1 递增；缺失或非法值直接忽略
        var raw = e.DataTransfer.TryGetValue(PageIdFormat);
        if (int.TryParse(raw, out var sourceId) && sourceId > 0)
            vm.MovePage(sourceId, target.Id);
    }

    // ── 编辑 PDF：画布点击放置 / 元素选中拖动 ────────────────

    private PdfEditorElement? _dragElement;
    private Point _dragStartPosition;
    private double _dragOriginalX;
    private double _dragOriginalY;

    /// <summary>插入模式下点击页面空白处：在该位置放置元素（元素自身已 Handled，不会进入此分支）。</summary>
    private void OnEditorPagePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Handled)
            return;
        if (DataContext is not ToolPageViewModel vm)
            return;
        if (vm.EditorMode == PdfEditorMode.Select)
            return;
        if (sender is not Grid { DataContext: PdfPageItem page } grid)
            return;
        if (!e.GetCurrentPoint(grid).Properties.IsLeftButtonPressed)
            return;

        e.Handled = true;
        vm.AddElementAt(page, e.GetPosition(grid));
    }

    /// <summary>点击元素：选中；选择模式下按住左键可拖动。</summary>
    private void OnElementPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // 元素上的删除按钮不触发选中/拖动
        if (e.Source is Button)
            return;
        if (sender is not Border { DataContext: PdfEditorElement element } border)
            return;
        if (DataContext is not ToolPageViewModel vm)
            return;

        e.Handled = true;
        vm.SelectElement(element);
        if (vm.EditorMode != PdfEditorMode.Select)
            return;
        if (!e.GetCurrentPoint(border).Properties.IsLeftButtonPressed)
            return;

        // 开始拖动：捕获指针，跟踪位移更新元素位置
        _dragElement = element;
        _dragStartPosition = e.GetPosition(null);
        _dragOriginalX = element.X;
        _dragOriginalY = element.Y;
        border.PointerMoved += OnDragElementPointerMoved;
        border.PointerReleased += OnDragElementPointerReleased;
        border.PointerCaptureLost += OnElementPointerCaptureLost;
        e.Pointer.Capture(border);
    }

    private void OnDragElementPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragElement is null || DataContext is not ToolPageViewModel vm)
            return;
        var position = e.GetPosition(null);
        // 页面经 LayoutTransformControl 缩放显示：屏幕位移 / 缩放系数 = 页面像素位移
        vm.MoveElement(_dragElement,
            _dragOriginalX + (position.X - _dragStartPosition.X) / vm.EditorZoom,
            _dragOriginalY + (position.Y - _dragStartPosition.Y) / vm.EditorZoom);
    }

    private void OnDragElementPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is Border border)
            DetachElementDrag(border);
        e.Pointer.Capture(null);
        _dragElement = null;
    }

    private void OnElementPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (sender is Border border)
            DetachElementDrag(border);
        _dragElement = null;
    }

    private void DetachElementDrag(Border border)
    {
        border.PointerMoved -= OnDragElementPointerMoved;
        border.PointerReleased -= OnDragElementPointerReleased;
        border.PointerCaptureLost -= OnElementPointerCaptureLost;
    }

    // ── 编辑 PDF：左栏缩略图定位 / 适应宽度 ─────────────────

    /// <summary>当前页变化（点击缩略图 / 翻页按钮）后滚动缩略图列表使其可见。</summary>
    private void OnEditorThumbSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox { SelectedItem: { } selected } listBox)
            listBox.ScrollIntoView(selected);
    }

    /// <summary>适应宽度：按中央视口宽度计算缩放系数并应用。</summary>
    private void OnEditorFitWidthClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ToolPageViewModel vm || vm.CurrentPage?.Thumbnail is null)
            return;
        var pageWidth = vm.CurrentPage.Thumbnail.Size.Width;
        var available = EditorPageScroll.Viewport.Width - 44; // 左右留白
        if (pageWidth <= 0 || available <= 0)
            return;
        vm.SetEditorZoom(available / pageWidth);
    }

    /// <summary>"适应宽度"按钮：加水印预览缩放到铺满左栏视口。</summary>
    private void OnWatermarkFitWidthClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ToolPageViewModel vm || vm.Pages.Count == 0)
            return;
        var thumbnail = vm.Pages[0].Thumbnail;
        if (thumbnail is null)
            return;
        // 缩放基准：zoom=1 时页面的显示宽度（Image 上限 430 + 卡片左右 padding 20），左右各留 22px
        var baseWidth = Math.Min(430, thumbnail.Size.Width) + 20;
        var available = WatermarkPreviewScroll.Viewport.Width - 44;
        if (baseWidth <= 0 || available <= 0)
            return;
        vm.SetWatermarkZoom(available / baseWidth);
    }
}
