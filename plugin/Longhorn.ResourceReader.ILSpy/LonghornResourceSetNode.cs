using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ICSharpCode.ILSpy;
using ICSharpCode.ILSpy.TextView;
using ICSharpCode.ILSpy.TreeNodes;
using ICSharpCode.ILSpy.ViewModels;
using Longhorn.ResourceReader.Resources;
using Longhorn.ResourceReader.Util;

namespace Longhorn.ResourceReader.ILSpy
{
    /// <summary>
    /// A resource node that renders a parsed Longhorn/.NET .resources listing
    /// in ILSpy's text view.
    /// </summary>
    public sealed class LonghornResourceSetNode : ResourceEntryNode
    {
        public LonghornResourceSetNode(string key, Func<Stream> openStream)
            : base(key, openStream)
        {
        }

        public override bool View(TabPageModel tabPage)
        {
            tabPage.SupportsLanguageSwitching = false;
            tabPage.ShowTextView(delegate(DecompilerTextView textView)
            {
                textView.RunWithCancellation((CancellationToken token) => Task.Factory.StartNew(delegate
                {
                    var output = new AvalonEditTextOutput();
                    try
                    {
                        WriteListing(output, token);
                    }
                    catch (Exception ex)
                    {
                        output.Write(ex.ToString());
                    }
                    return output;
                }, token)).Then(delegate(AvalonEditTextOutput output)
                {
                    textView.ShowNode(output, this, null);
                }).HandleExceptions();
            });
            return true;
        }

        private void WriteListing(AvalonEditTextOutput output, CancellationToken token)
        {
            byte[] data;
            using (Stream stream = OpenStream())
            {
                using (var memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    data = memory.ToArray();
                }
            }

            ResourceSet set = ResourceSetReader.Read(data, "resources");
            Line(output, "Longhorn/.NET .resources  v" + set.FormatVersion);
            Line(output, "Entries: " + set.Entries.Count);
            Line(output, "Reader: " + set.ReaderType);
            Line(output, "Resource set: " + set.ResourceSetType);
            if (set.TypeNames.Count > 0)
            {
                Line(output, "Type table:");
                foreach (string typeName in set.TypeNames) Line(output, "  " + typeName);
            }
            Line(output, string.Empty);
            Line(output, "KIND          SIZE  KEY / VALUE");

            foreach (ResourceEntry entry in set.Entries)
            {
                token.ThrowIfCancellationRequested();
                string kind = entry.Kind.ToString();
                string size = entry.ByteLength.ToString();
                Line(output, Pad(kind, 12) + "  " + PadLeft(size, 6) + "  " + entry.Name);

                if (entry.Kind == ResourceValueKind.String)
                {
                    string value = (entry.Value as string) ?? string.Empty;
                    value = value.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
                    if (value.Length > 160) value = value.Substring(0, 160) + "...";
                    Line(output, "              " + value);
                }
                else if (entry.RawValue != null)
                {
                    Line(output, "              " + entry.TypeName + "  sha256=" + Hashing.Sha256Hex(entry.RawValue));
                }
            }
        }

        private static void Line(AvalonEditTextOutput output, string text)
        {
            output.Write(text);
            output.Write("\n");
        }

        private static string Pad(string value, int width)
        {
            if (value == null) value = string.Empty;
            return value.Length >= width ? value : value + new string(' ', width - value.Length);
        }

        private static string PadLeft(string value, int width)
        {
            if (value == null) value = string.Empty;
            return value.Length >= width ? value : new string(' ', width - value.Length) + value;
        }
    }
}

