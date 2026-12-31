using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BioShockLbfViewer
{
    public class LbfFileEntry
    {
        public string FileName { get; set; }
        public byte[] RawBytes { get; set; }
        public bool HasUtf16Bom { get; set; }
        public bool IsModified { get; set; }
        public JpnDocument Document { get; set; }
    }

    public class LbfArchive
    {
        public string FilePath { get; private set; }
        public string ArchiveName { get; private set; }
        public List<LbfFileEntry> Files { get; private set; }

        public LbfArchive()
        {
            Files = new List<LbfFileEntry>();
        }

        public static LbfArchive Load(string path)
        {
            if (string.IsNullOrEmpty(path))
                throw new ArgumentNullException("path");

            byte[] data = File.ReadAllBytes(path);
            LbfArchive archive = new LbfArchive();
            archive.FilePath = Path.GetFullPath(path);
            archive.ArchiveName = Path.GetFileNameWithoutExtension(path);

            int pos = 0;
            while (pos < data.Length)
            {
                int nameLen = data[pos];
                pos += 1;
                if (nameLen <= 0 || pos + nameLen * 2 + 4 > data.Length)
                    throw new InvalidDataException("Invalid or truncated LBF header at offset " + (pos - 1));

                int charByteLen = nameLen * 2;
                // Trim trailing NUL code unit if present
                int decodeLen = charByteLen;
                if (nameLen > 0 && data[pos + charByteLen - 2] == 0 && data[pos + charByteLen - 1] == 0)
                    decodeLen -= 2;

                string fileName = Encoding.Unicode.GetString(data, pos, decodeLen);
                pos += charByteLen;

                uint fileSize = BitConverter.ToUInt32(data, pos);
                pos += 4;
                if ((long)pos + fileSize > data.Length)
                    throw new InvalidDataException("Truncated LBF payload for file: " + fileName);

                byte[] payload = new byte[fileSize];
                Buffer.BlockCopy(data, pos, payload, 0, (int)fileSize);
                pos += (int)fileSize;

                LbfFileEntry entry = new LbfFileEntry();
                entry.FileName = fileName;
                entry.RawBytes = payload;

                string text;
                if (payload.Length >= 2 && payload[0] == 0xFF && payload[1] == 0xFE)
                {
                    entry.HasUtf16Bom = true;
                    text = Encoding.Unicode.GetString(payload, 2, payload.Length - 2);
                }
                else
                {
                    entry.HasUtf16Bom = false;
                    text = Encoding.UTF8.GetString(payload);
                }

                entry.Document = JpnDocument.Parse(fileName, text);
                archive.Files.Add(entry);
            }

            return archive;
        }

        public void Save(string path)
        {
            if (string.IsNullOrEmpty(path))
                throw new ArgumentNullException("path");

            string tempPath = path + ".tmp";
            using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                for (int i = 0; i < Files.Count; i++)
                {
                    LbfFileEntry entry = Files[i];
                    byte[] nameBytes = Encoding.Unicode.GetBytes(entry.FileName + "\0");
                    int nameUnits = nameBytes.Length / 2;
                    if (nameUnits <= 0 || nameUnits > 255)
                        throw new InvalidDataException("Filename exceeds LBF 255 UTF-16 unit limit: " + entry.FileName);

                    byte[] payload;
                    if (entry.Document != null && entry.Document.IsDirty)
                    {
                        string rebuilt = entry.Document.Serialize();
                        if (entry.HasUtf16Bom)
                        {
                            byte[] body = Encoding.Unicode.GetBytes(rebuilt);
                            payload = new byte[2 + body.Length];
                            payload[0] = 0xFF;
                            payload[1] = 0xFE;
                            Buffer.BlockCopy(body, 0, payload, 2, body.Length);
                        }
                        else
                        {
                            payload = Encoding.UTF8.GetBytes(rebuilt);
                        }
                    }
                    else
                    {
                        payload = entry.RawBytes;
                    }

                    bw.Write((byte)nameUnits);
                    bw.Write(nameBytes);
                    bw.Write((uint)payload.Length);
                    bw.Write(payload);
                }
            }

            if (File.Exists(path))
                File.Delete(path);
            File.Move(tempPath, path);

            // Commit dirty state
            for (int i = 0; i < Files.Count; i++)
            {
                LbfFileEntry entry = Files[i];
                if (entry.Document != null && entry.Document.IsDirty)
                {
                    string rebuilt = entry.Document.Serialize();
                    if (entry.HasUtf16Bom)
                    {
                        byte[] body = Encoding.Unicode.GetBytes(rebuilt);
                        byte[] payload = new byte[2 + body.Length];
                        payload[0] = 0xFF;
                        payload[1] = 0xFE;
                        Buffer.BlockCopy(body, 0, payload, 2, body.Length);
                        entry.RawBytes = payload;
                    }
                    else
                    {
                        entry.RawBytes = Encoding.UTF8.GetBytes(rebuilt);
                    }
                    entry.Document.CommitDirtyState();
                }
                entry.IsModified = false;
            }

            FilePath = Path.GetFullPath(path);
            ArchiveName = Path.GetFileNameWithoutExtension(path);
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
    }
}
