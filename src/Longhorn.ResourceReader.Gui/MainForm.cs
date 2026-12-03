using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Longhorn.ResourceReader.Extraction;
using Longhorn.ResourceReader.Gui.Localization;
using Longhorn.ResourceReader.Pe;
using Longhorn.ResourceReader.Resources;
using Longhorn.ResourceReader.Util;

namespace Longhorn.ResourceReader.Gui
{
    public sealed class MainForm : Form
    {
        private readonly List<AssemblyResources> _assemblies = new List<AssemblyResources>();
        private SplitContainer _split;
        private TableLayoutPanel _rightLayout;
        private TreeView _tree;
        private ContextMenuStrip _nodeMenu;
        private TextBox _details;
        private TabControl _tabs;
        private TextBox _textPreview;
        private PictureBox _imagePreview;
        private TextBox _hexPreview;
        private ToolStripStatusLabel _status;
        private Image _currentImage;

        public MainForm()
        {
            if (L.UICulture == null) L.Initialize(null);

            // DPI is handled explicitly.  AutoScaleMode.Dpi on .NET 4.0 with a
            // code-only form scaled the window and fixed child sizes twice, so
            // the form uses design units multiplied by DpiScale() instead.
            AutoScaleMode = AutoScaleMode.None;
            float scale = DpiScale();
            Text = L.Get("AppTitle");
            Font = SystemFonts.MessageBoxFont;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = FitClientSize(scale);
            Rectangle working = Screen.PrimaryScreen.WorkingArea;
            int minWidth = Math.Min((int)(900 * scale), (int)(working.Width * 0.9));
            int minHeight = Math.Min((int)(560 * scale), (int)(working.Height * 0.9));
            MinimumSize = new Size(Math.Max(640, minWidth), Math.Max(420, minHeight));
            InitializeComponent();
        }

        private static Size FitClientSize(float scale)
        {
            Rectangle working = Screen.PrimaryScreen.WorkingArea;
            int width = (int)(1100 * scale);
            int height = (int)(650 * scale);
            int maxWidth = (int)(working.Width * 0.92);
            int maxHeight = (int)(working.Height * 0.92);
            if (width > maxWidth) width = maxWidth;
            if (height > maxHeight) height = maxHeight;
            if (width < 800) width = 800;
            if (height < 500) height = 500;
            return new Size(width, height);
        }

        private void InitializeComponent()
        {
            SuspendLayout();

            // A four-row root table keeps menu, toolbar, content and status in
            // separate cells.  Relying on Dock.Top z-order is what caused the
            // old toolbar/menu overlap.
            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.GrowStyle = TableLayoutPanelGrowStyle.FixedSize;
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            var menu = new MenuStrip();
            menu.Dock = DockStyle.Fill;
            menu.AutoSize = true;
            var fileMenu = new ToolStripMenuItem(L.Get("MenuFile"));
            var openItem = new ToolStripMenuItem(L.Get("MenuOpenAssembly"), null, delegate { OpenAssemblies(); });
            openItem.ShortcutKeys = Keys.Control | Keys.O;
            var clearItem = new ToolStripMenuItem(L.Get("MenuClear"), null, delegate { ClearAll(); });
            var removeItem = new ToolStripMenuItem(L.Get("MenuRemoveAssembly"), null, delegate { RemoveSelectedAssembly(); });
            removeItem.ShortcutKeys = Keys.Delete;
            var exitItem = new ToolStripMenuItem(L.Get("MenuExit"), null, delegate { Close(); });
            fileMenu.DropDownItems.Add(openItem);
            fileMenu.DropDownItems.Add(clearItem);
            fileMenu.DropDownItems.Add(removeItem);
            fileMenu.DropDownItems.Add(new ToolStripSeparator());
            fileMenu.DropDownItems.Add(exitItem);

            var actionsMenu = new ToolStripMenuItem(L.Get("MenuActions"));
            var extractItem = new ToolStripMenuItem(L.Get("MenuExtractAll"), null, delegate { ExtractAll(); });
            extractItem.ShortcutKeys = Keys.Control | Keys.E;
            actionsMenu.DropDownItems.Add(extractItem);

            var helpMenu = new ToolStripMenuItem(L.Get("MenuHelp"));
            helpMenu.DropDownItems.Add(new ToolStripMenuItem(L.Get("MenuAbout"), null, delegate { About(); }));

            menu.Items.Add(fileMenu);
            menu.Items.Add(actionsMenu);
            menu.Items.Add(helpMenu);
            MainMenuStrip = menu;
            root.Controls.Add(menu, 0, 0);

            var toolbar = new ToolStrip();
            toolbar.Dock = DockStyle.Fill;
            toolbar.AutoSize = true;
            toolbar.GripStyle = ToolStripGripStyle.Hidden;
            toolbar.Items.Add(new ToolStripButton(L.Get("ToolbarOpen"), null, delegate { OpenAssemblies(); }));
            toolbar.Items.Add(new ToolStripButton(L.Get("ToolbarExtractAll"), null, delegate { ExtractAll(); }));
            toolbar.Items.Add(new ToolStripSeparator());
            toolbar.Items.Add(new ToolStripLabel(L.Get("ToolbarHint")));
            root.Controls.Add(toolbar, 0, 1);

            _split = new SplitContainer();
            _split.Dock = DockStyle.Fill;
            _split.FixedPanel = FixedPanel.Panel1;
            _split.Panel1MinSize = 0;
            _split.Panel2MinSize = 0;
            _split.SplitterWidth = (int)(6 * DpiScale());
            _split.Panel1.Padding = new Padding((int)(6 * DpiScale()));
            _split.Panel2.Padding = new Padding((int)(6 * DpiScale()));
            root.Controls.Add(_split, 0, 2);

            _tree = new TreeView();
            _tree.Dock = DockStyle.Fill;
            _tree.HideSelection = false;
            _tree.ShowLines = true;
            _tree.ShowRootLines = true;
            _tree.AfterSelect += TreeAfterSelect;
            _tree.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Right) return;
                _tree.SelectedNode = _tree.GetNodeAt(e.X, e.Y);
            };
            _tree.NodeMouseClick += delegate(object sender, TreeNodeMouseClickEventArgs e)
            {
                if (e.Button == MouseButtons.Right) _tree.SelectedNode = e.Node;
            };
            _tree.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Delete)
                {
                    RemoveSelectedAssembly();
                    e.Handled = true;
                }
            };
            _nodeMenu = new ContextMenuStrip();
            _nodeMenu.Opening += NodeMenuOpening;
            _tree.ContextMenuStrip = _nodeMenu;
            _split.Panel1.Controls.Add(_tree);

            _rightLayout = new TableLayoutPanel();
            _rightLayout.Dock = DockStyle.Fill;
            _rightLayout.RowCount = 2;
            _rightLayout.ColumnCount = 1;
            _rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 104F * DpiScale()));
            _rightLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            _split.Panel2.Controls.Add(_rightLayout);

            _details = new TextBox();
            _details.Dock = DockStyle.Fill;
            _details.Multiline = true;
            _details.ReadOnly = true;
            _details.WordWrap = true;
            _details.ScrollBars = ScrollBars.Vertical;
            _details.Font = new Font("Consolas", 9f);
            _details.BackColor = SystemColors.Window;
            _rightLayout.Controls.Add(_details, 0, 0);

            _tabs = new TabControl();
            _tabs.Dock = DockStyle.Fill;

            _textPreview = new TextBox();
            _textPreview.Dock = DockStyle.Fill;
            _textPreview.Multiline = true;
            _textPreview.ReadOnly = true;
            _textPreview.ScrollBars = ScrollBars.Both;
            _textPreview.WordWrap = false;
            _textPreview.Font = new Font("Consolas", 9f);
            var textPage = new TabPage(L.Get("TabText"));
            textPage.Controls.Add(_textPreview);
            _tabs.TabPages.Add(textPage);

            _imagePreview = new PictureBox();
            _imagePreview.Dock = DockStyle.Fill;
            _imagePreview.SizeMode = PictureBoxSizeMode.Zoom;
            _imagePreview.BackColor = Color.FromArgb(32, 32, 32);
            var imagePage = new TabPage(L.Get("TabImage"));
            imagePage.Controls.Add(_imagePreview);
            _tabs.TabPages.Add(imagePage);

            _hexPreview = new TextBox();
            _hexPreview.Dock = DockStyle.Fill;
            _hexPreview.Multiline = true;
            _hexPreview.ReadOnly = true;
            _hexPreview.ScrollBars = ScrollBars.Both;
            _hexPreview.WordWrap = false;
            _hexPreview.Font = new Font("Consolas", 9f);
            var hexPage = new TabPage(L.Get("TabHex"));
            hexPage.Controls.Add(_hexPreview);
            _tabs.TabPages.Add(hexPage);

            _rightLayout.Controls.Add(_tabs, 0, 1);

            var status = new StatusStrip();
            status.Dock = DockStyle.Fill;
            status.AutoSize = true;
            status.SizingGrip = false;
            _status = new ToolStripStatusLabel(L.Get("StatusReady"));
            status.Items.Add(_status);
            root.Controls.Add(status, 0, 3);

            ResumeLayout(false);
            PerformLayout();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyDpiLayout();
        }

        private void ApplyDpiLayout()
        {
            if (_rightLayout != null)
            {
                _rightLayout.RowStyles[0].Height = 104F * DpiScale();
            }

            if (_split != null && _split.ClientSize.Width > 0)
            {
                float scale = DpiScale();
                int width = _split.ClientSize.Width;
                int minLeft = (int)(280 * scale);
                int minRight = (int)(420 * scale);
                if (minLeft + minRight + _split.SplitterWidth >= width)
                {
                    minLeft = 0;
                    minRight = 0;
                }

                _split.Panel1MinSize = minLeft;
                _split.Panel2MinSize = minRight;

                int desired = (int)(width * 0.36);
                int maximum = width - minRight - _split.SplitterWidth;
                if (maximum < minLeft) maximum = minLeft;
                if (desired < minLeft) desired = minLeft;
                if (desired > maximum) desired = maximum;
                _split.SplitterDistance = desired;
            }
        }

        private static float DpiScale()
        {
            using (Graphics graphics = Graphics.FromHwnd(IntPtr.Zero))
            {
                return graphics.DpiX / 96F;
            }
        }

        public void OpenPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                LoadAssembly(path);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, path + Environment.NewLine + Environment.NewLine + ex.Message,
                    L.Get("DialogOpenFailed"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OpenAssemblies()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = L.Get("DialogOpenTitle");
                dialog.Filter = L.Get("DialogOpenFilter");
                dialog.Multiselect = true;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                Cursor = Cursors.WaitCursor;
                try
                {
                    foreach (string path in dialog.FileNames)
                    {
                        try
                        {
                            LoadAssembly(path);
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show(this, path + Environment.NewLine + Environment.NewLine + ex.Message,
                                L.Get("DialogOpenFailed"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    }
                }
                finally
                {
                    Cursor = Cursors.Default;
                }
            }
        }

        private void LoadAssembly(string path)
        {
            foreach (AssemblyResources existing in _assemblies)
            {
                if (string.Equals(existing.Path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) return;
            }

            AssemblyResources assembly = PeImageReader.Read(path);
            _assemblies.Add(assembly);

            string name = string.IsNullOrEmpty(assembly.AssemblyName)
                ? Path.GetFileName(path)
                : assembly.AssemblyName;
            var root = new TreeNode(name);
            root.Tag = assembly;

            foreach (ManifestResource resource in assembly.Resources)
            {
                if (resource.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase))
                {
                    if (resource.Data == null)
                    {
                        root.Nodes.Add(new TreeNode(resource.Name + "  " + L.Get("NoDataText")));
                        continue;
                    }
                    try
                    {
                        ResourceSet set = ResourceSetReader.Read(resource.Data, resource.Name);
                        var setNode = new TreeNode(L.Format("ResourceSetNode", set.Name, set.FormatVersion, set.Entries.Count));
                        setNode.Tag = set;
                        foreach (ResourceEntry entry in set.Entries)
                        {
                            var entryNode = new TreeNode(entry.Name);
                            entryNode.Tag = entry;
                            setNode.Nodes.Add(entryNode);
                        }
                        root.Nodes.Add(setNode);
                    }
                    catch (Exception ex)
                    {
                        root.Nodes.Add(new TreeNode(resource.Name + "  " + L.Format("ParseErrorText", ex.Message)));
                    }
                }
                else if (resource.Data != null)
                {
                    var direct = new TreeNode(L.Format("DirectResourceNode", resource.Name, resource.Data.Length));
                    direct.Tag = resource;
                    root.Nodes.Add(direct);
                }
            }

            if (root.Nodes.Count == 0) root.Nodes.Add(new TreeNode(L.Get("NoManagedResources")));
            _tree.Nodes.Add(root);
            root.Expand();
            _tree.SelectedNode = root;
            _status.Text = L.Format("StatusLoaded", name, assembly.Resources.Count);
        }

        private void TreeAfterSelect(object sender, TreeViewEventArgs e)
        {
            if (e.Node == null) return;
            object tag = e.Node.Tag;
            if (tag is AssemblyResources)
            {
                ShowAssembly((AssemblyResources)tag);
            }
            else if (tag is ResourceSet)
            {
                ShowSet((ResourceSet)tag);
            }
            else if (tag is ResourceEntry)
            {
                ShowEntry((ResourceEntry)tag);
            }
            else if (tag is ManifestResource)
            {
                ShowDirect((ManifestResource)tag);
            }
        }

        private void NodeMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _nodeMenu.Items.Clear();
            TreeNode node = _tree.SelectedNode;
            if (node == null)
            {
                e.Cancel = true;
                return;
            }

            object tag = node.Tag;
            bool any = false;

            if (tag is AssemblyResources)
            {
                AssemblyResources assembly = (AssemblyResources)tag;
                AddMenuItem(L.Get("MenuExportAssembly"), delegate { ExportAssembly(assembly); });
                AddMenuItem(L.Get("MenuRemoveAssembly"), delegate { RemoveAssembly(node); });
                _nodeMenu.Items.Add(new ToolStripSeparator());
                AddMenuItem(L.Get("MenuCopyPath"), delegate { CopyText(assembly.Path); });
                any = true;
            }
            else if (tag is ResourceSet)
            {
                ResourceSet set = (ResourceSet)tag;
                AddMenuItem(L.Get("MenuExportSet"), delegate { ExportSet(set); });
                _nodeMenu.Items.Add(new ToolStripSeparator());
                AddMenuItem(L.Get("MenuCopyName"), delegate { CopyText(set.Name); });
                any = true;
            }
            else if (tag is ResourceEntry)
            {
                ResourceEntry entry = (ResourceEntry)tag;
                AddMenuItem(L.Get("MenuSaveAs"), delegate { SaveEntry(entry); });
                _nodeMenu.Items.Add(new ToolStripSeparator());
                AddMenuItem(L.Get("MenuCopyKey"), delegate { CopyText(entry.Name); });
                byte[] data = EntryBytes(entry);
                if (data != null)
                {
                    AddMenuItem(L.Get("MenuCopySha256"),
                        delegate { CopyText(Hashing.Sha256Hex(data)); });
                }
                any = true;
            }
            else if (tag is ManifestResource)
            {
                ManifestResource resource = (ManifestResource)tag;
                AddMenuItem(L.Get("MenuSaveAs"), delegate { SaveDirect(resource); });
                _nodeMenu.Items.Add(new ToolStripSeparator());
                AddMenuItem(L.Get("MenuCopyName"), delegate { CopyText(resource.Name); });
                any = true;
            }

            if (!any) e.Cancel = true;
        }

        private void AddMenuItem(string text, EventHandler handler)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += handler;
            _nodeMenu.Items.Add(item);
        }

        private void RemoveSelectedAssembly()
        {
            TreeNode node = _tree.SelectedNode;
            while (node != null && !(node.Tag is AssemblyResources)) node = node.Parent;
            if (node != null) RemoveAssembly(node);
        }

        private void RemoveAssembly(TreeNode node)
        {
            AssemblyResources assembly = node.Tag as AssemblyResources;
            if (assembly == null) return;

            _assemblies.Remove(assembly);
            _tree.Nodes.Remove(node);
            ResetPreview();
            SetDetails(string.Empty);
            string name = string.IsNullOrEmpty(assembly.AssemblyName)
                ? Path.GetFileNameWithoutExtension(assembly.Path)
                : assembly.AssemblyName;
            _status.Text = L.Format("StatusRemoved", name);
        }

        private void ExportAssembly(AssemblyResources assembly)
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = L.Get("DialogOutputTitle");
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                Cursor = Cursors.WaitCursor;
                try
                {
                    ExtractionSummary summary = ResourceExtractor.Extract(
                        new[] { assembly }, dialog.SelectedPath, new ExtractionOptions());
                    string message = FormatSummary(summary);
                    if (summary.Errors.Count > 0)
                        message += Environment.NewLine + Environment.NewLine +
                            string.Join(Environment.NewLine, summary.Errors.ToArray());
                    MessageBox.Show(this, message, L.Get("DialogExtractionComplete"),
                        MessageBoxButtons.OK, summary.Failures == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                    _status.Text = L.Format("StatusExtracted", dialog.SelectedPath);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, L.Get("DialogExportFailed"),
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    Cursor = Cursors.Default;
                }
            }
        }

        private void ExportSet(ResourceSet set)
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = L.Get("DialogOutputTitle");
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    int count = ExportSetToDirectory(set, dialog.SelectedPath);
                    MessageBox.Show(this, L.Format("ExportSetSummary", count, dialog.SelectedPath),
                        L.Get("DialogExportSetComplete"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    _status.Text = L.Format("StatusExtracted", dialog.SelectedPath);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, L.Get("DialogExportFailed"),
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private static int ExportSetToDirectory(ResourceSet set, string directory)
        {
            Directory.CreateDirectory(directory);
            int count = 0;
            foreach (ResourceEntry entry in set.Entries)
            {
                if (entry.Kind == ResourceValueKind.String)
                {
                    string extension = StringExtension(entry.Name);
                    string path = SafePath.GetUniqueFile(directory,
                        SafePath.FileName(ExtensionDetector.StripKnownExtension(entry.Name)) + extension, false);
                    File.WriteAllText(path, (entry.Value as string) ?? string.Empty, new UTF8Encoding(false));
                    count++;
                    continue;
                }

                byte[] data = EntryBytes(entry);
                if (data == null) continue;
                string ext = ExtensionDetector.Detect(entry.Name, data, entry.Kind);
                string file = SafePath.GetUniqueFile(directory,
                    SafePath.FileName(ExtensionDetector.StripKnownExtension(entry.Name)) + ext, false);
                File.WriteAllBytes(file, data);
                count++;
            }
            return count;
        }

        private void SaveEntry(ResourceEntry entry)
        {
            byte[] data = EntryBytes(entry);
            string text = entry.Value as string;
            if (data == null && text == null)
            {
                MessageBox.Show(this, L.Get("NoDataText"), L.Get("DialogExportFailed"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string extension = text != null
                ? StringExtension(entry.Name)
                : ExtensionDetector.Detect(entry.Name, data, entry.Kind);

            using (var dialog = new SaveFileDialog())
            {
                dialog.Title = L.Get("DialogSaveTitle");
                dialog.Filter = L.Get("DialogSaveFilter");
                dialog.FileName = SafePath.FileName(ExtensionDetector.StripKnownExtension(entry.Name)) + extension;
                dialog.AddExtension = true;
                dialog.OverwritePrompt = true;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    if (text != null) File.WriteAllText(dialog.FileName, text, new UTF8Encoding(false));
                    else File.WriteAllBytes(dialog.FileName, data);
                    _status.Text = L.Format("StatusSaved", dialog.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, L.Get("DialogExportFailed"),
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void SaveDirect(ManifestResource resource)
        {
            if (resource.Data == null) return;
            string extension = ExtensionDetector.Detect(resource.Name, resource.Data, ResourceValueKind.Bytes);
            using (var dialog = new SaveFileDialog())
            {
                dialog.Title = L.Get("DialogSaveTitle");
                dialog.Filter = L.Get("DialogSaveFilter");
                dialog.FileName = SafePath.FileName(ExtensionDetector.StripKnownExtension(resource.Name)) + extension;
                dialog.AddExtension = true;
                dialog.OverwritePrompt = true;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    File.WriteAllBytes(dialog.FileName, resource.Data);
                    _status.Text = L.Format("StatusSaved", dialog.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, L.Get("DialogExportFailed"),
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private static byte[] EntryBytes(ResourceEntry entry)
        {
            if (entry == null) return null;
            if (entry.RawValue != null) return entry.RawValue;
            return entry.Value as byte[];
        }

        private static string StringExtension(string key)
        {
            string lower = (key ?? string.Empty).ToLowerInvariant();
            if (lower.EndsWith(".xaml")) return ".xaml";
            if (lower.EndsWith(".xml")) return ".xml";
            if (lower.EndsWith(".css")) return ".css";
            if (lower.EndsWith(".txt")) return ".txt";
            return ".txt";
        }

        private void CopyText(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            try { Clipboard.SetText(text); }
            catch { /* clipboard can be temporarily locked */ }
        }

        private void ShowAssembly(AssemblyResources assembly)
        {
            ResetPreview();
            var sb = new StringBuilder();
            sb.AppendLine(L.Get("AssemblyLabel") + ": " + (assembly.AssemblyName ?? L.Get("NoneText")));
            sb.AppendLine(L.Get("PathLabel") + ": " + assembly.Path);
            sb.AppendLine(L.Get("ManifestResourcesLabel") + ": " + assembly.Resources.Count);
            int sets = 0;
            int direct = 0;
            foreach (ManifestResource resource in assembly.Resources)
            {
                if (resource.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) sets++;
                else if (resource.Data != null) direct++;
            }
            sb.AppendLine(L.Get("ResourceSetsLabel") + ": " + sets);
            sb.AppendLine(L.Get("DirectEmbeddedLabel") + ": " + direct);
            foreach (string warning in assembly.Warnings) sb.AppendLine(L.Get("WarningLabel") + ": " + warning);
            SetDetails(sb.ToString());
        }

        private void ShowSet(ResourceSet set)
        {
            ResetPreview();
            var sb = new StringBuilder();
            sb.AppendLine(L.Get("ResourceSetLabel") + ": " + set.Name);
            sb.AppendLine(L.Get("FormatLabel") + ": v" + set.FormatVersion);
            sb.AppendLine(L.Get("EntriesLabel") + ": " + set.Entries.Count);
            sb.AppendLine(L.Get("ReaderLabel") + ": " + set.ReaderType);
            sb.AppendLine(L.Get("ResourceSetTypeLabel") + ": " + set.ResourceSetType);
            if (set.TypeNames.Count > 0)
            {
                sb.AppendLine(L.Get("TypeTableLabel") + ":");
                foreach (string typeName in set.TypeNames) sb.AppendLine("  " + typeName);
            }
            SetDetails(sb.ToString());
        }

        private void ShowEntry(ResourceEntry entry)
        {
            ResetPreview();
            byte[] data = entry.RawValue ?? entry.Value as byte[];
            var sb = new StringBuilder();
            sb.AppendLine(L.Get("KeyLabel") + ": " + entry.Name);
            sb.AppendLine(L.Get("TypeLabel") + ": " + entry.TypeName);
            sb.AppendLine(L.Get("KindLabel") + ": " + KindText(entry.Kind));
            sb.AppendLine(L.Get("SizeLabel") + ": " + L.Format("SizeBytes", entry.ByteLength));
            if (data != null)
            {
                MimeTypeInfo mime = DetectMime(entry.Name, data);
                sb.AppendLine(L.Get("MimeLabel") + ": " + mime.MimeType + " (" + MimeSourceText(mime.Source) + ")");
                sb.AppendLine(L.Get("Sha256Label") + ": " + Hashing.Sha256Hex(data));
            }
            else if (entry.Value is string)
            {
                sb.AppendLine(L.Get("MimeLabel") + ": text/plain (" + L.Get("MimeSourceResource") + ")");
            }
            if (entry.Truncated) sb.AppendLine(L.Get("TruncatedNote"));
            SetDetails(sb.ToString());

            if (entry.Value is string)
            {
                ShowText((string)entry.Value);
            }
            else if (data != null)
            {
                ShowBytes(data, entry.Name, entry.Kind);
            }
        }

        private void ShowDirect(ManifestResource resource)
        {
            ResetPreview();
            byte[] data = resource.Data;
            var sb = new StringBuilder();
            sb.AppendLine(L.Get("EmbeddedResourceLabel") + ": " + resource.Name);
            sb.AppendLine(L.Get("SizeLabel") + ": " + L.Format("SizeBytes", data == null ? 0 : data.Length));
            sb.AppendLine(L.Get("ImplementationLabel") + ": " + (resource.IsEmbedded ? L.Get("EmbeddedValue") : resource.Implementation));
            if (data != null)
            {
                MimeTypeInfo mime = DetectMime(resource.Name, data);
                sb.AppendLine(L.Get("MimeLabel") + ": " + mime.MimeType + " (" + MimeSourceText(mime.Source) + ")");
                sb.AppendLine(L.Get("Sha256Label") + ": " + Hashing.Sha256Hex(data));
            }
            SetDetails(sb.ToString());
            if (data != null) ShowBytes(data, resource.Name, ResourceValueKind.Bytes);
        }

        private void ShowBytes(byte[] data, string key, ResourceValueKind kind)
        {
            string extension = ExtensionDetector.Detect(key, data, kind);
            if (IsImageExtension(extension))
            {
                try
                {
                    using (var stream = new MemoryStream(data, false))
                    using (var image = Image.FromStream(stream))
                    {
                        _currentImage = new Bitmap(image);
                    }
                    _imagePreview.Image = _currentImage;
                    _tabs.SelectedTab = _tabs.TabPages[1];
                    return;
                }
                catch
                {
                    // Fall through to hex if GDI+ cannot decode it.
                }
            }

            if (IsTextData(key, data))
            {
                ShowText(DecodeText(data));
                return;
            }

            ShowHex(data);
        }

        private void ShowText(string text)
        {
            _textPreview.Text = text ?? string.Empty;
            _tabs.SelectedTab = _tabs.TabPages[0];
        }

        private void ShowHex(byte[] data)
        {
            _hexPreview.Text = HexDump(data, 8192);
            _tabs.SelectedTab = _tabs.TabPages[2];
        }

        private void SetDetails(string text)
        {
            _details.Text = text;
        }

        private void ResetPreview()
        {
            _textPreview.Clear();
            _hexPreview.Clear();
            _imagePreview.Image = null;
            if (_currentImage != null)
            {
                _currentImage.Dispose();
                _currentImage = null;
            }
        }

        private static bool IsImageExtension(string extension)
        {
            return extension == ".png" || extension == ".ico" || extension == ".bmp" ||
                   extension == ".jpg" || extension == ".gif";
        }

        private static bool IsTextData(string key, byte[] data)
        {
            string lower = (key ?? string.Empty).ToLowerInvariant();
            if (lower.EndsWith(".xaml") || lower.EndsWith(".xml") || lower.EndsWith(".txt") ||
                lower.EndsWith(".css") || lower.EndsWith(".resx")) return true;
            if (data == null || data.Length == 0) return false;
            int start = 0;
            if (data.Length >= 3 && data[0] == 0xef && data[1] == 0xbb && data[2] == 0xbf) start = 3;
            if (start < data.Length && data[start] == (byte)'<') return true;

            int sample = Math.Min(data.Length - start, 512);
            if (sample <= 0) return false;
            int printable = 0;
            for (int i = 0; i < sample; i++)
            {
                byte b = data[start + i];
                if (b == 9 || b == 10 || b == 13 || (b >= 32 && b < 127) || b >= 128) printable++;
            }
            return printable >= sample * 0.9;
        }

        private static string DecodeText(byte[] data)
        {
            int start = 0;
            if (data.Length >= 3 && data[0] == 0xef && data[1] == 0xbb && data[2] == 0xbf) start = 3;
            return Encoding.UTF8.GetString(data, start, data.Length - start);
        }

        private static string HexDump(byte[] data, int limit)
        {
            if (data == null) return string.Empty;
            int count = Math.Min(data.Length, limit);
            var sb = new StringBuilder();
            for (int offset = 0; offset < count; offset += 16)
            {
                sb.Append(offset.ToString("x8")).Append("  ");
                int line = Math.Min(16, count - offset);
                for (int i = 0; i < 16; i++)
                {
                    if (i < line) sb.Append(data[offset + i].ToString("x2")).Append(' ');
                    else sb.Append("   ");
                    if (i == 7) sb.Append(' ');
                }
                sb.Append(" |");
                for (int i = 0; i < line; i++)
                {
                    byte b = data[offset + i];
                    sb.Append(b >= 32 && b < 127 ? (char)b : '.');
                }
                sb.AppendLine("|");
            }
            if (data.Length > count) sb.AppendLine(L.Format("MoreBytesText", data.Length - count));
            return sb.ToString();
        }

        private void ExtractAll()
        {
            if (_assemblies.Count == 0)
            {
                MessageBox.Show(this, L.Get("DialogNothingText"), L.Get("DialogNothingTitle"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = L.Get("DialogOutputTitle");
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                Cursor = Cursors.WaitCursor;
                try
                {
                    ExtractionSummary summary = ResourceExtractor.Extract(
                        _assemblies, dialog.SelectedPath, new ExtractionOptions());
                    string message = FormatSummary(summary);
                    if (summary.Errors.Count > 0)
                        message += Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, summary.Errors.ToArray());
                    MessageBox.Show(this, message, L.Get("DialogExtractionComplete"),
                        MessageBoxButtons.OK, summary.Failures == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                    _status.Text = L.Format("StatusExtracted", dialog.SelectedPath);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, L.Get("DialogExtractionFailed"),
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    Cursor = Cursors.Default;
                }
            }
        }

        private void ClearAll()
        {
            _assemblies.Clear();
            _tree.Nodes.Clear();
            ResetPreview();
            SetDetails(string.Empty);
            _status.Text = L.Get("StatusReady");
        }

        private void About()
        {
            MessageBox.Show(this, L.Get("AboutText"), L.Get("AboutTitle"),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static string FormatSummary(ExtractionSummary summary)
        {
            return L.Format("SummaryFormat",
                summary.Assemblies, summary.ResourceSets, summary.Entries, summary.Strings,
                summary.Baml, summary.ImageData, summary.MemoryStreams, summary.Bytes,
                summary.Primitives, summary.Unknown, summary.Failures, summary.Files);
        }

        private static MimeTypeInfo DetectMime(string key, byte[] data)
        {
            try
            {
                return WindowsMimeDetector.Detect(key, data);
            }
            catch
            {
                var fallback = new MimeTypeInfo();
                fallback.MimeType = "application/octet-stream";
                fallback.Source = "unknown";
                fallback.Extension = ExtensionDetector.Detect(key, data, ResourceValueKind.Bytes);
                return fallback;
            }
        }

        private static string MimeSourceText(string source)
        {
            switch (source)
            {
                case "windows-sniff": return L.Get("MimeSourceSniff");
                case "windows-extension": return L.Get("MimeSourceExtension");
                case "magic": return L.Get("MimeSourceMagic");
                case "resource": return L.Get("MimeSourceResource");
                default: return L.Get("MimeSourceUnknown");
            }
        }

        private static string KindText(ResourceValueKind kind)
        {
            switch (kind)
            {
                case ResourceValueKind.String: return L.Get("KindString");
                case ResourceValueKind.Null: return L.Get("KindNull");
                case ResourceValueKind.Primitive: return L.Get("KindPrimitive");
                case ResourceValueKind.Bytes: return L.Get("KindBytes");
                case ResourceValueKind.MemoryStream: return L.Get("KindMemoryStream");
                case ResourceValueKind.Baml: return L.Get("KindBaml");
                case ResourceValueKind.ImageData: return L.Get("KindImage");
                default: return L.Get("KindUnknown");
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ResetPreview();
            }
            base.Dispose(disposing);
        }
    }
}
