using System;
using System.Collections.Generic;
using System.IO;
using Longhorn.ResourceReader.Util;

namespace Longhorn.ResourceReader.Pe
{
    /// <summary>
    /// One entry from the CLI ManifestResource table.
    /// </summary>
    public sealed class ManifestResource
    {
        public string Name { get; internal set; }
        public uint Offset { get; internal set; }
        public uint Flags { get; internal set; }
        public bool IsEmbedded { get; internal set; }
        public string Implementation { get; internal set; }
        public byte[] Data { get; internal set; }
        public string Error { get; internal set; }

        public override string ToString()
        {
            return Name + (IsEmbedded ? string.Empty : " (linked)");
        }
    }

    /// <summary>
    /// Managed resources of one assembly. This is the output of the PE layer.
    /// </summary>
    public sealed class AssemblyResources
    {
        public string Path { get; internal set; }
        public string AssemblyName { get; internal set; }
        public IList<ManifestResource> Resources { get; internal set; }
        public IList<string> Warnings { get; internal set; }

        public AssemblyResources()
        {
            Resources = new List<ManifestResource>();
            Warnings = new List<string>();
        }
    }

    /// <summary>
    /// Reads embedded manifest resources without loading or executing the assembly.
    /// </summary>
    public static class PeImageReader
    {
        public static AssemblyResources Read(string path)
        {
            if (path == null) throw new ArgumentNullException("path");
            byte[] data = File.ReadAllBytes(path);
            AssemblyResources result = Read(data);
            result.Path = Path.GetFullPath(path);
            return result;
        }

        public static AssemblyResources Read(byte[] imageBytes)
        {
            if (imageBytes == null) throw new ArgumentNullException("imageBytes");

            PeImage image = PeImage.Read(imageBytes);
            if (!image.HasCli || image.MetadataRva == 0)
                throw new BadImageFormatException("Not a managed assembly (no CLI metadata).");

            CliMetadata metadata = CliMetadata.Read(image);
            var result = new AssemblyResources();
            result.AssemblyName = metadata.AssemblyName;
            result.Path = string.Empty;

            int resourcesBase = image.ResourcesRva == 0 ? -1 : image.RvaToOffset(image.ResourcesRva);
            if (resourcesBase < 0 && image.ResourcesRva != 0)
                result.Warnings.Add("CLI resources directory is not mapped.");

            foreach (ManifestResourceRecord record in metadata.ManifestResources)
            {
                var item = new ManifestResource();
                item.Name = record.Name;
                item.Offset = record.Offset;
                item.Flags = record.Flags;
                item.IsEmbedded = record.IsEmbedded;
                item.Implementation = record.ImplementationName;

                if (record.IsEmbedded)
                {
                    if (resourcesBase < 0)
                    {
                        item.Error = "No CLI resources directory.";
                    }
                    else
                    {
                        long at = (long)resourcesBase + record.Offset;
                        long resourcesEnd = (long)resourcesBase + image.ResourcesSize;
                        if (at < resourcesBase || at + 4 > resourcesEnd || at + 4 > imageBytes.Length)
                        {
                            item.Error = "Resource offset is outside the CLI resources directory.";
                        }
                        else
                        {
                            int length = ByteView.Int32(imageBytes, (int)at);
                            long dataAt = at + 4;
                            if (length < 0 || dataAt + length > resourcesEnd || dataAt + length > imageBytes.Length)
                            {
                                item.Error = "Resource length is outside the CLI resources directory.";
                            }
                            else
                            {
                                item.Data = ByteView.Slice(imageBytes, (int)dataAt, length);
                            }
                        }
                    }
                }

                result.Resources.Add(item);
            }

            return result;
        }
    }
}
