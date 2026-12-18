using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using justPDF.Services;

namespace justPDF.Views.Dialogs;

/// <summary>无默认浏览器时可打开的官网链接对话框：链接可选中复制，另附一键复制按钮。</summary>
public partial class WebsiteLinkDialog : Window
{
    private string _url = string.Empty;

    public WebsiteLinkDialog()
    {
        InitializeComponent();
    }

    /// <summary>以主窗口为 owner 弹出对话框并展示链接。</summary>
    public static Task ShowAsync(string url)
    {
        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
            ?? throw new InvalidOperationException("Main window is not available.");
        var dialog = new WebsiteLinkDialog
        {
            _url = url,
        };
        dialog.UrlBox.Text = url;
        return dialog.ShowDialog(owner);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        // 打开即全选，用户可直接 Ctrl+C
        UrlBox.Focus();
        UrlBox.SelectAll();
    }

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is null)
            return;
        var item = new DataTransferItem();
        item.SetText(_url);
        var data = new DataTransfer();
        data.Add(item);
        await Clipboard.SetDataAsync(data);
        CopyButton.Content = Localizer.GetString("Settings_Copied");
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
