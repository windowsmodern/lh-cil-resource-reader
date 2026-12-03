# Longhorn.ResourceReader.ILSpy

An ILSpy resource-node plugin for Longhorn/.NET `.resources` containers.

When an assembly is expanded in ILSpy, every `*.resources` node is replaced by a
`LonghornResourceSetNode`. Opening it renders a parsed listing in the text view:

```text
Longhorn/.NET .resources  v1
Entries: 25
Reader: System.Resources.ResourceReader, mscorlib
Resource set: System.Resources.RuntimeResourceSet, mscorlib, Version=1.2.3300.0...

KIND          SIZE  KEY / VALUE
String            12  FastForward_ToolTip
                         Skip forward
MemoryStream  135056  AlbumThumbnail.png
                         System.IO.MemoryStream...  sha256=...
```

## Why this is a separate project

ILSpy 10.1/11.1 target **net10.0-windows**. A net10 assembly cannot reference the
main `Longhorn.ResourceReader` library, which targets .NET Framework 4.0.

The plugin therefore compiles the resource/NRBF source files directly:

```text
..\..\src\Longhorn.ResourceReader\Resources\ResourceSet.cs
..\..\src\Longhorn.ResourceReader\Resources\ResourceSetReader.cs
..\..\src\Longhorn.ResourceReader\Nrbf\*.cs
..\..\src\Longhorn.ResourceReader\Util\ByteReader.cs
```

This is the same source the CUI, GUI and net4.0 library use. There is no second
parser to drift.

The main solution remains VS2015 / C# 6 / .NET 4.0. This plugin is built with
the .NET 10 SDK and is not part of `ResourceReader.sln`.

## Build

The `refs` folder contains the ILSpy 10.1.0.8386 contracts used for compilation:

```text
ILSpy.dll
ICSharpCode.ILSpyX.dll
ICSharpCode.Decompiler.dll
ICSharpCode.AvalonEdit.dll
System.Composition.AttributedModel.dll
TomsToolbox*.dll
```

Build:

```bat
dotnet build Longhorn.ResourceReader.ILSpy.csproj -c Release
```

Output:

```text
bin\Release\Longhorn.ResourceReader.ILSpy.Plugin.dll
```

To build against another ILSpy installation, override `ILSpyDir`:

```bat
dotnet build Longhorn.ResourceReader.ILSpy.csproj -c Release ^
    -p:ILSpyDir="C:\Tools\ILSpy"
```

`ILSpyDir` must contain `ILSpy.dll`, `ICSharpCode.ILSpyX.dll`,
`ICSharpCode.Decompiler.dll`, `ICSharpCode.AvalonEdit.dll`,
`System.Composition.AttributedModel.dll` and the `TomsToolbox*.dll` files.

## Install

Create a `Plugins` folder next to `ILSpy.exe` if it does not exist, then copy:

```text
Longhorn.ResourceReader.ILSpy.Plugin.dll
```

into it and restart ILSpy.

The plugin references ILSpy's own assemblies with `Private=false`; they are
resolved from the ILSpy installation, not copied into `Plugins`.

## Discovery check

Built against ILSpy 10.1.0.8386, the assembly was passed through ILSpy's own
composition binding (`TomsToolbox.Composition.MicrosoftExtensions.BindExports`).
The container resolves exactly one factory:

```text
factories=1
Longhorn.ResourceReader.ILSpy.LonghornResourceNodeFactory
```

That is the same MEF discovery path ILSpy uses for the shipped BAML plugin.

## Compatibility

* Built against ILSpy **10.1.0.8386** (net10.0-windows).
* ILSpy 11.1 uses the same `IResourceNodeFactory` / `ResourceEntryNode` shape;
  rebuild against its DLLs if the assembly version is enforced by your loader.
* The plugin does not decode BAML. Use `LonghornBaml.dll` for Longhorn BAML,
  or the official `ILSpy.BamlDecompiler.Plugin` for released WPF BAML.

## Limitations

* Only `.resources` containers get a custom node. Direct embedded resources
  (for example `StickyNoteTile`'s `NewButtonImageID`) are already shown as
  ordinary ILSpy resource nodes.
* The listing is read-only. Use the CUI/GUI tools or ILSpy's own Save command
  to export entries.
