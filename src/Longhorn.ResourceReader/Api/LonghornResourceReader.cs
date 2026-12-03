using System;
using System.Collections.Generic;
using System.IO;
using Longhorn.ResourceReader.Extraction;
using Longhorn.ResourceReader.Pe;
using Longhorn.ResourceReader.Resources;

namespace Longhorn.ResourceReader
{
    /// <summary>
    /// Stable public facade for embedding Longhorn resource reading in another tool.
    /// The lower-level readers remain public as well.
    /// </summary>
    public static class LonghornResourceReader
    {
        /// <summary>Reads the CLI manifest resources of one managed assembly.</summary>
        public static AssemblyResources Open(string assemblyPath)
        {
            if (assemblyPath == null) throw new ArgumentNullException("assemblyPath");
            return PeImageReader.Read(assemblyPath);
        }

        /// <summary>Reads and parses every .resources set in an assembly.</summary>
        public static IList<ResourceSet> ReadResourceSets(string assemblyPath)
        {
            return ReadResourceSets(Open(assemblyPath));
        }

        /// <summary>Reads and parses every .resources set in an already opened assembly.</summary>
        public static IList<ResourceSet> ReadResourceSets(AssemblyResources assembly)
        {
            if (assembly == null) throw new ArgumentNullException("assembly");
            var sets = new List<ResourceSet>();
            foreach (ManifestResource resource in assembly.Resources)
            {
                if (!resource.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) continue;
                if (resource.Data == null) continue;
                sets.Add(ResourceSetReader.Read(resource.Data, resource.Name));
            }
            return sets;
        }

        /// <summary>Extracts one managed assembly.</summary>
        public static ExtractionSummary Extract(string assemblyPath, string outputDirectory)
        {
            return Extract(assemblyPath, outputDirectory, new ExtractionOptions());
        }

        /// <summary>Extracts one managed assembly with explicit options.</summary>
        public static ExtractionSummary Extract(string assemblyPath, string outputDirectory, ExtractionOptions options)
        {
            if (assemblyPath == null) throw new ArgumentNullException("assemblyPath");
            return ResourceExtractor.Extract(new[] { PeImageReader.Read(assemblyPath) }, outputDirectory, options);
        }

        /// <summary>Extracts several managed assemblies into one output tree.</summary>
        public static ExtractionSummary Extract(IEnumerable<string> assemblyPaths, string outputDirectory, ExtractionOptions options)
        {
            if (assemblyPaths == null) throw new ArgumentNullException("assemblyPaths");
            var assemblies = new List<AssemblyResources>();
            foreach (string path in assemblyPaths)
            {
                assemblies.Add(PeImageReader.Read(path));
            }
            return ResourceExtractor.Extract(assemblies, outputDirectory, options);
        }

        /// <summary>
        /// Extracts every managed assembly in a directory. Native DLLs are skipped
        /// and recorded in the summary.
        /// </summary>
        public static ExtractionSummary ExtractDirectory(string directory, string outputDirectory, bool recursive, ExtractionOptions options)
        {
            if (directory == null) throw new ArgumentNullException("directory");
            if (options == null) options = new ExtractionOptions();

            var assemblies = new List<AssemblyResources>();
            var summary = new ExtractionSummary();
            foreach (string path in FindAssemblies(directory, recursive))
            {
                try
                {
                    assemblies.Add(PeImageReader.Read(path));
                }
                catch (Exception ex)
                {
                    summary.Errors.Add(path + ": " + ex.Message);
                }
            }
            ExtractionSummary extracted = ResourceExtractor.Extract(assemblies, outputDirectory, options);
            extracted.Errors.InsertRange(0, summary.Errors);
            return extracted;
        }

        /// <summary>Finds *.dll / *.exe candidates in a directory.</summary>
        public static IList<string> FindAssemblies(string directory, bool recursive)
        {
            if (directory == null) throw new ArgumentNullException("directory");
            if (!Directory.Exists(directory)) throw new DirectoryNotFoundException(directory);

            SearchOption option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            var files = new List<string>();
            files.AddRange(Directory.GetFiles(directory, "*.dll", option));
            files.AddRange(Directory.GetFiles(directory, "*.exe", option));
            files.Sort(StringComparer.OrdinalIgnoreCase);
            return files;
        }
    }
}
