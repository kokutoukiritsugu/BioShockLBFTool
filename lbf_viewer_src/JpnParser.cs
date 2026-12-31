using System;
using System.Collections.Generic;
using System.Text;

namespace BioShockLbfViewer
{
    public class JpnStringSpan
    {
        public string SubPath { get; set; }
        public int QuoteStart { get; set; }
        public int QuoteLength { get; set; }
        // Stored with \n expanded to \r\n for editing
        public string OriginalValue { get; set; }
        public string Value { get; set; }

        public bool IsModified
        {
            get { return !string.Equals(OriginalValue, Value, StringComparison.Ordinal); }
        }
    }

    public class JpnLine
    {
        public bool IsKeyValue { get; set; }
        public string RawText { get; set; }
        public string LineEnding { get; set; }

        public string Section { get; set; }
        public string Key { get; set; }
        public string KeyPrefix { get; set; } // exact text before '='
        public int DupIndex { get; set; }

        public string OriginalRawValue { get; set; }
        public string RawValue { get; set; }

        // For non-struct plain values: tracks whether outer quotes "..." were present
        public bool OriginalIsPlainQuoted { get; set; }
        public bool IsPlainQuoted { get; set; }

        public List<JpnStringSpan> Spans { get; set; }

        public bool HasExpandedSpans
        {
            get { return Spans != null && Spans.Count > 0; }
        }

        public bool IsModified
        {
            get
            {
                if (!IsKeyValue) return false;
                if (!string.Equals(OriginalRawValue, BuildCurrentRawValue(), StringComparison.Ordinal))
                    return true;
                return false;
            }
        }

        public string BuildCurrentRawValue()
        {
            if (Spans == null || Spans.Count == 0)
                return RawValue;

            bool anySpanModified = false;
            for (int i = 0; i < Spans.Count; i++)
            {
                if (Spans[i].IsModified)
                {
                    anySpanModified = true;
                    break;
                }
            }
            if (!anySpanModified)
                return RawValue;

            StringBuilder sb = new StringBuilder(RawValue.Length + 64);
            int cursor = 0;
            for (int i = 0; i < Spans.Count; i++)
            {
                JpnStringSpan span = Spans[i];
                sb.Append(RawValue, cursor, span.QuoteStart - cursor);
                sb.Append('"');
                sb.Append(JpnDocument.EscapeUnrealString(span.Value));
                sb.Append('"');
                cursor = span.QuoteStart + span.QuoteLength;
            }
            sb.Append(RawValue, cursor, RawValue.Length - cursor);
            return sb.ToString();
        }

        /// <summary>
        /// Gets the editable text for a non-expanded row:
        /// outer quotes stripped if IsPlainQuoted, and literal \n expanded to \r\n.
        /// </summary>
        public string GetPlainEditableValue()
        {
            string curRaw = BuildCurrentRawValue();
            if (IsPlainQuoted && curRaw.Length >= 2 && curRaw[0] == '"' && curRaw[curRaw.Length - 1] == '"')
            {
                string inner = curRaw.Substring(1, curRaw.Length - 2);
                return JpnDocument.ExpandNewlines(inner);
            }
            return JpnDocument.ExpandNewlines(curRaw);
        }

        public string GetPlainOriginalEditableValue()
        {
            if (OriginalIsPlainQuoted && OriginalRawValue.Length >= 2 &&
                OriginalRawValue[0] == '"' && OriginalRawValue[OriginalRawValue.Length - 1] == '"')
            {
                string inner = OriginalRawValue.Substring(1, OriginalRawValue.Length - 2);
                return JpnDocument.ExpandNewlines(inner);
            }
            return JpnDocument.ExpandNewlines(OriginalRawValue);
        }

        /// <summary>
        /// Updates a non-expanded row from editable text (real newlines collapsed back to \n,
        /// re-wrapped in quotes if quoted is true).
        /// </summary>
        public void SetPlainEditableValue(string editableValue, bool quoted)
        {
            string collapsed = JpnDocument.CollapseNewlines(editableValue ?? string.Empty);
            IsPlainQuoted = quoted;
            if (quoted)
                RawValue = "\"" + collapsed + "\"";
            else
                RawValue = collapsed;
            Spans = JpnDocument.ParseUnrealSpans(RawValue);
        }

        public void RevertRaw()
        {
            RawValue = OriginalRawValue;
            IsPlainQuoted = OriginalIsPlainQuoted;
            Spans = JpnDocument.ParseUnrealSpans(RawValue);
        }

        public void Commit()
        {
            if (!IsKeyValue) return;
            string finalVal = BuildCurrentRawValue();
            OriginalRawValue = finalVal;
            RawValue = finalVal;
            OriginalIsPlainQuoted = JpnDocument.DetectPlainQuoted(finalVal);
            IsPlainQuoted = OriginalIsPlainQuoted;
            Spans = JpnDocument.ParseUnrealSpans(RawValue);
        }
    }

    public class JpnRow
    {
        public LbfFileEntry FileEntry { get; set; }
        public JpnLine Line { get; set; }
        public JpnStringSpan Span { get; set; } // null if raw/plain row

        public string FileName { get { return FileEntry.FileName; } }
        public string Section { get { return Line.Section; } }
        public string Key { get { return Line.Key; } }
        public int DupIndex { get { return Line.DupIndex; } }
        public string SubPath { get { return Span != null ? Span.SubPath : string.Empty; } }

        public bool IsQuoted
        {
            get { return Span != null ? true : Line.IsPlainQuoted; }
        }

        public string DisplayKey
        {
            get
            {
                string k = Line.Key;
                if (Line.DupIndex > 0)
                    k = k + "#" + Line.DupIndex;
                if (Span != null && !string.IsNullOrEmpty(Span.SubPath))
                {
                    if (Span.SubPath.StartsWith("["))
                        return k + Span.SubPath;
                    return k + "." + Span.SubPath;
                }
                return k;
            }
        }

        public string OriginalValue
        {
            get { return Span != null ? Span.OriginalValue : Line.GetPlainOriginalEditableValue(); }
        }

        public string Value
        {
            get { return Span != null ? Span.Value : Line.GetPlainEditableValue(); }
            set
            {
                string v = JpnDocument.NormalizeNewlinesToCrlf(value ?? string.Empty);
                if (Span != null)
                {
                    Span.Value = v;
                }
                else
                {
                    Line.SetPlainEditableValue(v, Line.IsPlainQuoted);
                }
            }
        }

        public void SetValueAndQuoted(string value, bool quoted)
        {
            string v = JpnDocument.NormalizeNewlinesToCrlf(value ?? string.Empty);
            if (Span != null)
            {
                // Struct spans are always quoted in UnrealScript
                Span.Value = v;
            }
            else
            {
                Line.SetPlainEditableValue(v, quoted);
            }
        }

        public bool IsModified
        {
            get { return Span != null ? Span.IsModified : Line.IsModified; }
        }

        public void Revert()
        {
            if (Span != null)
                Span.Value = Span.OriginalValue;
            else
                Line.RevertRaw();
        }
    }

    public class JpnDocument
    {
        public string FileName { get; private set; }
        public List<JpnLine> Lines { get; private set; }

        public JpnDocument(string fileName)
        {
            FileName = fileName;
            Lines = new List<JpnLine>();
        }

        public bool IsDirty
        {
            get
            {
                for (int i = 0; i < Lines.Count; i++)
                {
                    if (Lines[i].IsModified) return true;
                }
                return false;
            }
        }

        public void CommitDirtyState()
        {
            for (int i = 0; i < Lines.Count; i++)
            {
                Lines[i].Commit();
            }
        }

        public string Serialize()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Lines.Count; i++)
            {
                JpnLine line = Lines[i];
                if (line.IsKeyValue)
                {
                    sb.Append(line.KeyPrefix);
                    sb.Append('=');
                    sb.Append(line.BuildCurrentRawValue());
                }
                else
                {
                    sb.Append(line.RawText);
                }
                sb.Append(line.LineEnding);
            }
            return sb.ToString();
        }

        public static bool DetectPlainQuoted(string rawValue)
        {
            if (string.IsNullOrEmpty(rawValue) || rawValue.Length < 2)
                return false;
            if (rawValue[0] != '"' || rawValue[rawValue.Length - 1] != '"')
                return false;
            // Ensure there is no unescaped quote in the middle
            for (int i = 1; i < rawValue.Length - 1; i++)
            {
                if (rawValue[i] == '"' && rawValue[i - 1] != '\\')
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Converts literal "\n" (two chars) into Windows newline "\r\n" for GUI & Excel editing.
        /// </summary>
        public static string ExpandNewlines(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf("\\n", StringComparison.Ordinal) < 0)
                return s ?? string.Empty;
            return s.Replace("\\n", "\r\n");
        }

        /// <summary>
        /// Converts real newlines ("\r\n", "\n", "\r") back into literal "\n" for .jpn storage.
        /// </summary>
        public static string CollapseNewlines(string s)
        {
            if (string.IsNullOrEmpty(s))
                return string.Empty;
            if (s.IndexOf('\r') < 0 && s.IndexOf('\n') < 0)
                return s;
            return s.Replace("\r\n", "\\n").Replace("\r", "\\n").Replace("\n", "\\n");
        }

        public static string NormalizeNewlinesToCrlf(string s)
        {
            if (string.IsNullOrEmpty(s))
                return string.Empty;
            if (s.IndexOf('\r') < 0 && s.IndexOf('\n') < 0)
                return s;
            return s.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
        }

        public static JpnDocument Parse(string fileName, string text)
        {
            JpnDocument doc = new JpnDocument(fileName);
            string currentSection = string.Empty;
            Dictionary<string, int> keyCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            int i = 0;
            int len = text.Length;
            while (i < len)
            {
                int lineStart = i;
                while (i < len && text[i] != '\r' && text[i] != '\n')
                    i++;

                string content = text.Substring(lineStart, i - lineStart);
                string ending = string.Empty;
                if (i < len)
                {
                    if (text[i] == '\r' && i + 1 < len && text[i + 1] == '\n')
                    {
                        ending = "\r\n";
                        i += 2;
                    }
                    else
                    {
                        ending = text[i].ToString();
                        i += 1;
                    }
                }

                JpnLine line = new JpnLine();
                line.RawText = content;
                line.LineEnding = ending;

                string trimmed = content.Trim();
                if (trimmed.Length >= 2 && trimmed[0] == '[' && trimmed[trimmed.Length - 1] == ']')
                {
                    currentSection = trimmed.Substring(1, trimmed.Length - 2);
                    keyCounts.Clear();
                    line.IsKeyValue = false;
                }
                else
                {
                    int eq = content.IndexOf('=');
                    if (eq > 0 && !trimmed.StartsWith(";") && !trimmed.StartsWith("//"))
                    {
                        string keyPrefix = content.Substring(0, eq);
                        string key = keyPrefix.Trim();
                        string val = content.Substring(eq + 1);

                        int dupIdx = 0;
                        if (keyCounts.TryGetValue(key, out dupIdx))
                        {
                            dupIdx++;
                            keyCounts[key] = dupIdx;
                        }
                        else
                        {
                            dupIdx = 0;
                            keyCounts[key] = 0;
                        }

                        line.IsKeyValue = true;
                        line.Section = currentSection;
                        line.KeyPrefix = keyPrefix;
                        line.Key = key;
                        line.DupIndex = dupIdx;
                        line.OriginalRawValue = val;
                        line.RawValue = val;
                        line.OriginalIsPlainQuoted = DetectPlainQuoted(val);
                        line.IsPlainQuoted = line.OriginalIsPlainQuoted;
                        line.Spans = ParseUnrealSpans(val);
                    }
                    else
                    {
                        line.IsKeyValue = false;
                    }
                }

                doc.Lines.Add(line);
            }

            return doc;
        }

        public static string EscapeUnrealString(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            string collapsed = CollapseNewlines(s);
            StringBuilder sb = new StringBuilder(collapsed.Length);
            for (int i = 0; i < collapsed.Length; i++)
            {
                char c = collapsed[i];
                if (c == '"')
                    sb.Append("\\\"");
                else
                    sb.Append(c);
            }
            return sb.ToString();
        }

        public static List<JpnStringSpan> ParseUnrealSpans(string rawValue)
        {
            if (string.IsNullOrEmpty(rawValue) || rawValue.Length < 4)
                return null;
            if (rawValue[0] != '(' || rawValue[rawValue.Length - 1] != ')')
                return null;

            List<JpnStringSpan> spans = new List<JpnStringSpan>();
            int pos = 0;
            bool ok = ParseGroup(rawValue, ref pos, string.Empty, spans);
            if (!ok || pos != rawValue.Length || spans.Count == 0)
                return null;

            Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < spans.Count; i++)
            {
                string sp = spans[i].SubPath;
                int count;
                if (seen.TryGetValue(sp, out count))
                {
                    count++;
                    seen[sp] = count;
                    spans[i].SubPath = sp + "#" + count;
                }
                else
                {
                    seen[sp] = 0;
                }
            }

            return spans;
        }

        private static void SkipWs(string s, ref int pos)
        {
            while (pos < s.Length && char.IsWhiteSpace(s[pos]))
                pos++;
        }

        private static bool ParseGroup(string s, ref int pos, string prefix, List<JpnStringSpan> spans)
        {
            if (pos >= s.Length || s[pos] != '(')
                return false;
            pos++;

            int elemIndex = 0;
            while (pos < s.Length)
            {
                SkipWs(s, ref pos);
                if (pos >= s.Length) return false;
                if (s[pos] == ')')
                {
                    pos++;
                    return true;
                }

                if (s[pos] == ',')
                {
                    pos++;
                    elemIndex++;
                    continue;
                }

                if (s[pos] == '(')
                {
                    string childPrefix = prefix + "[" + elemIndex + "]";
                    if (!ParseGroup(s, ref pos, childPrefix, spans))
                        return false;
                }
                else if (s[pos] == '"')
                {
                    string childPath = prefix + "[" + elemIndex + "]";
                    if (!ParseQuotedString(s, ref pos, childPath, spans))
                        return false;
                }
                else
                {
                    int tokStart = pos;
                    while (pos < s.Length && s[pos] != '=' && s[pos] != ',' && s[pos] != ')' && s[pos] != '(' && s[pos] != '"')
                        pos++;

                    if (pos < s.Length && s[pos] == '=')
                    {
                        string fieldName = s.Substring(tokStart, pos - tokStart).Trim();
                        pos++;
                        SkipWs(s, ref pos);

                        string childPath = string.IsNullOrEmpty(prefix) ? fieldName : (prefix + "." + fieldName);
                        if (pos < s.Length && s[pos] == '"')
                        {
                            if (!ParseQuotedString(s, ref pos, childPath, spans))
                                return false;
                        }
                        else if (pos < s.Length && s[pos] == '(')
                        {
                            if (!ParseGroup(s, ref pos, childPath, spans))
                                return false;
                        }
                        else
                        {
                            while (pos < s.Length && s[pos] != ',' && s[pos] != ')')
                                pos++;
                        }
                    }
                    else
                    {
                        while (pos < s.Length && s[pos] != ',' && s[pos] != ')')
                            pos++;
                    }
                }

                SkipWs(s, ref pos);
                if (pos < s.Length && s[pos] == ',')
                {
                    pos++;
                    elemIndex++;
                }
                else if (pos < s.Length && s[pos] == ')')
                {
                    pos++;
                    return true;
                }
                else
                {
                    return false;
                }
            }

            return false;
        }

        private static bool ParseQuotedString(string s, ref int pos, string subPath, List<JpnStringSpan> spans)
        {
            if (pos >= s.Length || s[pos] != '"')
                return false;

            int start = pos;
            pos++;
            StringBuilder decoded = new StringBuilder();

            while (pos < s.Length)
            {
                char c = s[pos];
                if (c == '\\' && pos + 1 < s.Length && s[pos + 1] == '"')
                {
                    decoded.Append('"');
                    pos += 2;
                }
                else if (c == '"')
                {
                    pos++;
                    string expanded = ExpandNewlines(decoded.ToString());
                    JpnStringSpan span = new JpnStringSpan();
                    span.SubPath = subPath;
                    span.QuoteStart = start;
                    span.QuoteLength = pos - start;
                    span.OriginalValue = expanded;
                    span.Value = expanded;
                    spans.Add(span);
                    return true;
                }
                else
                {
                    decoded.Append(c);
                    pos++;
                }
            }

            return false;
        }
    }
}
