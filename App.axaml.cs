using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using justPDF.Models;
using justPDF.Services;
using justPDF.ViewModels;
using justPDF.Views;
using Microsoft.Extensions.DependencyInjection;

namespace justPDF;

public partial class App : Application
{
    /// <summary>全局 DI 服务容器（页面/服务统一从该容器解析）。</summary>
    public IServiceProvider Services { get; private set; } = null!;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // 语言先于 UI 初始化；主题随设置应用（0 跟随系统 / 1 浅色 / 2 深色）
        Localizer.Instance.Initialize(AppSettings.Current.Language);
        ApplyTheme(AppSettings.Current.ThemeIndex);

        var services = new ServiceCollection();

        // ── 服务注册（合并/拆分已实现；其余工具在 PdfService 中待实现）──
        services.AddSingleton<IPdfService, PdfService>();
        services.AddSingleton<IFilePickerService, FilePickerService>();
        services.AddSingleton<AppSettings>(_ => AppSettings.Current);
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<Func<MainWindowViewModel>>(sp => () => sp.GetRequiredService<MainWindowViewModel>());

        // ── ViewModels ─────────────────────────────────────────
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<HomePageViewModel>();
        services.AddSingleton<SettingsPageViewModel>();
        services.AddTransient<Func<PdfTool, ToolPageViewModel>>(sp => tool =>
            ActivatorUtilities.CreateInstance<ToolPageViewModel>(sp, tool));

        Services = services.BuildServiceProvider();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow
            {
                DataContext = Services.GetRequiredService<MainWindowViewModel>(),
            };
            desktop.MainWindow = window;

            // 单实例：后续实例启动时把主窗口带回前台
            SingleInstanceGuard.Activated += () => Dispatcher.UIThread.Post(() =>
            {
                if (window.WindowState == WindowState.Minimized)
                    window.WindowState = WindowState.Normal;
                window.Activate();
            });
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>应用主题设置（0 跟随系统 / 1 浅色 / 2 深色），设置页与启动流程共用。</summary>
    public static void ApplyTheme(int themeIndex) =>
        (Application.Current ?? throw new InvalidOperationException("Application not initialized")).RequestedThemeVariant
            = themeIndex switch
            {
                1 => ThemeVariant.Light,
                2 => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
}
