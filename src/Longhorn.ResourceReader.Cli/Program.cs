using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Longhorn.ResourceReader.Extraction;
using Longhorn.ResourceReader.Pe;
using Longhorn.ResourceReader.Resources;

namespace Longhorn.ResourceReader.Cli
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try { Console.OutputEncoding = Encoding.UTF8; }
            catch { /* console encoding is best effort */ }

            if (args.Length == 0 || IsHelp(args[0]))
            {
                PrintUsage();
                return args.Length == 0 ? 2 : 0;
            }

            string command = args[0].ToLowerInvariant();
            try
            {
                switch (command)
                {
                    case "list": return ListCommand(args);
                    case "info": return InfoCommand(args);
                    case "extract": return ExtractCommand(args);
                    case "strings": return StringsCommand(args);
                    default:
                        Console.Error.WriteLine("Unknown command: " + args[0]);
                        PrintUsage();
                        return 2;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("error: " + ex.Message);
                return 1;
            }
        }

        private static bool IsHelp(string value)
        {
            return value == "-h" || value == "--help" || value == "/?" || value == "help";
        }

        private static void PrintUsage()
        {
            Console.WriteLine("Longhorn.ResourceReader.Cli - read Longhorn/.NET .resources without BinaryFormatter");
            Console.WriteLine();
            Console.WriteLine("usage:");
            Console.WriteLine("  ResourceReader.Cli list <assembly>");
            Console.WriteLine("  ResourceReader.Cli info <assembly|directory> [-r]");
            Console.WriteLine("  ResourceReader.Cli extract <assembly|directory>... -o <out> [-r] [--no-unknown] [--no-direct] [--overwrite] [--no-csv] [--no-strings]");
            Console.WriteLine("  ResourceReader.Cli strings <assembly|directory>... [-r] [-o <file>]");
            Console.WriteLine();
            Console.WriteLine("examples:");
            Console.WriteLine("  ResourceReader.Cli info \"Files\\4074 Tiles\\Microsoft.Windows.WCPClient.dll\"");
            Console.WriteLine("  ResourceReader.Cli extract \"Files\\4074 Tiles\" -o out -r");
            Console.WriteLine("  ResourceReader.Cli list \"Files\\4015 Tiles\\Multimedia\\MediaUXBarPart.dll\"");
        }

        private static int ListCommand(string[] args)
        {
            if (args.Length < 2) { PrintUsage(); return 2; }
            AssemblyResources assembly = PeImageReader.Read(args[1]);
            Console.WriteLine("assembly: " + (assembly.AssemblyName ?? "(none)"));
            Console.WriteLine("path: " + assembly.Path);
            Console.WriteLine();

            int sets = 0;
            int entries = 0;
            int direct = 0;
            foreach (ManifestResource manifest in assembly.Resources)
            {
                if (!manifest.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) continue;
                if (manifest.Data == null)
                {
                    Console.WriteLine("RESOURCE SET " + manifest.Name + " : " + (manifest.Error ?? "no data"));
                    continue;
                }
                ResourceSet set = ResourceSetReader.Read(manifest.Data, manifest.Name);
                sets++;
                entries += set.Entries.Count;
                Console.WriteLine("RESOURCE SET " + set.Name + "  v" + set.FormatVersion + "  (" + set.Entries.Count + " entries)");
                foreach (ResourceEntry entry in set.Entries)
                {
                    Console.WriteLine(string.Format("  {0,-42} {1,-10} {2,9}  {3}",
                        entry.Name, entry.Kind, entry.ByteLength, ShortType(entry.TypeName)));
                }
                Console.WriteLine();
            }

            Console.WriteLine();
            foreach (ManifestResource manifest in assembly.Resources)
            {
                if (manifest.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase) || manifest.Data == null) continue;
                direct++;
                Console.WriteLine(string.Format("  {0,-42} embedded  {1,9}  {2}",
                    manifest.Name, manifest.Data.Length, ExtensionDetector.Detect(manifest.Name, manifest.Data, ResourceValueKind.Bytes)));
            }
            if (direct > 0) Console.WriteLine();

            Console.WriteLine("sets=" + sets + " entries=" + entries + " direct=" + direct);
            return 0;
        }

        private static int InfoCommand(string[] args)
        {
            if (args.Length < 2) { PrintUsage(); return 2; }
            bool recursive = args.Any(a => a == "-r" || a == "--recursive");
            List<string> files = ResolveFiles(args.Skip(1).Where(a => a != "-r" && a != "--recursive").ToList(), recursive);
            int index = 0;
            foreach (string file in files)
            {
                if (index++ > 0) Console.WriteLine();
                try
                {
                    AssemblyResources assembly = PeImageReader.Read(file);
                    int manifestCount = assembly.Resources.Count;
                    int sets = 0;
                    int entries = 0;
                    int direct = 0;
                    foreach (ManifestResource manifest in assembly.Resources)
                    {
                        if (!manifest.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) continue;
                        if (manifest.Data == null) continue;
                        try
                        {
                            ResourceSet set = ResourceSetReader.Read(manifest.Data, manifest.Name);
                            sets++;
                            entries += set.Entries.Count;
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine("  " + manifest.Name + ": " + ex.Message);
                        }
                    }
                    Console.WriteLine(file);
                    Console.WriteLine("  assembly: " + (assembly.AssemblyName ?? "(none)"));
                    Console.WriteLine("  manifest resources: " + manifestCount);
                    Console.WriteLine("  .resources sets: " + sets);
                    Console.WriteLine("  resource entries: " + entries);
                    foreach (ManifestResource manifest in assembly.Resources)
                    {
                        if (!manifest.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase) && manifest.Data != null) direct++;
                    }
                    Console.WriteLine("  direct embedded resources: " + direct);
                }
                catch (Exception ex)
                {
                    Console.WriteLine(file);
                    Console.WriteLine("  skip: " + ex.Message);
                }
            }
            return 0;
        }

        private static int ExtractCommand(string[] args)
        {
            string output = null;
            bool recursive = false;
            bool includeUnknown = true;
            bool includeDirect = true;
            bool overwrite = false;
            bool csv = true;
            bool strings = true;
            var inputs = new List<string>();

            for (int i = 1; i < args.Length; i++)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "-o":
                    case "--out":
                        if (i + 1 >= args.Length) throw new ArgumentException("Missing value for " + arg);
                        output = args[++i];
                        break;
                    case "-r":
                    case "--recursive":
                        recursive = true;
                        break;
                    case "--no-unknown":
                        includeUnknown = false;
                        break;
                    case "--no-direct":
                        includeDirect = false;
                        break;
                    case "--overwrite":
                        overwrite = true;
                        break;
                    case "--no-csv":
                        csv = false;
                        break;
                    case "--no-strings":
                        strings = false;
                        break;
                    default:
                        if (arg.StartsWith("-", StringComparison.Ordinal)) throw new ArgumentException("Unknown option: " + arg);
                        inputs.Add(arg);
                        break;
                }
            }

            if (output == null || inputs.Count == 0) { PrintUsage(); return 2; }

            var assemblies = new List<AssemblyResources>();
            foreach (string file in ResolveFiles(inputs, recursive))
            {
                try
                {
                    assemblies.Add(PeImageReader.Read(file));
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("skip " + file + ": " + ex.Message);
                }
            }

            if (assemblies.Count == 0) { Console.Error.WriteLine("No managed assemblies found."); return 1; }

            var options = new ExtractionOptions();
            options.IncludeUnknown = includeUnknown;
            options.IncludeDirect = includeDirect;
            options.Overwrite = overwrite;
            options.WriteCsv = csv;
            options.WriteStrings = strings;
            ExtractionSummary summary = ResourceExtractor.Extract(assemblies, output, options);
            Console.WriteLine(summary.Format());
            foreach (string error in summary.Errors) Console.Error.WriteLine(error);
            return summary.Failures == 0 ? 0 : 1;
        }

        private static int StringsCommand(string[] args)
        {
            string output = null;
            bool recursive = false;
            var inputs = new List<string>();
            for (int i = 1; i < args.Length; i++)
            {
                string arg = args[i];
                if (arg == "-o" || arg == "--out")
                {
                    if (i + 1 >= args.Length) throw new ArgumentException("Missing value for " + arg);
                    output = args[++i];
                }
                else if (arg == "-r" || arg == "--recursive")
                {
                    recursive = true;
                }
                else if (arg.StartsWith("-", StringComparison.Ordinal))
                {
                    throw new ArgumentException("Unknown option: " + arg);
                }
                else
                {
                    inputs.Add(arg);
                }
            }
            if (inputs.Count == 0) { PrintUsage(); return 2; }

            var lines = new StringBuilder();
            lines.AppendLine("assembly\tresource_set\tkey\tvalue");
            int count = 0;
            foreach (string file in ResolveFiles(inputs, recursive))
            {
                try
                {
                    AssemblyResources assembly = PeImageReader.Read(file);
                    string assemblyName = assembly.AssemblyName ?? Path.GetFileNameWithoutExtension(file);
                    foreach (ManifestResource manifest in assembly.Resources)
                    {
                        if (!manifest.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase) || manifest.Data == null) continue;
                        ResourceSet set;
                        try { set = ResourceSetReader.Read(manifest.Data, manifest.Name); }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine("skip " + manifest.Name + ": " + ex.Message);
                            continue;
                        }
                        foreach (ResourceEntry entry in set.Entries)
                        {
                            if (entry.Kind != ResourceValueKind.String) continue;
                            string value = (entry.Value as string) ?? string.Empty;
                            lines.Append(assemblyName).Append('\t')
                                 .Append(manifest.Name).Append('\t')
                                 .Append(entry.Name).Append('\t')
                                 .Append(value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ')).AppendLine();
                            count++;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("skip " + file + ": " + ex.Message);
                }
            }

            if (output != null) File.WriteAllText(output, lines.ToString(), new UTF8Encoding(true));
            else Console.Write(lines.ToString());
            Console.Error.WriteLine("strings=" + count);
            return 0;
        }

        private static List<string> ResolveFiles(IEnumerable<string> inputs, bool recursive)
        {
            var files = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string input in inputs)
            {
                if (File.Exists(input))
                {
                    if (seen.Add(Path.GetFullPath(input))) files.Add(input);
                    continue;
                }
                if (Directory.Exists(input))
                {
                    SearchOption option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
                    foreach (string pattern in new[] { "*.dll", "*.exe" })
                    {
                        foreach (string file in Directory.GetFiles(input, pattern, option))
                        {
                            if (seen.Add(Path.GetFullPath(file))) files.Add(file);
                        }
                    }
                    continue;
                }
                throw new FileNotFoundException("Input not found: " + input);
            }
            files.Sort(StringComparer.OrdinalIgnoreCase);
            return files;
        }

        private static string ShortType(string type)
        {
            if (string.IsNullOrEmpty(type)) return string.Empty;
            int comma = type.IndexOf(',');
            return comma >= 0 ? type.Substring(0, comma) : type;
        }
    }
}


