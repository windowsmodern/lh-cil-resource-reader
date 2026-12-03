using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Longhorn.ResourceReader.Util;

namespace Longhorn.ResourceReader.Pe
{
    internal sealed class ManifestResourceRecord
    {
        public string Name;
        public uint Offset;
        public uint Flags;
        public int Implementation;
        public bool IsEmbedded;
        public string ImplementationName;
    }

    /// <summary>
    /// Reads the CLI metadata root, its streams, and the ManifestResource table.
    /// </summary>
    internal sealed class CliMetadata
    {
        public string AssemblyName { get; private set; }
        public MetadataTables Tables { get; private set; }
        public IList<ManifestResourceRecord> ManifestResources { get; private set; }

        private CliMetadata()
        {
            ManifestResources = new List<ManifestResourceRecord>();
        }

        public static CliMetadata Read(PeImage image)
        {
            if (image.MetadataRva == 0) throw new BadImageFormatException("No CLI metadata directory.");
            int rootOffset = image.RvaToOffset(image.MetadataRva);
            if (rootOffset < 0) throw new BadImageFormatException("CLI metadata RVA is not mapped.");

            int metadataEnd = rootOffset + (int)image.MetadataSize;
            if (metadataEnd > image.Data.Length) metadataEnd = image.Data.Length;

            var metadata = new CliMetadata();
            byte[] data = image.Data;
            if (rootOffset > data.Length - 16) throw new BadImageFormatException("Metadata root is truncated.");
            if (ByteView.UInt32(data, rootOffset) != 0x424A5342)
                throw new BadImageFormatException("Missing BSJB metadata signature.");

            int versionLength = ByteView.Int32(data, rootOffset + 12);
            if (versionLength < 0 || rootOffset + 16 + versionLength > data.Length)
                throw new BadImageFormatException("Invalid metadata version length.");
            int p = rootOffset + 16 + versionLength;
            p = (p + 3) & ~3;
            if (p + 4 > data.Length) throw new BadImageFormatException("Metadata stream header is truncated.");
            int streamCount = ByteView.UInt16(data, p + 2);
            p += 4;

            byte[] tableStream = null;
            byte[] stringHeap = null;
            for (int i = 0; i < streamCount; i++)
            {
                if (p + 8 > data.Length) throw new BadImageFormatException("Metadata stream header is truncated.");
                int offset = ByteView.Int32(data, p);
                int size = ByteView.Int32(data, p + 4);
                string name = ByteView.Utf8Z(data, p + 8);
                p += 8 + ((name.Length + 1 + 3) & ~3);
                if (offset < 0 || size < 0 || rootOffset + offset < 0 || rootOffset + offset + size > data.Length)
                    throw new BadImageFormatException("Metadata stream '" + name + "' is outside the image.");

                if (name == "#~" || name == "#-") tableStream = ByteView.Slice(data, rootOffset + offset, size);
                else if (name == "#Strings") stringHeap = ByteView.Slice(data, rootOffset + offset, size);
            }

            if (tableStream == null) throw new BadImageFormatException("No #~ metadata table stream.");
            metadata.Tables = MetadataTables.Read(tableStream, stringHeap);
            metadata.ReadAssemblyName();
            metadata.ReadManifestResources();
            return metadata;
        }

        private void ReadAssemblyName()
        {
            if (Tables.RowCount(0x20) == 0) return;
            int row = Tables.GetRowOffset(0x20, 0);
            int nameIndex = Tables.ReadStringIndex(row + 16 + Tables.BlobIndexSize);
            AssemblyName = Tables.ReadString(nameIndex);
        }

        private void ReadManifestResources()
        {
            int rows = Tables.RowCount(0x28);
            for (int i = 0; i < rows; i++)
            {
                int row = Tables.GetRowOffset(0x28, i);
                var record = new ManifestResourceRecord();
                record.Offset = ByteView.UInt32(TablesData, row);
                record.Flags = ByteView.UInt32(TablesData, row + 4);
                int nameIndex = Tables.ReadStringIndex(row + 8);
                record.Name = Tables.ReadString(nameIndex);
                int implOffset = row + 8 + Tables.StringIndexSize;
                record.Implementation = Tables.ReadCodedIndex(implOffset, MetadataTables.Implementation);
                record.IsEmbedded = record.Implementation == 0;
                if (!record.IsEmbedded)
                {
                    record.ImplementationName = ResolveImplementation(record.Implementation);
                }
                ManifestResources.Add(record);
            }
        }

        private string ResolveImplementation(int coded)
        {
            int tag = coded & 0x03;
            int index = coded >> 2;
            if (tag == 0) return "file";
            if (tag == 1) return "assemblyref";
            if (tag == 2) return "exportedtype";
            return "unknown";
        }

        private byte[] TablesData
        {
            get { return Tables == null ? null : Tables.TableData; }
        }
    }
}
