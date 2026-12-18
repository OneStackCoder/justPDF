<p align="center">
  <img src="Assets/logo.png" width="160" alt="justPDF logo" />
</p>

# justPDF

> A free, easy-to-use PDF toolbox — one codebase, running natively on Windows, Linux & macOS

**English** | [简体中文](README.zh-CN.md)

justPDF is a modern cross-platform desktop PDF toolbox with a clean, simple interface. **All processing happens locally on your machine** — no cloud uploads, no network required, total privacy. All 16 tools on the home page are live.

## Core Features (All 16 Tools Available)

### Page Operations

| Tool | Description |
|------|-------------|
| **Merge PDF** | Combine multiple files in one click, order adjustable |
| **Split PDF** | Flexible page ranges (e.g. `1-3,5,8-10`), each segment exported as a separate file |
| **Organize Pages** | Thumbnail preview with drag & drop reordering, per-page / global rotation, page deletion, blank-page insertion, one-click restore; live position numbering with original page badges |
| **Rotate PDF** | Rotate individual pages left / right or all at once, no quality loss on repeated rotations |

### Edit & Optimize

| Tool | Description |
|------|-------------|
| **Edit PDF** | Canvas-style editor: insert text, images, rectangles and ellipses; select, drag, edit properties, delete |
| **Compress PDF** | Lossless structural optimization with instant before/after size and savings report |
| **Watermark PDF** | Text watermarks tiled across the page or as a single centered stamp, semi-transparent, with proper CJK/Latin mixed rendering |

### Security & Repair

| Tool | Description |
|------|-------------|
| **Encrypt PDF** | Password-protect PDFs (batch export as ZIP) |
| **Unlock PDF** | Remove password protection (original password required); unencrypted files are copied as-is without rewriting |
| **Repair PDF** | Two-tier recovery: structural rebuild first (preserving text and forms), falling back to per-page visual recovery for heavily damaged files |

### Format Conversion

| Tool | Description |
|------|-------------|
| **PDF to Word** | Extracts the text layer, preserving heading hierarchy, font sizes, bold and page breaks |
| **Word to PDF** | Custom layout engine: headings, tables, images, alignment, automatic pagination |
| **PDF to PPT** | One slide per page, faithful 1:1 coordinates and font sizes |
| **PDF to Excel** | One worksheet per page, smart column splitting by word gaps, font size and bold preserved |
| **PDF to JPG** | High-resolution 150 DPI page-by-page export |
| **JPG to PDF** | Multiple images into one document, page orientation adapts to each image, scaled and centered |

## More Features

- **Live page previews everywhere**: every PDF tool shows a thumbnail grid as soon as files are picked — what you see is what you get
- **Configurable output directory**: defaults to your Documents folder, changeable in Settings; name conflicts auto-numbered; optionally open the folder after export
- **Persistent settings**: output preferences are saved locally and survive restarts

## Why justPDF

- **Privacy first**: 100% local processing — your documents never leave your machine, safe even for confidential files
- **Consistent cross-platform experience**: identical features and UI on Windows, Linux and macOS; say goodbye to "good PDF tools are Windows-only"
- **Lightweight & fast**: native rendering, not a web wrapper — quick startup, low memory footprint
- **Free**: every feature is free, no membership pop-ups

## Performance: Native vs Web

Web-based tools like iLovePDF and Smallpdf (browser or Electron wrappers) must round-trip every file through "upload → cloud queue → download". justPDF computes locally from start to finish — the difference is dramatic:

| Aspect | Web Tools | justPDF |
|--------|-----------|---------|
| File transfer | Upload + download, bandwidth-bound (100 MB may take minutes both ways) | **Zero transfer** — reads and writes stay on your disk |
| Processing engine | Cloud queues, waits at peak hours | **Instant execution** — full CPU/memory for your task |
| Memory & footprint | Browser/Chromium easily hundreds of MB | Native app, lightweight and low-resource |
| Offline | Dead without network | **Fully offline** — works in airplane mode |

For large files, batch jobs and offline environments, the native approach is an order-of-magnitude experience gap.

## Cross-Platform (Honestly)

justPDF is built on [Avalonia UI](https://avaloniaui.net/) — a truly native cross-platform .NET UI framework:

- One C# + XAML codebase renders natively on **Windows**, **Linux** and **macOS**
- No Wine / Electron / web wrappers, no bundled browser-engine bloat
- The PDF engines are fully cross-platform too — merging is just as fast on Linux as on Windows
- Whether you're a Windows office worker, a Linux developer or a macOS user, you get a first-class experience
- System requirements: **Windows 10 version 1803+** (April 2018 Update) x64 · Linux x64 · macOS on Apple Silicon

## Architecture: Two Complementary Engines

![justPDF engine architecture](docs/architecture.svg)

Every tool walks both paths at once: **PDFium** (Chrome's built-in renderer) rasterizes pages into bitmaps for thumbnails, live previews and JPG export, while **PDFsharp** manipulates the PDF object model — merging, splitting, rotating, watermarking and editing are lossless structural operations that keep text selectable and searchable. Rendering pages back into PDFs would destroy the text layer, and a renderer alone cannot write PDFs — which is why neither engine can replace the other.

Two specialists fill the remaining roles: **PdfPig** extracts the text layer for Word / PPT / Excel conversion, and **iTextSharp** handles encryption and repair rebuilds.

## Quick Start

Prerequisite: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (Windows, Linux or macOS)

```bash
git clone <repo-url>
cd justPDF
dotnet run
```

No other external dependencies required.

## Project Structure

```
justPDF/
├── App.axaml            # Global styles + DI assembly
├── Assets/              # App icon & brand logo (ico / png / svg)
├── Models/              # Tool catalog (16 tools), file / page / editor models
├── Services/            # PdfService (page ops / security / repair / conversion), font resolution, settings, file dialogs
├── ViewModels/          # Home / Tool / Settings page ViewModels
└── Views/Pages/         # Home grid, tool pages, settings page
```

## Roadmap

- [x] All 16 tools live (page operations / editing / security / repair / format conversion)
- [x] Live page previews + configurable output directory
- [ ] Theme switching (light / dark)
- [ ] Multi-language UI (Chinese / English)
