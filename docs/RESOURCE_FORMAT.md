# Longhorn managed resource format notes

This document records the on-disk details used by `Longhorn.ResourceReader`.
It is intentionally narrow: it covers what Longhorn sidebar/tile assemblies
actually contain, not every CLR feature.

## 1. Where the bytes live

A managed assembly stores embedded resources in the CLI `ManifestResource`
table. Each row has:

```text
Offset   uint32   offset from the CLI resources directory
Flags    uint32
Name     string heap index
Impl     Implementation coded index (0 = embedded)
```

The CLI header (`IMAGE_COR20_HEADER`) points at the resources directory:

```text
+0   cb
+4   MajorRuntimeVersion (uint16)
+6   MinorRuntimeVersion (uint16)
+8   MetaData RVA / Size
+16  Flags
+20  EntryPointToken
+24  Resources RVA / Size
+32  StrongNameSignature
...
```

At `resourcesBase + Offset` there is a 4-byte length followed by the resource
blob. For a `.resources` entry, the blob starts with `BEEFCACE`.

The reader locates all of this from the PE headers and never calls
`Assembly.Load`; old Longhorn assemblies do not have to be loadable on the
current machine.

Some assemblies also embed values directly, without a `.resources` container.
`StickyNoteTile`, for example, stores `NewButtonImageID` and 23 other PNGs as
individual manifest resources. Those are extracted under `files/<assembly>/_embedded/`
with `resource_set = (embedded)` and `format = 0` in the CSV.

## 2. `.resources` header (format v1 and v2)

```text
uint32  magic                 0xBEEFCACE
int32   resMgrHeaderVersion   1 for all Longhorn files seen
int32   numBytesToSkip
string  readerType            7-bit length + UTF-8
string  resourceSetType       7-bit length + UTF-8
int32   version               1 (Longhorn .NET 1.x) or 2
int32   numResources
int32   numTypes
string[numTypes] typeNames
        PADP + padding to 8-byte boundary (relative to blob start)
int32[numResources] nameHashes
int32[numResources] namePositions
int32   dataSectionOffset     relative to blob start
        name section
        data section
```

`string` here is 7-bit encoded byte length followed by UTF-8 bytes.

### Alignment trap

The padding after the type table is relative to the **start of the .resources
blob**, not relative to the containing PE file. The writer emits the ASCII
marker `PADP` followed by zero bytes until the position is 8-byte aligned.
A parser that aligns on the absolute file position will compute the wrong
name-hash offset for resources embedded at a non-8-byte file offset.

### Name section

```text
7-bit byteLength
UTF-16LE name bytes
int32 dataOffset          relative to dataSectionOffset
```

### Data section

At `dataSectionOffset + dataOffset`:

* v1: `7-bit typeIndex`; `typeIndex == -1` means null.
* v2: `7-bit ResourceTypeCode`.

## 3. v1 values

`typeIndex` selects a name from the type table. Longhorn v1 tile resources use:

```text
System.String
System.IO.MemoryStream
```

`System.String` is stored as 7-bit byte length + UTF-8. Everything else that is
not a primitive is a BinaryFormatter/MS-NRBF payload. In particular a v1 image
is not a `Stream`; it is a serialized `System.IO.MemoryStream`.

This is why modern `System.Resources.ResourceReader` throws:

```text
Cannot read resources that depend on serialization.
```

The reader implements just enough NRBF to recover `MemoryStream._buffer`; see
section 5.

## 4. v2 `ResourceTypeCode`

Standard codes (from `System.Resources.ResourceTypeCode`):

| code | value |
|---:|---|
| 0 | Null |
| 1 | String |
| 2 | Boolean |
| 3 | Char |
| 4 | Byte |
| 5 | SByte |
| 6 | Int16 |
| 7 | UInt16 |
| 8 | Int32 |
| 9 | UInt32 |
| 10 | Int64 |
| 11 | UInt64 |
| 12 | Single |
| 13 | Double |
| 14 | Decimal |
| 15 | DateTime |
| 16 | TimeSpan |
| 17 | ByteArray |
| 18 | Stream |
| >= 64 | user type (`code - 64` indexes the type table) |

Longhorn adds two private codes below 64:

| code | meaning | payload |
|---:|---|---|
| 32 (0x20) | BAML | `int32 length` + BAML bytes |
| 33 (0x21) | ImageData | `int32 length` + PNG/ICO/BMP bytes |

These are the reason 4074/4093 `.g.resources` cannot be enumerated with a
standard `ResourceReader` even though the file is format v2.

## 5. NRBF `MemoryStream`

A serialized `System.IO.MemoryStream` is a `SystemClassWithMembersAndTypes`
record. The member layout seen in Longhorn files is:

```text
_buffer      PrimitiveArray<Byte>
_origin      Int32
_position    Int32
_length      Int32
_capacity    Int32
_expandable  Boolean
_writable    Boolean
_exposable   Boolean
_isOpen      Boolean
__identity   Object
```

The `_buffer` value is normally a `MemberReference` to an
`ArraySinglePrimitive` record that appears after the class. The reader resolves
the reference, takes the byte array, and trims it to `_length`.

The relevant NRBF records are:

```text
0  SerializedStreamHeader
1  ClassWithId
2  SystemClassWithMembers
3  ClassWithMembers
4  SystemClassWithMembersAndTypes
5  ClassWithMembersAndTypes
6  BinaryObjectString
7  BinaryArray
8  MemberPrimitiveTyped
9  MemberReference
10 ObjectNull
11 MessageEnd
12 BinaryLibrary
13 ObjectNullMultiple256
14 ObjectNullMultiple
15 ArraySinglePrimitive
16 ArraySingleObject
17 ArraySingleString
```

Primitive type enumeration (subset):

```text
1 Boolean   2 Byte      3 Char      5 Decimal
6 Double    7 Int16     8 Int32     9 Int64
10 SByte    11 Single   12 TimeSpan 13 DateTime
14 UInt16   15 UInt32   16 UInt64
```

No type is instantiated and no `BinaryFormatter` code runs.

## 6. BAML

BAML bytes are extracted verbatim as `.baml`. Decompilation is a separate
concern; `BamlLonghorn` (`baml.exe xaml`) handles the Longhorn dialects.
The reader does not attempt to interpret BAML.

## 7. Native resources

`imageres.dll` and `shell32.dll` are native PE files, not managed assemblies.
Their `PNGFILE` / `RT_BITMAP` / `RT_ICON` resources are outside this project.
The CLI reports them as "Not a managed assembly (no CLI metadata)".
