using System;
using System.Collections.Generic;
using System.Text;
using Longhorn.ResourceReader.Util;

namespace Longhorn.ResourceReader.Pe
{
    internal sealed class MetadataTableInfo
    {
        public int RowCount;
        public int RowSize;
        public int Offset;
    }

    /// <summary>
    /// Reader for the ECMA-335 metadata table stream (#~ / #-).
    /// Only table layout is implemented; that is enough to reach ManifestResource.
    /// </summary>
    internal sealed class MetadataTables
    {
        private readonly int[] _rows = new int[64];
        private readonly MetadataTableInfo[] _tables = new MetadataTableInfo[64];
        private byte[] _tableData;

        public byte[] Strings { get; private set; }
        public byte[] TableData { get { return _tableData; } }
        public int StringIndexSize { get; private set; }
        public int GuidIndexSize { get; private set; }
        public int BlobIndexSize { get; private set; }

        public int RowCount(int table)
        {
            return table >= 0 && table < 64 ? _rows[table] : 0;
        }

        public int GetRowOffset(int table, int row)
        {
            MetadataTableInfo info = _tables[table];
            if (info == null || row < 0 || row >= info.RowCount)
                throw new ArgumentOutOfRangeException("row");
            return info.Offset + row * info.RowSize;
        }

        public string ReadString(int index)
        {
            if (Strings == null || index <= 0 || index >= Strings.Length) return string.Empty;
            int end = index;
            while (end < Strings.Length && Strings[end] != 0) end++;
            return Encoding.UTF8.GetString(Strings, index, end - index);
        }

        public int ReadStringIndex(int offset)
        {
            return StringIndexSize == 2 ? ByteView.UInt16(_tableData, offset) : ByteView.Int32(_tableData, offset);
        }

        public int ReadTableIndex(int offset, int targetTable)
        {
            int size = _rows[targetTable] < 65536 ? 2 : 4;
            return size == 2 ? ByteView.UInt16(_tableData, offset) : ByteView.Int32(_tableData, offset);
        }

        public int ReadCodedIndex(int offset, int[] targets)
        {
            int bits = 0;
            int n = targets.Length - 1;
            while (n > 0) { bits++; n >>= 1; }
            int max = 0;
            foreach (int t in targets) if (_rows[t] > max) max = _rows[t];
            int size = max < (1 << (16 - bits)) ? 2 : 4;
            return size == 2 ? ByteView.UInt16(_tableData, offset) : ByteView.Int32(_tableData, offset);
        }

        public static readonly int[] HasConstant = { 0x04, 0x08, 0x17 };
        public static readonly int[] HasCustomAttribute =
        {
            0x06, 0x04, 0x01, 0x02, 0x08, 0x09, 0x0a, 0x00, 0x0e, 0x17, 0x14,
            0x11, 0x1a, 0x1b, 0x20, 0x23, 0x26, 0x27, 0x28, 0x2a, 0x2c, 0x2b
        };
        public static readonly int[] HasFieldMarshal = { 0x04, 0x08 };
        public static readonly int[] HasDeclSecurity = { 0x02, 0x06, 0x20 };
        public static readonly int[] MemberRefParent = { 0x02, 0x01, 0x1a, 0x06, 0x1b };
        public static readonly int[] HasSemantics = { 0x14, 0x17 };
        public static readonly int[] MethodDefOrRef = { 0x06, 0x0a };
        public static readonly int[] MemberForwarded = { 0x04, 0x06 };
        public static readonly int[] Implementation = { 0x26, 0x23, 0x27 };
        public static readonly int[] CustomAttributeType = { 0x06, 0x0a, 0x00, 0x00, 0x00 };
        public static readonly int[] ResolutionScope = { 0x00, 0x1a, 0x23, 0x01 };
        public static readonly int[] TypeDefOrRef = { 0x02, 0x01, 0x1b };
        public static readonly int[] TypeOrMethodDef = { 0x02, 0x06 };

        public static MetadataTables Read(byte[] tableStream, byte[] stringHeap)
        {
            var tables = new MetadataTables();
            tables.Strings = stringHeap;
            tables.Parse(tableStream);
            return tables;
        }

        private void Parse(byte[] data)
        {
            if (data == null || data.Length < 24)
                throw new BadImageFormatException("Metadata table stream is truncated.");

            _tableData = data;
            int p = 4; // Reserved
            p++; // major
            p++; // minor
            byte heapSizes = data[p++];
            p++; // reserved
            ulong valid = ByteView.UInt64(data, p); p += 8;
            p += 8; // sorted

            StringIndexSize = (heapSizes & 0x01) != 0 ? 4 : 2;
            GuidIndexSize = (heapSizes & 0x02) != 0 ? 4 : 2;
            BlobIndexSize = (heapSizes & 0x04) != 0 ? 4 : 2;

            int present = 0;
            for (int i = 0; i < 64; i++)
            {
                if ((valid & (1UL << i)) != 0) present++;
                _tables[i] = new MetadataTableInfo();
            }
            if (p + present * 4 > data.Length)
                throw new BadImageFormatException("Metadata row-count table is truncated.");

            for (int i = 0; i < 64; i++)
            {
                if ((valid & (1UL << i)) == 0) continue;
                _rows[i] = ByteView.Int32(data, p);
                p += 4;
                if (_rows[i] < 0) throw new BadImageFormatException("Negative metadata row count.");
            }

            int offset = p;
            for (int i = 0; i < 64; i++)
            {
                if (_rows[i] == 0) continue;
                int size = RowSize(i);
                _tables[i].RowCount = _rows[i];
                _tables[i].RowSize = size;
                _tables[i].Offset = offset;
                long next = (long)offset + (long)_rows[i] * size;
                if (next > data.Length) throw new BadImageFormatException("Metadata table 0x" + i.ToString("x2") + " extends past the stream.");
                offset = (int)next;
            }
        }

        private int StringSize { get { return StringIndexSize; } }
        private int GuidSize { get { return GuidIndexSize; } }
        private int BlobSize { get { return BlobIndexSize; } }

        private int Table(int table)
        {
            return _rows[table] < 65536 ? 2 : 4;
        }

        private int Coded(params int[] targets)
        {
            int bits = 0;
            int n = targets.Length - 1;
            while (n > 0) { bits++; n >>= 1; }
            int max = 0;
            foreach (int t in targets)
            {
                if (_rows[t] > max) max = _rows[t];
            }
            int threshold = 1 << (16 - bits);
            return max < threshold ? 2 : 4;
        }

        private int RowSize(int table)
        {
            switch (table)
            {
                case 0x00: return 2 + StringSize + GuidSize * 3;
                case 0x01: return Coded(ResolutionScope) + StringSize * 2;
                case 0x02: return 4 + StringSize * 2 + Coded(TypeDefOrRef) + Table(0x04) + Table(0x06);
                case 0x03: return Table(0x04);
                case 0x04: return 2 + StringSize + BlobSize;
                case 0x05: return Table(0x06);
                case 0x06: return 4 + 2 + 2 + StringSize + BlobSize + Table(0x08);
                case 0x07: return Table(0x08);
                case 0x08: return 2 + 2 + StringSize;
                case 0x09: return Table(0x02) + Coded(TypeDefOrRef);
                case 0x0a: return Coded(MemberRefParent) + StringSize + BlobSize;
                case 0x0b: return 2 + Coded(HasConstant) + BlobSize;
                case 0x0c: return Coded(HasCustomAttribute) + Coded(CustomAttributeType) + BlobSize;
                case 0x0d: return Coded(HasFieldMarshal) + BlobSize;
                case 0x0e: return 2 + Coded(HasDeclSecurity) + BlobSize;
                case 0x0f: return 2 + 4 + Table(0x02);
                case 0x10: return 4 + Table(0x04);
                case 0x11: return BlobSize;
                case 0x12: return Table(0x02) + Table(0x14);
                case 0x13: return Table(0x14);
                case 0x14: return 2 + StringSize + Coded(TypeDefOrRef);
                case 0x15: return Table(0x02) + Table(0x17);
                case 0x16: return Table(0x17);
                case 0x17: return 2 + StringSize + BlobSize;
                case 0x18: return 2 + Table(0x06) + Coded(HasSemantics);
                case 0x19: return Table(0x02) + Coded(MethodDefOrRef) * 2;
                case 0x1a: return StringSize;
                case 0x1b: return BlobSize;
                case 0x1c: return 2 + Coded(MemberForwarded) + StringSize + Table(0x1a);
                case 0x1d: return 4 + Table(0x04);
                case 0x1e: return 4 + 4;
                case 0x1f: return 4;
                case 0x20: return 4 + 8 + 4 + BlobSize + StringSize * 2;
                case 0x21: return 4;
                case 0x22: return 4 + 4 + 4;
                case 0x23: return 8 + 4 + BlobSize + StringSize * 2 + BlobSize;
                case 0x24: return 4 + Table(0x23);
                case 0x25: return 4 + 4 + 4 + Table(0x23);
                case 0x26: return 4 + StringSize + BlobSize;
                case 0x27: return 4 + 4 + StringSize * 2 + Coded(Implementation);
                case 0x28: return 4 + 4 + StringSize + Coded(Implementation);
                case 0x29: return Table(0x02) * 2;
                case 0x2a: return 2 + 2 + Coded(TypeOrMethodDef) + StringSize;
                case 0x2b: return Coded(MethodDefOrRef) + BlobSize;
                case 0x2c: return Table(0x2a) + Coded(TypeDefOrRef);
                default:
                    throw new BadImageFormatException("Unsupported metadata table 0x" + table.ToString("x2") + ".");
            }
        }
    }
}
