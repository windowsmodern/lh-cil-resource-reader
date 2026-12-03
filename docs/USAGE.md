# CLI and GUI usage

This document covers the two end-user tools:

```text
ResourceReader.Cli.exe   CUI / batch extraction
ResourceReader.Gui.exe   WinForms browser / preview / single-node export
```

Both are built from the same `Longhorn.ResourceReader.dll` and use the same
resource parser.

## 1. Build outputs

After `build.cmd`:

```text
src\Longhorn.ResourceReader\bin\Release\Longhorn.ResourceReader.dll
src\Longhorn.ResourceReader.Cli\bin\Release\ResourceReader.Cli.exe
src\Longhorn.ResourceReader.Gui\bin\Release\ResourceReader.Gui.exe
```

The GUI copies the library beside it. If you move the GUI, keep
`Longhorn.ResourceReader.dll` in the same folder.

## 2. CUI

### 2.1 Syntax

```text
ResourceReader.Cli info    <assembly|directory> [-r]
ResourceReader.Cli list    <assembly>
ResourceReader.Cli strings <assembly|directory>... [-r] [-o <file>]
ResourceReader.Cli extract <assembly|directory>... -o <out> [-r]
                           [--no-unknown] [--no-direct] [--overwrite]
                           [--no-csv] [--no-strings]
```

`info`, `strings` and `extract` accept multiple inputs. `list` takes exactly one
assembly.

`-r` / `--recursive` walks a directory tree. Without it only the top directory is
scanned.

### 2.2 `info`

Shows a compact summary for each managed assembly:

```text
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

Native DLLs are reported as `skip: Not a managed assembly (no CLI metadata)`.
They are not failures of the resource parser.

### 2.3 `list`

Prints every resource set and every key of one assembly:

```text
ResourceReader.Cli list "C:\Longhorn\Files\Microsoft.Windows.WCPClient.dll"
```

```text
RESOURCE SET Microsoft.Windows.WCPClient.g.resources  v2  (109 entries)
  xaml/sidebar/outertile.baml      Baml    990  BAML
  ...
sets=1 entries=109 direct=0
```

For v1 MemoryStream values the `Size` column is the decoded stream length, not
the serialized BinaryFormatter payload length.

### 2.4 `strings`

Writes string resources as TSV:

```text
ResourceReader.Cli strings "C:\Longhorn\Files" -r -o strings.tsv
```

Columns:

```text
assembly    resource_set    key    value
```

Tabs and newlines inside values are flattened to spaces.

If `-o` is omitted, the TSV is written to stdout and the count goes to stderr.

### 2.5 `extract`

```text
ResourceReader.Cli extract "C:\Longhorn\Files" -o "C:\out" -r
```

Options:

| Option | Meaning |
|---|---|
| `-o`, `--out` | output root (required) |
| `-r`, `--recursive` | recurse into subdirectories |
| `--no-unknown` | do not write raw bytes for unknown value types |
| `--no-direct` | ignore direct embedded resources; only process `.resources` |
| `--overwrite` | overwrite existing files instead of adding `_1`, `_2` |
| `--no-csv` | do not write `resources.csv` |
| `--no-strings` | do not write `strings.tsv` |

Exit codes:

| Code | Meaning |
|---:|---|
| 0 | all processed assemblies passed |
| 1 | at least one assembly/resource set failed |
| 2 | usage error |

Non-managed DLLs are skipped with a message and are not counted as failures.

### 2.6 Output tree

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

`resources.csv` columns:

```text
assembly,assembly_path,resource_set,format,key,type,kind,output,bytes,sha256,mime,mime_source
```

- `format`: `1` or `2` for `.resources`; `0` for direct embedded resources.
- `kind`: `string`, `null`, `primitive`, `bytes`, `memorystream`, `baml`,
  `image`, `unknown`.
- `mime_source`: `windows-sniff`, `windows-extension`, `magic`, `resource`,
  `unknown`.
- `output` is relative to the output root.
- `sha256` is empty for strings and nulls.

### 2.7 CUI recipes

Extract only one build's tile assemblies:

```bat
ResourceReader.Cli extract "C:\Longhorn\Files\4074 Tiles" -o "C:\out\4074" -r
```

Re-extract everything and overwrite previous files:

```bat
ResourceReader.Cli extract "C:\Longhorn\Files" -o "C:\out" -r --overwrite
```

Only strings, no binary files:

```bat
ResourceReader.Cli strings "C:\Longhorn\Files" -r -o "C:\out\strings.tsv"
```

Ignore direct embedded resources to reproduce the old `.resources`-only pass:

```bat
ResourceReader.Cli extract "C:\Longhorn\Files" -o "C:\out" -r --no-direct
```

## 3. GUI

### 3.1 Launch

```text
ResourceReader.Gui.exe
ResourceReader.Gui.exe --open "C:\Longhorn\Files\Some.dll"
ResourceReader.Gui.exe --lang zh-CN
ResourceReader.Gui.exe --lang en-US
```

Language is selected at startup from `CultureInfo.CurrentUICulture`:

- `zh*` → Simplified Chinese
- everything else → English

`--lang` overrides detection for this process only.

### 3.2 Layout

```text
File / Actions / Help
Open / Extract All / hint
┌──────────────────────┬────────────────────────────────┐
│ assembly tree        │ details                         │
│  assembly            ├────────────────────────────────┤
│   .resources         │ Text / Image / Hex              │
│    key               │                                │
│   embedded resource  │                                │
└──────────────────────┴────────────────────────────────┘
status
```

The tree is built from `ManifestResource` entries. `.resources` sets are parsed
and expanded to individual keys. Resources that are embedded directly (without a
`.resources` container) appear under the assembly as `(embedded, N bytes)`.

### 3.3 Details and previews

Selecting a node shows:

- assembly: name, path, manifest count, `.resources` count, direct count
- resource set: format version, entry count, reader type, type table
- key: key, type, kind, size, MIME, MIME source, SHA-256
- embedded item: name, size, implementation, MIME, SHA-256

The preview tabs select automatically:

- strings and text-like data → Text
- PNG/ICO/BMP/GIF/JPEG → Image
- other data → Hex

### 3.4 Context menus

| Node | Items |
|---|---|
| assembly | Export Assembly..., Remove Assembly, Copy Path |
| resource set | Export Resource Set..., Copy Name |
| key | Save As..., Copy Key, Copy SHA-256 |
| embedded item | Save As..., Copy Name |

- **Save As...** writes one value. Strings are UTF-8 text; binary values keep
  their original bytes. The suggested extension comes from the resource key and
  the detected type.
- **Export Resource Set...** writes every entry of one `.resources` set into a
  chosen folder.
- **Export Assembly...** writes the full `resources.csv` / `strings.tsv` /
  `files/` tree for one assembly.
- **Remove Assembly** removes the selected assembly from the GUI only; it does
  not delete the file on disk.
- `Delete` removes the selected node's assembly; `File → Clear` removes all.

### 3.5 Language and DPI

- Translation tables: `Localization/Strings.english.xml`,
  `Localization/Strings.chinese.xml`.
- `app.manifest` declares system DPI awareness.
- Fixed dimensions are multiplied by `DpiScale()`.
- The initial window is clamped to 92% of the working area.
- Minimum size is also clamped so 125%/150% displays do not overflow.

## 4. Release archive

`package-release.ps1` creates:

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

The GitHub release zip uses the same layout.

## 5. Troubleshooting

### `Not a managed assembly (no CLI metadata)`

The file is native (`imageres.dll`, `shell32.dll`, Messenger native DLLs) or not
a PE image. Use a native PE resource tool; this project handles managed
`ManifestResource` data only.

### `.resources sets: 0`

The assembly has no managed `.resources` container. Some builds genuinely ship
without one (for example 4093 `MediaUXBarPart.dll`). Fall back to a sibling build,
a satellite assembly, or native resources.

### `MIME: application/octet-stream (unknown)`

URLMON did not recognize the content and the extension/magic fallback did not
match. The bytes are still extracted; MIME is advisory.

### GUI looks too large / clipped on a high-DPI screen

Make sure the copied `ResourceReader.Gui.exe` is the one with the embedded
`app.manifest`, and that `Longhorn.ResourceReader.dll` sits beside it. The app is
system-DPI aware, not per-monitor-v2; moving between monitors with different DPI
does not re-scale the current window.

### ILSpy plugin does not appear

Copy `Longhorn.ResourceReader.ILSpy.Plugin.dll` into the ILSpy `Plugins` folder
and restart ILSpy. The plugin is built against ILSpy 10.1; rebuild against your
ILSpy version if its loader rejects the assembly version.
