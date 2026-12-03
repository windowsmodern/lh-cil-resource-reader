# CLI 和 GUI 详细用法

本项目的两个终端工具：

```text
ResourceReader.Cli.exe   CUI / 批处理
ResourceReader.Gui.exe   WinForms 浏览 / 预览 / 单节点导出
```

两者都引用同一个 `Longhorn.ResourceReader.dll`，使用同一套 `.resources` 解析器。

## 1. 构建产物

执行 `build.cmd` 后：

```text
src\Longhorn.ResourceReader\bin\Release\Longhorn.ResourceReader.dll
src\Longhorn.ResourceReader.Cli\bin\Release\ResourceReader.Cli.exe
src\Longhorn.ResourceReader.Gui\bin\Release\ResourceReader.Gui.exe
```

GUI 输出目录会同时复制 `Longhorn.ResourceReader.dll`。移动 GUI 时必须把 DLL
放在同一目录。

## 2. CUI

### 2.1 语法

```text
ResourceReader.Cli info    <assembly|directory> [-r]
ResourceReader.Cli list    <assembly>
ResourceReader.Cli strings <assembly|directory>... [-r] [-o <file>]
ResourceReader.Cli extract <assembly|directory>... -o <out> [-r]
                           [--no-unknown] [--no-direct] [--overwrite]
                           [--no-csv] [--no-strings]
```

`info`、`strings`、`extract` 支持多个输入；`list` 只接受一个程序集。

`-r` / `--recursive` 递归扫描目录，未指定时只扫描顶层。

### 2.2 `info`

```bat
ResourceReader.Cli info "C:\Longhorn\Files\MediaUXBarPart.dll"
```

```text
C:\\Longhorn\\Files\\MediaUXBarPart.dll
  assembly: MediaUXBarPart
  manifest resources: 1
  .resources sets: 1
  resource entries: 113
  direct embedded resources: 0
```

native DLL 会显示 `skip: Not a managed assembly (no CLI metadata)`，这是跳过，
不是解析失败。

### 2.3 `list`

```bat
ResourceReader.Cli list "C:\Longhorn\Files\Microsoft.Windows.WCPClient.dll"
```

```text
RESOURCE SET Microsoft.Windows.WCPClient.g.resources  v2  (109 entries)
  xaml/sidebar/outertile.baml      Baml    990  BAML
  ...
sets=1 entries=109 direct=0
```

v1 `MemoryStream` 的 Size 是解码后的流长度，不是 BinaryFormatter 载荷长度。

### 2.4 `strings`

```bat
ResourceReader.Cli strings "C:\Longhorn\Files" -r -o strings.tsv
```

输出 TSV：

```text
assembly    resource_set    key    value
```

值中的 Tab/换行会替换为空格。未指定 `-o` 时写到 stdout，计数写到 stderr。

### 2.5 `extract`

```bat
ResourceReader.Cli extract "C:\Longhorn\Files" -o "C:\out" -r
```

选项：

| 选项 | 作用 |
|---|---|
| `-o`, `--out` | 输出根目录（必需） |
| `-r`, `--recursive` | 递归子目录 |
| `--no-unknown` | 不写 unknown 类型的原始字节 |
| `--no-direct` | 忽略直接嵌入资源，只处理 `.resources` |
| `--overwrite` | 覆盖同名文件，不追加 `_1`、`_2` |
| `--no-csv` | 不写 `resources.csv` |
| `--no-strings` | 不写 `strings.tsv` |

退出码：

| 代码 | 含义 |
|---:|---|
| 0 | 所有处理的程序集成功 |
| 1 | 至少一个程序集/资源集失败 |
| 2 | 参数错误 |

非托管 DLL 只跳过并提示，不计入失败。

### 2.6 输出目录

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

`resources.csv` 列：

```text
assembly,assembly_path,resource_set,format,key,type,kind,output,bytes,sha256,mime,mime_source
```

- `format`：`.resources` 为 `1`/`2`；直接嵌入资源为 `0`。
- `kind`：`string`、`null`、`primitive`、`bytes`、`memorystream`、`baml`、
  `image`、`unknown`。
- `mime_source`：`windows-sniff`、`windows-extension`、`magic`、`resource`、
  `unknown`。
- `output` 相对输出根目录。
- 字符串和 null 的 `sha256` 为空。

### 2.7 常用命令

只提取 4074 的磁贴程序集：

```bat
ResourceReader.Cli extract "C:\Longhorn\Files\4074 Tiles" -o "C:\out\4074" -r
```

覆盖旧输出重新提取：

```bat
ResourceReader.Cli extract "C:\Longhorn\Files" -o "C:\out" -r --overwrite
```

只要字符串：

```bat
ResourceReader.Cli strings "C:\Longhorn\Files" -r -o "C:\out\strings.tsv"
```

复现旧版“只处理 `.resources`”的结果：

```bat
ResourceReader.Cli extract "C:\Longhorn\Files" -o "C:\out" -r --no-direct
```

## 3. GUI

### 3.1 启动

```text
ResourceReader.Gui.exe
ResourceReader.Gui.exe --open "C:\Longhorn\Files\Some.dll"
ResourceReader.Gui.exe --lang zh-CN
ResourceReader.Gui.exe --lang en-US
```

启动时按 `CultureInfo.CurrentUICulture` 自动选择：

- `zh*` → 简体中文
- 其他 → English

`--lang` 只对当前进程生效。

### 3.2 布局

```text
文件 / 操作 / 帮助
打开 / 全部提取 / 提示
┌──────────────────────┬────────────────────────────────┐
│ 程序集树             │ 详情                            │
│  assembly            ├────────────────────────────────┤
│   .resources         │ 文本 / 图像 / 十六进制          │
│    key               │                                │
│   直接嵌入资源       │                                │
└──────────────────────┴────────────────────────────────┘
状态栏
```

树由 `ManifestResource` 构建。`.resources` 会解析并展开成 key；不属于
`.resources` 的直接嵌入资源以 `（嵌入，N 字节）` 显示在程序集下。

### 3.3 详情与预览

选中节点后显示：

- 程序集：名称、路径、清单资源数、`.resources` 数、直接嵌入数
- 资源集：格式版本、条目数、读取器、类型表
- key：键、类型、种类、大小、MIME、MIME 来源、SHA-256
- 直接嵌入项：名称、大小、实现方式、MIME、SHA-256

预览 Tab 自动切换：

- 字符串/文本 → 文本
- PNG/ICO/BMP/GIF/JPEG → 图像
- 其他 → 十六进制

### 3.4 右键菜单

| 节点 | 菜单 |
|---|---|
| 程序集 | 导出程序集... / 移除程序集 / 复制路径 |
| 资源集 | 导出资源集... / 复制名称 |
| key | 另存为... / 复制键 / 复制 SHA-256 |
| 直接嵌入项 | 另存为... / 复制名称 |

- **另存为...**：保存单个值。字符串按 UTF-8 文本保存，二进制保存原始字节；
  默认扩展名来自 key 和检测到的类型。
- **导出资源集...**：把一个 `.resources` 的所有条目写到目录。
- **导出程序集...**：为一个程序集生成完整 `resources.csv` / `strings.tsv` /
  `files/` 树。
- **移除程序集**：只从 GUI 中移除，不删除磁盘文件。
- `Delete` 移除当前节点所属程序集；`文件 → 清除` 清空全部。

### 3.5 语言与 DPI

- 翻译表：`Localization/Strings.english.xml`、`Strings.chinese.xml`
- `app.manifest` 声明 system DPI aware
- 固定尺寸乘以 `DpiScale()`
- 初始窗口限制为工作区的 92%
- 最小尺寸也按工作区限制，避免 125%/150% 下超出屏幕

## 4. 发布压缩包

`package-release.ps1` 生成：

```text
lh-cil-resource-reader-<version>/
├─ bin/
│  ├─ Longhorn.ResourceReader.dll
│  ├─ ResourceReader.Cli.exe
│  └─ ResourceReader.Gui.exe
├─ ilspy-plugin/
│  └─ Longhorn.ResourceReader.ILSpy.Plugin.dll
├─ docs/
│  ├─ USAGE.md
│  ├─ USAGE.zh-CN.md
│  └─ RESOURCE_FORMAT.md
├─ README.md
└─ README.zh-CN.md
```

GitHub Release 使用同样的压缩包结构。

## 5. 常见问题

### `Not a managed assembly (no CLI metadata)`

文件是 native DLL（`imageres.dll`、`shell32.dll`、Messenger 原生 DLL）或不是
PE 文件。本工具只处理托管 `ManifestResource`。

### `.resources sets: 0`

程序集没有托管 `.resources`。有些构建确实如此（例如 4093
`MediaUXBarPart.dll`）。需要回退到同名旧构建、satellite assembly 或 native
资源。

### `MIME: application/octet-stream (unknown)`

URLMON 没识别出内容，扩展名/魔数回退也未命中。字节仍会提取；MIME 仅供参考。

### 高 DPI 下 GUI 过大或截断

确认使用的是内嵌 `app.manifest` 的 `ResourceReader.Gui.exe`，并且
`Longhorn.ResourceReader.dll` 在同一目录。当前是 system-DPI aware，不是
per-monitor-v2；跨不同 DPI 显示器移动窗口不会重新缩放当前窗口。

### ILSpy 插件不显示

把 `Longhorn.ResourceReader.ILSpy.Plugin.dll` 复制到 ILSpy 的 `Plugins`
目录并重启。插件按 ILSpy 10.1 构建；如果 loader 拒绝程序集版本，请用目标
ILSpy 的 DLL 重新构建。
