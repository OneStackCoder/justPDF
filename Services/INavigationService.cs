using justPDF.Models;
using justPDF.ViewModels;

namespace justPDF.Services;

/// <summary>页面导航服务：供各 ViewModel 请求跳转，解耦页面之间的依赖。</summary>
public interface INavigationService
{
    /// <summary>返回首页（工具网格）。</summary>
    void GoHome();

    /// <summary>前往设置页。</summary>
    void GoSettings();

    /// <summary>打开指定工具的操作页。</summary>
    void OpenTool(PdfTool tool);
}

/// <summary>INavigationService 的默认实现：持有主窗口 ViewModel 并切换当前页（延迟解析以打破循环依赖）。</summary>
public sealed class NavigationService(Func<MainWindowViewModel> main) : INavigationService
{
    public void GoHome() => main().NavigateHome();

    public void GoSettings() => main().NavigateSettings();

    public void OpenTool(PdfTool tool) => main().OpenTool(tool);
}
