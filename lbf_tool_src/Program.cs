using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace BioShockLbfViewer
{
    internal static class Program
    {
        private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);
        private const int STD_OUTPUT_HANDLE = -11;
        private const int STD_ERROR_HANDLE = -12;
        private const uint FILE_TYPE_UNKNOWN = 0x0000;
        private const uint FILE_TYPE_CHAR = 0x0002;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDPIAware();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetConsoleProcessList(uint[] processList, uint processCount);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeConsole();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetFileType(IntPtr hFile);

        private static void EnableHighDpi()
        {
            try
            {
                if (!SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
                {
                    SetProcessDPIAware();
                }
            }
            catch
            {
                try { SetProcessDPIAware(); } catch { }
            }
        }

        private static bool IsHandleRedirected(int stdHandle)
        {
            try
            {
                IntPtr h = GetStdHandle(stdHandle);
                if (h == IntPtr.Zero || h == new IntPtr(-1))
                    return false;
                uint ft = GetFileType(h);
                return ft != FILE_TYPE_CHAR && ft != FILE_TYPE_UNKNOWN;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Returns true when launched from an existing console shell (CMD, PowerShell, Terminal, CI, redirected pipe),
        /// and false when double-clicked or dragged-onto in Windows Explorer.
        /// </summary>
        private static bool IsLaunchedFromCli()
        {
            if (IsHandleRedirected(STD_OUTPUT_HANDLE) || IsHandleRedirected(STD_ERROR_HANDLE))
                return true;

            try
            {
                uint[] pids = new uint[8];
                uint count = GetConsoleProcessList(pids, (uint)pids.Length);
                return count > 1;
            }
            catch
            {
                return false;
            }
        }

        private static void SetupConsoleUtf8()
        {
            try
            {
                Console.OutputEncoding = new UTF8Encoding(false);
            }
            catch { }
        }

        private static int LaunchGui(string initialPath)
        {
            try { FreeConsole(); } catch { }
            EnableHighDpi();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(initialPath));
            return 0;
        }

        private static void PrintUsage()
        {
            Console.WriteLine("BioShock LBF Tool & Viewer (CLI + GUI 一体化工具)");
            Console.WriteLine("支持版本 (全部 4 个版本通用，自动识别归档结构并无损回写):");
            Console.WriteLine("  - BioShock 1             (生化奇兵 1 原版, 如 bs1\\Localizedint.lbf)");
            Console.WriteLine("  - BioShock 1 Remastered  (生化奇兵 1 重制版, 如 bs1r\\Localizedjpn.lbf)");
            Console.WriteLine("  - BioShock 2             (生化奇兵 2 原版, 如 bs2\\Localizedint.lbf)");
            Console.WriteLine("  - BioShock 2 Remastered  (生化奇兵 2 重制版, 如 bs2r\\Localizedjpn.lbf)");
            Console.WriteLine();
            Console.WriteLine("启动方式:");
            Console.WriteLine("  - 资源管理器双击 lbf_tool.exe 或拖入 .lbf 文件 -> 打开可视化编辑器窗口 (GUI)");
            Console.WriteLine("  - 命令行无参数运行 lbf_tool.exe                -> 显示本命令行帮助 (不打开窗口)");
            Console.WriteLine("  - 命令行运行 lbf_tool.exe gui [input.lbf]      -> 从命令行打开可视化编辑器窗口");
            Console.WriteLine();
            Console.WriteLine("命令行用法 (Usage):");
            Console.WriteLine("  lbf_tool list       <input.lbf>                        列出归档内文件与自动识别的版本格式");
            Console.WriteLine("  lbf_tool unpack     <input.lbf> [output_dir]           解包 .lbf 到目录");
            Console.WriteLine("  lbf_tool pack       <input_dir> [output.lbf] [选项]    将目录打包为 .lbf (自动识别 1代/2代 格式)");
            Console.WriteLine("  lbf_tool export-csv <in.lbf> [out.csv] [ref.lbf]       导出 Excel 友好的 UTF-8 BOM CSV");
            Console.WriteLine("  lbf_tool import-csv <in.lbf> <in.csv> [out.lbf]        将修改后的 CSV 批量导入回 .lbf");
            Console.WriteLine("  lbf_tool associate                                     关联 .lbf 文件图标与双击打开");
            Console.WriteLine("  lbf_tool unassociate                                   取消 .lbf 文件关联");
            Console.WriteLine("  lbf_tool gui        [input.lbf]                        启动可视化查看/编辑器窗口");
            Console.WriteLine("  lbf_tool <path>                                        快捷模式 (文件 -> 解包, 目录 -> 打包)");
            Console.WriteLine();
            Console.WriteLine("命令别名 (Aliases):");
            Console.WriteLine("  list:       l, ls, -l");
            Console.WriteLine("  unpack:     u, x, -u");
            Console.WriteLine("  pack:       p, c, -p");
            Console.WriteLine("  export-csv: --export-csv");
            Console.WriteLine("  import-csv: --import-csv");
            Console.WriteLine("  associate:  assoc, --associate");
            Console.WriteLine("  unassociate:unassoc, --unassociate");
            Console.WriteLine("  gui:        --gui, -g");
            Console.WriteLine();
            Console.WriteLine("选项 (Options):");
            Console.WriteLine("  --bs1            打包(pack)时强制指定为 BS1 / BS1R 格式 (4字节长度 + 原始文件流)");
            Console.WriteLine("  --bs2            打包(pack)时强制指定为 BS2 / BS2R 格式 (FCompactIndex + UTF-16LE FString)");
            Console.WriteLine("  --raw            导出/导入 CSV 时不展开 UnrealScript 结构体数组");
            Console.WriteLine("  -v, --verbose    解包/打包时打印每个文件明细");
            Console.WriteLine("  -q, --quiet      静默模式 (仅输出错误信息)");
            Console.WriteLine("  -h, --help       显示本帮助信息");
            Console.WriteLine();
            Console.WriteLine("转义约定:");
            Console.WriteLine("  GUI 界面、CSV 导出/导入与命令行统一采用单行转义表示（如换行显示为 \\n、回车为 \\r），避免多行换行混用。");
        }

        [STAThread]
        private static int Main(string[] args)
        {
            bool isCli = IsLaunchedFromCli();

            if (args == null || args.Length == 0)
            {
                if (isCli)
                {
                    SetupConsoleUtf8();
                    PrintUsage();
                    return 0;
                }
                return LaunchGui(null);
            }

            // Explorer drag-and-drop onto lbf_tool.exe icon:
            // - Single file dropped -> open in GUI Viewer
            // - Single directory dropped whose format cannot be auto-detected -> open GUI interactive packer
            if (!isCli && args.Length == 1)
            {
                if (File.Exists(args[0]))
                    return LaunchGui(args[0]);
            }

            SetupConsoleUtf8();

            bool verbose = false;
            bool quiet = false;
            bool expandStructs = true;
            LbfFormat requestedFormat = LbfFormat.Auto;
            List<string> posArgs = new List<string>();

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "-h", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--help", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "help", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "/?", StringComparison.OrdinalIgnoreCase))
                {
                    PrintUsage();
                    return 0;
                }
                else if (string.Equals(a, "-v", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(a, "--verbose", StringComparison.OrdinalIgnoreCase))
                {
                    verbose = true;
                }
                else if (string.Equals(a, "-q", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(a, "--quiet", StringComparison.OrdinalIgnoreCase))
                {
                    quiet = true;
                }
                else if (string.Equals(a, "--bs1", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(a, "--bs1r", StringComparison.OrdinalIgnoreCase))
                {
                    requestedFormat = LbfFormat.Bs1;
                }
                else if (string.Equals(a, "--bs2", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(a, "--bs2r", StringComparison.OrdinalIgnoreCase))
                {
                    requestedFormat = LbfFormat.Bs2;
                }
                else if (string.Equals(a, "--raw", StringComparison.OrdinalIgnoreCase))
                {
                    expandStructs = false;
                }
                else
                {
                    posArgs.Add(a);
                }
            }

            if (posArgs.Count == 0)
            {
                PrintUsage();
                return 0;
            }

            string cmd = posArgs[0];

            // GUI command
            if (string.Equals(cmd, "gui", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(cmd, "--gui", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(cmd, "-g", StringComparison.OrdinalIgnoreCase))
            {
                string initialPath = posArgs.Count >= 2 ? posArgs[1] : null;
                return LaunchGui(initialPath);
            }

            try
            {
                // List command
                if (string.Equals(cmd, "list", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "l", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "ls", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "-l", StringComparison.OrdinalIgnoreCase))
                {
                    if (posArgs.Count != 2)
                    {
                        Console.Error.WriteLine("错误: list 命令需要参数 <input.lbf>。");
                        return 1;
                    }
                    return RunList(posArgs[1], quiet);
                }

                // Unpack command
                if (string.Equals(cmd, "unpack", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "u", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "x", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "-u", StringComparison.OrdinalIgnoreCase))
                {
                    if (posArgs.Count < 2 || posArgs.Count > 3)
                    {
                        Console.Error.WriteLine("错误: unpack 命令需要参数 <input.lbf> [output_dir]。");
                        return 1;
                    }
                    string inLbf = posArgs[1];
                    string outDir = posArgs.Count == 3 ? posArgs[2] : DefaultUnpackDir(inLbf);
                    return RunUnpack(inLbf, outDir, verbose, quiet);
                }

                // Pack command
                if (string.Equals(cmd, "pack", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "p", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "c", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "-p", StringComparison.OrdinalIgnoreCase))
                {
                    if (posArgs.Count < 2 || posArgs.Count > 3)
                    {
                        Console.Error.WriteLine("错误: pack 命令需要参数 <input_dir> [output.lbf]。");
                        return 1;
                    }
                    string inDir = posArgs[1];
                    string outLbf = posArgs.Count == 3 ? posArgs[2] : DefaultPackFile(inDir);
                    return RunPack(inDir, outLbf, requestedFormat, verbose, quiet);
                }

                // Export CSV command
                if (string.Equals(cmd, "export-csv", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "--export-csv", StringComparison.OrdinalIgnoreCase))
                {
                    if (posArgs.Count < 2 || posArgs.Count > 4)
                    {
                        Console.Error.WriteLine("错误: export-csv 命令需要参数 <in.lbf> [out.csv] [ref.lbf]。");
                        return 1;
                    }
                    string inLbf = posArgs[1];
                    string outCsv = posArgs.Count >= 3 ? posArgs[2] : DefaultCsvFile(inLbf);
                    string refLbf = posArgs.Count >= 4 ? posArgs[3] : null;
                    return RunExportCsv(inLbf, outCsv, refLbf, expandStructs, quiet);
                }

                // Import CSV command
                if (string.Equals(cmd, "import-csv", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "--import-csv", StringComparison.OrdinalIgnoreCase))
                {
                    if (posArgs.Count < 3 || posArgs.Count > 4)
                    {
                        Console.Error.WriteLine("错误: import-csv 命令需要参数 <in.lbf> <in.csv> [out.lbf]。");
                        return 1;
                    }
                    string inLbf = posArgs[1];
                    string inCsv = posArgs[2];
                    string outLbf = posArgs.Count >= 4 ? posArgs[3] : inLbf;
                    return RunImportCsv(inLbf, inCsv, outLbf, expandStructs, quiet);
                }

                // Associate .lbf file extension
                if (string.Equals(cmd, "associate", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "assoc", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "--associate", StringComparison.OrdinalIgnoreCase))
                {
                    string warn;
                    FileAssociation.Associate(out warn);
                    if (!quiet)
                    {
                        Console.WriteLine("已关联 .lbf 文件到: " + FileAssociation.GetExecutablePath());
                        if (!string.IsNullOrEmpty(warn))
                            Console.WriteLine(warn);
                    }
                    return 0;
                }

                // Unassociate .lbf file extension
                if (string.Equals(cmd, "unassociate", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "unassoc", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cmd, "--unassociate", StringComparison.OrdinalIgnoreCase))
                {
                    FileAssociation.Unassociate();
                    if (!quiet)
                        Console.WriteLine("已取消 .lbf 文件关联。");
                    return 0;
                }

                // Auto single-path shortcut (directory -> pack, .lbf file in CLI -> unpack)
                if (posArgs.Count == 1)
                {
                    string target = posArgs[0];
                    if (Directory.Exists(target))
                    {
                        string outLbf = DefaultPackFile(target);
                        if (!isCli && requestedFormat == LbfFormat.Auto)
                        {
                            string[] files = Directory.GetFiles(target);
                            List<string> names = new List<string>(files.Length);
                            string fullTarget = Path.GetFullPath(outLbf);
                            for (int i = 0; i < files.Length; i++)
                            {
                                if (LbfArchive.ShouldIncludeFileForPack(files[i], fullTarget))
                                    names.Add(Path.GetFileName(files[i]));
                            }
                            if (LbfArchive.DetectDirectoryFormat(names, fullTarget) == LbfFormat.Auto)
                                return LaunchGui(target);
                        }
                        int rc = RunPack(target, outLbf, requestedFormat, verbose, quiet);
                        if (!isCli) { try { FreeConsole(); } catch { } }
                        return rc;
                    }
                    if (File.Exists(target))
                    {
                        string outDir = DefaultUnpackDir(target);
                        int rc = RunUnpack(target, outDir, verbose, quiet);
                        if (!quiet)
                            Console.WriteLine("提示: 如需在可视化界面打开，请运行 lbf_tool gui \"" + target + "\"");
                        return rc;
                    }
                }

                Console.Error.WriteLine("错误: 未知命令或路径不存在: '" + cmd + "'");
                Console.Error.WriteLine();
                PrintUsage();
                return 1;
            }
            catch (Exception ex)
            {
                if (!isCli)
                {
                    try { FreeConsole(); } catch { }
                    MessageBox.Show("执行失败:\n" + ex.Message, "BioShock LBF Tool", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                else
                {
                    Console.Error.WriteLine("错误: " + ex.Message);
                }
                return 1;
            }
        }

        private static string StripTrailingSlashes(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            int len = path.Length;
            while (len > 1 && (path[len - 1] == '\\' || path[len - 1] == '/'))
            {
                if (len == 3 && path[1] == ':') break;
                len--;
            }
            return path.Substring(0, len);
        }

        private static string DefaultUnpackDir(string lbfPath)
        {
            string full = Path.GetFullPath(lbfPath);
            string name = Path.GetFileName(full);
            if (name.Length > 4 && name.EndsWith(".lbf", StringComparison.OrdinalIgnoreCase))
                return full.Substring(0, full.Length - 4);
            return full + "_unpacked";
        }

        private static string DefaultPackFile(string dirPath)
        {
            string full = StripTrailingSlashes(Path.GetFullPath(dirPath));
            if (full.Length == 3 && full[1] == ':')
                return Path.Combine(full, "Packed.lbf");
            return full + ".lbf";
        }

        private static string DefaultCsvFile(string lbfPath)
        {
            string full = Path.GetFullPath(lbfPath);
            string name = Path.GetFileName(full);
            if (name.Length > 4 && name.EndsWith(".lbf", StringComparison.OrdinalIgnoreCase))
                return full.Substring(0, full.Length - 4) + ".csv";
            return full + ".csv";
        }

        private static int RunList(string lbfPath, bool quiet)
        {
            LbfArchive archive = LbfArchive.Load(lbfPath);
            long totalPayload = 0;

            if (!quiet)
            {
                Console.WriteLine("File:   " + archive.FilePath);
                Console.WriteLine("Format: " + LbfArchive.FormatDescription(archive.Format));
                Console.WriteLine();
                if (archive.Format == LbfFormat.Bs2)
                {
                    Console.WriteLine("{0,-5}  {1,-10}  {2,-10}  {3,-10}  {4}", "Index", "Offset", "Chars", "Bytes", "Filename");
                    Console.WriteLine("-----  ----------  ----------  ----------  ------------------------------");
                }
                else
                {
                    Console.WriteLine("{0,-5}  {1,-10}  {2,-10}  {3}", "Index", "Offset", "Size", "Filename");
                    Console.WriteLine("-----  ----------  ----------  ------------------------------");
                }
            }

            for (int i = 0; i < archive.Files.Count; i++)
            {
                LbfFileEntry e = archive.Files[i];
                int bytes = e.RawBytes != null ? e.RawBytes.Length : 0;
                totalPayload += bytes;

                if (!quiet)
                {
                    if (archive.Format == LbfFormat.Bs2)
                    {
                        Console.WriteLine("{0,5}  {1,10}  {2,10}  {3,10}  {4}",
                            i + 1, e.ArchiveOffset, bytes / 2, bytes, e.FileName);
                    }
                    else
                    {
                        Console.WriteLine("{0,5}  {1,10}  {2,10}  {3}",
                            i + 1, e.ArchiveOffset, bytes, e.FileName);
                    }
                }
            }

            if (!quiet)
            {
                if (archive.Format == LbfFormat.Bs2)
                    Console.WriteLine("-----  ----------  ----------  ----------  ------------------------------");
                else
                    Console.WriteLine("-----  ----------  ----------  ------------------------------");

                Console.WriteLine("Total: {0} file(s), {1} payload byte(s), {2} archive byte(s) [{3}]",
                    archive.Files.Count, totalPayload, archive.ArchiveByteSize, LbfArchive.FormatLabel(archive.Format));
            }
            return 0;
        }

        private static int RunUnpack(string lbfPath, string outDir, bool verbose, bool quiet)
        {
            LbfArchive archive = LbfArchive.Load(lbfPath);
            long totalBytes = archive.UnpackToDirectory(outDir, delegate(int index, string path, int size)
            {
                if (verbose && !quiet)
                    Console.WriteLine("[{0}] {1} ({2} bytes)", index, path, size);
            });

            if (!quiet)
            {
                Console.WriteLine("Unpacked {0} file(s) ({1} bytes) [{2}] from '{3}' to '{4}'.",
                    archive.Files.Count, totalBytes, LbfArchive.FormatLabel(archive.Format), lbfPath, outDir);
            }
            return 0;
        }

        private static int RunPack(string inDir, string outLbf, LbfFormat requestedFormat, bool verbose, bool quiet)
        {
            LbfFormat resolvedFormat;
            int fileCount;
            long totalBytes;

            LbfArchive.PackDirectoryToLbf(
                inDir,
                outLbf,
                requestedFormat,
                delegate(int index, string name, int size)
                {
                    if (verbose && !quiet)
                        Console.WriteLine("[{0}] {1} ({2} bytes)", index, name, size);
                },
                out resolvedFormat,
                out fileCount,
                out totalBytes);

            if (!quiet)
            {
                Console.WriteLine("Packed {0} file(s) ({1} payload bytes) [{2}] from '{3}' to '{4}'.",
                    fileCount, totalBytes, LbfArchive.FormatLabel(resolvedFormat), inDir, outLbf);
            }
            return 0;
        }

        private static int RunExportCsv(string inLbf, string outCsv, string refLbf, bool expandStructs, bool quiet)
        {
            LbfArchive archive = LbfArchive.Load(inLbf);
            Dictionary<string, string> refMap = null;
            if (!string.IsNullOrEmpty(refLbf))
            {
                LbfArchive refArc = LbfArchive.Load(refLbf);
                refMap = TagValidator.BuildReferenceMap(refArc, expandStructs);
            }
            List<JpnRow> rows = BuildAllRows(archive, expandStructs);
            CsvHelper.Export(outCsv, rows, refMap);

            if (!quiet)
            {
                Console.WriteLine("Exported {0} row(s) from '{1}' [{2}] to '{3}'.",
                    rows.Count, inLbf, LbfArchive.FormatLabel(archive.Format), outCsv);
            }
            return 0;
        }

        private static int RunImportCsv(string inLbf, string inCsv, string outLbf, bool expandStructs, bool quiet)
        {
            LbfArchive archive = LbfArchive.Load(inLbf);
            // Always register both expanded SubPath rows and raw rows so either CSV mode imports seamlessly
            CsvImportResult res = CsvHelper.Import(inCsv, archive, true, null);
            archive.Save(outLbf);

            if (!quiet)
            {
                Console.WriteLine("Imported '{0}' into '{1}' [{2}]: total={3}, updated={4}, unchanged={5}, unmatched={6}, tag_issues={7}.",
                    inCsv, outLbf, LbfArchive.FormatLabel(archive.Format),
                    res.TotalRows, res.UpdatedRows, res.UnchangedRows, res.UnmatchedRows, res.ValidationIssueRows);
            }
            return 0;
        }

        internal static List<JpnRow> BuildAllRows(LbfArchive archive, bool expandStructs)
        {
            List<JpnRow> rows = new List<JpnRow>();
            for (int f = 0; f < archive.Files.Count; f++)
            {
                LbfFileEntry fe = archive.Files[f];
                if (fe.Document == null) continue;
                for (int l = 0; l < fe.Document.Lines.Count; l++)
                {
                    JpnLine line = fe.Document.Lines[l];
                    if (!line.IsKeyValue) continue;
                    if (expandStructs && line.HasExpandedSpans)
                    {
                        for (int s = 0; s < line.Spans.Count; s++)
                        {
                            rows.Add(new JpnRow { FileEntry = fe, Line = line, Span = line.Spans[s] });
                        }
                    }
                    else
                    {
                        rows.Add(new JpnRow { FileEntry = fe, Line = line, Span = null });
                    }
                }
            }
            return rows;
        }
    }
}
