using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BioShockLbfViewer
{
    public enum LbfFormat
    {
        Auto = 0,
        /// <summary>
        /// BioShock 1 &amp; BioShock 1 Remastered (bs1 / bs1r):
        /// uint8 name_units + UTF-16LE name (NUL-term) + uint32 byte_size + raw file payload bytes.
        /// </summary>
        Bs1 = 1,
        /// <summary>
        /// BioShock 2 &amp; BioShock 2 Remastered (bs2 / bs2r):
        /// FCompactIndex name_units + UTF-16LE name (NUL-term) + FCompactIndex body_units + UTF-16LE text (no BOM, NUL-term).
        /// </summary>
        Bs2 = 2
    }

    public enum Bs1PayloadEncoding
    {
        Utf16LeBom,
        Utf8Bom,
        Utf8NoBom,
        Ansi1252
    }

    public class LbfFileEntry
    {
        public string FileName { get; set; }
        public long ArchiveOffset { get; set; }
        public byte[] RawBytes { get; set; }
        public Bs1PayloadEncoding Bs1Encoding { get; set; }
        public bool HasUtf16Bom { get; set; }
        public bool HasTrailingNull { get; set; }
        public bool IsModified { get; set; }
        public JpnDocument Document { get; set; }
    }

    public class LbfArchive
    {
        private static readonly UTF8Encoding StrictUtf8NoBom = new UTF8Encoding(false, true);

        private static readonly HashSet<string> Bs2SignatureStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "bioshock2", "bio2logs", "ps3", "abymcbuttons", "abyss",
            "dlc4prefabs", "shockmp", "plasmidupgrades", "bio2_dlc1_quest"
        };

        private static readonly HashSet<string> Bs1SignatureStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "bioshock", "0-lighthouse", "1-medical", "1-welcome",
            "2-fisheries", "vengeanceshared", "challengeroomcombat"
        };

        private static readonly HashSet<string> IgnoredPackFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "desktop.ini", "thumbs.db", ".ds_store"
        };

        private static readonly HashSet<string> IgnoredPackExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".lbf", ".tmp", ".csv", ".exe", ".dll", ".pdb", ".bak", ".zip", ".7z", ".rar"
        };

        public static bool ShouldIncludeFileForPack(string filePath, string targetLbfFullPath)
        {
            if (string.IsNullOrEmpty(filePath)) return false;
            string full = Path.GetFullPath(filePath);
            if (!string.IsNullOrEmpty(targetLbfFullPath) &&
                string.Equals(full, targetLbfFullPath, StringComparison.OrdinalIgnoreCase))
                return false;

            string name = Path.GetFileName(full);
            if (string.IsNullOrEmpty(name) || name.StartsWith(".", StringComparison.Ordinal))
                return false;
            if (IgnoredPackFileNames.Contains(name))
                return false;

            string ext = Path.GetExtension(name);
            if (!string.IsNullOrEmpty(ext) && IgnoredPackExtensions.Contains(ext))
                return false;

            try
            {
                FileAttributes attrs = File.GetAttributes(full);
                if ((attrs & (FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System)) != 0)
                    return false;
            }
            catch
            {
                return false;
            }

            return true;
        }

        private static void SafeReplaceTempFile(string tempPath, string targetPath)
        {
            if (File.Exists(targetPath))
            {
                FileAttributes attrs = File.GetAttributes(targetPath);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                    throw new UnauthorizedAccessException("目标文件为只读属性，请先取消只读后再保存: " + targetPath);

                try
                {
                    File.Replace(tempPath, targetPath, null, true);
                    return;
                }
                catch (PlatformNotSupportedException) { }
                catch (IOException)
                {
                    // Fallback for filesystems/network shares where File.Replace is unsupported
                }
                File.Delete(targetPath);
            }
            File.Move(tempPath, targetPath);
        }

        public string FilePath { get; private set; }
        public string ArchiveName { get; private set; }
        public long ArchiveByteSize { get; private set; }
        public LbfFormat Format { get; set; }
        public List<LbfFileEntry> Files { get; private set; }

        public LbfArchive()
        {
            Format = LbfFormat.Bs1;
            Files = new List<LbfFileEntry>();
        }

        public static string FormatLabel(LbfFormat format)
        {
            switch (format)
            {
                case LbfFormat.Bs1: return "BS1/BS1R";
                case LbfFormat.Bs2: return "BS2/BS2R";
                default: return "Auto";
            }
        }

        public static string FormatDescription(LbfFormat format)
        {
            switch (format)
            {
                case LbfFormat.Bs1: return "BioShock 1 / 1 Remastered (BS1/BS1R)";
                case LbfFormat.Bs2: return "BioShock 2 / 2 Remastered (BS2/BS2R)";
                default: return "自动识别";
            }
        }

        /* ---------- Unreal FCompactIndex helpers ---------- */

        private static bool TryReadCompactIndex(byte[] data, ref int pos, out int value)
        {
            value = 0;
            if (pos < 0 || pos >= data.Length)
                return false;

            byte b0 = data[pos++];
            bool neg = (b0 & 0x80) != 0;
            uint val = (uint)(b0 & 0x3F);

            if ((b0 & 0x40) != 0)
            {
                int shift = 6;
                for (int i = 0; i < 4; i++)
                {
                    if (pos >= data.Length)
                        return false;
                    byte bi = data[pos++];
                    if (i == 3 && (bi & 0xE0) != 0)
                        return false;
                    val |= ((uint)(bi & 0x7F)) << shift;
                    if ((bi & 0x80) == 0)
                        break;
                    shift += 7;
                }
            }

            if (val > int.MaxValue)
                return false;

            value = neg ? -(int)val : (int)val;
            return true;
        }

        private static int ReadCompactIndex(byte[] data, ref int pos)
        {
            int val;
            int start = pos;
            if (!TryReadCompactIndex(data, ref pos, out val))
                throw new InvalidDataException("无效或截断的 LBF 变长索引 (offset " + start + ")。");
            return val;
        }

        private static void WriteCompactIndex(BinaryWriter bw, int value)
        {
            bool neg = value < 0;
            uint v = neg ? (uint)(-(long)value) : (uint)value;

            byte b0 = (byte)(v & 0x3F);
            v >>= 6;
            if (neg) b0 |= 0x80;
            if (v != 0) b0 |= 0x40;
            bw.Write(b0);

            while (v != 0)
            {
                byte bi = (byte)(v & 0x7F);
                v >>= 7;
                if (v != 0) bi |= 0x80;
                bw.Write(bi);
            }
        }

        /* ---------- Full-archive format auto-detection ---------- */

        private static bool ValidateUtf16NameSlice(byte[] data, int offset, int units)
        {
            if (units < 2) return false; // at least 1 char + trailing NUL
            int byteLen = units * 2;
            if ((long)offset + byteLen > data.Length) return false;
            // Last code unit must be NUL (0x0000)
            if (data[offset + byteLen - 2] != 0 || data[offset + byteLen - 1] != 0)
                return false;

            for (int i = 0; i < units - 1; i++)
            {
                ushort ch = (ushort)(data[offset + i * 2] | (data[offset + i * 2 + 1] << 8));
                if (ch < 0x20) return false;
            }
            return true;
        }

        public static bool CanParseAsBs1(byte[] data)
        {
            if (data == null || data.Length == 0) return false;
            int pos = 0;
            int count = 0;
            while (pos < data.Length)
            {
                int nameUnits = data[pos++];
                if (nameUnits < 2 || nameUnits > 255) return false;
                int nameBytes = nameUnits * 2;
                if ((long)pos + nameBytes + 4 > data.Length) return false;
                if (!ValidateUtf16NameSlice(data, pos, nameUnits)) return false;
                pos += nameBytes;

                uint fileSize = BitConverter.ToUInt32(data, pos);
                pos += 4;
                if ((long)pos + fileSize > data.Length) return false;
                pos += (int)fileSize;
                count++;
            }
            return pos == data.Length && count > 0;
        }

        public static bool CanParseAsBs2(byte[] data)
        {
            if (data == null || data.Length == 0) return false;
            int pos = 0;
            int count = 0;
            while (pos < data.Length)
            {
                int nameUnits;
                if (!TryReadCompactIndex(data, ref pos, out nameUnits)) return false;
                if (nameUnits < 2 || nameUnits > 1024) return false;
                int nameBytes = nameUnits * 2;
                if ((long)pos + nameBytes >= data.Length) return false;
                if (!ValidateUtf16NameSlice(data, pos, nameUnits)) return false;
                pos += nameBytes;

                int bodyUnits;
                if (!TryReadCompactIndex(data, ref pos, out bodyUnits)) return false;
                if (bodyUnits < 0 || bodyUnits > int.MaxValue / 2) return false;
                int bodyBytes = bodyUnits * 2;
                if ((long)pos + bodyBytes > data.Length) return false;
                if (bodyUnits > 0)
                {
                    if (data[pos + bodyBytes - 2] != 0 || data[pos + bodyBytes - 1] != 0)
                        return false;
                }
                pos += bodyBytes;
                count++;
            }
            return pos == data.Length && count > 0;
        }

        public static LbfFormat DetectFormat(byte[] data)
        {
            bool bs2 = CanParseAsBs2(data);
            bool bs1 = CanParseAsBs1(data);
            if (bs2 && !bs1) return LbfFormat.Bs2;
            if (bs1 && !bs2) return LbfFormat.Bs1;
            if (bs2) return LbfFormat.Bs2;
            throw new InvalidDataException("无效或截断的 BioShock LBF 文件（既不符合 BS1/BS1R 格式，也不符合 BS2/BS2R 格式）。");
        }

        public static bool TryDetectFileFormat(string path, out LbfFormat format)
        {
            format = LbfFormat.Auto;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                    return false;
                byte[] data = File.ReadAllBytes(path);
                format = DetectFormat(data);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /* ---------- Load & Save ---------- */

        public static LbfArchive Load(string path)
        {
            if (string.IsNullOrEmpty(path))
                throw new ArgumentNullException("path");

            byte[] data = File.ReadAllBytes(path);
            LbfFormat format = DetectFormat(data);

            LbfArchive archive = new LbfArchive();
            archive.FilePath = Path.GetFullPath(path);
            archive.ArchiveName = Path.GetFileNameWithoutExtension(path);
            archive.ArchiveByteSize = data.Length;
            archive.Format = format;

            if (format == LbfFormat.Bs1)
                LoadBs1Entries(archive, data);
            else
                LoadBs2Entries(archive, data);

            return archive;
        }

        private static void LoadBs1Entries(LbfArchive archive, byte[] data)
        {
            int pos = 0;
            while (pos < data.Length)
            {
                long entryOffset = pos;
                int nameLen = data[pos++];
                if (nameLen <= 0 || pos + nameLen * 2 + 4 > data.Length)
                    throw new InvalidDataException("无效或截断的 BS1/BS1R LBF 文件头 (offset " + entryOffset + ")。");

                int charByteLen = nameLen * 2;
                int decodeLen = charByteLen;
                if (charByteLen >= 2 && data[pos + charByteLen - 2] == 0 && data[pos + charByteLen - 1] == 0)
                    decodeLen -= 2;

                string fileName = Encoding.Unicode.GetString(data, pos, decodeLen);
                pos += charByteLen;

                uint fileSize = BitConverter.ToUInt32(data, pos);
                pos += 4;
                if ((long)pos + fileSize > data.Length)
                    throw new InvalidDataException("截断的 BS1/BS1R LBF 数据段: " + fileName);

                byte[] payload = new byte[fileSize];
                if (fileSize > 0)
                    Buffer.BlockCopy(data, pos, payload, 0, (int)fileSize);
                pos += (int)fileSize;

                LbfFileEntry entry = new LbfFileEntry();
                entry.FileName = fileName;
                entry.ArchiveOffset = entryOffset;
                entry.RawBytes = payload;

                string text;
                if (payload.Length >= 2 && payload[0] == 0xFF && payload[1] == 0xFE)
                {
                    entry.HasUtf16Bom = true;
                    entry.Bs1Encoding = Bs1PayloadEncoding.Utf16LeBom;
                    text = Encoding.Unicode.GetString(payload, 2, payload.Length - 2);
                }
                else if (payload.Length >= 3 && payload[0] == 0xEF && payload[1] == 0xBB && payload[2] == 0xBF)
                {
                    entry.HasUtf16Bom = false;
                    entry.Bs1Encoding = Bs1PayloadEncoding.Utf8Bom;
                    text = Encoding.UTF8.GetString(payload, 3, payload.Length - 3);
                }
                else
                {
                    entry.HasUtf16Bom = false;
                    try
                    {
                        text = StrictUtf8NoBom.GetString(payload);
                        entry.Bs1Encoding = Bs1PayloadEncoding.Utf8NoBom;
                    }
                    catch
                    {
                        entry.Bs1Encoding = Bs1PayloadEncoding.Ansi1252;
                        text = Encoding.GetEncoding(1252).GetString(payload);
                    }
                }

                entry.Document = JpnDocument.Parse(fileName, text);
                archive.Files.Add(entry);
            }
        }

        private static void LoadBs2Entries(LbfArchive archive, byte[] data)
        {
            int pos = 0;
            while (pos < data.Length)
            {
                long entryOffset = pos;
                int nameUnits = ReadCompactIndex(data, ref pos);
                if (nameUnits <= 0 || nameUnits > 1024 || (long)pos + (long)nameUnits * 2 > data.Length)
                    throw new InvalidDataException("无效或截断的 BS2/BS2R LBF 文件头 (offset " + entryOffset + ")。");

                int nameByteLen = nameUnits * 2;
                int nameDecodeLen = nameByteLen;
                if (nameByteLen >= 2 && data[pos + nameByteLen - 2] == 0 && data[pos + nameByteLen - 1] == 0)
                    nameDecodeLen -= 2;

                string fileName = Encoding.Unicode.GetString(data, pos, nameDecodeLen);
                pos += nameByteLen;

                int bodyUnits = ReadCompactIndex(data, ref pos);
                if (bodyUnits < 0 || (long)pos + (long)bodyUnits * 2 > data.Length)
                    throw new InvalidDataException("截断的 BS2/BS2R LBF 数据段: " + fileName);

                int bodyByteLen = bodyUnits * 2;
                byte[] payload = new byte[bodyByteLen];
                if (bodyByteLen > 0)
                    Buffer.BlockCopy(data, pos, payload, 0, bodyByteLen);
                pos += bodyByteLen;

                LbfFileEntry entry = new LbfFileEntry();
                entry.FileName = fileName;
                entry.ArchiveOffset = entryOffset;
                entry.RawBytes = payload;

                int textOffset = 0;
                int textLen = payload.Length;

                if (textLen >= 2 && payload[0] == 0xFF && payload[1] == 0xFE)
                {
                    entry.HasUtf16Bom = true;
                    textOffset += 2;
                    textLen -= 2;
                }
                else
                {
                    entry.HasUtf16Bom = false;
                }

                if (textLen >= 2 && payload[textOffset + textLen - 2] == 0 && payload[textOffset + textLen - 1] == 0)
                {
                    entry.HasTrailingNull = true;
                    textLen -= 2;
                }
                else
                {
                    entry.HasTrailingNull = false;
                }

                string text = textLen > 0 ? Encoding.Unicode.GetString(payload, textOffset, textLen) : string.Empty;
                entry.Document = JpnDocument.Parse(fileName, text);
                archive.Files.Add(entry);
            }
        }

        private static bool ContainsNonAscii(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] > 0x7F) return true;
            }
            return false;
        }

        private static byte[] BuildBs1PayloadBytes(LbfFileEntry entry, string rebuilt)
        {
            if (entry.Bs1Encoding == Bs1PayloadEncoding.Utf16LeBom)
            {
                byte[] body = Encoding.Unicode.GetBytes(rebuilt);
                byte[] payload = new byte[2 + body.Length];
                payload[0] = 0xFF;
                payload[1] = 0xFE;
                Buffer.BlockCopy(body, 0, payload, 2, body.Length);
                return payload;
            }
            if (entry.Bs1Encoding == Bs1PayloadEncoding.Utf8Bom)
            {
                byte[] body = Encoding.UTF8.GetBytes(rebuilt);
                byte[] payload = new byte[3 + body.Length];
                payload[0] = 0xEF;
                payload[1] = 0xBB;
                payload[2] = 0xBF;
                Buffer.BlockCopy(body, 0, payload, 3, body.Length);
                return payload;
            }
            if (entry.Bs1Encoding == Bs1PayloadEncoding.Ansi1252)
            {
                Encoding win1252 = Encoding.GetEncoding(1252);
                byte[] ansi = win1252.GetBytes(rebuilt);
                if (string.Equals(win1252.GetString(ansi), rebuilt, StringComparison.Ordinal))
                    return ansi;
                // Upgraded to CJK/Unicode: emit UTF-16LE with BOM so UE2.5 renders Unicode properly
                byte[] body = Encoding.Unicode.GetBytes(rebuilt);
                byte[] payload = new byte[2 + body.Length];
                payload[0] = 0xFF;
                payload[1] = 0xFE;
                Buffer.BlockCopy(body, 0, payload, 2, body.Length);
                return payload;
            }

            // Originally pure ASCII / UTF-8 without BOM (e.g. BioShock 1 Localizedint.lbf):
            // Keep 1-byte ASCII if still ASCII; upgrade to UTF-16LE BOM if localized to CJK/Unicode so UE2.5 loads Unicode.
            if (!ContainsNonAscii(rebuilt))
                return Encoding.ASCII.GetBytes(rebuilt);

            byte[] uBody = Encoding.Unicode.GetBytes(rebuilt);
            byte[] uPayload = new byte[2 + uBody.Length];
            uPayload[0] = 0xFF;
            uPayload[1] = 0xFE;
            Buffer.BlockCopy(uBody, 0, uPayload, 2, uBody.Length);
            return uPayload;
        }

        private static byte[] BuildBs2PayloadBytes(LbfFileEntry entry, string rebuilt)
        {
            if (rebuilt.Length == 0 && !entry.HasUtf16Bom && !entry.HasTrailingNull)
                return new byte[0];

            byte[] body = Encoding.Unicode.GetBytes(rebuilt);
            int bomBytes = entry.HasUtf16Bom ? 2 : 0;
            int nulBytes = (entry.HasTrailingNull || rebuilt.Length > 0) ? 2 : 0;
            byte[] payload = new byte[bomBytes + body.Length + nulBytes];

            int offset = 0;
            if (bomBytes > 0)
            {
                payload[0] = 0xFF;
                payload[1] = 0xFE;
                offset += 2;
            }
            if (body.Length > 0)
            {
                Buffer.BlockCopy(body, 0, payload, offset, body.Length);
                offset += body.Length;
            }
            if (nulBytes > 0)
            {
                payload[offset] = 0x00;
                payload[offset + 1] = 0x00;
            }
            return payload;
        }

        public void Save(string path)
        {
            if (string.IsNullOrEmpty(path))
                throw new ArgumentNullException("path");

            string fullTarget = Path.GetFullPath(path);
            string outParent = Path.GetDirectoryName(fullTarget);
            if (!string.IsNullOrEmpty(outParent) && !Directory.Exists(outParent))
                Directory.CreateDirectory(outParent);

            LbfFormat saveFormat = (Format == LbfFormat.Bs2) ? LbfFormat.Bs2 : LbfFormat.Bs1;
            string tempPath = fullTarget + ".tmp";
            long finalSize = 0;
            long[] newOffsets = new long[Files.Count];

            try
            {
                using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (BinaryWriter bw = new BinaryWriter(fs))
                {
                    for (int i = 0; i < Files.Count; i++)
                    {
                        bw.Flush();
                        newOffsets[i] = fs.Position;

                        LbfFileEntry entry = Files[i];
                        byte[] nameBytes = Encoding.Unicode.GetBytes(entry.FileName + "\0");
                        int nameUnits = nameBytes.Length / 2;

                        if (saveFormat == LbfFormat.Bs1)
                        {
                            if (nameUnits <= 0 || nameUnits > 255)
                                throw new InvalidDataException("文件名超出 BS1/BS1R 255 字符上限: " + entry.FileName);

                            byte[] payload = (entry.Document != null && entry.Document.IsDirty)
                                ? BuildBs1PayloadBytes(entry, entry.Document.Serialize())
                                : entry.RawBytes;

                            bw.Write((byte)nameUnits);
                            bw.Write(nameBytes);
                            bw.Write((uint)payload.Length);
                            if (payload.Length > 0)
                                bw.Write(payload);
                        }
                        else
                        {
                            if (nameUnits <= 0 || nameUnits > 1024)
                                throw new InvalidDataException("文件名超出 BS2/BS2R 1024 字符上限: " + entry.FileName);

                            byte[] payload = (entry.Document != null && entry.Document.IsDirty)
                                ? BuildBs2PayloadBytes(entry, entry.Document.Serialize())
                                : entry.RawBytes;

                            int bodyUnits = payload.Length / 2;
                            WriteCompactIndex(bw, nameUnits);
                            bw.Write(nameBytes);
                            WriteCompactIndex(bw, bodyUnits);
                            if (payload.Length > 0)
                                bw.Write(payload);
                        }
                    }
                    bw.Flush();
                    finalSize = fs.Length;
                }

                SafeReplaceTempFile(tempPath, fullTarget);
            }
            catch
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                throw;
            }

            for (int i = 0; i < Files.Count; i++)
            {
                LbfFileEntry entry = Files[i];
                entry.ArchiveOffset = newOffsets[i];
                if (entry.Document != null && entry.Document.IsDirty)
                {
                    string rebuilt = entry.Document.Serialize();
                    entry.RawBytes = (saveFormat == LbfFormat.Bs1)
                        ? BuildBs1PayloadBytes(entry, rebuilt)
                        : BuildBs2PayloadBytes(entry, rebuilt);
                    if (saveFormat == LbfFormat.Bs1 && entry.RawBytes.Length >= 2 &&
                        entry.RawBytes[0] == 0xFF && entry.RawBytes[1] == 0xFE)
                    {
                        entry.HasUtf16Bom = true;
                        entry.Bs1Encoding = Bs1PayloadEncoding.Utf16LeBom;
                    }
                    entry.Document.CommitDirtyState();
                }
                entry.IsModified = false;
            }

            FilePath = fullTarget;
            ArchiveName = Path.GetFileNameWithoutExtension(fullTarget);
            ArchiveByteSize = finalSize;
        }

        public bool HasUnsavedChanges()
        {
            for (int i = 0; i < Files.Count; i++)
            {
                if (Files[i].Document != null && Files[i].Document.IsDirty)
                    return true;
            }
            return false;
        }

        /* ---------- Directory Unpack & Pack (BS1 / BS1R / BS2 / BS2R) ---------- */

        private static bool IsSafeEntryName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (name == "." || name == "..") return false;
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '/' || c == '\\' || c == ':') return false;
            }
            return true;
        }

        public long UnpackToDirectory(string outputDir, Action<int, string, int> onFileUnpacked)
        {
            if (string.IsNullOrEmpty(outputDir))
                throw new ArgumentNullException("outputDir");

            for (int i = 0; i < Files.Count; i++)
            {
                if (!IsSafeEntryName(Files[i].FileName))
                    throw new InvalidDataException("检测到不安全的条目文件名: " + Files[i].FileName);
            }

            Directory.CreateDirectory(outputDir);
            long totalWritten = 0;

            for (int i = 0; i < Files.Count; i++)
            {
                LbfFileEntry entry = Files[i];
                byte[] diskBytes;

                if (Format == LbfFormat.Bs1)
                {
                    diskBytes = (entry.Document != null && entry.Document.IsDirty)
                        ? BuildBs1PayloadBytes(entry, entry.Document.Serialize())
                        : entry.RawBytes;
                }
                else
                {
                    if (entry.Document != null && entry.Document.IsDirty)
                    {
                        byte[] body = Encoding.Unicode.GetBytes(entry.Document.Serialize());
                        diskBytes = new byte[2 + body.Length];
                        diskBytes[0] = 0xFF;
                        diskBytes[1] = 0xFE;
                        Buffer.BlockCopy(body, 0, diskBytes, 2, body.Length);
                    }
                    else
                    {
                        byte[] raw = entry.RawBytes ?? new byte[0];
                        int writeLen = raw.Length;
                        if (writeLen >= 2 && raw[writeLen - 2] == 0 && raw[writeLen - 1] == 0)
                            writeLen -= 2;

                        bool hasBom = (writeLen >= 2 && raw[0] == 0xFF && raw[1] == 0xFE);
                        if (hasBom)
                        {
                            diskBytes = new byte[writeLen];
                            Buffer.BlockCopy(raw, 0, diskBytes, 0, writeLen);
                        }
                        else
                        {
                            diskBytes = new byte[2 + writeLen];
                            diskBytes[0] = 0xFF;
                            diskBytes[1] = 0xFE;
                            if (writeLen > 0)
                                Buffer.BlockCopy(raw, 0, diskBytes, 2, writeLen);
                        }
                    }
                }

                string outPath = Path.Combine(outputDir, entry.FileName);
                File.WriteAllBytes(outPath, diskBytes);
                totalWritten += diskBytes.Length;

                if (onFileUnpacked != null)
                    onFileUnpacked(i + 1, outPath, diskBytes.Length);
            }

            return totalWritten;
        }

        public static LbfFormat DetectDirectoryFormat(IList<string> fileNames, string targetLbfPath)
        {
            if (fileNames != null)
            {
                for (int i = 0; i < fileNames.Count; i++)
                {
                    string stem = Path.GetFileNameWithoutExtension(fileNames[i]);
                    if (Bs2SignatureStems.Contains(stem))
                        return LbfFormat.Bs2;
                }
                for (int i = 0; i < fileNames.Count; i++)
                {
                    string stem = Path.GetFileNameWithoutExtension(fileNames[i]);
                    if (Bs1SignatureStems.Contains(stem))
                        return LbfFormat.Bs1;
                }
            }

            LbfFormat existingFmt;
            if (!string.IsNullOrEmpty(targetLbfPath) && TryDetectFileFormat(targetLbfPath, out existingFmt))
                return existingFmt;

            return LbfFormat.Auto;
        }

        private class UpperOrdinalFilenameComparer : IComparer<string>
        {
            private static char AsciiToUpper(char c)
            {
                return (c >= 'a' && c <= 'z') ? (char)(c - 'a' + 'A') : c;
            }

            public int Compare(string a, string b)
            {
                if (ReferenceEquals(a, b)) return 0;
                if (a == null) return -1;
                if (b == null) return 1;

                int n = Math.Min(a.Length, b.Length);
                for (int i = 0; i < n; i++)
                {
                    char ca = AsciiToUpper(a[i]);
                    char cb = AsciiToUpper(b[i]);
                    if (ca != cb) return ca < cb ? -1 : 1;
                }
                if (a.Length != b.Length)
                    return a.Length < b.Length ? -1 : 1;
                return string.CompareOrdinal(a, b);
            }
        }

        private static bool HasZeroByte(byte[] buf)
        {
            for (int i = 0; i < buf.Length; i++)
            {
                if (buf[i] == 0) return true;
            }
            return false;
        }

        private static byte[] ConvertDiskFileToBs2Payload(byte[] fileBytes)
        {
            byte[] utf16Body;
            int offset = 0;
            int byteLen = 0;

            if (fileBytes.Length >= 2 && fileBytes[0] == 0xFF && fileBytes[1] == 0xFE)
            {
                if (((fileBytes.Length - 2) % 2) != 0)
                    throw new InvalidDataException("UTF-16LE 文件字节数异常（非偶数）。");
                utf16Body = fileBytes;
                offset = 2;
                byteLen = fileBytes.Length - 2;
            }
            else if (fileBytes.Length >= 2 && fileBytes[0] == 0xFE && fileBytes[1] == 0xFF)
            {
                if (((fileBytes.Length - 2) % 2) != 0)
                    throw new InvalidDataException("UTF-16BE 文件字节数异常（非偶数）。");
                string s = Encoding.BigEndianUnicode.GetString(fileBytes, 2, fileBytes.Length - 2);
                utf16Body = Encoding.Unicode.GetBytes(s);
                offset = 0;
                byteLen = utf16Body.Length;
            }
            else if (fileBytes.Length >= 3 && fileBytes[0] == 0xEF && fileBytes[1] == 0xBB && fileBytes[2] == 0xBF)
            {
                string s = StrictUtf8NoBom.GetString(fileBytes, 3, fileBytes.Length - 3);
                utf16Body = Encoding.Unicode.GetBytes(s);
                offset = 0;
                byteLen = utf16Body.Length;
            }
            else if (fileBytes.Length == 0)
            {
                return new byte[0];
            }
            else if ((fileBytes.Length % 2) == 0 && HasZeroByte(fileBytes))
            {
                utf16Body = fileBytes;
                offset = 0;
                byteLen = fileBytes.Length;
            }
            else
            {
                string s;
                try
                {
                    s = StrictUtf8NoBom.GetString(fileBytes);
                }
                catch
                {
                    s = Encoding.GetEncoding(1252).GetString(fileBytes);
                }
                utf16Body = Encoding.Unicode.GetBytes(s);
                offset = 0;
                byteLen = utf16Body.Length;
            }

            // Strip any existing trailing UTF-16 NULs so we emit exact single FString trailing NUL
            while (byteLen >= 2 && utf16Body[offset + byteLen - 2] == 0 && utf16Body[offset + byteLen - 1] == 0)
            {
                byteLen -= 2;
            }

            if (byteLen == 0)
                return new byte[0];

            byte[] outPayload = new byte[byteLen + 2];
            Buffer.BlockCopy(utf16Body, offset, outPayload, 0, byteLen);
            outPayload[byteLen] = 0x00;
            outPayload[byteLen + 1] = 0x00;
            return outPayload;
        }

        public static void PackDirectoryToLbf(
            string inputDir,
            string outputLbfPath,
            LbfFormat requestedFormat,
            Action<int, string, int> onFilePacked,
            out LbfFormat resolvedFormat,
            out int fileCount,
            out long totalPayloadBytes)
        {
            if (string.IsNullOrEmpty(inputDir))
                throw new ArgumentNullException("inputDir");
            if (string.IsNullOrEmpty(outputLbfPath))
                throw new ArgumentNullException("outputLbfPath");
            if (!Directory.Exists(inputDir))
                throw new DirectoryNotFoundException("找不到输入目录: " + inputDir);

            string fullTarget = Path.GetFullPath(outputLbfPath);
            string[] fullPaths = Directory.GetFiles(inputDir);

            List<string> fileNames = new List<string>(fullPaths.Length);
            for (int i = 0; i < fullPaths.Length; i++)
            {
                if (ShouldIncludeFileForPack(fullPaths[i], fullTarget))
                    fileNames.Add(Path.GetFileName(fullPaths[i]));
            }

            if (fileNames.Count == 0)
                throw new InvalidDataException("输入目录中没有可打包的本地化文本文件: " + inputDir);

            fileNames.Sort(new UpperOrdinalFilenameComparer());

            resolvedFormat = requestedFormat;
            if (resolvedFormat == LbfFormat.Auto)
            {
                resolvedFormat = DetectDirectoryFormat(fileNames, fullTarget);
                if (resolvedFormat == LbfFormat.Auto)
                {
                    throw new InvalidDataException(
                        "无法从目录文件名自动判断游戏版本，请添加参数 --bs1 (生化奇兵 1 / 1 重制版) 或 --bs2 (生化奇兵 2 / 2 重制版)。");
                }
            }

            string outParent = Path.GetDirectoryName(fullTarget);
            if (!string.IsNullOrEmpty(outParent) && !Directory.Exists(outParent))
                Directory.CreateDirectory(outParent);

            string tempPath = fullTarget + ".tmp";
            totalPayloadBytes = 0;
            fileCount = 0;

            try
            {
                using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (BinaryWriter bw = new BinaryWriter(fs))
                {
                    for (int i = 0; i < fileNames.Count; i++)
                    {
                        string name = fileNames[i];
                        string inPath = Path.Combine(inputDir, name);
                        byte[] rawDisk = File.ReadAllBytes(inPath);

                        byte[] nameBytes = Encoding.Unicode.GetBytes(name + "\0");
                        int nameUnits = nameBytes.Length / 2;

                        if (resolvedFormat == LbfFormat.Bs1)
                        {
                            if (nameUnits <= 0 || nameUnits > 255)
                                throw new InvalidDataException("文件名超出 BS1/BS1R 255 字符上限: " + name);

                            bw.Write((byte)nameUnits);
                            bw.Write(nameBytes);
                            bw.Write((uint)rawDisk.Length);
                            if (rawDisk.Length > 0)
                                bw.Write(rawDisk);

                            fileCount++;
                            totalPayloadBytes += rawDisk.Length;
                            if (onFilePacked != null)
                                onFilePacked(fileCount, name, rawDisk.Length);
                        }
                        else
                        {
                            if (nameUnits <= 0 || nameUnits > 1024)
                                throw new InvalidDataException("文件名超出 BS2/BS2R 1024 字符上限: " + name);

                            byte[] payload = ConvertDiskFileToBs2Payload(rawDisk);
                            int bodyUnits = payload.Length / 2;

                            WriteCompactIndex(bw, nameUnits);
                            bw.Write(nameBytes);
                            WriteCompactIndex(bw, bodyUnits);
                            if (payload.Length > 0)
                                bw.Write(payload);

                            fileCount++;
                            totalPayloadBytes += payload.Length;
                            if (onFilePacked != null)
                                onFilePacked(fileCount, name, payload.Length);
                        }
                    }
                }

                SafeReplaceTempFile(tempPath, fullTarget);
            }
            catch
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                throw;
            }
        }
    }
}
