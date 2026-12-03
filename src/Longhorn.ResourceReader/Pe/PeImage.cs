using System;
using System.Collections.Generic;
using Longhorn.ResourceReader.Util;

namespace Longhorn.ResourceReader.Pe
{
    internal sealed class PeSection
    {
        public string Name;
        public uint VirtualSize;
        public uint VirtualAddress;
        public uint SizeOfRawData;
        public uint PointerToRawData;
    }

    /// <summary>
    /// Minimal PE/PE32+ reader: enough to locate the CLI header, metadata and
    /// manifest resources. It does not load or execute the image.
    /// </summary>
    internal sealed class PeImage
    {
        public byte[] Data { get; private set; }
        public int PeOffset { get; private set; }
        public IList<PeSection> Sections { get; private set; }
        public uint CliRva { get; private set; }
        public uint CliSize { get; private set; }
        public uint MetadataRva { get; private set; }
        public uint MetadataSize { get; private set; }
        public uint ResourcesRva { get; private set; }
        public uint ResourcesSize { get; private set; }
        public bool HasCli { get { return CliRva != 0; } }

        private PeImage()
        {
            Sections = new List<PeSection>();
        }

        public static PeImage Read(byte[] data)
        {
            if (data == null) throw new ArgumentNullException("data");
            if (data.Length < 0x40) throw new BadImageFormatException("File is too small to be a PE image.");

            var image = new PeImage();
            image.Data = data;
            image.PeOffset = ByteView.Int32(data, 0x3c);
            if (image.PeOffset < 0 || image.PeOffset > data.Length - 24)
                throw new BadImageFormatException("Invalid DOS header (e_lfanew).");
            if (ByteView.UInt32(data, image.PeOffset) != 0x00004550)
                throw new BadImageFormatException("Missing PE signature.");

            int coff = image.PeOffset + 4;
            int numberOfSections = ByteView.UInt16(data, coff + 2);
            int sizeOfOptionalHeader = ByteView.UInt16(data, coff + 16);
            int optional = image.PeOffset + 24;
            if (optional > data.Length - 2) throw new BadImageFormatException("Missing optional header.");

            ushort magic = ByteView.UInt16(data, optional);
            int dataDirectoryOffset;
            int numberOfRvaAndSizesOffset;
            if (magic == 0x10b)
            {
                dataDirectoryOffset = optional + 96;
                numberOfRvaAndSizesOffset = optional + 92;
            }
            else if (magic == 0x20b)
            {
                dataDirectoryOffset = optional + 112;
                numberOfRvaAndSizesOffset = optional + 108;
            }
            else
            {
                throw new BadImageFormatException("Unknown optional header magic 0x" + magic.ToString("x4"));
            }

            int numberOfRvaAndSizes = ByteView.Int32(data, numberOfRvaAndSizesOffset);
            if (numberOfRvaAndSizes > 0 && dataDirectoryOffset <= data.Length - 8)
            {
                int cliDirectory = dataDirectoryOffset + 14 * 8;
                if (numberOfRvaAndSizes > 14 && cliDirectory <= data.Length - 8)
                {
                    image.CliRva = ByteView.UInt32(data, cliDirectory);
                    image.CliSize = ByteView.UInt32(data, cliDirectory + 4);
                }
            }

            int sectionTable = optional + sizeOfOptionalHeader;
            for (int i = 0; i < numberOfSections; i++)
            {
                int at = sectionTable + i * 40;
                if (at > data.Length - 40) throw new BadImageFormatException("Truncated section table.");
                var section = new PeSection();
                section.Name = ByteView.Utf8Z(data, at);
                section.VirtualSize = ByteView.UInt32(data, at + 8);
                section.VirtualAddress = ByteView.UInt32(data, at + 12);
                section.SizeOfRawData = ByteView.UInt32(data, at + 16);
                section.PointerToRawData = ByteView.UInt32(data, at + 20);
                image.Sections.Add(section);
            }

            if (image.CliRva != 0 && image.CliSize >= 32)
            {
                int cli = image.RvaToOffset(image.CliRva);
                if (cli >= 0 && cli <= data.Length - 32)
                {
                    image.MetadataRva = ByteView.UInt32(data, cli + 8);
                    image.MetadataSize = ByteView.UInt32(data, cli + 12);
                    image.ResourcesRva = ByteView.UInt32(data, cli + 24);
                    image.ResourcesSize = ByteView.UInt32(data, cli + 28);
                }
            }

            return image;
        }

        public int RvaToOffset(uint rva)
        {
            if (rva == 0) return 0;
            foreach (PeSection section in Sections)
            {
                uint size = Math.Max(section.VirtualSize, section.SizeOfRawData);
                if (rva >= section.VirtualAddress && rva < section.VirtualAddress + size)
                {
                    uint delta = rva - section.VirtualAddress;
                    if (delta >= section.SizeOfRawData) return -1;
                    long offset = section.PointerToRawData + delta;
                    if (offset < 0 || offset > Data.Length) return -1;
                    return (int)offset;
                }
            }
            return -1;
        }
    }
}

