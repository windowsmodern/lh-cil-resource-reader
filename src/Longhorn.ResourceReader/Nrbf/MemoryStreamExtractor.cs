using System;

namespace Longhorn.ResourceReader.Nrbf
{
    /// <summary>
    /// Extracts the payload of a BinaryFormatter-serialized System.IO.MemoryStream
    /// without deserializing arbitrary types.
    /// </summary>
    public static class MemoryStreamExtractor
    {
        public static byte[] Extract(byte[] blob, int offset)
        {
            if (blob == null || offset < 0 || offset >= blob.Length) return null;
            try
            {
                NrbfDocument document = NrbfReader.Read(blob, offset);
                var cls = document.Root as NrbfClass;
                if (cls == null || cls.Name == null || !cls.Name.EndsWith("MemoryStream", StringComparison.Ordinal))
                    return null;

                object buffer = document.Resolve(cls.GetValue("_buffer"));
                var array = buffer as NrbfArray;
                if (array == null) return null;
                byte[] bytes = array.AsBytes();
                if (bytes == null) return null;

                object lengthValue = document.Resolve(cls.GetValue("_length"));
                if (lengthValue is int)
                {
                    int length = (int)lengthValue;
                    if (length >= 0 && length <= bytes.Length)
                    {
                        if (length != bytes.Length)
                        {
                            var trimmed = new byte[length];
                            Buffer.BlockCopy(bytes, 0, trimmed, 0, length);
                            bytes = trimmed;
                        }
                    }
                }
                return bytes;
            }
            catch
            {
                return null;
            }
        }
    }
}
