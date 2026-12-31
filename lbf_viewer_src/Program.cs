using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BioShockLbfViewer
{
    internal static class Program
    {
        private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDPIAware();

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

        [STAThread]
        private static int Main(string[] args)
        {
            // Optional headless CLI helpers for batch CSV export/import:
            //   lbf_viewer.exe --export-csv <in.lbf> <out.csv> [ref.lbf]
            //   lbf_viewer.exe --import-csv <in.lbf> <in.csv> <out.lbf>
            if (args != null && args.Length >= 3)
            {
                if (string.Equals(args[0], "--export-csv", StringComparison.OrdinalIgnoreCase))
                {
                    LbfArchive archive = LbfArchive.Load(args[1]);
                    Dictionary<string, string> refMap = null;
                    if (args.Length >= 4)
                    {
                        LbfArchive refArc = LbfArchive.Load(args[3]);
                        refMap = TagValidator.BuildReferenceMap(refArc, true);
                    }
                    List<JpnRow> rows = BuildAllRows(archive, true);
                    CsvHelper.Export(args[2], rows, refMap);
                    return 0;
                }
                if (string.Equals(args[0], "--import-csv", StringComparison.OrdinalIgnoreCase) && args.Length >= 4)
                {
                    LbfArchive archive = LbfArchive.Load(args[1]);
                    CsvHelper.Import(args[2], archive, true, null);
                    archive.Save(args[3]);
                    return 0;
                }
            }

            EnableHighDpi();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string initialPath = (args != null && args.Length > 0) ? args[0] : null;
            Application.Run(new MainForm(initialPath));
            return 0;
        }

        private static List<JpnRow> BuildAllRows(LbfArchive archive, bool expandStructs)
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
