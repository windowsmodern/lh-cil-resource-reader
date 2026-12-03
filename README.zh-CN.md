# Longhorn.ResourceReader

[![build](https://github.com/windowsmodern/lh-cil-resource-reader/actions/workflows/build.yml/badge.svg)](https://github.com/windowsmodern/lh-cil-resource-reader/actions/workflows/build.yml)

[English](README.md) | 简体中文

一个不加载程序集、不执行 `BinaryFormatter` 的 Windows Longhorn 托管资源读取/提取器。

目标环境：

```text
Visual Studio 2015 (ToolsVersion 14.0)
C# 6.0
.NET Framework 4.0
无 NuGet 依赖
```

交付物：

```text
类库      Longhorn.ResourceReader.dll      标准化 API，可被其他项目引用
CUI       ResourceReader.Cli.exe           命令行读取/列出/提取
GUI       ResourceReader.Gui.exe           WinForms 浏览/预览/提取
ILSpy     Longhorn.ResourceReader.ILSpy.Plugin.dll
```

ILSpy 10.1/11.1 本身是 net10.0-windows，插件因此单独用 .NET 10 SDK 构建；
类库、CUI、GUI 和测试仍然全部是 VS2015 / C# 6 / .NET Framework 4.0。

它解决的是 `session-38b2d2cb` 里第一版提取器的两个问题：

```text
Cannot read resources that depend on serialization.
```

以及 4074/4093 `.g.resources` 中 Longhorn 私有的 BAML / ImageData 类型码。

## 1. 功能

* 直接解析 PE / CLI metadata，枚举 `ManifestResource`，不调用 `Assembly.Load`。
* 解析 `.resources` v1（Longhorn .NET 1.x）和 v2。
* v1 `System.IO.MemoryStream`：用内置的最小 MS-NRBF 读取器取 `_buffer`，
  不使用 `BinaryFormatter`，不实例化任何 Longhorn 类型。
* Longhorn 私有类型码：
  * `32 (0x20)` → BAML；
  * `33 (0x21)` → ImageData（PNG / ICO / BMP）。
* 提取 string / BAML / ImageData / v1 MemoryStream / byte[] / Stream / primitive。
* 同时提取不属于 `.resources` 资源集的直接嵌入资源（例如 `StickyNoteTile`
  的 `NewButtonImageID`、`MrmTile` 的 16 个直接资源）。
* 输出 `resources.csv`、`strings.tsv` 和按 key 命名的文件。
* 类库提供 `LonghornResourceReader` 门面，CUI 和 GUI 都基于同一套 API。
* GUI 用 WinForms（.NET 4.0 自带，兼容性最好）浏览树、预览字符串/图片/十六进制、批量提取。
* GUI 支持简体中文/英文，启动时按 Windows UI 语言自动选择，也可用 `--lang` 覆盖。
* GUI 已启用 DPI 感知（`app.manifest` + 显式 DPI 尺寸计算），不再依赖固定像素布局。
* GUI 右键菜单支持单节点另存为、导出资源集/程序集、复制 key/名称/路径/SHA-256，
  以及移除已打开的程序集。
* MIME 检测通过 Windows `FindMimeFromData`（URLMON）完成，并带扩展名/魔数回退。
* ILSpy 插件把每个 `*.resources` 节点替换成可读的资源清单。
* 命令行支持单文件、目录、递归目录。

## 2. 目录结构

```text
ResourceReader/
├─ ResourceReader.sln
├─ build.cmd
├─ README.md
├─ docs/
│  └─ RESOURCE_FORMAT.md          .resources / NRBF / Longhorn 类型码说明
├─ src/
│  ├─ Longhorn.ResourceReader/    类库
│  │  ├─ Api/                     LonghornResourceReader 门面
│  │  ├─ Pe/                      PE、CLI metadata、ManifestResource
│  │  ├─ Resources/               .resources v1/v2
│  │  ├─ Nrbf/                    最小 MS-NRBF + MemoryStream
│  │  ├─ Extraction/              文件命名、扩展名、CSV/TSV
│  │  └─ Util/
│  ├─ Longhorn.ResourceReader.Cli/  CUI
│  └─ Longhorn.ResourceReader.Gui/  WinForms GUI
│     ├─ app.manifest              DPI awareness (system DPI aware)
│     └─ Localization/             Strings.english.xml / Strings.chinese.xml
├─ plugin/
│  └─ Longhorn.ResourceReader.ILSpy/  ILSpy 10/11 插件（net10.0-windows）
└─ tests/
   └─ Longhorn.ResourceReader.Tests/ 自包含测试（控制台）
```

## 3. 构建

### Visual Studio 2015

打开 `ResourceReader.sln`，选择 `Release | Any CPU`，生成解决方案。

### 命令行

```bat
build.cmd
```

`build.cmd` 会：

1. 使用 `MSBuild 14.0` 重新生成整个解决方案；
2. 运行 `ResourceReader.Tests.exe`。

也可以手动：

```bat
"%ProgramFiles(x86)%\MSBuild\14.0\Bin\MSBuild.exe" ResourceReader.sln /t:Rebuild /p:Configuration=Release
tests\Longhorn.ResourceReader.Tests\bin\Release\ResourceReader.Tests.exe
```

输出：

```text
src\Longhorn.ResourceReader\bin\Release\Longhorn.ResourceReader.dll
src\Longhorn.ResourceReader.Cli\bin\Release\ResourceReader.Cli.exe
src\Longhorn.ResourceReader.Gui\bin\Release\ResourceReader.Gui.exe
tests\Longhorn.ResourceReader.Tests\bin\Release\ResourceReader.Tests.exe
```

ILSpy 插件是独立的 SDK-style 工程（ILSpy 10/11 的契约是 net10.0-windows）：

```bat
dotnet build plugin\Longhorn.ResourceReader.ILSpy\Longhorn.ResourceReader.ILSpy.csproj -c Release
```

输出：

```text
plugin\Longhorn.ResourceReader.ILSpy\bin\Release\Longhorn.ResourceReader.ILSpy.Plugin.dll
```

### GitHub Actions

`.github/workflows/build.yml` 在 `windows-2022` 上：

1. 用 NuGet 包 `Microsoft.NETFramework.ReferenceAssemblies.net40` 提供 .NET 4.0 参考程序集；
2. 用 MSBuild 构建 VS2015 解决方案并运行 9 个测试；
3. 用 .NET 10 SDK 构建 ILSpy 插件；
4. 上传库、CUI、GUI 和插件作为 artifact。

## 4. CUI 与 GUI 用法

```text
ResourceReader.Cli info    <assembly|directory> [-r]
ResourceReader.Cli list    <assembly>
ResourceReader.Cli strings <assembly|directory>... [-r] [-o <file>]
ResourceReader.Cli extract <assembly|directory>... -o <out> [-r]
                           [--no-unknown] [--no-direct] [--overwrite]
                           [--no-csv] [--no-strings]
```

示例：

```bat
ResourceReader.Cli info "F:\AI Agent WorkSpace\DeepSeek Harness\Sidebar Tiles\Files\4015 Tiles\Multimedia\MediaUXBarPart.dll"

ResourceReader.Cli list "F:\AI Agent WorkSpace\DeepSeek Harness\Sidebar Tiles\Files\4074 Tiles\Microsoft.Windows.WCPClient.dll"

ResourceReader.Cli extract "F:\AI Agent WorkSpace\DeepSeek Harness\Sidebar Tiles\Files" -o "...\TilesResources-v2" -r

ResourceReader.Cli strings "F:\AI Agent WorkSpace\DeepSeek Harness\Sidebar Tiles\Files\4015 Tiles\Multimedia\MediaUXBarPart.dll" -o strings.tsv
```

`extract` 对非托管 DLL（`imageres.dll`、`shell32.dll`、Messenger 原生 DLL）会打印
`skip ... Not a managed assembly` 并继续。

### GUI

```text
src\Longhorn.ResourceReader.Gui\bin\Release\ResourceReader.Gui.exe
```

操作流程：

1. `File → Open Assembly...` 打开一个或多个 DLL/EXE；
2. 左侧树展开 `assembly → .resources → key`，直接嵌入资源在 assembly 下单独列出；
3. 右侧显示 detail、MIME、文本预览、图片预览或十六进制；
4. `Actions → Extract All...` 选择输出目录，生成与 CUI 相同的
   `resources.csv`、`strings.tsv` 和 `files/`。

右侧树每个节点都有右键菜单：

```text
assembly      → 导出程序集... / 移除程序集 / 复制路径
resource set  → 导出资源集... / 复制名称
resource key  → 另存为... / 复制键 / 复制 SHA-256
embedded item → 另存为... / 复制名称
```

- “移除程序集”只删除当前打开项，`File → Clear` 清空全部；
- `Delete` 键也可移除当前选中节点所属的程序集；
- 单节点“另存为”会把该条目的原始字节或字符串写入用户选择的文件；
- “导出资源集”把该 `.resources` 的所有条目写到目录中；
- “导出程序集”复用 `ResourceExtractor`，生成完整输出树。

语言：

```text
默认：按 CultureInfo.CurrentUICulture 自动选择
      zh*  → 简体中文
      其他 → English
覆盖：ResourceReader.Gui.exe --lang zh-CN
      ResourceReader.Gui.exe --lang en-US
打开：ResourceReader.Gui.exe --open "path\to\assembly.dll"
```

翻译表在：

```text
Localization/Strings.english.xml
Localization/Strings.chinese.xml
```

它们是普通 XML（`<data name="..."><value>...</value></data>`），不经过
`GenerateResource`，因此 VS2015 和当前沙箱都能直接构建。

DPI：

- `app.manifest` 声明 system DPI aware；
- 所有固定尺寸通过 `DpiScale()` 计算；
- 启动窗口大小按工作区比例限制，避免 125%/150% 缩放下超出屏幕；
- 不依赖 `AutoScaleMode.Dpi` 的二次缩放。

GUI 只使用 .NET 4.0 自带的 WinForms，不引入 WPF 或第三方 UI 包。

## 5. 输出格式

```text
<out>/
├─ resources.csv
├─ strings.tsv
└─ files/
   └─ <assembly>/
      ├─ <resource set>/
      │  ├─ AlbumThumbnail.png
      │  ├─ MediaPlayer.ico
      │  └─ xaml_sidebar_outertile.baml
      └─ _embedded/
         └─ NewButtonImageID.png
```

`resources.csv`：

```text
assembly,assembly_path,resource_set,format,key,type,kind,output,bytes,sha256,mime,mime_source
```

`strings.tsv`：

```text
assembly<TAB>resource_set<TAB>key<TAB>value
```

`kind`：

```text
string / null / primitive / bytes / memorystream / baml / image / unknown
```

`output` 是相对输出根目录的路径；二进制条目带 SHA-256。
直接嵌入资源的 `resource_set` 为 `(embedded)`，`format` 为 `0`。

`mime` / `mime_source`：

```text
mime        Windows URLMON 检测到的 MIME，或扩展名/魔数回退值
mime_source windows-sniff / windows-extension / magic / resource / unknown
```

字符串资源固定为 `text/plain` + `resource`；二进制走完整的 MIME 检测。

## 6. 类库 API

推荐入口是 `Longhorn.ResourceReader.LonghornResourceReader`：

```csharp
using Longhorn.ResourceReader;
using Longhorn.ResourceReader.Extraction;
using Longhorn.ResourceReader.Pe;
using Longhorn.ResourceReader.Resources;

// 打开程序集（不加载、不执行）
AssemblyResources assembly = LonghornResourceReader.Open(path);

// 读取所有 .resources 资源集
IList<ResourceSet> sets = LonghornResourceReader.ReadResourceSets(assembly);

// 提取单个程序集
ExtractionSummary one = LonghornResourceReader.Extract(path, outputRoot);

// 提取整个目录（跳过 native DLL）
ExtractionSummary all = LonghornResourceReader.ExtractDirectory(
    inputDirectory, outputRoot, true, new ExtractionOptions());
Console.WriteLine(all.Format());
```

底层 reader 也保持 public，适合只要字节不要文件的场景：

```csharp
using Longhorn.ResourceReader.Extraction;
using Longhorn.ResourceReader.Pe;
using Longhorn.ResourceReader.Resources;

AssemblyResources assembly = PeImageReader.Read(path);
foreach (ManifestResource manifest in assembly.Resources)
{
    if (!manifest.Name.EndsWith(".resources")) continue;

    ResourceSet set = ResourceSetReader.Read(manifest.Data, manifest.Name);
    foreach (ResourceEntry entry in set.Entries)
    {
        if (entry.Kind == ResourceValueKind.String)
            Console.WriteLine(entry.Name + " = " + entry.Value);
        else if (entry.Kind == ResourceValueKind.Baml)
            File.WriteAllBytes(entry.Name + ".baml", (byte[])entry.Value);
    }
}
```

批量提取：

```csharp
var assemblies = new[] { PeImageReader.Read(path) };
ExtractionSummary summary = ResourceExtractor.Extract(
    assemblies, outputRoot, new ExtractionOptions());
Console.WriteLine(summary.Format());
```

## 7. 测试

`ResourceReader.Tests.exe` 是自包含控制台测试，不依赖测试框架：

```text
PASS v2 strings/bytes/BAML/ImageData
PASS v1 string + serialized MemoryStream
PASS NRBF MemoryStream fixture
PASS PE manifest resource on this test assembly
PASS public facade
PASS facade extraction
PASS extension detection
PASS Windows MIME detection
PASS safe file names

passed=9 failed=0
```

其中：

* v1/v2 `.resources` 由测试代码现场合成，覆盖 PADP 对齐、name table、data offset；
* NRBF 使用一个真实的 `BinaryFormatter` MemoryStream 固定字节；
* PE 测试读取测试程序集自身内嵌的 `TestPayload.txt`；
* MIME 测试实际调用 `urlmon.dll!FindMimeFromData`，验证 PNG 和 CSS 映射。

## 8. 真实语料验证

对 `Sidebar Tiles\Files` 全树运行：

```text
ResourceReader.Cli extract "...\Sidebar Tiles\Files" -o ... -r
```

结果：

```text
managed assemblies   59
resource sets        40
entries             952
strings             280
BAML                324
ImageData            82
MemoryStream        266
failures              0
files               672
```

其中 16 条是 `MrmTile` 的直接嵌入资源（`(embedded)`），其余来自 `.resources`。
245 张图片全部能被 Pillow 解码。

典型恢复项：

```text
4015 MediaUXBarPart:
  AlbumThumbnail.png   135056
  Highlight.png           934
  MediaPlayer.ico       25214
  BarPartTitle          "Windows Media Player"

4074 Microsoft.Windows.WCPClient:
  109 个 BAML（xaml/sidebar/*.baml 等）

4074 system.windows.contacts:
  29 个 ImageData（frame_back.png、contactpickerdialog.ico 等）

4074 StickyNoteTile:
  19 个字符串 + 24 个直接嵌入图片（NewButtonImageID 等）
```

## 9. 与旧流程的区别

旧流程：

```text
.NET 10 ResourceReader
  → 整组抛 Cannot read resources that depend on serialization
  → .raw.resources + raw-strings + carved 图片
```

本流程：

```text
PE/CLI metadata
  → 精确定位 .resources blob
  → 解析 v1/v2 header 与 name/data table
  → v1 MemoryStream 用 MS-NRBF 取 _buffer
  → v2 32/33 直接取 BAML/ImageData
  → 原始 key 级别的文件 + CSV/TSV
```

因此不会再有“按魔数切图”的噪声，也不会丢 BAML 的资源名。

## 10. 限制

* 只处理 managed `.resources` 和直接嵌入资源；native `PNGFILE` /
  `RT_BITMAP` / `RT_ICON` 不在范围内。
* 只处理 embedded manifest resource；linked resource / satellite assembly
  需要在外部先解析。
* v1 中除 `String` / `MemoryStream` / 常见 primitive 之外的类型会标记为
  `unknown` 并保留原始字节。
* v2 中 32/33 之外的 Longhorn 私有类型码会标记为 `unknown`。
* 不反编译 BAML；请使用 `BamlLonghorn` 的 `baml.exe xaml`。
* 4093 `MediaUXBarPart.dll` 本身没有 managed `.resources`，本工具会如实报告
  0 个资源集；需要从 4039 同名程序集、satellite 或 native 资源回退。

## 11. ILSpy 插件

工程：

```text
plugin\Longhorn.ResourceReader.ILSpy\
```

作用：在 ILSpy 的程序集树里，把每个 `*.resources` 节点替换成可读清单，
显示格式版本、条数、type table，以及每个 key 的 kind / size / string / sha256。

构建与安装：

```bat
dotnet build plugin\Longhorn.ResourceReader.ILSpy\Longhorn.ResourceReader.ILSpy.csproj -c Release
```

把 `Longhorn.ResourceReader.ILSpy.Plugin.dll` 复制到 ILSpy 安装目录的
`Plugins` 文件夹，重启 ILSpy。

说明：

* 插件编译的是 `src\Longhorn.ResourceReader` 里同一套 `ResourceSetReader` /
  NRBF 源码，不是引用 net4.0 的 DLL；
* `plugin\...\refs` 里是 ILSpy 10.1.0.8386 的契约 DLL，换 ILSpy 版本时替换
  这些引用并重新构建；
* BAML 解码不在此插件中：Longhorn BAML 用 `LonghornBaml.dll`，WPF BAML 用
  官方 `ILSpy.BamlDecompiler.Plugin`。

## 12. 格式细节

见 [docs/RESOURCE_FORMAT.md](docs/RESOURCE_FORMAT.md)。

## 13. Windows MIME 检测（`FindMimeFromData`）

实现：[MimeDetector.cs](src/Longhorn.ResourceReader/Extraction/MimeDetector.cs)

`WindowsMimeDetector` 直接 P/Invoke URLMON：

```csharp
[DllImport("urlmon.dll", CharSet = CharSet.Unicode,
           ExactSpelling = true, PreserveSig = true)]
static extern int FindMimeFromData(
    IntPtr pBC, string pwzUrl, byte[] pBuffer, int cbSize,
    string pwzMimeProposed, int dwMimeFlags,
    out IntPtr ppwzMimeOut, int dwReserved);
```

调用方式：

```csharp
MimeTypeInfo info = WindowsMimeDetector.Detect(key, data);
// info.MimeType  e.g. image/png
// info.Source    windows-sniff / windows-extension / magic
// info.Extension e.g. .png
```

必须理解的 API 细节：

1. **它是启发式嗅探器，不是文件类型数据库。**
   只对 URLMON 已知的格式有稳定结果，未知内容通常是
   `application/octet-stream`。
2. **通常只检查前 256 字节。**
   本实现只传 `min(data.Length, 256)`，不把整个大文件复制进去。
3. **`pBuffer` 与 `pwzUrl` 二选一。**
   有内容时传 buffer、`pwzUrl = NULL`；只有扩展名时传
   `pwzUrl = "file.png"` 并使用 `FMFD_URLASFILENAME`。
4. **`pwzMimeProposed` 是“无法从数据判断时”的回退值，不是强制值。**
   本实现先做纯内容嗅探，再用扩展名/魔数回退，避免扩展名污染内容判断。
5. **flags 有实际语义。**
   `FMFD_ENABLEMIMESNIFFING` 强制嗅探；
   `FMFD_RETURNUPDATEDIMGMIMES` 把旧 IE 的 `image/x-png` /
   `image/pjpeg` 规范成 `image/png` / `image/jpeg`。
6. **返回字符串是 COM task 分配的内存，必须释放。**
   成功时用 `Marshal.PtrToStringUni` 读取，然后
   `Marshal.FreeCoTaskMem(ppwzMimeOut)`；异常路径也要释放。
7. **MIME 不是安全边界。**
   它只用于预览、文件命名提示和索引；真正解析资源仍以
   `.resources` 结构、type code 和原始字节为准。
8. **有回退。**
   URLMON 不认识的格式，用扩展名（URLMON 文件名模式 → 注册表
   `Content Type` → 已知扩展名表）和魔数（PNG/JPEG/GIF/BMP/ICO/XAML）
   补足。
9. **兼容性边界。**
   `FindMimeFromData` 是 IE4 时代的 URLMON API，依赖 `urlmon.dll`；
   Server Core / 精简系统可能没有该 DLL。本实现捕获
   `DllNotFoundException` / `EntryPointNotFoundException`，仍会走扩展名/魔数回退。
10. **不是线程安全的类型判定服务。**
    每次调用独立分配输出字符串；不要缓存 `ppwzMimeOut` 指针。

因此 GUI 显示的是：

```text
MIME: image/png (Windows content sniffing)
```

而不是简单把 `.png` 当 MIME。

