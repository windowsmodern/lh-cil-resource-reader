using System;
using System.IO;
using System.Text;

namespace Longhorn.ResourceReader.Util
{
    /// <summary>
    /// Little-endian primitives over a byte array. Used by the PE and metadata readers,
    /// where random access is more natural than a stream.
    /// </summary>
    public static class ByteView
    {
        public static ushort UInt16(byte[] data, int offset)
        {
            Require(data, offset, 2);
            return (ushort)(data[offset] | (data[offset + 1] << 8));
        }

        public static uint UInt32(byte[] data, int offset)
        {
            Require(data, offset, 4);
            return (uint)(data[offset]
                | (data[offset + 1] << 8)
                | (data[offset + 2] << 16)
                | (data[offset + 3] << 24));
        }

        public static int Int32(byte[] data, int offset)
        {
            return unchecked((int)UInt32(data, offset));
        }

        public static ulong UInt64(byte[] data, int offset)
        {
            Require(data, offset, 8);
            return (ulong)UInt32(data, offset) | ((ulong)UInt32(data, offset + 4) << 32);
        }

        public static byte[] Slice(byte[] data, int offset, int count)
        {
            Require(data, offset, count);
            byte[] result = new byte[count];
            Buffer.BlockCopy(data, offset, result, 0, count);
            return result;
        }

        public static string Utf8Z(byte[] data, int offset)
        {
            Require(data, offset, 1);
            int end = offset;
            while (end < data.Length && data[end] != 0) end++;
            return Encoding.UTF8.GetString(data, offset, end - offset);
        }

        private static void Require(byte[] data, int offset, int count)
        {
            if (data == null) throw new ArgumentNullException("data");
            if (offset < 0 || count < 0 || offset > data.Length - count)
                throw new ArgumentOutOfRangeException("offset", "Read outside the buffer.");
        }
    }

    /// <summary>
    /// BinaryReader with the two string encodings used by .NET resource files:
    /// 7-bit length + UTF-8, and 7-bit byte length + UTF-16LE.
    /// </summary>
    public sealed class ResourceBinaryReader : IDisposable
    {
        private readonly BinaryReader _reader;

        public ResourceBinaryReader(byte[] data)
        {
            _reader = new BinaryReader(new MemoryStream(data, false), Encoding.UTF8);
        }

        public long Position
        {
            get { return _reader.BaseStream.Position; }
            set
            {
                if (value < 0 || value > _reader.BaseStream.Length)
                    throw new ArgumentOutOfRangeException("value", "Seek outside the resource blob.");
                _reader.BaseStream.Position = value;
            }
        }

        public long Length
        {
            get { return _reader.BaseStream.Length; }
        }

        public int Remaining
        {
            get
            {
                long remaining = _reader.BaseStream.Length - _reader.BaseStream.Position;
                return remaining > int.MaxValue ? int.MaxValue : (int)remaining;
            }
        }

        public byte ReadByte()
        {
            return _reader.ReadByte();
        }

        public byte[] ReadBytes(int count)
        {
            if (count < 0 || count > Remaining) throw new EndOfStreamException("Resource blob ended early.");
            return _reader.ReadBytes(count);
        }

        public int ReadInt32()
        {
            return _reader.ReadInt32();
        }

        public uint ReadUInt32()
        {
            return _reader.ReadUInt32();
        }

        public long ReadInt64()
        {
            return _reader.ReadInt64();
        }

        public ushort ReadUInt16()
        {
            return _reader.ReadUInt16();
        }

        public int Read7BitEncodedInt()
        {
            int value = 0;
            int shift = 0;
            while (true)
            {
                byte b = _reader.ReadByte();
                value |= (b & 0x7f) << shift;
                if ((b & 0x80) == 0) return value;
                shift += 7;
                if (shift > 35) throw new InvalidDataException("Invalid 7-bit encoded integer.");
            }
        }

        public string ReadUtf8String()
        {
            int length = Read7BitEncodedInt();
            if (length < 0 || length > Remaining) throw new EndOfStreamException("Invalid UTF-8 string length.");
            return Encoding.UTF8.GetString(ReadBytes(length));
        }

        public string ReadUnicodeString()
        {
            int byteLength = Read7BitEncodedInt();
            if (byteLength < 0 || byteLength > Remaining || (byteLength & 1) != 0)
                throw new EndOfStreamException("Invalid UTF-16 string length.");
            return Encoding.Unicode.GetString(ReadBytes(byteLength));
        }

        public void Seek(long position)
        {
            Position = position;
        }

        public void Dispose()
        {
            _reader.Dispose();
        }
    }

    public static class Hashing
    {
        public static string Sha256Hex(byte[] data)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }
    }
}
