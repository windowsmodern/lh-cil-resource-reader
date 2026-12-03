# Longhorn.ResourceReader

[![build](https://github.com/windowsmodern/lh-cil-resource-reader/actions/workflows/build.yml/badge.svg)](https://github.com/windowsmodern/lh-cil-resource-reader/actions/workflows/build.yml)

[English](README.md) | [简体中文](README.zh-CN.md)

A managed-resource reader/extractor for Windows Longhorn (pre-Vista) class libraries.
It reads `.resources` v1/v2 and Longhorn's private BAML/ImageData type codes without
loading the assembly or executing `BinaryFormatter`.

## Deliverables

| Component | Output | Target |
|---|---|---|
| Class library | `Longhorn.ResourceReader.dll` | .NET Framework 4.0 |
| CUI | `ResourceReader.Cli.exe` | .NET Framework 4.0 |
| GUI | `ResourceReader.Gui.exe` | .NET Framework 4.0, WinForms |
| ILSpy plugin | `Longhorn.ResourceReader.ILSpy.Plugin.dll` | net10.0-windows, ILSpy 10/11 |

The VS2015 solution (`ResourceReader.sln`) uses:

```text
Visual Studio 2015 (ToolsVersion 14.0)
C# 6.0
.NET Framework 4.0
```

The ILSpy plugin is a separate SDK-style project because ILSpy 10/11 contracts
target `net10.0-windows` and cannot reference a net4.0 assembly.

## Build

### Visual Studio 2015

Open `ResourceReader.sln`, choose `Release | Any CPU`, build.

### Command line (local)

```bat
build.cmd
```

This builds the solution with MSBuild 14 and runs all tests.

```text
src\Longhorn.ResourceReader\bin\Release\Longhorn.ResourceReader.dll
src\Longhorn.ResourceReader.Cli\bin\Release\ResourceReader.Cli.exe
src\Longhorn.ResourceReader.Gui\bin\Release\ResourceReader.Gui.exe
tests\Longhorn.ResourceReader.Tests\bin\Release\ResourceReader.Tests.exe
```

### ILSpy plugin

```bat
plugin\Longhorn.ResourceReader.ILSpy\build-plugin.cmd
```

Requires the .NET 10 SDK. Output:

```text
plugin\Longhorn.ResourceReader.ILSpy\bin\Release\Longhorn.ResourceReader.ILSpy.Plugin.dll
```

Copy the plugin DLL into the `Plugins` folder of an ILSpy installation and
restart ILSpy.

## CUI quick start

```bat
ResourceReader.Cli info    <assembly|directory> [-r]
ResourceReader.Cli list    <assembly>
ResourceReader.Cli strings <assembly|directory>... [-r] [-o <file>]
ResourceReader.Cli extract <assembly|directory>... -o <out> [-r]
                           [--no-unknown] [--no-direct] [--overwrite]
                           [--no-csv] [--no-strings]
```

Examples:

```bat
ResourceReader.Cli info "C:\Longhorn\Files\MediaUXBarPart.dll"
ResourceReader.Cli list "C:\Longhorn\Files\Microsoft.Windows.WCPClient.dll"
ResourceReader.Cli extract "C:\Longhorn\Files" -o "C:\out" -r
ResourceReader.Cli strings "C:\Longhorn\Files" -r -o strings.tsv
```

The CUI skips native DLLs (`imageres.dll`, `shell32.dll`, Messenger binaries)
with `Not a managed assembly (no CLI metadata)` and continues.

See [docs/USAGE.md](docs/USAGE.md) for every command, option, exit code and
output column.

## GUI quick start

```text
src\Longhorn.ResourceReader.Gui\bin\Release\ResourceReader.Gui.exe
```

- `File → Open Assembly...` (multi-select supported)
- Tree: `assembly → .resources → key`; direct embedded resources appear under
  the assembly.
- Right pane: details, MIME, text/image/hex preview.
- Right-click menus:
  - assembly: Export Assembly / Remove Assembly / Copy Path
  - resource set: Export Resource Set / Copy Name
  - key: Save As / Copy Key / Copy SHA-256
  - embedded item: Save As / Copy Name
- `Delete` removes the selected assembly; `File → Clear` removes all.
- `Actions → Extract All...` writes the same output tree as the CUI.

Language is detected from `CultureInfo.CurrentUICulture` at startup
(`zh*` → Simplified Chinese, everything else → English) and can be overridden:

```bat
ResourceReader.Gui.exe --lang zh-CN
ResourceReader.Gui.exe --lang en-US
ResourceReader.Gui.exe --open "C:\Longhorn\Files\Some.dll"
```

The GUI is system-DPI aware (`app.manifest`) and computes fixed dimensions from
the current DPI. All UI strings live in `Localization/Strings.english.xml` and
`Localization/Strings.chinese.xml`.

## Library API

```csharp
using Longhorn.ResourceReader;
using Longhorn.ResourceReader.Extraction;
using Longhorn.ResourceReader.Pe;
using Longhorn.ResourceReader.Resources;

AssemblyResources assembly = LonghornResourceReader.Open(path);
IList<ResourceSet> sets = LonghornResourceReader.ReadResourceSets(assembly);

ExtractionSummary summary = LonghornResourceReader.Extract(
    path, outputRoot, new ExtractionOptions());
```

Lower-level readers are public:

```csharp
AssemblyResources assembly = PeImageReader.Read(path);
foreach (ManifestResource manifest in assembly.Resources)
{
    if (!manifest.Name.EndsWith(".resources")) continue;
    ResourceSet set = ResourceSetReader.Read(manifest.Data, manifest.Name);
    foreach (ResourceEntry entry in set.Entries)
    {
        if (entry.Kind == ResourceValueKind.String)
            Console.WriteLine(entry.Name + " = " + entry.Value);
    }
}
```

## Supported resource formats

- PE/CLI metadata reader: `ManifestResource`, `#~`/`#-`, `#Strings`; never
  `Assembly.Load`.
- `.resources` v1 (Longhorn .NET 1.x) and v2.
- v1 `System.IO.MemoryStream` via a small non-executing MS-NRBF reader.
- Longhorn private v2 type codes:
  - `32 (0x20)`: BAML (`int32 length` + bytes)
  - `33 (0x21)`: ImageData (`int32 length` + PNG/ICO/BMP)
- Direct embedded manifest resources (for example `StickyNoteTile` button PNGs).
- Strings, primitives, byte arrays, streams, BAML, ImageData.

The output index is `resources.csv`:

```text
assembly,assembly_path,resource_set,format,key,type,kind,output,bytes,sha256,mime,mime_source
```

plus `strings.tsv` and `files/<assembly>/<resource set>/...`.

## MIME detection

`WindowsMimeDetector` calls URLMON's `FindMimeFromData`:

```csharp
MimeTypeInfo info = WindowsMimeDetector.Detect(key, data);
// info.MimeType, info.Source, info.Extension
```

Important API properties:

- heuristic sniffing, not a complete file-type database;
- typically the first 256 bytes are significant;
- `pBuffer` or `pwzUrl` is used, not both;
- `pwzMimeProposed` is only a fallback;
- `FMFD_ENABLEMIMESNIFFING` and `FMFD_RETURNUPDATEDIMGMIMES` are used;
- `ppwzMimeOut` is COM-task allocated and freed with `Marshal.FreeCoTaskMem`;
- unknown data may still be `application/octet-stream`;
- extension and magic-byte fallbacks are applied when URLMON has no answer.

`mime_source` records `windows-sniff`, `windows-extension`, `magic`, `resource`
or `unknown`.

## Tests and CI

Local:

```bat
build.cmd
```

Result:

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

GitHub Actions (`.github/workflows/build.yml`) runs on `windows-2022`:

1. restores `Microsoft.NETFramework.ReferenceAssemblies.net40` (VS2015 itself is
   not available on hosted runners);
2. builds the VS2015 solution with MSBuild;
3. runs all tests;
4. builds the ILSpy plugin with .NET 10;
5. uploads the library, CUI, GUI, plugin and release zip.

Tag builds (`v*`) also create a GitHub Release with a zip that contains the
binaries and the usage documentation.

## Repository layout

```text
ResourceReader.sln
build.cmd
README.md / README.zh-CN.md
docs/
  USAGE.md / USAGE.zh-CN.md
  RESOURCE_FORMAT.md
src/
  Longhorn.ResourceReader/
  Longhorn.ResourceReader.Cli/
  Longhorn.ResourceReader.Gui/
plugin/
  Longhorn.ResourceReader.ILSpy/
tests/
  Longhorn.ResourceReader.Tests/
```

## Limitations

- Managed resources only; native `PNGFILE`/`RT_BITMAP`/`RT_ICON` are out of scope.
- Embedded manifest resources only; linked resources and satellite assemblies
  need external resolution.
- v1 types other than String/MemoryStream/common primitives are kept as raw bytes
  and marked `unknown`.
- BAML is extracted as `.baml`; use `LonghornBaml` or `baml.exe` to decompile it.
- 4093 `MediaUXBarPart.dll` genuinely has no managed `.resources`; fall back to
  4039 or native resources.

## Documentation

- [CLI and GUI usage](docs/USAGE.md)
- [CLI 和 GUI 用法](docs/USAGE.zh-CN.md)
- [Resource format notes](docs/RESOURCE_FORMAT.md)
- [中文 README](README.zh-CN.md)
