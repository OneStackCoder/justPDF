# AGENTS.md

本文件面向在该仓库中工作的 AI 编码代理。修改代码前请先阅读，尤其是「关键约定」一节。

## 项目概览

justPDF 是一个跨平台桌面 PDF 工具箱（16 个工具：合并、拆分、排序、旋转、压缩、水印、编辑、加密、解锁、修复、PDF↔Word/PPT/Excel/JPG）。所有处理均在本地完成，不联网、不上传。

- 技术栈：.NET 10（`net10.0`）、Avalonia 12.1.4（Fluent 主题）、CommunityToolkit.Mvvm、Microsoft.Extensions.DependencyInjection
- 平台：Windows 10 1803+ / Linux x64 / macOS（Apple Silicon）；单实例运行（`SingleInstanceGuard`）
- Debug 构建启用 Avalonia 开发者工具，Release 不包含；发布走 NativeAOT 单文件

## 常用命令

```bash
dotnet run          # 本地运行
dotnet build        # 构建；提交前必须通过（无错误）
dotnet build -c Release
```

发布（与 CI 一致，`-r` 替换为目标平台）：

```bash
dotnet publish justPDF.csproj -c Release -r win-x64 -p:PublishAot=true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:StripSymbols=true -o publish
```

- 仓库没有测试项目、没有 `.editorconfig`。验证方式：`dotnet build` 无错误 + 手动运行受影响工具，检查输入、预览、导出结果。
- CI 在发布 GitHub Release 时触发（[.github/workflows/release.yml](file:///d:/justPDF/.github/workflows/release.yml)），生成 Windows/Linux/macOS NativeAOT 产物并镜像到 `justPDF_website`。

## 目录结构

| 路径 | 职责 |
|------|------|
| [App.axaml](file:///d:/justPDF/App.axaml) | 全局样式、`Brush.*` 语义色板（Light/Dark 两套 ThemeDictionaries） |
| [App.axaml.cs](file:///d:/justPDF/App.axaml.cs) | DI 容器注册、语言与主题启动初始化 |
| [Program.cs](file:///d:/justPDF/Program.cs) | 入口：Windows 版本门禁、单实例、Linux 输入法环境变量 |
| [Models/](file:///d:/justPDF/Models) | 工具目录（16 个工具）、文件 / 页面 / 编辑器模型 |
| [Services/](file:///d:/justPDF/Services) | `PdfService`（页面操作/安全/修复/转换）、`Localizer`、`AppSettings`、字体解析、文件选择 |
| [ViewModels/](file:///d:/justPDF/ViewModels) | 首页 / 工具页 / 设置页 ViewModel |
| [Views/](file:///d:/justPDF/Views) | 主窗口、各页面、`WatermarkOverlay` 自绘控件 |

注意：`ViewModels/ToolPageViewModel.cs`（约 112 KB）与 `Views/Pages/ToolPage.axaml`（约 165 KB）是单体大文件，优先用搜索定位，不要整文件通读。

## 处理引擎分工

| 引擎 | 用途 |
|------|------|
| PDFsharp | 文档对象模型：合并、拆分、排序、旋转、水印、编辑、压缩（保持文本层可选中） |
| PDFtoImage（PDFium） | 页面栅格化：缩略图、预览、JPG 导出、渲染重建 |
| PdfPig | 文本层提取：PDF → Word / PPT / Excel |
| iTextSharp | 加密 / 解锁 / 结构重建修复 |
| ClosedXML + DocumentFormat.OpenXml | Excel、Word 文档读写 |
| ShapeCrawler | PPT 生成（仅文本型） |

原则：结构类操作不要改成「渲染成图片再写 PDF」，会丢失文本层；需要位图时才走 PDFium。

## 关键约定（必读）

### 1. 所有用户可见文案必须本地化

- 文案唯一来源是 [Localizer.cs](file:///d:/justPDF/Services/Localizer.cs) 的 `Strings` 表；键名按 `App_ / Nav_ / Home_ / Tool_ / Settings_ / Status_` 前缀分组。
- 新增键必须同时提供 zh-CN 与 en 两种文案，不允许只补一种。
- XAML 引用：`{Binding [Key], Source={x:Static services:Localizer.Instance}}`；C# 引用：`Localizer.GetString("Key")` 或 `Localizer.Format("Key", args)`。
- 依赖语言的 ViewModel 计算属性需在 `Localizer.LanguageChanged` 后刷新（参考现有 `ToolPageViewModel`）。
- 索引器刷新通知的属性名必须是 `"Item"`，不能使用 WPF 风格的 `"Item[]"`，否则 Avalonia 绑定不刷新。

### 2. 主题颜色只能使用语义画刷

- 颜色定义在 `App.axaml` 的 `ThemeDictionaries` 中（`Brush.WindowBackground`、`Brush.TextPrimary` 等）；新增颜色必须在 Light 与 Dark 两个字典同时添加。
- XAML 中一律用 `DynamicResource` 引用 `Brush.*`，禁止硬编码颜色字面量。
- 主题索引：0 跟随系统 / 1 浅色 / 2 深色，统一经 `App.ApplyTheme` 应用。

### 3. 设置持久化

- [AppSettings.cs](file:///d:/justPDF/Services/AppSettings.cs) 的 `AppSettings.Current` 为进程内单例；修改属性后调用 `Save()`。
- 落盘路径：Windows `%APPDATA%\justPDF\settings.json`，Linux/macOS 对应的 ApplicationData 目录；序列化走源生成上下文，保持 NativeAOT 兼容。
- 读写失败必须静默回退默认值，不能让启动崩溃；snap 沙箱下 XDG 目录为空的兜底逻辑不要删。

### 4. PDF 渲染参数

- 每个 PDFium 渲染入口都必须显式设置 `RenderOptions.WithAnnotations = true` 与 `WithFormFill = true`，否则注释、高亮、签名、表单内容会丢失（参考 [PdfService.cs](file:///d:/justPDF/Services/PdfService.cs#L259-L266) 等四处）。
- 渲染统一走 `PdfService`，不要在 ViewModel 中直接调用 PDFtoImage/SkiaSharp。
- `SkiaSharp` 与 `SkiaSharp.NativeAssets.Linux` 必须保持完全相同的版本，否则 PDFium 会因原生库版本不匹配而崩溃。

### 5. 布局

- 横向 `StackPanel` 内的文本无法获得受限宽度，`TextWrapping="Wrap"` 不生效；需要换行的文本放入 `Grid`（`Auto` + `*`）分栏。
- 工具页布局集中在 [ToolPage.axaml](file:///d:/justPDF/Views/Pages/ToolPage.axaml)，通过 `ToolPageViewModel` 的 `Needs*` 布尔属性切换工作区；不要为单个工具新建页面。

### 6. MVVM 边界

- 业务逻辑放 `ViewModels/ToolPageViewModel.cs` 或 `Services/PdfService*.cs`；code-behind 只放纯视图交互（指针、焦点、Flyout 收起、快捷键兜底）。
- 服务经构造函数注入；新增服务在 `App.OnFrameworkInitializationCompleted` 的 `ServiceCollection` 中注册，并优先面向接口编程。
- 属性用 `[ObservableProperty]`，命令用 `[RelayCommand]`（CommunityToolkit.Mvvm）。

### 7. 新增或修改工具的完整链路

1. [ToolCatalog.cs](file:///d:/justPDF/Models/ToolCatalog.cs)：工具定义（Key、分类、品牌色、图标）
2. `Localizer`：补 `Tool_<key>_Title` / `Tool_<key>_Desc` 及该工具所有界面文案（中英双语）
3. `ToolPageViewModel`：`Needs*` 工作区判定、状态文案、执行命令与参数校验
4. `ToolPage.axaml`：对应工作区布局，复用现有卡片 / 网格 / 提示条样式
5. `IPdfService` + `PdfService`：底层操作实现（`PdfService.Conversion.cs` 放格式转换）
6. 编译并手动运行该工具，验证文件选择、预览、导出与输出目录行为

### 8. 代码风格

- 注释与文案沿用简体中文；公共类型/方法写 XML 文档注释，解释「为什么」而非逐行翻译代码。
- 保持现有文件组织，不为一次性逻辑新增抽象层或工具类。
- 不提交 `bin/`、`obj/`、`publish/` 等构建产物。

## 平台注意事项

- Windows 入口有最低版本门禁（1803 / build 17134），低于该版本弹 MessageBox 直接退出。
- Linux 启动时为缺失 `XMODIFIERS` 的会话自动补 fcitx/ibus 环境变量，必须在 Avalonia 初始化前完成。
- 输出文件默认保存到「文档」目录（可配置）；`OverwriteExistingOutput` 关闭时已存在文件自动追加 ` (n)` 编号，新增导出逻辑需沿用该行为。
