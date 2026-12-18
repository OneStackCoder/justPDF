using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using justPDF.Models;
using justPDF.Services;

namespace justPDF.ViewModels;

/// <summary>
/// 主窗口 ViewModel：持有当前页面并负责页面导航（顶栏返回 / 工具入口均汇聚于此）。
/// </summary>
public partial class MainWindowViewModel : ViewModelBase
{
    private readonly HomePageViewModel _homePage;
    private readonly SettingsPageViewModel _settingsPage;
    private readonly Func<PdfTool, ToolPageViewModel> _toolPageFactory;

    [ObservableProperty]
    private ViewModelBase? _currentPage;

    public MainWindowViewModel(
        HomePageViewModel homePage,
        SettingsPageViewModel settingsPage,
        Func<PdfTool, ToolPageViewModel> toolPageFactory)
    {
        _homePage = homePage;
        _settingsPage = settingsPage;
        _toolPageFactory = toolPageFactory;
        CurrentPage = homePage;
    }

    /// <summary>当前是否停留在首页（用于顶栏 Logo 可见性判断）。</summary>
    public bool IsOnHomePage => CurrentPage == _homePage;

    /// <summary>首页 ViewModel（顶栏搜索框直接绑定其 SearchText，过滤逻辑不变）。</summary>
    public HomePageViewModel Home => _homePage;

    [RelayCommand]
    private void GoHome() => NavigateHome();

    [RelayCommand]
    private void GoSettings() => NavigateSettings();

    partial void OnCurrentPageChanged(ViewModelBase? value) => OnPropertyChanged(nameof(IsOnHomePage));

    /// <summary>返回首页（供 INavigationService 调用）。</summary>
    public void NavigateHome() => CurrentPage = _homePage;

    /// <summary>前往设置页（供 INavigationService 调用）。</summary>
    public void NavigateSettings() => CurrentPage = _settingsPage;

    /// <summary>由 INavigationService 调用：打开工具操作页（每次进入均创建新实例）。</summary>
    public void OpenTool(PdfTool tool) => CurrentPage = _toolPageFactory(tool);
}
