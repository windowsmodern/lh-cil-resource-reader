using System;
using System.Collections.Generic;

namespace Longhorn.ResourceReader.Resources
{
    public enum ResourceValueKind
    {
        Null,
        String,
        Bytes,
        MemoryStream,
        Baml,
        ImageData,
        Primitive,
        Unknown
    }

    /// <summary>
    /// One logical value from a .resources file.
    /// </summary>
    public sealed class ResourceEntry
    {
        public string Name { get; internal set; }
        public string TypeName { get; internal set; }
        public int TypeCodeOrIndex { get; internal set; }
        public ResourceValueKind Kind { get; internal set; }
        public object Value { get; internal set; }
        public byte[] RawValue { get; internal set; }
        public long DataOffset { get; internal set; }
        public bool Truncated { get; internal set; }

        public int ByteLength
        {
            get
            {
                if (RawValue != null) return RawValue.Length;
                if (Value is string) return System.Text.Encoding.UTF8.GetByteCount((string)Value);
                return 0;
            }
        }

        public override string ToString()
        {
            return Name + " [" + Kind + "]";
        }
    }

    /// <summary>
    /// A parsed .resources file (one resource set).
    /// </summary>
    public sealed class ResourceSet
    {
        public string Name { get; internal set; }
        public int FormatVersion { get; internal set; }
        public string ReaderType { get; internal set; }
        public string ResourceSetType { get; internal set; }
        public IList<string> TypeNames { get; internal set; }
        public IList<ResourceEntry> Entries { get; internal set; }
        public int DeclaredResourceCount { get; internal set; }
        public byte[] Blob { get; internal set; }

        public ResourceSet()
        {
            TypeNames = new List<string>();
            Entries = new List<ResourceEntry>();
        }

        public override string ToString()
        {
            return Name + " (v" + FormatVersion + ", " + Entries.Count + " entries)";
        }
    }
}
