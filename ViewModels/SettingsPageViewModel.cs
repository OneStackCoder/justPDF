using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using justPDF.Services;
using justPDF.Views.Dialogs;

namespace justPDF.ViewModels;

/// <summary>设置页 ViewModel：主题 / 语言 / 输出目录与输出行为（AppSettings 持久化）。</summary>
public partial class SettingsPageViewModel : ViewModelBase
{
    private readonly IFilePickerService _filePicker;
    private readonly AppSettings _settings;

    /// <summary>主题选项（随语言刷新）。</summary>
    public IReadOnlyList<string> ThemeOptions =>
    [
        Localizer.GetString("Settings_Theme_System"),
        Localizer.GetString("Settings_Theme_Light"),
        Localizer.GetString("Settings_Theme_Dark"),
    ];

    /// <summary>语言选项（0 跟随系统 / 1 简体中文 / 2 English）。</summary>
    public IReadOnlyList<string> LanguageOptions =>
    [
        Localizer.GetString("Settings_Language_System"),
        Localizer.GetString("Settings_Language_Zh"),
        Localizer.GetString("Settings_Language_En"),
    ];

    /// <summary>当前输出目录（工具执行后文件直接写入该目录）。</summary>
    [ObservableProperty]
    private string _outputDirectory;

    /// <summary>导出完成后自动打开输出文件夹。</summary>
    [ObservableProperty]
    private bool _openOutputFolderAfterExport;

    /// <summary>覆盖已存在的输出文件（关闭时自动追加 " (n)" 编号）。</summary>
    [ObservableProperty]
    private bool _overwriteExistingOutput;

    [ObservableProperty]
    private string? _statusText;

    [ObservableProperty]
    private int _selectedThemeIndex;

    [ObservableProperty]
    private int _selectedLanguageIndex;

    public SettingsPageViewModel(IFilePickerService filePicker, AppSettings settings)
    {
        _filePicker = filePicker;
        _settings = settings;
        _outputDirectory = settings.OutputDirectory;
        _openOutputFolderAfterExport = settings.OpenOutputFolderAfterExport;
        _overwriteExistingOutput = settings.OverwriteExistingOutput;
        _selectedThemeIndex = settings.ThemeIndex;
        _selectedLanguageIndex = settings.Language switch
        {
            Localizer.Chinese => 1,
            Localizer.English => 2,
            _ => 0,
        };

        // 语言切换后刷新选项文案与状态提示
        Localizer.Instance.LanguageChanged += RefreshLocalizedTexts;
    }

    private void RefreshLocalizedTexts()
    {
        OnPropertyChanged(nameof(ThemeOptions));
        OnPropertyChanged(nameof(LanguageOptions));
    }

    /// <summary>语言应用中标志：语言切换会刷新选项集合（换 ItemsSource 实例），
    /// ComboBox 随之重算选中项并经 TwoWay 绑定回写 index，形成嵌套通知把刚设的语言切回去；此标志拦截该回写。</summary>
    private bool _languageApplying;

    /// <summary>主题应用中标志：拦截同类 ComboBox TwoWay 回写嵌套。</summary>
    private bool _themeApplying;

    partial void OnSelectedThemeIndexChanged(int value)
    {
        // 语言/主题应用期间选项集合刷新引起的回写是噪声，忽略
        if (_languageApplying || _themeApplying)
            return;

        _themeApplying = true;
        try
        {
            _settings.ThemeIndex = value;
            _settings.Save();
            App.ApplyTheme(value);
            if (SelectedThemeIndex != value)
                SelectedThemeIndex = value;
            StatusText = Localizer.Format("Settings_Status_ThemeApplied", ThemeOptions[value]);
        }
        finally
        {
            _themeApplying = false;
        }
    }

    partial void OnSelectedLanguageIndexChanged(int value)
    {
        // 语言/主题应用期间选项集合刷新引起的回写是噪声，忽略
        if (_languageApplying || _themeApplying)
            return;

        _languageApplying = true;
        try
        {
            var preference = value switch
            {
                1 => Localizer.Chinese,
                2 => Localizer.English,
                _ => Localizer.SystemLanguage,
            };
            _settings.Language = preference;
            _settings.Save();
            Localizer.Instance.SetLanguage(preference);

            // 回写可能令两个下拉的 index 错位；SetLanguage 幂等，校准不会引发二次切换
            var actual = Localizer.Instance.Language switch
            {
                Localizer.Chinese => 1,
                Localizer.English => 2,
                _ => 0,
            };
            if (SelectedLanguageIndex != actual)
                SelectedLanguageIndex = actual;
            if (SelectedThemeIndex != _settings.ThemeIndex)
                SelectedThemeIndex = _settings.ThemeIndex;

            StatusText = Localizer.Format("Settings_Status_LanguageApplied", LanguageOptions[actual]);
        }
        finally
        {
            _languageApplying = false;
        }
    }

    partial void OnOpenOutputFolderAfterExportChanged(bool value)
    {
        _settings.OpenOutputFolderAfterExport = value;
        _settings.Save();
    }

    partial void OnOverwriteExistingOutputChanged(bool value)
    {
        _settings.OverwriteExistingOutput = value;
        _settings.Save();
    }

    [RelayCommand]
    private async Task BrowseOutputDirectoryAsync()
    {
        var picked = await _filePicker.PickFolderAsync(Localizer.GetString("Picker_SelectOutputDir"), OutputDirectory);
        if (picked is null)
            return; // 用户取消

        ApplyOutputDirectory(picked);
        StatusText = Localizer.Format("Settings_Status_OutputDirUpdated", OutputDirectory);
    }

    [RelayCommand]
    private void ResetOutputDirectory()
    {
        ApplyOutputDirectory(AppSettings.DefaultOutputDirectory);
        StatusText = Localizer.Format("Settings_Status_OutputDirReset", OutputDirectory);
    }

    /// <summary>项目官网地址。</summary>
    private const string WebsiteUrl = "https://onestackcoder.github.io/justPDF_website/";

    [RelayCommand]
    private async Task OpenWebsiteAsync()
    {
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                Process.Start(new ProcessStartInfo(WebsiteUrl) { UseShellExecute = true });
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                Process.Start("open", WebsiteUrl);
            else
                Process.Start("xdg-open", WebsiteUrl);
        }
        catch (Exception)
        {
            // 无默认浏览器（如无桌面环境）：弹窗展示链接供手动复制
            await WebsiteLinkDialog.ShowAsync(WebsiteUrl);
        }
    }

    private void ApplyOutputDirectory(string directory)
    {
        OutputDirectory = directory;
        _settings.OutputDirectory = directory;
        _settings.Save();
    }
}
