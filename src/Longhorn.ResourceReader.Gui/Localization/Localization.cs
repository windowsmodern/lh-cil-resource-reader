using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Xml;

namespace Longhorn.ResourceReader.Gui.Localization
{
    /// <summary>
    /// Two-language UI localization.
    ///
    /// The tables are ordinary XML files embedded as raw resources instead of
    /// .resx-generated .resources.  This keeps the VS2015 build free of the
    /// GenerateResource task and makes the translation files easy to diff:
    ///
    ///   Localization/Strings.en.xml
    ///   Localization/Strings.zh-CN.xml
    ///
    /// zh* UI cultures map to Simplified Chinese; everything else falls back
    /// to English, which matches the two languages shipped by this tool.
    /// </summary>
    internal static class L
    {
        private static readonly Dictionary<string, string> English = Load("en");
        private static readonly Dictionary<string, string> Chinese = Load("zh-CN");

        public static CultureInfo UICulture { get; private set; }
        public static string LanguageTag { get; private set; }
        public static bool IsChinese { get { return LanguageTag == "zh-CN"; } }

        public static void Initialize(string forcedLanguage)
        {
            CultureInfo detected = CultureInfo.CurrentUICulture;
            if (detected == null || string.IsNullOrEmpty(detected.Name))
                detected = CultureInfo.InstalledUICulture;

            string tag = Normalize(forcedLanguage) ?? Normalize(detected == null ? null : detected.Name);
            if (tag == null) tag = "en-US";

            LanguageTag = tag;
            UICulture = new CultureInfo(tag);
            Thread.CurrentThread.CurrentUICulture = UICulture;
        }

        public static string Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            Dictionary<string, string> table = LanguageTag == "zh-CN" ? Chinese : English;
            string value;
            return table.TryGetValue(key, out value) ? value : key;
        }

        public static string Format(string key, params object[] args)
        {
            return string.Format(UICulture ?? CultureInfo.CurrentUICulture, Get(key), args);
        }

        private static string Normalize(string language)
        {
            if (string.IsNullOrEmpty(language)) return null;
            string value = language.Trim().Replace('_', '-');
            if (value.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) return "zh-CN";
            if (value.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return "en-US";
            return null;
        }

        private static Dictionary<string, string> Load(string culture)
        {
            var table = new Dictionary<string, string>(StringComparer.Ordinal);
            string name = "Longhorn.ResourceReader.Gui.Localization.Strings." +
                (culture == "zh-CN" ? "chinese" : "english") + ".xml";
            try
            {
                using (Stream stream = typeof(L).Assembly.GetManifestResourceStream(name))
                {
                    if (stream == null) return table;
                    var document = new XmlDocument();
                    document.Load(stream);
                    XmlNodeList nodes = document.SelectNodes("/root/data");
                    if (nodes == null) return table;
                    foreach (XmlNode node in nodes)
                    {
                        XmlElement element = node as XmlElement;
                        if (element == null) continue;
                        string key = element.GetAttribute("name");
                        XmlNode valueNode = element.SelectSingleNode("value");
                        if (!string.IsNullOrEmpty(key) && valueNode != null)
                            table[key] = valueNode.InnerText;
                    }
                }
            }
            catch
            {
                // A missing/broken translation table falls back to keys, not a crash.
            }
            return table;
        }
    }
}
