using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Longhorn.ResourceReader.Pe;
using Longhorn.ResourceReader.Resources;
using Longhorn.ResourceReader.Util;

namespace Longhorn.ResourceReader.Extraction
{
    public sealed class ExtractionOptions
    {
        public bool IncludeUnknown = true;
        public bool IncludeDirect = true;
        public bool WriteStrings = true;
        public bool WriteCsv = true;
        public bool Overwrite = false;
    }

    public sealed class ExtractionSummary
    {
        public int Assemblies;
        public int ResourceSets;
        public int Entries;
        public int Strings;
        public int Baml;
        public int ImageData;
        public int MemoryStreams;
        public int Bytes;
        public int Primitives;
        public int Unknown;
        public int Failures;
        public int Files;
        public readonly List<string> Errors = new List<string>();

        public void Add(ExtractionSummary other)
        {
            Assemblies += other.Assemblies;
            ResourceSets += other.ResourceSets;
            Entries += other.Entries;
            Strings += other.Strings;
            Baml += other.Baml;
            ImageData += other.ImageData;
            MemoryStreams += other.MemoryStreams;
            Bytes += other.Bytes;
            Primitives += other.Primitives;
            Unknown += other.Unknown;
            Failures += other.Failures;
            Files += other.Files;
            Errors.AddRange(other.Errors);
        }

        public string Format()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "assemblies={0} sets={1} entries={2} strings={3} baml={4} imageData={5} memoryStream={6} bytes={7} primitives={8} unknown={9} failures={10} files={11}",
                Assemblies, ResourceSets, Entries, Strings, Baml, ImageData, MemoryStreams, Bytes, Primitives, Unknown, Failures, Files);
        }
    }

    /// <summary>
    /// Extracts Longhorn resource sets to disk and writes a machine-readable index.
    /// </summary>
    public static class ResourceExtractor
    {
        public static ExtractionSummary Extract(IEnumerable<AssemblyResources> assemblies, string outputRoot, ExtractionOptions options)
        {
            if (assemblies == null) throw new ArgumentNullException("assemblies");
            if (outputRoot == null) throw new ArgumentNullException("outputRoot");
            if (options == null) options = new ExtractionOptions();

            Directory.CreateDirectory(outputRoot);
            string filesRoot = Path.Combine(outputRoot, "files");
            Directory.CreateDirectory(filesRoot);

            var summary = new ExtractionSummary();
            var csv = new StringBuilder();
            var strings = new StringBuilder();
            csv.AppendLine("assembly,assembly_path,resource_set,format,key,type,kind,output,bytes,sha256,mime,mime_source");
            strings.AppendLine("assembly\tresource_set\tkey\tvalue");

            foreach (AssemblyResources assembly in assemblies)
            {
                summary.Assemblies++;
                string assemblyName = string.IsNullOrEmpty(assembly.AssemblyName)
                    ? Path.GetFileNameWithoutExtension(assembly.Path ?? "assembly")
                    : assembly.AssemblyName;
                string assemblyDir = Path.Combine(filesRoot, SafePath.FileName(assemblyName));

                foreach (string warning in assembly.Warnings)
                {
                    summary.Errors.Add(assemblyName + ": " + warning);
                }

                foreach (ManifestResource resource in assembly.Resources)
                {
                    if (!resource.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase))
                    {
                        if (options.IncludeDirect) ExtractDirect(assembly, resource, assemblyName, assemblyDir, outputRoot, options, summary, csv);
                        continue;
                    }
                    if (resource.Data == null)
                    {
                        summary.Failures++;
                        summary.Errors.Add(assemblyName + "/" + resource.Name + ": " + (resource.Error ?? "no data"));
                        continue;
                    }

                    ResourceSet set;
                    try
                    {
                        set = ResourceSetReader.Read(resource.Data, resource.Name);
                    }
                    catch (Exception ex)
                    {
                        summary.Failures++;
                        summary.Errors.Add(assemblyName + "/" + resource.Name + ": " + ex.Message);
                        continue;
                    }

                    summary.ResourceSets++;
                    string setDir = Path.Combine(assemblyDir, SafePath.FileName(resource.Name));

                    foreach (ResourceEntry entry in set.Entries)
                    {
                        summary.Entries++;
                        string kind;
                        string output = string.Empty;
                        int byteCount = entry.ByteLength;
                        string hash = string.Empty;
                        string mime = string.Empty;
                        string mimeSource = string.Empty;

                        if (entry.Kind == ResourceValueKind.String)
                        {
                            summary.Strings++;
                            kind = "string";
                            mime = "text/plain";
                            mimeSource = "resource";
                            strings.Append(assemblyName).Append('\t')
                                .Append(resource.Name).Append('\t')
                                .Append(entry.Name).Append('\t')
                                .Append(Flatten(entry.Value as string)).AppendLine();
                        }
                        else if (entry.Kind == ResourceValueKind.Null)
                        {
                            kind = "null";
                        }
                        else if (entry.Kind == ResourceValueKind.Primitive)
                        {
                            summary.Primitives++;
                            kind = "primitive";
                        }
                        else
                        {
                            byte[] data = entry.RawValue ?? entry.Value as byte[];
                            if (data == null)
                            {
                                summary.Unknown++;
                                kind = "unknown";
                            }
                            else
                            {
                                switch (entry.Kind)
                                {
                                    case ResourceValueKind.Baml: summary.Baml++; kind = "baml"; break;
                                    case ResourceValueKind.ImageData: summary.ImageData++; kind = "image"; break;
                                    case ResourceValueKind.MemoryStream: summary.MemoryStreams++; kind = "memorystream"; break;
                                    case ResourceValueKind.Bytes: summary.Bytes++; kind = "bytes"; break;
                                    default: summary.Unknown++; kind = "unknown"; break;
                                }

                                MimeTypeInfo detected = DetectMime(entry.Name, data);
                                mime = detected.MimeType;
                                mimeSource = detected.Source;

                                if (kind != "unknown" || options.IncludeUnknown)
                                {
                                    string extension = ExtensionDetector.Detect(entry.Name, data, entry.Kind);
                                    string baseName = SafePath.FileName(ExtensionDetector.StripKnownExtension(entry.Name));
                                    string path = SafePath.GetUniqueFile(setDir, baseName + extension, options.Overwrite);
                                    File.WriteAllBytes(path, data);
                                    output = Relative(outputRoot, path);
                                    summary.Files++;
                                    byteCount = data.Length;
                                    hash = Hashing.Sha256Hex(data);
                                }
                            }
                        }

                        csv.Append(Csv(assemblyName)).Append(',')
                           .Append(Csv(assembly.Path)).Append(',')
                           .Append(Csv(resource.Name)).Append(',')
                           .Append(set.FormatVersion).Append(',')
                           .Append(Csv(entry.Name)).Append(',')
                           .Append(Csv(entry.TypeName)).Append(',')
                           .Append(kind).Append(',')
                           .Append(Csv(output)).Append(',')
                           .Append(byteCount.ToString(CultureInfo.InvariantCulture)).Append(',')
                           .Append(hash).Append(',')
                           .Append(Csv(mime)).Append(',')
                           .Append(Csv(mimeSource)).AppendLine();
                    }
                }
            }

            if (options.WriteCsv)
                File.WriteAllText(Path.Combine(outputRoot, "resources.csv"), csv.ToString(), new UTF8Encoding(true));
            if (options.WriteStrings)
                File.WriteAllText(Path.Combine(outputRoot, "strings.tsv"), strings.ToString(), new UTF8Encoding(true));

            return summary;
        }

        private static void ExtractDirect(AssemblyResources assembly, ManifestResource resource, string assemblyName,
            string assemblyDir, string outputRoot, ExtractionOptions options, ExtractionSummary summary, StringBuilder csv)
        {
            if (resource.Data == null)
            {
                summary.Failures++;
                summary.Errors.Add(assemblyName + "/" + resource.Name + ": " + (resource.Error ?? "no data"));
                return;
            }

            summary.Entries++;
            byte[] data = resource.Data;
            ResourceValueKind kind = GuessDirectKind(resource.Name, data);
            string kindName;
            switch (kind)
            {
                case ResourceValueKind.Baml: summary.Baml++; kindName = "baml"; break;
                case ResourceValueKind.ImageData: summary.ImageData++; kindName = "image"; break;
                default: summary.Bytes++; kindName = "bytes"; break;
            }

            string dir = Path.Combine(assemblyDir, "_embedded");
            string extension = ExtensionDetector.Detect(resource.Name, data, kind);
            string baseName = SafePath.FileName(ExtensionDetector.StripKnownExtension(resource.Name));
            string path = SafePath.GetUniqueFile(dir, baseName + extension, options.Overwrite);
            File.WriteAllBytes(path, data);
            summary.Files++;
            MimeTypeInfo mime = DetectMime(resource.Name, data);

            csv.Append(Csv(assemblyName)).Append(',')
               .Append(Csv(assembly.Path)).Append(',')
               .Append("(embedded)").Append(',')
               .Append('0').Append(',')
               .Append(Csv(resource.Name)).Append(',')
               .Append("embedded").Append(',')
               .Append(kindName).Append(',')
               .Append(Csv(Relative(outputRoot, path))).Append(',')
               .Append(data.Length.ToString(CultureInfo.InvariantCulture)).Append(',')
               .Append(Hashing.Sha256Hex(data)).Append(',')
               .Append(Csv(mime.MimeType)).Append(',')
               .Append(Csv(mime.Source)).AppendLine();
        }

        private static MimeTypeInfo DetectMime(string key, byte[] data)
        {
            try
            {
                return WindowsMimeDetector.Detect(key, data);
            }
            catch
            {
                var fallback = new MimeTypeInfo();
                fallback.MimeType = "application/octet-stream";
                fallback.Source = "unknown";
                fallback.Extension = ExtensionDetector.Detect(key, data, ResourceValueKind.Bytes);
                return fallback;
            }
        }

        private static ResourceValueKind GuessDirectKind(string name, byte[] data)
        {
            if (name.EndsWith(".baml", StringComparison.OrdinalIgnoreCase)) return ResourceValueKind.Baml;
            if (data != null)
            {
                if (data.Length >= 8 && data[0] == 0x89 && data[1] == 0x50) return ResourceValueKind.ImageData;
                if (data.Length >= 4 && data[0] == 0x00 && data[1] == 0x00 && data[2] == 0x01 && data[3] == 0x00) return ResourceValueKind.ImageData;
                if (data.Length >= 2 && data[0] == 0x42 && data[1] == 0x4d) return ResourceValueKind.ImageData;
                if (data.Length >= 3 && data[0] == 0xff && data[1] == 0xd8 && data[2] == 0xff) return ResourceValueKind.ImageData;
                if (data.Length >= 4 && data[0] == 0x00 && data[1] == 0x01 && data[2] == 0x00 && data[3] == 0x00) return ResourceValueKind.Baml;
            }
            return ResourceValueKind.Bytes;
        }

        private static string Relative(string root, string path)
        {
            string fullRoot = Path.GetFullPath(root);
            if (!fullRoot.EndsWith(Path.DirectorySeparatorChar.ToString())) fullRoot += Path.DirectorySeparatorChar;
            string fullPath = Path.GetFullPath(path);
            if (fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                return fullPath.Substring(fullRoot.Length);
            return fullPath;
        }

        private static string Flatten(string value)
        {
            if (value == null) return string.Empty;
            return value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        }

        private static string Csv(string value)
        {
            if (value == null) return string.Empty;
            if (value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}

