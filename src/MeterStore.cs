using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Handyman
{
    public class MeterStore
    {
        private static readonly byte[] Magic = new byte[] { 0x48, 0x4D, 0x54, 0x52 };
        private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private const int FormatVersion = 1;
        private const int HeaderSize = 12;
        private const int HashSize = 32;
        private const int MaxFileBytes = 64 * 1024 * 1024;
        private const int MinEntryBytes = 13;

        private readonly object sync = new object();
        private readonly Dictionary<string, long> totals;

        public MeterStore() { totals = new Dictionary<string, long>(StringComparer.Ordinal); }
        private MeterStore(Dictionary<string, long> loaded) { totals = loaded; }

        public void Record(string id, int watts)
        {
            ValidateText(id, "id");
            if (watts < 0)
                throw new ArgumentOutOfRangeException("watts", "Watts must be non-negative.");
            lock (sync)
            {
                long current;
                totals.TryGetValue(id, out current);
                totals[id] = checked(current + (long)watts);
            }
        }

        public long Read(string id)
        {
            ValidateText(id, "id");
            lock (sync)
            {
                long current;
                return totals.TryGetValue(id, out current) ? current : 0L;
            }
        }

        public void Save(string path)
        {
            ValidateText(path, "path");
            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            byte[] frame;
            lock (sync) { frame = Serialize(totals); }

            string tempPath = fullPath + ".tmp";
            string backupPath = fullPath + ".bak";
            bool committed = false;
            try
            {
                using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(frame, 0, frame.Length);
                    fs.Flush(true);
                }
                if (File.Exists(fullPath))
                    File.Replace(tempPath, fullPath, backupPath, true);
                else
                    File.Move(tempPath, fullPath);
                committed = true;
            }
            finally
            {
                if (!committed)
                {
                    try { if (File.Exists(tempPath)) File.Delete(tempPath); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        public static MeterStore Load(string path)
        {
            ValidateText(path, "path");
            string fullPath = Path.GetFullPath(path);
            string backupPath = fullPath + ".bak";
            bool primaryMissing, backupMissing;
            InvalidDataException primaryError, backupError;
            Dictionary<string, long> loaded;

            if (TryLoadFile(fullPath, out loaded, out primaryMissing, out primaryError))
                return new MeterStore(loaded);
            if (TryLoadFile(backupPath, out loaded, out backupMissing, out backupError))
                return new MeterStore(loaded);
            if (primaryMissing && backupMissing)
                return new MeterStore();
            if (primaryError != null && backupError != null)
                throw new InvalidDataException("Primary and backup meter stores are corrupt.", primaryError);
            throw primaryError != null ? primaryError : backupError;
        }

        private static byte[] Serialize(Dictionary<string, long> data)
        {
            List<string> keys = new List<string>(data.Keys);
            keys.Sort(StringComparer.Ordinal);
            using (MemoryStream ms = new MemoryStream())
            {
                using (BinaryWriter w = new BinaryWriter(ms, StrictUtf8, true))
                {
                    w.Write(Magic);
                    w.Write(FormatVersion);
                    w.Write(keys.Count);
                    for (int i = 0; i < keys.Count; i++)
                    {
                        byte[] keyBytes = StrictUtf8.GetBytes(keys[i]);
                        w.Write(keyBytes.Length);
                        w.Write(keyBytes);
                        w.Write(data[keys[i]]);
                    }
                    w.Flush();
                }
                if (ms.Length > MaxFileBytes - HashSize)
                    throw new InvalidDataException("Meter store exceeds maximum file size.");
                byte[] payload = ms.ToArray();
                byte[] hash;
                using (SHA256 sha = SHA256.Create())
                    hash = sha.ComputeHash(payload);
                byte[] frame = new byte[payload.Length + hash.Length];
                Buffer.BlockCopy(payload, 0, frame, 0, payload.Length);
                Buffer.BlockCopy(hash, 0, frame, payload.Length, hash.Length);
                return frame;
            }
        }

        private static bool TryLoadFile(string path, out Dictionary<string, long> loaded, out bool missing, out InvalidDataException error)
        {
            loaded = null; missing = false; error = null;
            try
            {
                byte[] data;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    long len = fs.Length;
                    if (len < HeaderSize + HashSize || len > MaxFileBytes)
                        throw new InvalidDataException("Invalid meter store file size.");
                    data = new byte[(int)len];
                    int offset = 0;
                    while (offset < data.Length)
                    {
                        int read = fs.Read(data, offset, data.Length - offset);
                        if (read <= 0) throw new InvalidDataException("Unexpected end of meter store file.");
                        offset += read;
                    }
                }
                loaded = Deserialize(data);
                return true;
            }
            catch (FileNotFoundException) { missing = true; return false; }
            catch (DirectoryNotFoundException) { missing = true; return false; }
            catch (InvalidDataException ex) { error = ex; return false; }
        }

        private static Dictionary<string, long> Deserialize(byte[] data)
        {
            int payloadLength = data.Length - HashSize;
            using (SHA256 sha = SHA256.Create())
            {
                byte[] expected = sha.ComputeHash(data, 0, payloadLength);
                int diff = 0;
                for (int i = 0; i < HashSize; i++) diff |= expected[i] ^ data[payloadLength + i];
                if (diff != 0) throw new InvalidDataException("Meter store checksum mismatch.");
            }
            using (MemoryStream ms = new MemoryStream(data, 0, payloadLength, false))
            using (BinaryReader r = new BinaryReader(ms, StrictUtf8, true))
            {
                byte[] magic = r.ReadBytes(Magic.Length);
                for (int i = 0; i < Magic.Length; i++)
                    if (magic[i] != Magic[i]) throw new InvalidDataException("Invalid meter store magic.");
                if (r.ReadInt32() != FormatVersion) throw new InvalidDataException("Unsupported meter store version.");
                int count = r.ReadInt32();
                if (count < 0 || count > (payloadLength - HeaderSize) / MinEntryBytes)
                    throw new InvalidDataException("Invalid meter store entry count.");
                Dictionary<string, long> result = new Dictionary<string, long>(count, StringComparer.Ordinal);
                for (int i = 0; i < count; i++)
                {
                    long remaining = payloadLength - ms.Position;
                    if (remaining < MinEntryBytes) throw new InvalidDataException("Truncated meter store entry.");
                    int keyLen = r.ReadInt32();
                    if (keyLen <= 0 || keyLen > remaining - 12) throw new InvalidDataException("Invalid meter ID length.");
                    string id;
                    try { id = StrictUtf8.GetString(r.ReadBytes(keyLen)); }
                    catch (DecoderFallbackException ex) { throw new InvalidDataException("Invalid UTF-8 meter ID.", ex); }
                    if (string.IsNullOrWhiteSpace(id)) throw new InvalidDataException("Empty or whitespace meter ID.");
                    long value = r.ReadInt64();
                    if (value < 0) throw new InvalidDataException("Negative meter total.");
                    if (result.ContainsKey(id)) throw new InvalidDataException("Duplicate meter ID.");
                    result.Add(id, value);
                }
                if (ms.Position != payloadLength) throw new InvalidDataException("Trailing data in meter store.");
                return result;
            }
        }

        private static void ValidateText(string value, string paramName)
        {
            if (value == null) throw new ArgumentNullException(paramName);
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Value cannot be empty or whitespace.", paramName);
        }
    }
}
