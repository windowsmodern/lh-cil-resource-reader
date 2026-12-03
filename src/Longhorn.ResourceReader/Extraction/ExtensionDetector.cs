using System;
using System.IO;
using Longhorn.ResourceReader.Resources;

namespace Longhorn.ResourceReader.Extraction
{
    public static class ExtensionDetector
    {
        public static string Detect(string key, byte[] data, ResourceValueKind kind)
        {
            if (kind == ResourceValueKind.Baml) return ".baml";

            if (data != null)
            {
                if (StartsWith(data, 0x89, 0x50, 0x4e, 0x47)) return ".png";
                if (StartsWith(data, 0xff, 0xd8, 0xff)) return ".jpg";
                if (StartsWith(data, 0x47, 0x49, 0x46, 0x38)) return ".gif";
                if (StartsWith(data, 0x42, 0x4d)) return ".bmp";
                if (StartsWith(data, 0x00, 0x00, 0x01, 0x00)) return ".ico";
                if (data.Length > 0 && data[0] == (byte)'<') return ".xaml";
                if (StartsWith(data, 0x00, 0x01, 0x00, 0x00)) return ".baml";
            }

            string lower = (key ?? string.Empty).ToLowerInvariant();
            if (lower.EndsWith(".baml")) return ".baml";
            if (lower.EndsWith(".xaml")) return ".xaml";
            if (lower.EndsWith(".png")) return ".png";
            if (lower.EndsWith(".ico")) return ".ico";
            if (lower.EndsWith(".bmp")) return ".bmp";
            if (lower.EndsWith(".jpg") || lower.EndsWith(".jpeg")) return ".jpg";
            if (lower.EndsWith(".gif")) return ".gif";
            if (lower.EndsWith(".css")) return ".css";
            if (lower.EndsWith(".xml")) return ".xml";
            if (lower.EndsWith(".txt")) return ".txt";
            if (kind == ResourceValueKind.ImageData) return ".png";
            return ".bin";
        }

        public static string StripKnownExtension(string key)
        {
            if (string.IsNullOrEmpty(key)) return key;
            string[] extensions = { ".png", ".ico", ".bmp", ".jpg", ".jpeg", ".gif", ".baml", ".xaml", ".css", ".xml", ".txt" };
            string lower = key.ToLowerInvariant();
            foreach (string extension in extensions)
            {
                if (lower.EndsWith(extension)) return key.Substring(0, key.Length - extension.Length);
            }
            return key;
        }

        private static bool StartsWith(byte[] data, params byte[] prefix)
        {
            if (data.Length < prefix.Length) return false;
            for (int i = 0; i < prefix.Length; i++)
            {
                if (data[i] != prefix[i]) return false;
            }
            return true;
        }
    }

    public static class SafePath
    {
        public static string FileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "_";
            char[] invalid = Path.GetInvalidFileNameChars();
            var chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                if (c == '/' || c == '\\' || Array.IndexOf(invalid, c) >= 0 || c < 32) chars[i] = '_';
            }
            string result = new string(chars).Trim().TrimEnd('.');
            if (result.Length == 0) result = "_";
            if (result.Length > 120) result = result.Substring(0, 120);
            return result;
        }

        public static string GetUniqueFile(string directory, string fileName, bool overwrite)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, fileName);
            if (overwrite || !File.Exists(path)) return path;

            string baseName = Path.GetFileNameWithoutExtension(fileName);
            string extension = Path.GetExtension(fileName);
            int index = 1;
            while (true)
            {
                path = Path.Combine(directory, baseName + "_" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + extension);
                if (!File.Exists(path)) return path;
                index++;
            }
        }
    }
}
