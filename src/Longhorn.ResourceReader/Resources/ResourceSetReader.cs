using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Longhorn.ResourceReader.Nrbf;
using Longhorn.ResourceReader.Util;

namespace Longhorn.ResourceReader.Resources
{
    /// <summary>
    /// Parses a .NET .resources blob. Supports format v1 (Longhorn .NET 1.x)
    /// and v2, including Longhorn's private type codes 32 (BAML) and 33 (ImageData).
    /// </summary>
    public static class ResourceSetReader
    {
        private const uint Magic = 0xbeefcace;
        private const int MaxUnknownBytes = 32 * 1024 * 1024;

        private sealed class Descriptor
        {
            public string Name;
            public int DataOffset;
        }

        public static ResourceSet Read(byte[] blob, string name)
        {
            if (blob == null) throw new ArgumentNullException("blob");
            if (blob.Length < 16) throw new BadImageFormatException("Resource blob is too small.");

            using (var reader = new ResourceBinaryReader(blob))
            {
                if (reader.ReadUInt32() != Magic)
                    throw new BadImageFormatException("Missing .resources magic (0xBEEFCACE).");

                int headerVersion = reader.ReadInt32();
                int headerSize = reader.ReadInt32();
                if (headerVersion < 0 || headerVersion > 1)
                {
                    // The runtime skips a ResMgr header it does not understand.
                    if (headerVersion > 1)
                    {
                        reader.Seek(12L + headerSize);
                    }
                }

                string readerType = string.Empty;
                string setType = string.Empty;
                if (headerVersion <= 1)
                {
                    readerType = reader.ReadUtf8String();
                    setType = reader.ReadUtf8String();
                }

                int version = reader.ReadInt32();
                if (version != 1 && version != 2)
                    throw new BadImageFormatException("Unsupported .resources version " + version + ".");

                int count = reader.ReadInt32();
                int typeCount = reader.ReadInt32();
                if (count < 0 || typeCount < 0 || count > 1000000 || typeCount > 100000)
                    throw new BadImageFormatException("Invalid resource/type count.");

                var typeNames = new List<string>(typeCount);
                for (int i = 0; i < typeCount; i++) typeNames.Add(reader.ReadUtf8String());

                long pos = reader.Position;
                int align = (int)(pos & 7);
                if (align != 0) reader.Seek(pos + (8 - align));

                // Name hashes are not needed for sequential enumeration.
                for (int i = 0; i < count; i++) reader.ReadInt32();
                var positions = new int[count];
                for (int i = 0; i < count; i++)
                {
                    positions[i] = reader.ReadInt32();
                    if (positions[i] < 0) throw new BadImageFormatException("Negative name position.");
                }
                int dataSectionOffset = reader.ReadInt32();
                if (dataSectionOffset < 0 || dataSectionOffset > blob.Length)
                    throw new BadImageFormatException("Invalid data section offset.");
                long nameSectionOffset = reader.Position;
                if (dataSectionOffset < nameSectionOffset)
                    throw new BadImageFormatException("Data section precedes the name section.");

                var descriptors = new List<Descriptor>(count);
                for (int i = 0; i < count; i++)
                {
                    long at = nameSectionOffset + positions[i];
                    if (at < 0 || at >= blob.Length) throw new BadImageFormatException("Name position outside blob.");
                    reader.Seek(at);
                    string entryName = reader.ReadUnicodeString();
                    int dataOffset = reader.ReadInt32();
                    if (dataOffset < 0) throw new BadImageFormatException("Negative data offset.");
                    descriptors.Add(new Descriptor { Name = entryName, DataOffset = dataOffset });
                }

                var offsets = new List<int>(count);
                foreach (Descriptor d in descriptors) offsets.Add(d.DataOffset);
                offsets.Sort();

                var result = new ResourceSet();
                result.Name = name;
                result.FormatVersion = version;
                result.ReaderType = readerType;
                result.ResourceSetType = setType;
                result.TypeNames = typeNames;
                result.DeclaredResourceCount = count;
                result.Blob = blob;

                foreach (Descriptor descriptor in descriptors)
                {
                    int dataAt = dataSectionOffset + descriptor.DataOffset;
                    if (dataAt < 0 || dataAt >= blob.Length)
                    {
                        var bad = new ResourceEntry();
                        bad.Name = descriptor.Name;
                        bad.Kind = ResourceValueKind.Unknown;
                        bad.TypeName = string.Empty;
                        bad.DataOffset = dataAt;
                        result.Entries.Add(bad);
                        continue;
                    }

                    reader.Seek(dataAt);
                    int typeCode = reader.Read7BitEncodedInt();
                    long payload = reader.Position;
                    ResourceEntry entry = version == 1
                        ? ReadV1(reader, blob, descriptor.Name, typeCode, payload, offsets, typeNames, dataSectionOffset)
                        : ReadV2(reader, blob, descriptor.Name, typeCode, payload, offsets, typeNames, dataSectionOffset);
                    entry.DataOffset = dataAt;
                    result.Entries.Add(entry);
                }

                return result;
            }
        }

        private static ResourceEntry ReadV1(ResourceBinaryReader reader, byte[] blob, string name,
            int typeIndex, long payload, List<int> offsets, IList<string> typeNames, int dataSectionOffset)
        {
            if (typeIndex < 0)
                return Entry(name, "<null>", typeIndex, ResourceValueKind.Null, null);

            string typeName = typeIndex < typeNames.Count ? typeNames[typeIndex] : "<type " + typeIndex + ">";
            string shortName = ShortTypeName(typeName);

            if (shortName == "System.String")
            {
                return Entry(name, typeName, typeIndex, ResourceValueKind.String, reader.ReadUtf8String());
            }

            if (shortName == "System.IO.MemoryStream")
            {
                byte[] stream = MemoryStreamExtractor.Extract(blob, (int)payload);
                if (stream != null)
                    return Entry(name, typeName, typeIndex, ResourceValueKind.MemoryStream, stream);
                return RawEntry(name, typeName, typeIndex, ResourceValueKind.Unknown, reader, payload, offsets, dataSectionOffset);
            }

            object primitive;
            if (TryReadPrimitiveV1(reader, shortName, out primitive))
                return Entry(name, typeName, typeIndex, ResourceValueKind.Primitive, primitive);

            return RawEntry(name, typeName, typeIndex, ResourceValueKind.Unknown, reader, payload, offsets, dataSectionOffset);
        }

        private static ResourceEntry ReadV2(ResourceBinaryReader reader, byte[] blob, string name,
            int typeCode, long payload, List<int> offsets, IList<string> typeNames, int dataSectionOffset)
        {
            switch (typeCode)
            {
                case 0:
                    return Entry(name, "Null", typeCode, ResourceValueKind.Null, null);
                case 1:
                    return Entry(name, "String", typeCode, ResourceValueKind.String, reader.ReadUtf8String());
                case 17:
                    return Entry(name, "ByteArray", typeCode, ResourceValueKind.Bytes, ReadLengthPrefixed(reader));
                case 18:
                    return Entry(name, "Stream", typeCode, ResourceValueKind.Bytes, ReadLengthPrefixed(reader));
                case 32:
                    return Entry(name, "BAML", typeCode, ResourceValueKind.Baml, ReadLengthPrefixed(reader));
                case 33:
                    return Entry(name, "ImageData", typeCode, ResourceValueKind.ImageData, ReadLengthPrefixed(reader));
                default:
                    if (typeCode >= 2 && typeCode <= 16)
                    {
                        object value;
                        if (TryReadPrimitiveV2(reader, typeCode, out value))
                            return Entry(name, "Primitive(" + typeCode + ")", typeCode, ResourceValueKind.Primitive, value);
                    }
                    break;
            }

            string typeName = string.Empty;
            if (typeCode >= 64)
            {
                int index = typeCode - 64;
                if (index >= 0 && index < typeNames.Count) typeName = typeNames[index];
                if (ShortTypeName(typeName) == "System.IO.MemoryStream")
                {
                    byte[] stream = MemoryStreamExtractor.Extract(blob, (int)payload);
                    if (stream != null)
                        return Entry(name, typeName, typeCode, ResourceValueKind.MemoryStream, stream);
                }
            }

            return RawEntry(name, typeName, typeCode, ResourceValueKind.Unknown, reader, payload, offsets, dataSectionOffset);
        }

        private static ResourceEntry RawEntry(string name, string typeName, int code, ResourceValueKind kind,
            ResourceBinaryReader reader, long payload, List<int> offsets, int dataSectionOffset)
        {
            int start = (int)payload;
            int end = reader.Length > int.MaxValue ? int.MaxValue : (int)reader.Length;
            foreach (int offset in offsets)
            {
                long candidate = (long)dataSectionOffset + offset;
                if (candidate > start && candidate < end) { end = (int)candidate; break; }
            }
            int length = end - start;
            if (length < 0) length = 0;
            bool truncated = length > MaxUnknownBytes;
            if (truncated) length = MaxUnknownBytes;
            reader.Seek(start);
            byte[] raw = reader.ReadBytes(length);
            var entry = Entry(name, typeName, code, kind, raw);
            entry.Truncated = truncated;
            return entry;
        }

        private static byte[] ReadLengthPrefixed(ResourceBinaryReader reader)
        {
            int length = reader.ReadInt32();
            if (length < 0 || length > reader.Remaining)
                throw new BadImageFormatException("Invalid length-prefixed resource value.");
            return reader.ReadBytes(length);
        }

        private static bool TryReadPrimitiveV1(ResourceBinaryReader reader, string typeName, out object value)
        {
            switch (typeName)
            {
                case "System.Int32": value = reader.ReadInt32(); return true;
                case "System.UInt32": value = reader.ReadUInt32(); return true;
                case "System.Int64": value = reader.ReadInt64(); return true;
                case "System.UInt64": value = (ulong)reader.ReadInt64(); return true;
                case "System.Int16": value = reader.ReadUInt16(); return true;
                case "System.UInt16": value = reader.ReadUInt16(); return true;
                case "System.Byte": value = reader.ReadByte(); return true;
                case "System.SByte": value = (sbyte)reader.ReadByte(); return true;
                case "System.Boolean": value = reader.ReadByte() != 0; return true;
                case "System.Char": value = (char)reader.ReadUInt16(); return true;
                case "System.Single": value = BitConverter.ToSingle(reader.ReadBytes(4), 0); return true;
                case "System.Double": value = BitConverter.ToDouble(reader.ReadBytes(8), 0); return true;
                default: value = null; return false;
            }
        }

        private static bool TryReadPrimitiveV2(ResourceBinaryReader reader, int code, out object value)
        {
            switch (code)
            {
                case 2: value = reader.ReadByte() != 0; return true;
                case 3: value = (char)reader.ReadUInt16(); return true;
                case 4: value = reader.ReadByte(); return true;
                case 5: value = (sbyte)reader.ReadByte(); return true;
                case 6: value = (short)reader.ReadUInt16(); return true;
                case 7: value = reader.ReadUInt16(); return true;
                case 8: value = reader.ReadInt32(); return true;
                case 9: value = reader.ReadUInt32(); return true;
                case 10: value = reader.ReadInt64(); return true;
                case 11: value = (ulong)reader.ReadInt64(); return true;
                case 12: value = BitConverter.ToSingle(reader.ReadBytes(4), 0); return true;
                case 13: value = BitConverter.ToDouble(reader.ReadBytes(8), 0); return true;
                case 14:
                    reader.ReadBytes(16);
                    value = null; return true;
                case 15: value = DateTime.FromBinary(reader.ReadInt64()); return true;
                case 16: value = new TimeSpan(reader.ReadInt64()); return true;
                default: value = null; return false;
            }
        }

        private static string ShortTypeName(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return string.Empty;
            int comma = typeName.IndexOf(',');
            return (comma >= 0 ? typeName.Substring(0, comma) : typeName).Trim();
        }

        private static ResourceEntry Entry(string name, string typeName, int code, ResourceValueKind kind, object value)
        {
            var entry = new ResourceEntry();
            entry.Name = name;
            entry.TypeName = typeName;
            entry.TypeCodeOrIndex = code;
            entry.Kind = kind;
            entry.Value = value;
            if (value is byte[]) entry.RawValue = (byte[])value;
            return entry;
        }
    }
}
