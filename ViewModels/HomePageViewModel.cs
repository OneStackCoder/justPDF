using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using justPDF.Models;
using justPDF.Services;

namespace justPDF.ViewModels;

/// <summary>首页 ViewModel：工具网格 + 搜索过滤（对标 iLovePDF 首页）。</summary>
public partial class HomePageViewModel : ViewModelBase
{
    private readonly INavigationService _navigation;

    public IReadOnlyList<PdfTool> AllTools { get; } = ToolCatalog.Tools;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<PdfTool> _filteredTools;

    public HomePageViewModel(INavigationService navigation)
    {
        _navigation = navigation;
        _filteredTools = AllTools;
    }

    /// <summary>搜索结果是否为空（空态提示可见性）。</summary>
    public bool HasNoResults => FilteredTools.Count == 0;

    partial void OnSearchTextChanged(string value)
    {
        var keyword = value?.Trim();
        FilteredTools = string.IsNullOrEmpty(keyword)
            ? AllTools
            : AllTools
                .Where(t => t.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                            || t.Description.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                            || t.Key.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                .ToList();
        OnPropertyChanged(nameof(HasNoResults));
    }

    [RelayCommand]
    private void OpenTool(PdfTool? tool)
    {
        if (tool is not null)
            _navigation.OpenTool(tool);
    }
}
