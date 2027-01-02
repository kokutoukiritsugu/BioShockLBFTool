using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace BioShockLbfViewer
{
    public class MainForm : Form
    {
        private const string BaseWindowTitle = "BioShock LBF Tool & Viewer (BS1 / BS1R / BS2 / BS2R)";

        private LbfArchive _archive;
        private LbfArchive _refArchive;
        private Dictionary<string, string> _refMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<JpnRow, string> _rowIssues = new Dictionary<JpnRow, string>();

        private List<JpnRow> _allRows = new List<JpnRow>();
        private List<JpnRow> _filteredRows = new List<JpnRow>();
        private int _sortColumnIndex = -1;
        private SortOrder _sortOrder = SortOrder.None;
        private bool _updatingDetail = false;
        private Timer _searchTimer;
        private readonly string _initialLbfPath;

        // UI Controls
        private ToolStrip _toolStrip;
        private ToolStripButton _btnOpen;
        private ToolStripButton _btnSave;
        private ToolStripButton _btnSaveAs;
        private ToolStripButton _btnUnpackDir;
        private ToolStripButton _btnPackDir;
        private ToolStripButton _btnLoadRef;
        private ToolStripButton _btnExportCsv;
        private ToolStripButton _btnImportCsv;
        private ToolStripButton _btnValidate;
        private ToolStripButton _btnAssociate;
        private ToolStripButton _btnUnassociate;

        private FlowLayoutPanel _filterPanel;
        private ComboBox _cmbFile;
        private TextBox _txtSearch;
        private CheckBox _chkExpandStructs;
        private CheckBox _chkModifiedOnly;
        private CheckBox _chkIssuesOnly;
        private CheckBox _chkHideEmpty;

        private SplitContainer _split;
        private DataGridView _grid;
        private DataGridViewTextBoxColumn _colRef;

        private Panel _detailPanel;
        private Label _lblDetailInfo;
        private Button _btnRevertRow;
        private SplitContainer _detailSplit;
        private TextBox _txtRefValue;
        private TextBox _txtDetailValue;

        private StatusStrip _statusStrip;
        private ToolStripStatusLabel _lblStatus;

        public MainForm(string initialLbfPath)
        {
            _initialLbfPath = initialLbfPath;
            InitializeUi();
        }

        private void InitializeUi()
        {
            SuspendLayout();

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = BaseWindowTitle;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            ClientSize = new Size(1340, 740);
            MinimumSize = new Size(940, 540);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9F);
            AllowDrop = true;
            KeyPreview = true;

            DragEnter += MainForm_DragEnter;
            DragDrop += MainForm_DragDrop;
            KeyDown += MainForm_KeyDown;
            FormClosing += MainForm_FormClosing;
            Shown += MainForm_Shown;

            _searchTimer = new Timer();
            _searchTimer.Interval = 160;
            _searchTimer.Tick += delegate
            {
                _searchTimer.Stop();
                ApplyFilter();
            };

            // Compact ToolStrip
            _toolStrip = new ToolStrip();
            _toolStrip.GripStyle = ToolStripGripStyle.Hidden;
            _toolStrip.Padding = new Padding(4, 1, 4, 1);

            _btnOpen = new ToolStripButton("打开 LBF");
            _btnOpen.ToolTipText = "打开 BS1 / BS1R / BS2 / BS2R 的 .lbf 文件 (Ctrl+O)";
            _btnOpen.Click += delegate { OpenArchiveDialog(); };

            _btnSave = new ToolStripButton("保存 LBF");
            _btnSave.ToolTipText = "按原版本格式保存到当前 .lbf (Ctrl+S)";
            _btnSave.Enabled = false;
            _btnSave.Click += delegate { SaveArchive(false); };

            _btnSaveAs = new ToolStripButton("另存为");
            _btnSaveAs.Enabled = false;
            _btnSaveAs.Click += delegate { SaveArchive(true); };

            _btnUnpackDir = new ToolStripButton("解包到目录");
            _btnUnpackDir.ToolTipText = "将当前打开的 LBF 解包为独立的本地化文本文件";
            _btnUnpackDir.Enabled = false;
            _btnUnpackDir.Click += delegate { UnpackCurrentArchiveDialog(); };

            _btnPackDir = new ToolStripButton("从目录打包");
            _btnPackDir.ToolTipText = "选择一个解包目录重新打包生成 .lbf (自动识别 1代/2代 格式)";
            _btnPackDir.Click += delegate { PackDirectoryDialog(); };

            _btnLoadRef = new ToolStripButton("加载对照 LBF(英文)");
            _btnLoadRef.ToolTipText = "加载英文版 Localizedint.lbf 作为对照原文列（支持全部 4 个版本，按文件名去后缀自动匹配）";
            _btnLoadRef.Enabled = false;
            _btnLoadRef.Click += delegate { LoadReferenceArchiveDialog(); };

            _btnExportCsv = new ToolStripButton("导出 CSV");
            _btnExportCsv.ToolTipText = "导出 UTF-8 BOM CSV（含 Original 原文列，可直接用 Excel 打开）";
            _btnExportCsv.Enabled = false;
            _btnExportCsv.Click += delegate { ExportCsvDialog(); };

            _btnImportCsv = new ToolStripButton("导入 CSV");
            _btnImportCsv.Enabled = false;
            _btnImportCsv.Click += delegate { ImportCsvDialog(); };

            _btnValidate = new ToolStripButton("校验标签/占位符");
            _btnValidate.ToolTipText = "检查 <Mapping=...>、<img>、%s/%d、(&Key) 是否遗漏或多余";
            _btnValidate.Enabled = false;
            _btnValidate.Click += delegate { RunValidation(true); };

            _btnAssociate = new ToolStripButton("关联 .lbf");
            _btnAssociate.ToolTipText = "将 .lbf 文件关联到本程序（设置 LBF 专属像素图标并支持双击直接打开，无需管理员权限）";
            _btnAssociate.Click += delegate { AssociateLbfFiles(); };

            _btnUnassociate = new ToolStripButton("取消关联");
            _btnUnassociate.ToolTipText = "取消 .lbf 文件与本程序的关联并恢复默认图标";
            _btnUnassociate.Click += delegate { UnassociateLbfFiles(); };

            _toolStrip.Items.Add(_btnOpen);
            _toolStrip.Items.Add(_btnSave);
            _toolStrip.Items.Add(_btnSaveAs);
            _toolStrip.Items.Add(new ToolStripSeparator());
            _toolStrip.Items.Add(_btnUnpackDir);
            _toolStrip.Items.Add(_btnPackDir);
            _toolStrip.Items.Add(new ToolStripSeparator());
            _toolStrip.Items.Add(_btnLoadRef);
            _toolStrip.Items.Add(new ToolStripSeparator());
            _toolStrip.Items.Add(_btnExportCsv);
            _toolStrip.Items.Add(_btnImportCsv);
            _toolStrip.Items.Add(new ToolStripSeparator());
            _toolStrip.Items.Add(_btnValidate);
            _toolStrip.Items.Add(new ToolStripSeparator());
            _toolStrip.Items.Add(_btnAssociate);
            _toolStrip.Items.Add(_btnUnassociate);

            UpdateAssociationButtonState();

            // Compact Filter Bar
            _filterPanel = new FlowLayoutPanel();
            _filterPanel.Dock = DockStyle.Top;
            _filterPanel.AutoSize = true;
            _filterPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _filterPanel.WrapContents = true;
            _filterPanel.Padding = new Padding(6, 3, 6, 3);

            Label lblFile = new Label
            {
                Text = "文件:",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 5, 3, 0)
            };
            _cmbFile = new ComboBox
            {
                Width = 185,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Margin = new Padding(0, 1, 10, 1)
            };
            _cmbFile.SelectedIndexChanged += delegate
            {
                ApplyFilter();
                AutoAdjustColumnWidths();
            };

            Label lblSearch = new Label
            {
                Text = "搜索:",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 5, 3, 0)
            };
            _txtSearch = new TextBox
            {
                Width = 220,
                Margin = new Padding(0, 1, 10, 1)
            };
            _txtSearch.TextChanged += delegate
            {
                _searchTimer.Stop();
                _searchTimer.Start();
            };

            _chkExpandStructs = new CheckBox
            {
                Text = "展开结构体数组",
                AutoSize = true,
                Checked = true,
                Margin = new Padding(0, 4, 10, 0)
            };
            _chkExpandStructs.CheckedChanged += delegate
            {
                RebuildReferenceMap();
                RebuildRows();
                RunValidation(false);
                ApplyFilter();
                AutoAdjustColumnWidths();
            };

            _chkModifiedOnly = new CheckBox
            {
                Text = "仅已修改",
                AutoSize = true,
                Margin = new Padding(0, 4, 10, 0)
            };
            _chkModifiedOnly.CheckedChanged += delegate { ApplyFilter(); };

            _chkIssuesOnly = new CheckBox
            {
                Text = "仅校验异常",
                AutoSize = true,
                Margin = new Padding(0, 4, 10, 0)
            };
            _chkIssuesOnly.CheckedChanged += delegate { ApplyFilter(); };

            _chkHideEmpty = new CheckBox
            {
                Text = "隐藏空值/()",
                AutoSize = true,
                Margin = new Padding(0, 4, 0, 0)
            };
            _chkHideEmpty.CheckedChanged += delegate { ApplyFilter(); };

            _filterPanel.Controls.Add(lblFile);
            _filterPanel.Controls.Add(_cmbFile);
            _filterPanel.Controls.Add(lblSearch);
            _filterPanel.Controls.Add(_txtSearch);
            _filterPanel.Controls.Add(_chkExpandStructs);
            _filterPanel.Controls.Add(_chkModifiedOnly);
            _filterPanel.Controls.Add(_chkIssuesOnly);
            _filterPanel.Controls.Add(_chkHideEmpty);

            // SplitContainer
            _split = new SplitContainer();
            _split.Dock = DockStyle.Fill;
            _split.Orientation = Orientation.Horizontal;
            _split.SplitterWidth = 4;
            _split.Panel2MinSize = 130;
            _split.FixedPanel = FixedPanel.Panel2;

            // DataGridView
            _grid = new DataGridView();
            _grid.Dock = DockStyle.Fill;
            _grid.VirtualMode = true;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AllowUserToResizeRows = false;
            _grid.AllowUserToResizeColumns = true;
            _grid.RowHeadersVisible = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
            _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            _grid.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            _grid.BackgroundColor = SystemColors.Window;
            _grid.BorderStyle = BorderStyle.Fixed3D;
            _grid.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;

            typeof(DataGridView).InvokeMember(
                "DoubleBuffered",
                BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.SetProperty,
                null,
                _grid,
                new object[] { true });

            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "colFile",
                HeaderText = "文件",
                Width = 200,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.Programmatic
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "colSection",
                HeaderText = "节",
                Width = 160,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.Programmatic
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "colKey",
                HeaderText = "键",
                Width = 210,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.Programmatic
            });

            DataGridViewTextBoxColumn colQuoted = new DataGridViewTextBoxColumn
            {
                Name = "colQuoted",
                HeaderText = "引号",
                Width = 66,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.Programmatic
            };
            colQuoted.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            _grid.Columns.Add(colQuoted);

            _colRef = new DataGridViewTextBoxColumn
            {
                Name = "colRef",
                HeaderText = "对照原文",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = 46F,
                MinimumWidth = 120,
                ReadOnly = true,
                Visible = false,
                SortMode = DataGridViewColumnSortMode.Programmatic
            };
            _grid.Columns.Add(_colRef);

            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "colValue",
                HeaderText = "值",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = 54F,
                MinimumWidth = 140,
                ReadOnly = false,
                SortMode = DataGridViewColumnSortMode.Programmatic
            });

            DataGridViewTextBoxColumn colStatus = new DataGridViewTextBoxColumn
            {
                Name = "colStatus",
                HeaderText = "状态",
                Width = 86,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.Programmatic
            };
            colStatus.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            _grid.Columns.Add(colStatus);

            _grid.CellValueNeeded += Grid_CellValueNeeded;
            _grid.CellValuePushed += Grid_CellValuePushed;
            _grid.CellFormatting += Grid_CellFormatting;
            _grid.SelectionChanged += Grid_SelectionChanged;
            _grid.ColumnHeaderMouseClick += Grid_ColumnHeaderMouseClick;

            _split.Panel1.Controls.Add(_grid);

            // Compact Bottom Detail Editor
            _detailPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6, 3, 6, 4) };

            Panel detailHeader = new Panel { Dock = DockStyle.Top, Height = 24 };
            _lblDetailInfo = new Label
            {
                Text = "提示：支持全部 4 个版本；GUI 与 CSV/命令行统一使用转义符表示换行 (\\n / \\r)，编辑框按回车或粘贴多行会自动转为 \\n。",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _btnRevertRow = new Button
            {
                Text = "还原当前项",
                Dock = DockStyle.Right,
                AutoSize = true,
                Padding = new Padding(6, 0, 6, 0),
                Enabled = false
            };
            _btnRevertRow.Click += BtnRevertRow_Click;

            detailHeader.Controls.Add(_lblDetailInfo);
            detailHeader.Controls.Add(_btnRevertRow);

            _detailSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterWidth = 4,
                Panel1Collapsed = true
            };

            _txtRefValue = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(248, 248, 248)
            };

            _txtDetailValue = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                WordWrap = true,
                AcceptsReturn = false,
                ScrollBars = ScrollBars.Vertical,
                Enabled = false
            };
            _txtDetailValue.KeyDown += TxtDetailValue_KeyDown;
            _txtDetailValue.TextChanged += TxtDetailValue_TextChanged;

            _detailSplit.Panel1.Controls.Add(_txtRefValue);
            _detailSplit.Panel2.Controls.Add(_txtDetailValue);

            _detailPanel.Controls.Add(_detailSplit);
            _detailPanel.Controls.Add(detailHeader);
            _split.Panel2.Controls.Add(_detailPanel);

            // Compact StatusStrip
            _statusStrip = new StatusStrip();
            _statusStrip.SizingGrip = true;
            _lblStatus = new ToolStripStatusLabel("未打开文件 - 支持生化奇兵 1 / 1重制版 / 2 / 2重制版 (.lbf)");
            _statusStrip.Items.Add(_lblStatus);

            Controls.Add(_split);
            Controls.Add(_filterPanel);
            Controls.Add(_toolStrip);
            Controls.Add(_statusStrip);

            ResumeLayout(true);

            _grid.RowTemplate.Height = Math.Max(21, Font.Height + 6);
            _grid.ColumnHeadersHeight = Math.Max(24, Font.Height + 8);
        }

        private void CommitGridEdit()
        {
            if (_grid != null && _grid.IsCurrentCellInEditMode)
            {
                _grid.EndEdit();
            }
        }

        private void MainForm_Shown(object sender, EventArgs e)
        {
            int targetBottomHeight = Math.Max(_split.Panel2MinSize, Font.Height * 11);
            int dist = _split.ClientSize.Height - targetBottomHeight;
            if (dist > 150 && dist < _split.ClientSize.Height - _split.Panel2MinSize)
            {
                _split.SplitterDistance = dist;
            }

            AutoAdjustColumnWidths();

            if (!string.IsNullOrEmpty(_initialLbfPath))
            {
                if (Directory.Exists(_initialLbfPath))
                {
                    PackDirectoryInteractive(_initialLbfPath);
                }
                else if (File.Exists(_initialLbfPath))
                {
                    if (string.Equals(Path.GetExtension(_initialLbfPath), ".csv", StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show("请先打开一个 .lbf 文件，再将 .csv 文件拖入窗口导入。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    else
                    {
                        LoadArchive(_initialLbfPath);
                    }
                }
                else
                {
                    MessageBox.Show("找不到指定路径：\n" + _initialLbfPath, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void MainForm_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.O)
            {
                e.SuppressKeyPress = true;
                OpenArchiveDialog();
            }
            else if (e.Control && e.KeyCode == Keys.S)
            {
                e.SuppressKeyPress = true;
                if (_archive != null) SaveArchive(e.Shift);
            }
            else if (e.Control && e.KeyCode == Keys.F)
            {
                e.SuppressKeyPress = true;
                _txtSearch.Focus();
                _txtSearch.SelectAll();
            }
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            CommitGridEdit();
            if (_archive != null && _archive.HasUnsavedChanges())
            {
                DialogResult dr = MessageBox.Show(
                    "当前有未保存的修改，是否先保存到 LBF？",
                    "未保存的修改",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Warning);

                if (dr == DialogResult.Cancel)
                {
                    e.Cancel = true;
                }
                else if (dr == DialogResult.Yes)
                {
                    if (!SaveArchive(false))
                        e.Cancel = true;
                }
            }
        }

        private void MainForm_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private void MainForm_DragDrop(object sender, DragEventArgs e)
        {
            CommitGridEdit();
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;

            string path = files[0];
            if (Directory.Exists(path))
            {
                PackDirectoryInteractive(path);
                return;
            }
            if (!File.Exists(path)) return;

            string ext = Path.GetExtension(path);
            if (string.Equals(ext, ".csv", StringComparison.OrdinalIgnoreCase))
            {
                if (_archive == null)
                {
                    MessageBox.Show("请先打开一个 .lbf 文件，再拖入 .csv 导入。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                ImportCsvFile(path);
            }
            else
            {
                if (_archive != null && _archive.HasUnsavedChanges())
                {
                    DialogResult dr = MessageBox.Show("当前有未保存的修改，确定要打开新文件并放弃修改吗？", "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (dr != DialogResult.Yes) return;
                }
                LoadArchive(path);
            }
        }

        private void OpenArchiveDialog()
        {
            CommitGridEdit();
            if (_archive != null && _archive.HasUnsavedChanges())
            {
                DialogResult dr = MessageBox.Show("当前有未保存的修改，确定要打开新文件并放弃修改吗？", "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (dr != DialogResult.Yes) return;
            }

            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "打开 BioShock LBF 文件 (支持 1代 / 1重制 / 2代 / 2重制)";
                ofd.Filter = "BioShock LBF (*.lbf)|*.lbf|所有文件 (*.*)|*.*";
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    LoadArchive(ofd.FileName);
                }
            }
        }

        private void UnpackCurrentArchiveDialog()
        {
            if (_archive == null) return;
            CommitGridEdit();

            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = "选择解包输出目录 (共 " + _archive.Files.Count + " 个文件):";
                string archiveParentDir = null;
                if (!string.IsNullOrEmpty(_archive.FilePath))
                {
                    archiveParentDir = Path.GetDirectoryName(_archive.FilePath);
                    if (Directory.Exists(archiveParentDir))
                        fbd.SelectedPath = archiveParentDir;
                }

                if (fbd.ShowDialog(this) == DialogResult.OK)
                {
                    string targetDir = fbd.SelectedPath;
                    if (!string.IsNullOrEmpty(archiveParentDir) &&
                        string.Equals(Path.GetFullPath(targetDir).TrimEnd('\\', '/'),
                                      Path.GetFullPath(archiveParentDir).TrimEnd('\\', '/'),
                                      StringComparison.OrdinalIgnoreCase))
                    {
                        string subDir = Path.Combine(targetDir, _archive.ArchiveName);
                        DialogResult subPick = MessageBox.Show(
                            string.Format("你选择了当前 LBF 所在的同级目录。\n\n是否自动解包到子文件夹 \"{0}\" 中（推荐，避免 {1} 个文件散落混入当前目录）？\n\n选“是” -> 解包到 {2}\n选“否” -> 直接解包到当前所选目录",
                                _archive.ArchiveName, _archive.Files.Count, subDir),
                            "解包目录确认",
                            MessageBoxButtons.YesNoCancel,
                            MessageBoxIcon.Question);
                        if (subPick == DialogResult.Cancel)
                            return;
                        if (subPick == DialogResult.Yes)
                            targetDir = subDir;
                    }

                    try
                    {
                        Cursor = Cursors.WaitCursor;
                        long bytes = _archive.UnpackToDirectory(targetDir, null);
                        MessageBox.Show(
                            string.Format("已解包 {0} 个文件 ({1:N0} 字节) [{2}] 到：\n{3}",
                                _archive.Files.Count, bytes, LbfArchive.FormatLabel(_archive.Format), targetDir),
                            "解包完成",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("解包失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    finally
                    {
                        Cursor = Cursors.Default;
                    }
                }
            }
        }

        private void PackDirectoryDialog()
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = "选择要打包为 .lbf 的本地化文本目录:";
                if (fbd.ShowDialog(this) == DialogResult.OK)
                {
                    PackDirectoryInteractive(fbd.SelectedPath);
                }
            }
        }

        private void PackDirectoryInteractive(string inputDir)
        {
            string fullInputDir = Path.GetFullPath(inputDir).TrimEnd('\\', '/');
            string defaultLbf = fullInputDir + ".lbf";
            string[] fullPaths = Directory.GetFiles(inputDir);

            List<string> names = new List<string>(fullPaths.Length);
            for (int i = 0; i < fullPaths.Length; i++)
            {
                if (LbfArchive.ShouldIncludeFileForPack(fullPaths[i], defaultLbf))
                    names.Add(Path.GetFileName(fullPaths[i]));
            }

            if (names.Count == 0)
            {
                MessageBox.Show("所选目录中没有可打包的本地化文本文件：\n" + inputDir, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            LbfFormat fmt = LbfArchive.DetectDirectoryFormat(names, defaultLbf);

            if (fmt == LbfFormat.Auto)
            {
                DialogResult pick = MessageBox.Show(
                    "无法从文件名自动区分 1代 与 2代，请选择目标 LBF 格式：\n\n" +
                    "点击“是 (Yes)” -> 生化奇兵 1 / 1 重制版 (BS1 / BS1R)\n" +
                    "点击“否 (No)”  -> 生化奇兵 2 / 2 重制版 (BS2 / BS2R)",
                    "选择 LBF 目标版本",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);
                if (pick == DialogResult.Cancel) return;
                fmt = (pick == DialogResult.Yes) ? LbfFormat.Bs1 : LbfFormat.Bs2;
            }

            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "保存打包后的 LBF 文件 [" + LbfArchive.FormatLabel(fmt) + "]";
                sfd.Filter = "BioShock LBF (*.lbf)|*.lbf|所有文件 (*.*)|*.*";
                sfd.InitialDirectory = Path.GetDirectoryName(defaultLbf);
                sfd.FileName = Path.GetFileName(defaultLbf);
                if (sfd.ShowDialog(this) != DialogResult.OK)
                    return;

                try
                {
                    Cursor = Cursors.WaitCursor;
                    LbfFormat resolvedFmt;
                    int packedCount;
                    long totalBytes;
                    LbfArchive.PackDirectoryToLbf(inputDir, sfd.FileName, fmt, null, out resolvedFmt, out packedCount, out totalBytes);

                    DialogResult openNow = MessageBox.Show(
                        string.Format("已成功打包 {0} 个文件 ({1:N0} 字节) [{2}] 到：\n{3}\n\n是否立即在编辑器中打开该 LBF 文件？",
                            packedCount, totalBytes, LbfArchive.FormatLabel(resolvedFmt), sfd.FileName),
                        "打包完成",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Information);

                    if (openNow == DialogResult.Yes)
                    {
                        CommitGridEdit();
                        if (_archive != null && _archive.HasUnsavedChanges())
                        {
                            DialogResult confirm = MessageBox.Show("当前有未保存的修改，确定要打开新打包的 LBF 并放弃当前修改吗？", "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                            if (confirm != DialogResult.Yes) return;
                        }
                        LoadArchive(sfd.FileName);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show("打包失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    Cursor = Cursors.Default;
                }
            }
        }

        private void ClearReferenceArchive()
        {
            _refArchive = null;
            _refMap.Clear();
            _colRef.Visible = false;
            _detailSplit.Panel1Collapsed = true;
            _btnLoadRef.Text = "加载对照 LBF(英文)";
        }

        private void LoadReferenceArchiveDialog()
        {
            if (_archive == null) return;
            CommitGridEdit();

            if (_refArchive != null)
            {
                DialogResult action = MessageBox.Show(
                    "当前已加载对照原文：" + Path.GetFileName(_refArchive.FilePath) + "\n\n" +
                    "选“是” -> 更换其他对照 LBF 文件\n" +
                    "选“否” -> 清除并关闭当前对照列",
                    "对照 LBF 管理",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);
                if (action == DialogResult.Cancel)
                    return;
                if (action == DialogResult.No)
                {
                    ClearReferenceArchive();
                    RunValidation(false);
                    ApplyFilter();
                    AutoAdjustColumnWidths();
                    return;
                }
            }

            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "选择对照原文 LBF（如 Localizedint.lbf）";
                ofd.Filter = "BioShock LBF (*.lbf)|*.lbf|所有文件 (*.*)|*.*";
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        Cursor = Cursors.WaitCursor;
                        _refArchive = LbfArchive.Load(ofd.FileName);
                        RebuildReferenceMap();
                        _colRef.Visible = true;
                        _detailSplit.Panel1Collapsed = false;
                        if (_detailSplit.ClientSize.Width > 120)
                            _detailSplit.SplitterDistance = _detailSplit.ClientSize.Width / 2;
                        _btnLoadRef.Text = "对照: " + Path.GetFileName(_refArchive.FilePath);
                        RunValidation(false);
                        ApplyFilter();
                        AutoAdjustColumnWidths();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("加载对照 LBF 失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    finally
                    {
                        Cursor = Cursors.Default;
                    }
                }
            }
        }

        private void RebuildReferenceMap()
        {
            if (_refArchive != null)
                _refMap = TagValidator.BuildReferenceMap(_refArchive, _chkExpandStructs.Checked);
            else
                _refMap.Clear();
        }

        public void LoadArchive(string path)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                LbfArchive loaded = LbfArchive.Load(path);
                if (_refArchive != null && _refArchive.Format != loaded.Format)
                {
                    ClearReferenceArchive();
                }
                _archive = loaded;

                _cmbFile.BeginUpdate();
                _cmbFile.Items.Clear();
                _cmbFile.Items.Add("全部文件 (" + _archive.Files.Count + ")");
                for (int i = 0; i < _archive.Files.Count; i++)
                {
                    _cmbFile.Items.Add(_archive.Files[i].FileName);
                }
                _cmbFile.SelectedIndex = 0;
                _cmbFile.EndUpdate();

                _btnSave.Enabled = true;
                _btnSaveAs.Enabled = true;
                _btnUnpackDir.Enabled = true;
                _btnLoadRef.Enabled = true;
                _btnExportCsv.Enabled = true;
                _btnImportCsv.Enabled = true;
                _btnValidate.Enabled = true;

                ResetSortState();
                RebuildRows();
                RunValidation(false);
                ApplyFilter();
                AutoAdjustColumnWidths();
                UpdateTitle();
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开 LBF 失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void RebuildRows()
        {
            _allRows.Clear();
            _rowIssues.Clear();
            if (_archive == null) return;

            bool expand = _chkExpandStructs.Checked;
            for (int f = 0; f < _archive.Files.Count; f++)
            {
                LbfFileEntry fe = _archive.Files[f];
                if (fe.Document == null) continue;

                for (int l = 0; l < fe.Document.Lines.Count; l++)
                {
                    JpnLine line = fe.Document.Lines[l];
                    if (!line.IsKeyValue) continue;

                    if (expand && line.HasExpandedSpans)
                    {
                        for (int s = 0; s < line.Spans.Count; s++)
                        {
                            _allRows.Add(new JpnRow { FileEntry = fe, Line = line, Span = line.Spans[s] });
                        }
                    }
                    else
                    {
                        _allRows.Add(new JpnRow { FileEntry = fe, Line = line, Span = null });
                    }
                }
            }
        }

        private string GetBaselineForRow(JpnRow row)
        {
            if (_refMap.Count > 0)
            {
                string refText = TagValidator.LookupReference(_refMap, row);
                if (!string.IsNullOrEmpty(refText))
                    return refText;
            }
            return row.OriginalValue;
        }

        private void ValidateSingleRow(JpnRow row)
        {
            if (row == null) return;
            string baseline = GetBaselineForRow(row);
            string issue = TagValidator.ValidateRow(row, baseline);
            if (!string.IsNullOrEmpty(issue))
                _rowIssues[row] = issue;
            else
                _rowIssues.Remove(row);
        }

        private void RunValidation(bool showDialog)
        {
            if (showDialog) CommitGridEdit();
            _rowIssues.Clear();
            if (_archive == null) return;

            bool hasRef = _refMap.Count > 0;
            for (int i = 0; i < _allRows.Count; i++)
            {
                JpnRow r = _allRows[i];
                if (!hasRef && !r.IsModified)
                    continue;
                ValidateSingleRow(r);
            }

            _grid.Invalidate();
            UpdateDetailFromSelection();
            UpdateStatus();

            if (showDialog)
            {
                if (_rowIssues.Count == 0)
                {
                    MessageBox.Show(
                        hasRef
                            ? "校验通过！全部条目的游戏标签、占位符和快捷键与对照原文一致。"
                            : "校验通过！所有已修改条目的游戏标签、占位符和快捷键与原文一致。\n（提示：加载英文对照 LBF 后可对全库进行跨语言校验）",
                        "标签/占位符校验",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                else
                {
                    DialogResult dr = MessageBox.Show(
                        string.Format("检测到 {0} 条存在标签/占位符/快捷键异常！\n\n是否立即筛选只显示异常条目？", _rowIssues.Count),
                        "标签/占位符校验",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning);
                    if (dr == DialogResult.Yes)
                    {
                        _chkIssuesOnly.Checked = true;
                    }
                }
            }
        }

        private void ApplyFilter()
        {
            _filteredRows.Clear();
            if (_archive == null)
            {
                _grid.RowCount = 0;
                UpdateStatus();
                return;
            }

            string selectedFile = (_cmbFile.SelectedIndex > 0) ? (_cmbFile.SelectedItem as string) : null;
            string query = (_txtSearch.Text ?? string.Empty).Trim();
            bool hasQuery = query.Length > 0;
            bool modifiedOnly = _chkModifiedOnly.Checked;
            bool issuesOnly = _chkIssuesOnly.Checked;
            bool hideEmpty = _chkHideEmpty.Checked;
            bool hasRef = _refMap.Count > 0;

            for (int i = 0; i < _allRows.Count; i++)
            {
                JpnRow r = _allRows[i];
                if (selectedFile != null && !string.Equals(r.FileName, selectedFile, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (modifiedOnly && !r.IsModified)
                    continue;
                if (issuesOnly && !_rowIssues.ContainsKey(r))
                    continue;
                if (hideEmpty)
                {
                    string v = r.Value;
                    if (string.IsNullOrEmpty(v) || v == "()")
                        continue;
                }
                if (hasQuery)
                {
                    bool match =
                        (r.FileName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (r.Section.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (r.DisplayKey.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (r.Value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (hasRef && TagValidator.LookupReference(_refMap, r).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!match) continue;
                }

                _filteredRows.Add(r);
            }

            _grid.RowCount = _filteredRows.Count;
            if (_sortColumnIndex >= 0 && _sortOrder != SortOrder.None && _filteredRows.Count > 1)
            {
                SortFilteredRows();
            }
            _grid.Invalidate();
            UpdateDetailFromSelection();
            UpdateStatus();
        }

        private void ResetSortState()
        {
            _sortColumnIndex = -1;
            _sortOrder = SortOrder.None;
            for (int i = 0; i < _grid.Columns.Count; i++)
            {
                _grid.Columns[i].HeaderCell.SortGlyphDirection = SortOrder.None;
            }
        }

        private void Grid_ColumnHeaderMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || e.ColumnIndex < 0 || e.ColumnIndex >= _grid.Columns.Count)
                return;

            CommitGridEdit();
            JpnRow selectedRow = GetSelectedRow();

            if (_sortColumnIndex == e.ColumnIndex)
            {
                // Cycle: Ascending -> Descending -> None (original archive order)
                if (_sortOrder == SortOrder.Ascending)
                    _sortOrder = SortOrder.Descending;
                else if (_sortOrder == SortOrder.Descending)
                    _sortOrder = SortOrder.None;
                else
                    _sortOrder = SortOrder.Ascending;
            }
            else
            {
                _sortColumnIndex = e.ColumnIndex;
                _sortOrder = SortOrder.Ascending;
            }

            for (int i = 0; i < _grid.Columns.Count; i++)
            {
                _grid.Columns[i].HeaderCell.SortGlyphDirection =
                    (i == _sortColumnIndex && _sortOrder != SortOrder.None) ? _sortOrder : SortOrder.None;
            }

            if (_sortOrder == SortOrder.None)
            {
                _sortColumnIndex = -1;
                ApplyFilter();
            }
            else
            {
                SortFilteredRows();
                _grid.Invalidate();
            }

            if (selectedRow != null && _filteredRows.Count > 0)
            {
                int newIdx = _filteredRows.IndexOf(selectedRow);
                if (newIdx >= 0 && newIdx < _grid.RowCount)
                {
                    int colIdx = (_grid.CurrentCell != null && _grid.CurrentCell.ColumnIndex >= 0 && _grid.Columns[_grid.CurrentCell.ColumnIndex].Visible)
                        ? _grid.CurrentCell.ColumnIndex
                        : 5;
                    _grid.ClearSelection();
                    _grid.Rows[newIdx].Selected = true;
                    _grid.CurrentCell = _grid.Rows[newIdx].Cells[colIdx];
                }
            }
            UpdateDetailFromSelection();
        }

        private int GetRowStatusRank(JpnRow r)
        {
            if (_rowIssues.ContainsKey(r)) return 2;
            if (r.IsModified) return 1;
            return 0;
        }

        private static int CompareNaturalIgnoreCase(string a, string b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return -1;
            if (b == null) return 1;

            int ia = 0, ib = 0;
            int na = a.Length, nb = b.Length;

            while (ia < na && ib < nb)
            {
                char ca = a[ia];
                char cb = b[ib];

                if (ca >= '0' && ca <= '9' && cb >= '0' && cb <= '9')
                {
                    int za = ia;
                    while (za < na && a[za] == '0') za++;
                    int ea = za;
                    while (ea < na && a[ea] >= '0' && a[ea] <= '9') ea++;

                    int zb = ib;
                    while (zb < nb && b[zb] == '0') zb++;
                    int eb = zb;
                    while (eb < nb && b[eb] >= '0' && b[eb] <= '9') eb++;

                    int digitsA = ea - za;
                    int digitsB = eb - zb;
                    if (digitsA != digitsB)
                        return digitsA < digitsB ? -1 : 1;

                    for (int k = 0; k < digitsA; k++)
                    {
                        if (a[za + k] != b[zb + k])
                            return a[za + k] < b[zb + k] ? -1 : 1;
                    }

                    int rawLenA = ea - ia;
                    int rawLenB = eb - ib;
                    if (rawLenA != rawLenB)
                        return rawLenA < rawLenB ? -1 : 1;

                    ia = ea;
                    ib = eb;
                }
                else
                {
                    char ua = char.ToUpperInvariant(ca);
                    char ub = char.ToUpperInvariant(cb);
                    if (ua != ub)
                        return ua < ub ? -1 : 1;
                    ia++;
                    ib++;
                }
            }

            if (na != nb)
                return na < nb ? -1 : 1;
            return string.CompareOrdinal(a, b);
        }

        private void SortFilteredRows()
        {
            if (_sortColumnIndex < 0 || _sortOrder == SortOrder.None || _filteredRows.Count <= 1)
                return;

            int dir = (_sortOrder == SortOrder.Descending) ? -1 : 1;
            int col = _sortColumnIndex;

            // Keep original index map for deterministic tie-breaking
            Dictionary<JpnRow, int> origOrder = new Dictionary<JpnRow, int>(_filteredRows.Count);
            for (int i = 0; i < _filteredRows.Count; i++)
                origOrder[_filteredRows[i]] = i;

            _filteredRows.Sort(delegate(JpnRow x, JpnRow y)
            {
                if (ReferenceEquals(x, y)) return 0;
                int cmp = 0;
                switch (col)
                {
                    case 0: // 文件
                        cmp = CompareNaturalIgnoreCase(x.FileName, y.FileName);
                        break;
                    case 1: // 节
                        cmp = CompareNaturalIgnoreCase(x.Section, y.Section);
                        break;
                    case 2: // 键
                        cmp = CompareNaturalIgnoreCase(x.DisplayKey, y.DisplayKey);
                        break;
                    case 3: // 引号
                        cmp = x.IsQuoted.CompareTo(y.IsQuoted);
                        break;
                    case 4: // 对照原文
                        cmp = string.Compare(TagValidator.LookupReference(_refMap, x),
                                             TagValidator.LookupReference(_refMap, y),
                                             StringComparison.CurrentCultureIgnoreCase);
                        break;
                    case 5: // 值
                        cmp = string.Compare(x.Value, y.Value, StringComparison.CurrentCultureIgnoreCase);
                        break;
                    case 6: // 状态 (优先显示 异常! -> 已修改 -> 未修改)
                        if (_sortOrder == SortOrder.Ascending)
                            cmp = GetRowStatusRank(y).CompareTo(GetRowStatusRank(x));
                        else
                            cmp = GetRowStatusRank(x).CompareTo(GetRowStatusRank(y));
                        if (cmp != 0) return cmp;
                        return origOrder[x].CompareTo(origOrder[y]);
                }

                if (cmp != 0)
                    return cmp * dir;
                return origOrder[x].CompareTo(origOrder[y]);
            });
        }

        private int MeasureCellTextWidth(string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        }

        private void AutoAdjustColumnWidths()
        {
            if (_grid == null || _grid.Columns.Count < 7) return;

            Font f = _grid.Font ?? Font;
            // Extra space needed in header for cell margins + WinForms programmatic sort arrow glyph
            int headerSortPad = (int)Math.Ceiling(f.Height * 1.55) + 8;
            int cellPad = (int)Math.Ceiling(f.Height * 0.9) + 6;

            int twoCjkWidth = MeasureCellTextWidth("汉字", f);
            int threeCjkWidth = MeasureCellTextWidth("已修改", f);

            // 引号: at least 2 Chinese characters wide (+ sort arrow allowance so header "引号 ▲" never clips)
            int minQuotedWidth = Math.Max(twoCjkWidth + headerSortPad, twoCjkWidth + cellPad + 12);
            _grid.Columns[3].MinimumWidth = minQuotedWidth;
            _grid.Columns[3].Width = minQuotedWidth;

            // 状态: at least 3 Chinese characters wide (+ sort arrow allowance so "已修改" / "状态 ▲" never clips)
            int minStatusWidth = Math.Max(threeCjkWidth + headerSortPad + 6, threeCjkWidth + cellPad + 18);
            _grid.Columns[6].MinimumWidth = minStatusWidth;
            _grid.Columns[6].Width = minStatusWidth;

            // Minimum widths for metadata & text columns
            int minFileW = MeasureCellTextWidth("文件", f) + headerSortPad;
            int minSecW  = MeasureCellTextWidth("节", f) + headerSortPad + 8;
            int minKeyW  = MeasureCellTextWidth("键", f) + headerSortPad + 8;

            _grid.Columns[0].MinimumWidth = minFileW;
            _grid.Columns[1].MinimumWidth = minSecW;
            _grid.Columns[2].MinimumWidth = minKeyW;
            _grid.Columns[4].MinimumWidth = Math.Max(100, MeasureCellTextWidth("对照原文", f) + headerSortPad);
            _grid.Columns[5].MinimumWidth = Math.Max(120, MeasureCellTextWidth("值", f) + headerSortPad + 40);

            IList<JpnRow> source = (_filteredRows.Count > 0) ? _filteredRows : _allRows;
            if (source.Count == 0)
            {
                _grid.Columns[0].Width = Math.Max(minFileW, twoCjkWidth * 7);
                _grid.Columns[1].Width = Math.Max(minSecW, twoCjkWidth * 6);
                _grid.Columns[2].Width = Math.Max(minKeyW, twoCjkWidth * 7);
                return;
            }

            string archivePrefix = (_archive != null) ? (_archive.ArchiveName + "\\") : string.Empty;

            // Fast O(N) scan for longest strings in File, Section, DisplayKey, then measure exact pixel width
            string maxFileStr = string.Empty;
            string maxSecStr = string.Empty;
            string maxKeyStr = string.Empty;

            for (int i = 0; i < source.Count; i++)
            {
                JpnRow r = source[i];
                if (r.FileName != null && r.FileName.Length > maxFileStr.Length)
                    maxFileStr = r.FileName;
                if (r.Section != null && r.Section.Length > maxSecStr.Length)
                    maxSecStr = r.Section;
                string dk = r.DisplayKey;
                if (dk != null && dk.Length > maxKeyStr.Length)
                    maxKeyStr = dk;
            }

            int gridAvail = Math.Max(700, _grid.ClientSize.Width > 0 ? _grid.ClientSize.Width : ClientSize.Width - 24);
            int maxFileCap = Math.Max(160, (int)(gridAvail * 0.19));
            int maxSecCap  = Math.Max(150, (int)(gridAvail * 0.17));
            int maxKeyCap  = Math.Max(180, (int)(gridAvail * 0.21));

            int fitFile = Math.Min(maxFileCap, Math.Max(minFileW, MeasureCellTextWidth(archivePrefix + maxFileStr, f) + cellPad));
            int fitSec  = Math.Min(maxSecCap,  Math.Max(minSecW,  MeasureCellTextWidth(maxSecStr, f) + cellPad));
            int fitKey  = Math.Min(maxKeyCap,  Math.Max(minKeyW,  MeasureCellTextWidth(maxKeyStr, f) + cellPad));

            _grid.Columns[0].Width = fitFile;
            _grid.Columns[1].Width = fitSec;
            _grid.Columns[2].Width = fitKey;
        }

        private void Grid_CellValueNeeded(object sender, DataGridViewCellValueEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _filteredRows.Count) return;
            JpnRow r = _filteredRows[e.RowIndex];
            switch (e.ColumnIndex)
            {
                case 0:
                    e.Value = (_archive != null ? _archive.ArchiveName + "\\" : "") + r.FileName;
                    break;
                case 1:
                    e.Value = r.Section;
                    break;
                case 2:
                    e.Value = r.DisplayKey;
                    break;
                case 3:
                    e.Value = r.IsQuoted ? "\"" : "";
                    break;
                case 4:
                    e.Value = TagValidator.LookupReference(_refMap, r);
                    break;
                case 5:
                    e.Value = r.Value;
                    break;
                case 6:
                    if (_rowIssues.ContainsKey(r))
                        e.Value = "异常!";
                    else if (r.IsModified)
                        e.Value = "已修改";
                    else
                        e.Value = "";
                    break;
            }
        }

        private void Grid_CellValuePushed(object sender, DataGridViewCellValueEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _filteredRows.Count) return;
            if (e.ColumnIndex != 5) return;

            JpnRow r = _filteredRows[e.RowIndex];
            string pushed = e.Value != null ? e.Value.ToString() : string.Empty;
            string newVal = JpnDocument.CollapseNewlines(pushed);
            if (!string.Equals(r.Value, newVal, StringComparison.Ordinal))
            {
                r.Value = newVal;
                ValidateSingleRow(r);
                _grid.InvalidateRow(e.RowIndex);
                UpdateDetailFromSelection();
                UpdateTitle();
                UpdateStatus();
            }
        }

        private void Grid_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _filteredRows.Count) return;
            JpnRow r = _filteredRows[e.RowIndex];
            if (_rowIssues.ContainsKey(r))
            {
                e.CellStyle.BackColor = Color.FromArgb(255, 232, 232);
            }
            else if (r.IsModified)
            {
                e.CellStyle.BackColor = Color.FromArgb(255, 249, 219);
            }
        }

        private void Grid_SelectionChanged(object sender, EventArgs e)
        {
            UpdateDetailFromSelection();
        }

        private JpnRow GetSelectedRow()
        {
            if (_grid.CurrentCell == null) return null;
            int idx = _grid.CurrentCell.RowIndex;
            if (idx < 0 || idx >= _filteredRows.Count) return null;
            return _filteredRows[idx];
        }

        private void UpdateDetailFromSelection()
        {
            JpnRow r = GetSelectedRow();
            _updatingDetail = true;
            try
            {
                if (r == null)
                {
                    _lblDetailInfo.Text = "未选中行";
                    _lblDetailInfo.ForeColor = SystemColors.ControlText;
                    _txtRefValue.Text = string.Empty;
                    _txtDetailValue.Text = string.Empty;
                    _txtDetailValue.Enabled = false;
                    _btnRevertRow.Enabled = false;
                }
                else
                {
                    string issue;
                    bool hasIssue = _rowIssues.TryGetValue(r, out issue);
                    string prefix = _archive != null ? _archive.ArchiveName + "\\" : "";
                    string info = string.Format(
                        "{0}{1} [{2}] {3} | 引号:{4} | {5}字",
                        prefix, r.FileName, r.Section, r.DisplayKey,
                        r.IsQuoted ? "有" : "无",
                        r.Value.Length);
                    if (hasIssue)
                    {
                        info += "  [校验异常: " + issue + "]";
                        _lblDetailInfo.ForeColor = Color.Firebrick;
                    }
                    else
                    {
                        if (r.IsModified) info += "  [已修改]";
                        _lblDetailInfo.ForeColor = SystemColors.ControlText;
                    }

                    _lblDetailInfo.Text = info;
                    _txtRefValue.Text = TagValidator.LookupReference(_refMap, r);
                    _txtDetailValue.Text = r.Value;
                    _txtDetailValue.Enabled = true;
                    _btnRevertRow.Enabled = r.IsModified;
                }
            }
            finally
            {
                _updatingDetail = false;
            }
        }

        private void TxtDetailValue_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && !e.Control && !e.Alt)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                if (!_txtDetailValue.ReadOnly && _txtDetailValue.Enabled)
                {
                    _txtDetailValue.SelectedText = "\\n";
                }
            }
        }

        private void TxtDetailValue_TextChanged(object sender, EventArgs e)
        {
            if (_updatingDetail) return;
            JpnRow r = GetSelectedRow();
            if (r == null) return;

            string newVal = _txtDetailValue.Text;
            if (newVal.IndexOf('\r') >= 0 || newVal.IndexOf('\n') >= 0)
            {
                int sel = _txtDetailValue.SelectionStart;
                string beforeCaret = sel > 0 ? newVal.Substring(0, Math.Min(sel, newVal.Length)) : string.Empty;
                string escapedBefore = JpnDocument.CollapseNewlines(beforeCaret);
                string escapedAll = JpnDocument.CollapseNewlines(newVal);

                _updatingDetail = true;
                try
                {
                    _txtDetailValue.Text = escapedAll;
                    _txtDetailValue.SelectionStart = Math.Min(escapedBefore.Length, escapedAll.Length);
                }
                finally
                {
                    _updatingDetail = false;
                }
                newVal = escapedAll;
            }

            if (!string.Equals(r.Value, newVal, StringComparison.Ordinal))
            {
                r.Value = newVal;
                ValidateSingleRow(r);
                _btnRevertRow.Enabled = r.IsModified;
                if (_grid.CurrentCell != null)
                    _grid.InvalidateRow(_grid.CurrentCell.RowIndex);
                UpdateDetailHeaderOnly(r);
                UpdateTitle();
                UpdateStatus();
            }
        }

        private void UpdateDetailHeaderOnly(JpnRow r)
        {
            string issue;
            bool hasIssue = _rowIssues.TryGetValue(r, out issue);
            string prefix = _archive != null ? _archive.ArchiveName + "\\" : "";
            string info = string.Format(
                "{0}{1} [{2}] {3} | 引号:{4} | {5}字",
                prefix, r.FileName, r.Section, r.DisplayKey,
                r.IsQuoted ? "有" : "无",
                r.Value.Length);
            if (hasIssue)
            {
                info += "  [校验异常: " + issue + "]";
                _lblDetailInfo.ForeColor = Color.Firebrick;
            }
            else
            {
                if (r.IsModified) info += "  [已修改]";
                _lblDetailInfo.ForeColor = SystemColors.ControlText;
            }
            _lblDetailInfo.Text = info;
        }

        private void BtnRevertRow_Click(object sender, EventArgs e)
        {
            JpnRow r = GetSelectedRow();
            if (r == null) return;
            r.Revert();
            ValidateSingleRow(r);
            if (_grid.CurrentCell != null)
                _grid.InvalidateRow(_grid.CurrentCell.RowIndex);
            UpdateDetailFromSelection();
            UpdateTitle();
            UpdateStatus();
        }

        private bool SaveArchive(bool saveAs)
        {
            if (_archive == null) return false;
            CommitGridEdit();

            if (_rowIssues.Count > 0)
            {
                DialogResult warn = MessageBox.Show(
                    string.Format("当前存在 {0} 条标签/占位符校验异常，确定仍要保存吗？", _rowIssues.Count),
                    "保存前提醒",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (warn != DialogResult.Yes) return false;
            }

            string targetPath = _archive.FilePath;
            if (saveAs || string.IsNullOrEmpty(targetPath))
            {
                using (SaveFileDialog sfd = new SaveFileDialog())
                {
                    sfd.Title = "保存 BioShock LBF 文件 [" + LbfArchive.FormatLabel(_archive.Format) + "]";
                    sfd.Filter = "BioShock LBF (*.lbf)|*.lbf|所有文件 (*.*)|*.*";
                    sfd.FileName = Path.GetFileName(targetPath);
                    if (sfd.ShowDialog(this) != DialogResult.OK)
                        return false;
                    targetPath = sfd.FileName;
                }
            }

            try
            {
                Cursor = Cursors.WaitCursor;
                _archive.Save(targetPath);
                RebuildRows();
                RunValidation(false);
                ApplyFilter();
                UpdateTitle();
                _lblStatus.Text = "已保存 [" + LbfArchive.FormatLabel(_archive.Format) + "] 到：" + targetPath;
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存 LBF 失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void ExportCsvDialog()
        {
            if (_archive == null) return;
            CommitGridEdit();

            bool exportFilteredOnly = false;
            if (_filteredRows.Count < _allRows.Count)
            {
                DialogResult dr = MessageBox.Show(
                    string.Format("当前已筛选显示 {0} / {1} 行。\n\n选“是”仅导出当前筛选结果；\n选“否”导出全部 {1} 行。", _filteredRows.Count, _allRows.Count),
                    "导出 CSV 范围",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);
                if (dr == DialogResult.Cancel) return;
                exportFilteredOnly = (dr == DialogResult.Yes);
            }

            IList<JpnRow> rowsToExport = exportFilteredOnly ? _filteredRows : _allRows;

            int overLimitCount = 0;
            for (int i = 0; i < rowsToExport.Count; i++)
            {
                if (rowsToExport[i].Value.Length > 32767)
                    overLimitCount++;
            }
            if (overLimitCount > 0)
            {
                DialogResult warn = MessageBox.Show(
                    string.Format("检测到 {0} 行文本超过 Excel 单元格 32,767 字符上限！\n建议勾选“展开结构体数组”后再导出。\n\n确定仍要继续导出吗？", overLimitCount),
                    "Excel 单元格长度警告",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (warn != DialogResult.Yes) return;
            }

            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "导出 CSV (UTF-8 BOM，可直接用 Excel 打开)";
                sfd.Filter = "CSV 文件 (*.csv)|*.csv";
                sfd.FileName = _archive.ArchiveName + ".csv";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        Cursor = Cursors.WaitCursor;
                        CsvHelper.Export(sfd.FileName, rowsToExport, _refMap);
                        MessageBox.Show(
                            string.Format("已导出 {0} 行到：\n{1}\n\n（含 Original 原文列{2}，在 Excel 中修改 Value 列后即可导入）",
                                rowsToExport.Count, sfd.FileName, _refMap.Count > 0 ? " + RefText 对照列" : ""),
                            "导出成功",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("导出 CSV 失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    finally
                    {
                        Cursor = Cursors.Default;
                    }
                }
            }
        }

        private void ImportCsvDialog()
        {
            if (_archive == null) return;
            CommitGridEdit();
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "导入 CSV";
                ofd.Filter = "CSV 文件 (*.csv)|*.csv|所有文件 (*.*)|*.*";
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    ImportCsvFile(ofd.FileName);
                }
            }
        }

        private void ImportCsvFile(string csvPath)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                CsvImportResult res = CsvHelper.Import(csvPath, _archive, true, _refMap);
                RebuildRows();
                RunValidation(false);
                ApplyFilter();
                UpdateTitle();

                string msg = string.Format(
                    "CSV 导入完成：\n总读取：{0} 行\n已更新：{1} 项\n未变化：{2} 项\n未匹配：{3} 项",
                    res.TotalRows, res.UpdatedRows, res.UnchangedRows, res.UnmatchedRows);
                if (_rowIssues.Count > 0)
                    msg += string.Format("\n\n⚠ 检测到 {0} 项标签/占位符校验异常，可勾选“仅校验异常”查看！", _rowIssues.Count);
                else
                    msg += "\n\n标签/占位符校验全部通过，请点击“保存 LBF”写回归档。";

                MessageBox.Show(msg, "导入完成", MessageBoxButtons.OK,
                    _rowIssues.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("导入 CSV 失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void UpdateAssociationButtonState()
        {
            bool assoc = FileAssociation.IsAssociated();
            _btnAssociate.Text = assoc ? "已关联 .lbf ✓" : "关联 .lbf";
        }

        private void AssociateLbfFiles()
        {
            try
            {
                string warn;
                FileAssociation.Associate(out warn);
                UpdateAssociationButtonState();

                string msg = "已成功关联 .lbf 文件到当前程序：\n" + FileAssociation.GetExecutablePath() +
                             "\n\n现在可以双击任意 .lbf 文件直接打开，并显示专属 LBF 文件图标。";
                if (!string.IsNullOrEmpty(warn))
                    msg += "\n\n提示：\n" + warn;

                MessageBox.Show(msg, "关联成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("关联 .lbf 文件失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void UnassociateLbfFiles()
        {
            try
            {
                FileAssociation.Unassociate();
                UpdateAssociationButtonState();
                MessageBox.Show("已取消 .lbf 文件与本程序的关联。", "取消关联", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("取消关联失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void UpdateTitle()
        {
            if (_archive == null)
            {
                Text = BaseWindowTitle;
            }
            else
            {
                string dirty = _archive.HasUnsavedChanges() ? " *" : "";
                Text = string.Format("{0} [{1}]{2} - BioShock LBF Tool & Viewer",
                    Path.GetFileName(_archive.FilePath),
                    LbfArchive.FormatLabel(_archive.Format),
                    dirty);
            }
        }

        private void UpdateStatus()
        {
            if (_archive == null)
            {
                _lblStatus.Text = "未打开文件 - 支持生化奇兵 1 / 1重制版 / 2 / 2重制版 (.lbf)";
                return;
            }

            int modCount = 0;
            for (int i = 0; i < _allRows.Count; i++)
            {
                if (_allRows[i].IsModified) modCount++;
            }

            _lblStatus.Text = string.Format(
                "{0} [{1}] | {2} 文件 | 显示 {3}/{4} 行 | 已修改 {5} | 校验异常 {6}{7}",
                Path.GetFileName(_archive.FilePath),
                LbfArchive.FormatLabel(_archive.Format),
                _archive.Files.Count,
                _filteredRows.Count,
                _allRows.Count,
                modCount,
                _rowIssues.Count,
                _refArchive != null ? (" | 对照: " + Path.GetFileName(_refArchive.FilePath)) : "");
        }
    }
}
