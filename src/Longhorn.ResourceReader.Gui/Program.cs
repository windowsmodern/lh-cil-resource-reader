using System;
using System.Windows.Forms;
using Longhorn.ResourceReader.Gui.Localization;

namespace Longhorn.ResourceReader.Gui
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string forcedLanguage = null;
            string initialPath = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    forcedLanguage = args[++i];
                }
                else if (string.Equals(args[i], "--open", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    initialPath = args[++i];
                }
            }

            // Detect the Windows UI language before creating any form; zh* maps
            // to Simplified Chinese, everything else falls back to English.
            L.Initialize(forcedLanguage);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var form = new MainForm();
            if (!string.IsNullOrEmpty(initialPath))
            {
                form.Shown += delegate { form.OpenPath(initialPath); };
            }
            Application.Run(form);
        }
    }
}
