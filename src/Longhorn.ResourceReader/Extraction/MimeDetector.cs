using System;
using System.IO;
using System.Runtime.InteropServices;
using Longhorn.ResourceReader.Resources;
using Microsoft.Win32;

namespace Longhorn.ResourceReader.Extraction
{
    /// <summary>
    /// Result of content/extension/magic MIME detection.
    /// </summary>
    public sealed class MimeTypeInfo
    {
        public string MimeType { get; set; }
        public string Extension { get; set; }
        /// <summary>windows-sniff, windows-extension, magic or unknown.</summary>
        public string Source { get; set; }
    }

    /// <summary>
    /// MIME detection built around the Windows URLMON FindMimeFromData API.
    ///
    /// Important properties of that API:
    ///  * it sniffs content; only roughly the first 256 bytes are significant;
    ///  * it is a legacy heuristic, not a complete file-type database;
    ///  * it can use a proposed MIME / URL extension as a fallback;
    ///  * it returns a COM-task-allocated string that the caller must free;
    ///  * unknown data normally comes back as application/octet-stream, and
    ///    plain text can be reported as text/plain even for markup.
    ///
    /// Therefore content sniffing wins when it is specific, but extension and
    /// magic-byte fallbacks are kept for formats URLMON does not know.
    /// </summary>
    public static class WindowsMimeDetector
    {
        public const int FMFD_DEFAULT = 0x00000000;
        public const int FMFD_URLASFILENAME = 0x00000001;
        public const int FMFD_ENABLEMIMESNIFFING = 0x00000002;
        public const int FMFD_IGNOREMIMETEXTPLAIN = 0x00000004;
        public const int FMFD_SERVERMIME = 0x00000008;
        public const int FMFD_RESPECTTEXTPLAIN = 0x00000010;
        public const int FMFD_RETURNUPDATEDIMGMIMES = 0x00000020;

        [DllImport("urlmon.dll", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = true)]
        private static extern int FindMimeFromData(
            IntPtr pBC,
            string pwzUrl,
            [In] byte[] pBuffer,
            int cbSize,
            string pwzMimeProposed,
            int dwMimeFlags,
            out IntPtr ppwzMimeOut,
            int dwReserved);

        public static MimeTypeInfo Detect(string key, byte[] data)
        {
            string extension = ExtensionDetector.Detect(key, data, ResourceValueKind.Bytes);
            string sniffed = Sniff(data);
            string fromExtension = FromExtension(key);

            string mime = null;
            string source = null;

            if (IsSpecificMime(sniffed))
            {
                mime = sniffed;
                source = "windows-sniff";
            }

            // URLMON often calls markup/plain text "text/plain".  When the key
            // has a more specific text type, keep that instead.  Likewise, do
            // not let a text/plain sniff override an image extension.
            if (fromExtension != null && IsBetterExtensionMatch(sniffed, fromExtension))
            {
                mime = fromExtension;
                source = "windows-extension";
            }

            if (string.IsNullOrEmpty(mime) || mime == "application/octet-stream")
            {
                string magic = FromMagic(extension);
                if (magic != null)
                {
                    mime = magic;
                    source = "magic";
                }
            }

            if (string.IsNullOrEmpty(mime))
            {
                mime = "application/octet-stream";
                source = "unknown";
            }

            var result = new MimeTypeInfo();
            result.MimeType = mime;
            result.Extension = extension;
            result.Source = source;
            return result;
        }

        /// <summary>Content-only sniff. Returns null when URLMON has no answer.</summary>
        public static string Sniff(byte[] data)
        {
            if (data == null || data.Length == 0) return null;
            int length = Math.Min(data.Length, 256);
            byte[] sample = new byte[length];
            Buffer.BlockCopy(data, 0, sample, 0, length);

            IntPtr pointer = IntPtr.Zero;
            try
            {
                int hr = FindMimeFromData(
                    IntPtr.Zero, null, sample, length, null,
                    FMFD_ENABLEMIMESNIFFING | FMFD_RETURNUPDATEDIMGMIMES,
                    out pointer, 0);
                if (hr < 0 || pointer == IntPtr.Zero) return null;
                return Normalize(Marshal.PtrToStringUni(pointer));
            }
            catch (DllNotFoundException) { return null; }
            catch (EntryPointNotFoundException) { return null; }
            finally
            {
                // URLMON allocates ppwzMimeOut with the COM task allocator.
                // It is not a .NET string and must be freed explicitly.
                if (pointer != IntPtr.Zero) Marshal.FreeCoTaskMem(pointer);
            }
        }

        /// <summary>MIME from the extension (URLMON file-name mode, then registry).</summary>
        public static string FromExtension(string keyOrPath)
        {
            string extension = Path.GetExtension(keyOrPath ?? string.Empty);
            if (string.IsNullOrEmpty(extension)) return null;
            extension = extension.ToLowerInvariant();

            IntPtr pointer = IntPtr.Zero;
            try
            {
                int hr = FindMimeFromData(
                    IntPtr.Zero, "file" + extension, null, 0, null,
                    FMFD_URLASFILENAME, out pointer, 0);
                if (hr >= 0 && pointer != IntPtr.Zero)
                {
                    string mime = Normalize(Marshal.PtrToStringUni(pointer));
                    if (!string.IsNullOrEmpty(mime) && mime != "application/octet-stream")
                        return mime;
                }
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            finally
            {
                if (pointer != IntPtr.Zero) Marshal.FreeCoTaskMem(pointer);
            }

            // URLMON's table is intentionally small; the shell's content-type
            // registration is a useful secondary source.
            try
            {
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(extension))
                {
                    if (key != null)
                    {
                        string contentType = key.GetValue("Content Type") as string;
                        if (!string.IsNullOrEmpty(contentType)) return Normalize(contentType);
                    }
                }
            }
            catch { /* registry is optional */ }

            return FromKnownExtension(extension);
        }

        private static bool IsSpecificMime(string mime)
        {
            if (string.IsNullOrEmpty(mime)) return false;
            if (mime == "application/octet-stream") return false;
            if (mime == "text/plain") return false;
            return true;
        }

        private static bool IsBetterExtensionMatch(string sniffed, string extensionMime)
        {
            if (string.IsNullOrEmpty(extensionMime)) return false;
            if (string.IsNullOrEmpty(sniffed) || sniffed == "application/octet-stream") return true;
            if (sniffed == "text/plain")
            {
                if (extensionMime.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) return true;
                if (extensionMime == "text/css" || extensionMime == "application/xml" ||
                    extensionMime == "text/xml" || extensionMime == "application/xaml+xml") return true;
            }
            return false;
        }

        private static string FromMagic(string extension)
        {
            switch (extension)
            {
                case ".png": return "image/png";
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                case ".gif": return "image/gif";
                case ".bmp": return "image/bmp";
                case ".ico": return "image/x-icon";
                case ".xaml": return "application/xml";
                case ".xml": return "application/xml";
                case ".css": return "text/css";
                case ".txt": return "text/plain";
                case ".baml": return "application/octet-stream";
                default: return null;
            }
        }

        private static string FromKnownExtension(string extension)
        {
            switch (extension)
            {
                case ".png": return "image/png";
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                case ".gif": return "image/gif";
                case ".bmp": return "image/bmp";
                case ".ico": return "image/x-icon";
                case ".xaml": return "application/xml";
                case ".xml": return "application/xml";
                case ".css": return "text/css";
                case ".txt": return "text/plain";
                default: return null;
            }
        }

        private static string Normalize(string mime)
        {
            if (string.IsNullOrEmpty(mime)) return mime;
            mime = mime.Trim();
            if (mime == "image/x-png" || mime == "image/x-png;") return "image/png";
            if (mime == "image/pjpeg" || mime == "image/pjpeg;") return "image/jpeg";
            return mime;
        }
    }
}
