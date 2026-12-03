using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Longhorn.ResourceReader.Extraction;
using Longhorn.ResourceReader.Nrbf;
using Longhorn.ResourceReader.Pe;
using Longhorn.ResourceReader.Resources;

namespace Longhorn.ResourceReader.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static readonly List<string> Failures = new List<string>();

        private static int Main()
        {
            Run("v2 strings/bytes/BAML/ImageData", TestV2);
            Run("v1 string + serialized MemoryStream", TestV1);
            Run("NRBF MemoryStream fixture", TestNrbfFixture);
            Run("PE manifest resource on this test assembly", TestPeReaderOnSelf);
            Run("public facade", TestFacade);
            Run("facade extraction", TestFacadeExtract);
            Run("extension detection", TestExtensions);
            Run("Windows MIME detection", TestMime);
            Run("safe file names", TestSafePath);

            Console.WriteLine();
            Console.WriteLine("passed=" + _passed + " failed=" + Failures.Count);
            foreach (string failure in Failures) Console.WriteLine("FAIL " + failure);
            return Failures.Count == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS " + name);
            }
            catch (Exception ex)
            {
                Failures.Add(name + ": " + ex.Message);
                Console.WriteLine("FAIL " + name + ": " + ex.Message);
            }
        }

        private static void TestV2()
        {
            byte[] png = { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 1, 2, 3 };
            byte[] blob = BuildV2(new[]
            {
                EntrySpec.String("Greeting", "Hello Longhorn"),
                EntrySpec.Bytes("Blob", new byte[] { 1, 2, 3, 4 }),
                EntrySpec.Baml("Page", Encoding.UTF8.GetBytes("<Page/>")),
                EntrySpec.Image("Icon", png)
            });

            ResourceSet set = ResourceSetReader.Read(blob, "Test.g.resources");
            AssertEqual(2, set.FormatVersion, "format");
            AssertEqual(4, set.Entries.Count, "entry count");
            AssertEqual("Hello Longhorn", Find(set, "Greeting").Value as string, "string");
            AssertEqual(ResourceValueKind.Bytes, Find(set, "Blob").Kind, "byte kind");
            AssertEqual(4, ((byte[])Find(set, "Blob").Value).Length, "byte length");
            AssertEqual(ResourceValueKind.Baml, Find(set, "Page").Kind, "baml kind");
            AssertEqual(".baml", ExtensionDetector.Detect("Page", (byte[])Find(set, "Page").Value, ResourceValueKind.Baml), "baml ext");
            AssertEqual(ResourceValueKind.ImageData, Find(set, "Icon").Kind, "image kind");
            AssertEqual(".png", ExtensionDetector.Detect("Icon", (byte[])Find(set, "Icon").Value, ResourceValueKind.ImageData), "png ext");
        }

        private static void TestV1()
        {
            byte[] nrbf = Convert.FromBase64String(NrbfAbcBase64);
            byte[] blob = BuildV1(new[]
            {
                EntrySpec.String("Title", "Windows Media Player"),
                EntrySpec.MemoryStream("AlbumThumbnail.png", nrbf)
            });

            ResourceSet set = ResourceSetReader.Read(blob, "LocalResources.resources");
            AssertEqual(1, set.FormatVersion, "format");
            AssertEqual(2, set.Entries.Count, "entry count");
            AssertEqual("Windows Media Player", Find(set, "Title").Value as string, "string");
            ResourceEntry stream = Find(set, "AlbumThumbnail.png");
            AssertEqual(ResourceValueKind.MemoryStream, stream.Kind, "stream kind");
            AssertEqual("ABC", Encoding.UTF8.GetString((byte[])stream.Value), "stream bytes");
        }

        private static void TestNrbfFixture()
        {
            byte[] nrbf = Convert.FromBase64String(NrbfAbcBase64);
            byte[] bytes = MemoryStreamExtractor.Extract(nrbf, 0);
            AssertTrue(bytes != null, "MemoryStream payload was not decoded");
            AssertEqual("ABC", Encoding.UTF8.GetString(bytes), "payload");
        }

        private static void TestPeReaderOnSelf()
        {
            string path = Assembly.GetExecutingAssembly().Location;
            AssemblyResources assembly = PeImageReader.Read(path);
            ManifestResource payload = assembly.Resources.FirstOrDefault(r => r.Name.EndsWith("TestPayload.txt", StringComparison.Ordinal));
            AssertTrue(payload != null, "embedded TestPayload.txt not found");
            AssertTrue(payload.Data != null, "TestPayload.txt has no data");
            string text = Encoding.UTF8.GetString(payload.Data).Replace("\r\n", "\n");
            AssertEqual("Longhorn ResourceReader test payload.\n", text, "payload text");
        }

        private static void TestFacade()
        {
            string path = Assembly.GetExecutingAssembly().Location;
            AssemblyResources assembly = LonghornResourceReader.Open(path);
            AssertTrue(assembly.Resources.Count > 0, "facade did not return manifest resources");
            AssertTrue(LonghornResourceReader.ReadResourceSets(assembly).Count == 0, "test assembly unexpectedly has .resources sets");
        }

        private static void TestFacadeExtract()
        {
            string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "LonghornResourceReaderTests_" + Guid.NewGuid().ToString("N"));
            try
            {
                ExtractionSummary summary = LonghornResourceReader.Extract(
                    Assembly.GetExecutingAssembly().Location, directory);
                AssertEqual(0, summary.Failures, "extraction failures");
                AssertTrue(summary.Files >= 1, "expected at least the embedded test payload");
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static void TestExtensions()
        {
            AssertEqual(".png", ExtensionDetector.Detect("x", new byte[] { 0x89, 0x50, 0x4e, 0x47 }, ResourceValueKind.MemoryStream), "png");
            AssertEqual(".ico", ExtensionDetector.Detect("x", new byte[] { 0, 0, 1, 0 }, ResourceValueKind.MemoryStream), "ico");
            AssertEqual(".xaml", ExtensionDetector.Detect("x", Encoding.UTF8.GetBytes("<Page/>"), ResourceValueKind.MemoryStream), "xaml");
            AssertEqual(".css", ExtensionDetector.Detect("Sidebar.css", Encoding.UTF8.GetBytes("body{}"), ResourceValueKind.Bytes), "css");
        }

        private static void TestMime()
        {
            byte[] png = { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0, 0, 0, 0 };
            string sniffed = WindowsMimeDetector.Sniff(png);
            AssertTrue(!string.IsNullOrEmpty(sniffed), "URLMON did not return a MIME type for PNG");
            MimeTypeInfo info = WindowsMimeDetector.Detect("icon.png", png);
            AssertEqual("image/png", info.MimeType, "PNG MIME");
            AssertEqual("text/css", WindowsMimeDetector.FromExtension("style.css"), "CSS extension MIME");
        }

        private static void TestSafePath()
        {
            AssertEqual("a_b_c", SafePath.FileName("a/b:c"), "invalid chars");
            AssertTrue(SafePath.FileName("..").Length > 0, "empty result");
        }

        private static ResourceEntry Find(ResourceSet set, string name)
        {
            ResourceEntry entry = set.Entries.FirstOrDefault(e => e.Name == name);
            AssertTrue(entry != null, "missing entry " + name);
            return entry;
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void AssertEqual(object expected, object actual, string message)
        {
            if (!object.Equals(expected, actual))
                throw new InvalidOperationException(message + " expected=" + expected + " actual=" + actual);
        }

        private sealed class EntrySpec
        {
            public string Name;
            public string Text;
            public byte[] Data;
            public int Kind; // 0 string, 1 bytes, 2 baml, 3 image, 4 memorystream

            public static EntrySpec String(string name, string value)
            {
                return new EntrySpec { Name = name, Text = value, Kind = 0 };
            }

            public static EntrySpec Bytes(string name, byte[] data)
            {
                return new EntrySpec { Name = name, Data = data, Kind = 1 };
            }

            public static EntrySpec Baml(string name, byte[] data)
            {
                return new EntrySpec { Name = name, Data = data, Kind = 2 };
            }

            public static EntrySpec Image(string name, byte[] data)
            {
                return new EntrySpec { Name = name, Data = data, Kind = 3 };
            }

            public static EntrySpec MemoryStream(string name, byte[] data)
            {
                return new EntrySpec { Name = name, Data = data, Kind = 4 };
            }
        }

        private static byte[] BuildV2(EntrySpec[] entries)
        {
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream, Encoding.UTF8))
                {
                    writer.Write(0xbeefcaceu);
                    writer.Write(1); // ResMgr header version
                    writer.Write(0); // header size (unused by reader)
                    WriteUtf8(writer, "System.Resources.ResourceReader, mscorlib");
                    WriteUtf8(writer, "System.Resources.RuntimeResourceSet, mscorlib");
                    writer.Write(2); // file format version
                    writer.Write(entries.Length);
                    writer.Write(0); // type count
                    PadTo8(writer);

                    for (int i = 0; i < entries.Length; i++) writer.Write(0); // name hashes
                    long positions = stream.Position;
                    for (int i = 0; i < entries.Length; i++) writer.Write(0); // positions
                    long dataOffsetPatch = stream.Position;
                    writer.Write(0); // data section offset

                    long nameStart = stream.Position;
                    var nameOffsets = new int[entries.Length];
                    var dataOffsetPositions = new long[entries.Length];
                    for (int i = 0; i < entries.Length; i++)
                    {
                        nameOffsets[i] = (int)(stream.Position - nameStart);
                        WriteUtf16(writer, entries[i].Name);
                        dataOffsetPositions[i] = stream.Position;
                        writer.Write(0); // data offset placeholder
                    }

                    long dataStart = stream.Position;
                    var dataOffsets = new int[entries.Length];
                    for (int i = 0; i < entries.Length; i++)
                    {
                        dataOffsets[i] = (int)(stream.Position - dataStart);
                        WriteV2Value(writer, entries[i]);
                    }

                    for (int i = 0; i < entries.Length; i++)
                    {
                        stream.Position = dataOffsetPositions[i];
                        writer.Write(dataOffsets[i]);
                    }
                    stream.Position = positions;
                    for (int i = 0; i < entries.Length; i++) writer.Write(nameOffsets[i]);
                    stream.Position = dataOffsetPatch;
                    writer.Write((int)dataStart);
                }
                return stream.ToArray();
            }
        }

        private static byte[] BuildV1(EntrySpec[] entries)
        {
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream, Encoding.UTF8))
                {
                    writer.Write(0xbeefcaceu);
                    writer.Write(1);
                    writer.Write(0);
                    WriteUtf8(writer, "System.Resources.ResourceReader, mscorlib");
                    WriteUtf8(writer, "System.Resources.RuntimeResourceSet, mscorlib");
                    writer.Write(1); // file format version
                    writer.Write(entries.Length);
                    writer.Write(2); // type count
                    WriteUtf8(writer, "System.String, mscorlib");
                    WriteUtf8(writer, "System.IO.MemoryStream, mscorlib");
                    PadTo8(writer);

                    for (int i = 0; i < entries.Length; i++) writer.Write(0);
                    long positions = stream.Position;
                    for (int i = 0; i < entries.Length; i++) writer.Write(0);
                    long dataOffsetPatch = stream.Position;
                    writer.Write(0);

                    long nameStart = stream.Position;
                    var nameOffsets = new int[entries.Length];
                    var dataOffsetPositions = new long[entries.Length];
                    for (int i = 0; i < entries.Length; i++)
                    {
                        nameOffsets[i] = (int)(stream.Position - nameStart);
                        WriteUtf16(writer, entries[i].Name);
                        dataOffsetPositions[i] = stream.Position;
                        writer.Write(0);
                    }

                    long dataStart = stream.Position;
                    var dataOffsets = new int[entries.Length];
                    for (int i = 0; i < entries.Length; i++)
                    {
                        dataOffsets[i] = (int)(stream.Position - dataStart);
                        Write7Bit(writer, entries[i].Kind == 0 ? 0 : 1); // type index
                        if (entries[i].Kind == 0) WriteUtf8(writer, entries[i].Text);
                        else writer.Write(entries[i].Data);
                    }

                    for (int i = 0; i < entries.Length; i++)
                    {
                        stream.Position = dataOffsetPositions[i];
                        writer.Write(dataOffsets[i]);
                    }
                    stream.Position = positions;
                    for (int i = 0; i < entries.Length; i++) writer.Write(nameOffsets[i]);
                    stream.Position = dataOffsetPatch;
                    writer.Write((int)dataStart);
                }
                return stream.ToArray();
            }
        }

        private static void WriteV2Value(BinaryWriter writer, EntrySpec entry)
        {
            switch (entry.Kind)
            {
                case 0:
                    Write7Bit(writer, 1);
                    WriteUtf8(writer, entry.Text);
                    break;
                case 1:
                    Write7Bit(writer, 17);
                    writer.Write(entry.Data.Length);
                    writer.Write(entry.Data);
                    break;
                case 2:
                    Write7Bit(writer, 32);
                    writer.Write(entry.Data.Length);
                    writer.Write(entry.Data);
                    break;
                case 3:
                    Write7Bit(writer, 33);
                    writer.Write(entry.Data.Length);
                    writer.Write(entry.Data);
                    break;
                default:
                    throw new InvalidOperationException("Unsupported v2 test entry.");
            }
        }

        private static void WriteUtf8(BinaryWriter writer, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            Write7Bit(writer, bytes.Length);
            writer.Write(bytes);
        }

        private static void WriteUtf16(BinaryWriter writer, string value)
        {
            byte[] bytes = Encoding.Unicode.GetBytes(value);
            Write7Bit(writer, bytes.Length);
            writer.Write(bytes);
        }

        private static void Write7Bit(BinaryWriter writer, int value)
        {
            while (value >= 0x80)
            {
                writer.Write((byte)((value & 0x7f) | 0x80));
                value >>= 7;
            }
            writer.Write((byte)value);
        }

        private static void PadTo8(BinaryWriter writer)
        {
            long pos = writer.BaseStream.Position;
            int pad = (int)((8 - (pos & 7)) & 7);
            for (int i = 0; i < pad; i++) writer.Write((byte)0);
        }

        // BinaryFormatter-serialized System.IO.MemoryStream containing "ABC".
        private const string NrbfAbcBase64 =
            "AAEAAAD/////AQAAAAAAAAAEAQAAABZTeXN0ZW0uSU8uTWVtb3J5U3RyZWFtCgAAAAdfYnVmZmVyB19vcmlnaW4JX3Bvc2l0aW9uB19sZW5ndGgJX2NhcGFjaXR5C19leHBhbmRhYmxlCV93cml0YWJsZQpfZXhwb3NhYmxlB19pc09wZW4dTWFyc2hhbEJ5UmVmT2JqZWN0K19faWRlbnRpdHkHAAAAAAAAAAACAggICAgBAQEBCQIAAAAAAAAAAAAAAAMAAAAAAQAAAQEBAQoPAgAAAAABAAACQUJDAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAs=";
    }
}



