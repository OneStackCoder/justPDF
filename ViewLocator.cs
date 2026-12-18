using System;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using justPDF.ViewModels;

namespace justPDF;

/// <summary>
/// Given a view model, returns the corresponding view.
/// NativeAOT/裁剪安全：静态映射替代反射 —— 反射创建的视图类型会被裁剪器当作未引用而移除，
/// 导致发布版主界面显示 "Not Found: justPDF.Views.Pages.HomePage"。
/// 新增页面时在 Build 中登记一条映射。
/// </summary>
public class ViewLocator : IDataTemplate
{
    public Control? Build(object? param)
    {
        if (param is null)
            return null;

        return param switch
        {
            HomePageViewModel => new Views.Pages.HomePage(),
            ToolPageViewModel => new Views.Pages.ToolPage(),
            SettingsPageViewModel => new Views.Pages.SettingsPage(),
            _ => new TextBlock { Text = "Not Found: " + param.GetType().FullName }
        };
    }

    public bool Match(object? data)
    {
        return data is ViewModelBase;
    }
}
