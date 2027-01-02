using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BioShockLbfViewer
{
    public class CsvImportResult
    {
        public int TotalRows { get; set; }
        public int UpdatedRows { get; set; }
        public int UnchangedRows { get; set; }
        public int UnmatchedRows { get; set; }
        public int ValidationIssueRows { get; set; }
    }

    public static class CsvHelper
    {
        public static void Export(string csvPath, IList<JpnRow> rows, Dictionary<string, string> refMap)
        {
            if (string.IsNullOrEmpty(csvPath))
                throw new ArgumentNullException("csvPath");

            string outDir = Path.GetDirectoryName(Path.GetFullPath(csvPath));
            if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
                Directory.CreateDirectory(outDir);

            // UTF-8 with BOM so Microsoft Excel opens CJK text without mojibake
            UTF8Encoding utf8Bom = new UTF8Encoding(true);
            bool hasRef = (refMap != null && refMap.Count > 0);

            using (StreamWriter sw = new StreamWriter(csvPath, false, utf8Bom))
            {
                sw.NewLine = "\r\n";
                if (hasRef)
                    sw.WriteLine("File,Section,Key,DupIndex,SubPath,Quoted,RefText,Original,Value");
                else
                    sw.WriteLine("File,Section,Key,DupIndex,SubPath,Quoted,Original,Value");

                for (int i = 0; i < rows.Count; i++)
                {
                    JpnRow r = rows[i];
                    string excelOrig = JpnDocument.CollapseNewlines(r.OriginalValue ?? string.Empty);
                    string excelVal = JpnDocument.CollapseNewlines(r.Value ?? string.Empty);

                    sw.Write(EscapeField(r.FileName));
                    sw.Write(',');
                    sw.Write(EscapeField(r.Section));
                    sw.Write(',');
                    sw.Write(EscapeField(r.Key));
                    sw.Write(',');
                    sw.Write(r.DupIndex.ToString());
                    sw.Write(',');
                    sw.Write(EscapeField(r.SubPath));
                    sw.Write(',');
                    sw.Write(r.IsQuoted ? "1" : "0");
                    sw.Write(',');
                    if (hasRef)
                    {
                        string refText = JpnDocument.CollapseNewlines(TagValidator.LookupReference(refMap, r));
                        sw.Write(EscapeField(refText));
                        sw.Write(',');
                    }
                    sw.Write(EscapeField(excelOrig));
                    sw.Write(',');
                    sw.WriteLine(EscapeField(excelVal));
                }
            }
        }

        public static CsvImportResult Import(string csvPath, LbfArchive archive, bool expandStructs, Dictionary<string, string> refMap)
        {
            List<string[]> records = ReadCsv(csvPath);
            CsvImportResult result = new CsvImportResult();
            if (records.Count == 0)
                return result;

            string[] header = records[0];
            int colFile = FindColumn(header, "File");
            int colSection = FindColumn(header, "Section");
            int colKey = FindColumn(header, "Key");
            int colDup = FindColumn(header, "DupIndex");
            int colSub = FindColumn(header, "SubPath");
            int colQuoted = FindColumn(header, "Quoted");
            int colValue = FindColumn(header, "Value");

            if (colFile < 0 || colSection < 0 || colKey < 0 || colValue < 0)
                throw new InvalidDataException("CSV 缺少必要列（需要 File, Section, Key, Value）。");

            Dictionary<string, JpnRow> rowMap = new Dictionary<string, JpnRow>(StringComparer.OrdinalIgnoreCase);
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
                            JpnRow r = new JpnRow { FileEntry = fe, Line = line, Span = line.Spans[s] };
                            string id = MakeRowId(r.FileName, r.Section, r.Key, r.DupIndex, r.SubPath);
                            if (!rowMap.ContainsKey(id))
                                rowMap[id] = r;
                        }
                    }

                    JpnRow rawRow = new JpnRow { FileEntry = fe, Line = line, Span = null };
                    string rawId = MakeRowId(rawRow.FileName, rawRow.Section, rawRow.Key, rawRow.DupIndex, string.Empty);
                    if (!rowMap.ContainsKey(rawId))
                        rowMap[rawId] = rawRow;
                }
            }

            for (int i = 1; i < records.Count; i++)
            {
                string[] rec = records[i];
                if (rec.Length == 0 || (rec.Length == 1 && string.IsNullOrEmpty(rec[0])))
                    continue;

                result.TotalRows++;

                string file = GetField(rec, colFile);
                int slash = file.LastIndexOfAny(new char[] { '\\', '/' });
                if (slash >= 0)
                    file = file.Substring(slash + 1);

                string section = GetField(rec, colSection);
                string key = GetField(rec, colKey);
                int dupIndex = 0;
                if (colDup >= 0)
                    int.TryParse(GetField(rec, colDup), out dupIndex);
                string subPath = colSub >= 0 ? GetField(rec, colSub) : string.Empty;
                string newValue = JpnDocument.CollapseNewlines(GetField(rec, colValue));

                string id = MakeRowId(file, section, key, dupIndex, subPath);
                JpnRow target;
                if (rowMap.TryGetValue(id, out target))
                {
                    bool quoted = target.IsQuoted;
                    if (colQuoted >= 0)
                    {
                        string qStr = GetField(rec, colQuoted).Trim();
                        quoted = (qStr == "1" || qStr == "\"" ||
                                  string.Equals(qStr, "true", StringComparison.OrdinalIgnoreCase));
                    }

                    bool valChanged = !string.Equals(target.Value, newValue, StringComparison.Ordinal);
                    bool quoteChanged = (target.Span == null && target.IsQuoted != quoted);

                    if (valChanged || quoteChanged)
                    {
                        target.SetValueAndQuoted(newValue, quoted);
                        result.UpdatedRows++;

                        string baseline = (refMap != null && refMap.Count > 0)
                            ? TagValidator.LookupReference(refMap, target)
                            : target.OriginalValue;
                        if (string.IsNullOrEmpty(baseline))
                            baseline = target.OriginalValue;
                        if (!string.IsNullOrEmpty(TagValidator.ValidateRow(target, baseline)))
                            result.ValidationIssueRows++;
                    }
                    else
                    {
                        result.UnchangedRows++;
                    }
                }
                else
                {
                    result.UnmatchedRows++;
                }
            }

            return result;
        }

        private static string MakeRowId(string file, string section, string key, int dupIndex, string subPath)
        {
            return file + "\0" + section + "\0" + key + "\0" + dupIndex + "\0" + (subPath ?? string.Empty);
        }

        private static int FindColumn(string[] header, string name)
        {
            for (int i = 0; i < header.Length; i++)
            {
                string h = header[i].Trim().TrimStart('\uFEFF');
                if (string.Equals(h, name, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        private static string GetField(string[] rec, int index)
        {
            if (index < 0 || index >= rec.Length) return string.Empty;
            return rec[index] ?? string.Empty;
        }

        private static string EscapeField(string field)
        {
            if (string.IsNullOrEmpty(field))
                return string.Empty;

            bool needsQuote = false;
            for (int i = 0; i < field.Length; i++)
            {
                char c = field[i];
                if (c == ',' || c == '"' || c == '\r' || c == '\n')
                {
                    needsQuote = true;
                    break;
                }
            }

            if (!needsQuote)
                return field;

            return "\"" + field.Replace("\"", "\"\"") + "\"";
        }

        private static List<string[]> ReadCsv(string path)
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            List<string[]> rows = new List<string[]>();
            List<string> currentRow = new List<string>();
            StringBuilder field = new StringBuilder();
            bool inQuotes = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"')
                        {
                            field.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        field.Append(c);
                    }
                }
                else
                {
                    if (c == '"' && field.Length == 0)
                    {
                        inQuotes = true;
                    }
                    else if (c == ',')
                    {
                        currentRow.Add(field.ToString());
                        field.Length = 0;
                    }
                    else if (c == '\r' || c == '\n')
                    {
                        if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                            i++;
                        currentRow.Add(field.ToString());
                        field.Length = 0;
                        rows.Add(currentRow.ToArray());
                        currentRow.Clear();
                    }
                    else
                    {
                        field.Append(c);
                    }
                }
            }

            if (field.Length > 0 || currentRow.Count > 0)
            {
                currentRow.Add(field.ToString());
                rows.Add(currentRow.ToArray());
            }

            return rows;
        }
    }
}
