using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace BioShockLbfViewer
{
    public static class TagValidator
    {
        private static readonly Regex TagRegex = new Regex(@"<[^<>]+>", RegexOptions.Compiled);
        // Matches printf-style (%s, %d, %i, %02d, %.1f...) without space flag (avoids false positives on "50% damage")
        // plus BioShock engine tokens (%1..%9, %o, %k, %w, %credits).
        private static readonly Regex PlaceholderRegex = new Regex(@"%(?:credits\b|[1-9]|(?:[0-9]+\$)?[-+#0]*[0-9]*(?:\.[0-9]+)?[sdifuxXokw])", RegexOptions.Compiled);
        private static readonly Regex HotkeyRegex = new Regex(@"\(&[A-Za-z0-9]\)", RegexOptions.Compiled);

        public static string ValidateRow(JpnRow row, string baseline)
        {
            if (row == null) return null;
            string current = row.Value ?? string.Empty;
            string reference = baseline ?? string.Empty;

            if (string.Equals(current, reference, StringComparison.Ordinal))
                return null;

            List<string> issues = new List<string>();

            CheckTokenSet(TagRegex, reference, current, "标签", issues);
            CheckTokenSet(PlaceholderRegex, reference, current, "占位符", issues);
            CheckTokenSet(HotkeyRegex, reference, current, "快捷键", issues);

            if (issues.Count == 0)
                return null;

            return string.Join("; ", issues.ToArray());
        }

        private static void CheckTokenSet(Regex regex, string reference, string current, string label, List<string> issues)
        {
            Dictionary<string, int> refCounts = CountMatches(regex, reference);
            Dictionary<string, int> curCounts = CountMatches(regex, current);

            if (refCounts.Count == 0 && curCounts.Count == 0)
                return;

            List<string> missing = new List<string>();
            List<string> extra = new List<string>();

            foreach (KeyValuePair<string, int> kv in refCounts)
            {
                int c;
                curCounts.TryGetValue(kv.Key, out c);
                if (c < kv.Value)
                    missing.Add(kv.Key);
            }

            foreach (KeyValuePair<string, int> kv in curCounts)
            {
                int r;
                refCounts.TryGetValue(kv.Key, out r);
                if (kv.Value > r)
                    extra.Add(kv.Key);
            }

            if (missing.Count > 0)
                issues.Add("缺少" + label + ": " + string.Join(", ", missing.ToArray()));
            if (extra.Count > 0)
                issues.Add("多余" + label + ": " + string.Join(", ", extra.ToArray()));
        }

        private static Dictionary<string, int> CountMatches(Regex regex, string text)
        {
            Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(text)) return map;

            MatchCollection matches = regex.Matches(text);
            for (int i = 0; i < matches.Count; i++)
            {
                string val = matches[i].Value;
                int count;
                if (map.TryGetValue(val, out count))
                    map[val] = count + 1;
                else
                    map[val] = 1;
            }
            return map;
        }

        /// <summary>
        /// Builds a lookup table from a reference LBF (e.g. Localizedint.lbf) keyed by
        /// (FileStem, Section, Key, DupIndex, SubPath) so *.int matches *.jpn automatically.
        /// </summary>
        public static Dictionary<string, string> BuildReferenceMap(LbfArchive refArchive, bool expandStructs)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (refArchive == null) return map;

            for (int f = 0; f < refArchive.Files.Count; f++)
            {
                LbfFileEntry fe = refArchive.Files[f];
                if (fe.Document == null) continue;
                string stem = Path.GetFileNameWithoutExtension(fe.FileName);

                for (int l = 0; l < fe.Document.Lines.Count; l++)
                {
                    JpnLine line = fe.Document.Lines[l];
                    if (!line.IsKeyValue) continue;

                    if (expandStructs && line.HasExpandedSpans)
                    {
                        for (int s = 0; s < line.Spans.Count; s++)
                        {
                            JpnStringSpan sp = line.Spans[s];
                            string id = MakeStemId(stem, line.Section, line.Key, line.DupIndex, sp.SubPath);
                            if (!map.ContainsKey(id))
                                map[id] = sp.Value;
                        }
                    }

                    string rawId = MakeStemId(stem, line.Section, line.Key, line.DupIndex, string.Empty);
                    if (!map.ContainsKey(rawId))
                        map[rawId] = line.GetPlainEditableValue();
                }
            }

            return map;
        }

        public static string LookupReference(Dictionary<string, string> refMap, JpnRow row)
        {
            if (refMap == null || row == null) return string.Empty;
            string stem = Path.GetFileNameWithoutExtension(row.FileName);
            string id = MakeStemId(stem, row.Section, row.Key, row.DupIndex, row.SubPath);
            string val;
            if (refMap.TryGetValue(id, out val))
                return val;
            return string.Empty;
        }

        private static string MakeStemId(string fileStem, string section, string key, int dupIndex, string subPath)
        {
            return fileStem + "\0" + section + "\0" + key + "\0" + dupIndex + "\0" + (subPath ?? string.Empty);
        }
    }
}
