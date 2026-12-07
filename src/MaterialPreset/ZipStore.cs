using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace KK_MaterialPreset
{
    /// <summary>
    /// 最小 zip 读写。写只用 store（PNG 本身已经压过，再 deflate 没意义），
    /// 这样不依赖游戏 Managed 目录里没有的 System.IO.Compression.dll；
    /// 读同时兼容 store 和 deflate，别人用资源管理器重新压过的包也能进。
    /// </summary>
    internal static class ZipStore
    {
        const uint SignatureLocal = 0x04034b50;
        const uint SignatureCentral = 0x02014b50;
        const uint SignatureEnd = 0x06054b50;

        static readonly uint[] CrcTable = BuildCrcTable();

        struct Entry
        {
            public string Name;
            public ushort Method;
            public uint CompressedSize;
            public uint Size;
            public uint Offset;
        }

        static uint[] BuildCrcTable()
        {
            uint[] table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint value = i;
                for (int bit = 0; bit < 8; bit++)
                    value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
                table[i] = value;
            }
            return table;
        }

        static uint Crc32(byte[] data)
        {
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < data.Length; i++)
                crc = CrcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        // ---------------- 写 ----------------

        /// <summary>把 entries（包内路径 → 字节）写成 zip</summary>
        public static void Write(string path, Dictionary<string, byte[]> entries)
        {
            DateTime now = DateTime.Now;
            ushort dosTime = DosTime(now);
            ushort dosDate = DosDate(now);

            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                List<byte[]> names = new List<byte[]>();
                List<uint> crcs = new List<uint>();
                List<uint> sizes = new List<uint>();
                List<uint> offsets = new List<uint>();

                foreach (KeyValuePair<string, byte[]> kv in entries)
                {
                    if (kv.Value == null) continue;
                    byte[] name = Encoding.UTF8.GetBytes(kv.Key);
                    byte[] data = kv.Value;
                    uint crc = Crc32(data);
                    long offset = fs.Position;

                    WriteUInt(fs, SignatureLocal);
                    WriteUShort(fs, 20);       // 解压所需版本
                    WriteUShort(fs, 0x0800);   // 文件名 UTF-8
                    WriteUShort(fs, 0);        // store
                    WriteUShort(fs, dosTime);
                    WriteUShort(fs, dosDate);
                    WriteUInt(fs, crc);
                    WriteUInt(fs, (uint)data.Length);
                    WriteUInt(fs, (uint)data.Length);
                    WriteUShort(fs, (ushort)name.Length);
                    WriteUShort(fs, 0);
                    fs.Write(name, 0, name.Length);
                    fs.Write(data, 0, data.Length);

                    names.Add(name);
                    crcs.Add(crc);
                    sizes.Add((uint)data.Length);
                    offsets.Add((uint)offset);
                }

                long centralStart = fs.Position;
                for (int i = 0; i < names.Count; i++)
                {
                    WriteUInt(fs, SignatureCentral);
                    WriteUShort(fs, 20);       // 创建版本
                    WriteUShort(fs, 20);       // 解压所需版本
                    WriteUShort(fs, 0x0800);
                    WriteUShort(fs, 0);
                    WriteUShort(fs, dosTime);
                    WriteUShort(fs, dosDate);
                    WriteUInt(fs, crcs[i]);
                    WriteUInt(fs, sizes[i]);
                    WriteUInt(fs, sizes[i]);
                    WriteUShort(fs, (ushort)names[i].Length);
                    WriteUShort(fs, 0);
                    WriteUShort(fs, 0);
                    WriteUShort(fs, 0);
                    WriteUShort(fs, 0);
                    WriteUInt(fs, 0);
                    WriteUInt(fs, offsets[i]);
                    fs.Write(names[i], 0, names[i].Length);
                }
                long centralEnd = fs.Position;

                WriteUInt(fs, SignatureEnd);
                WriteUShort(fs, 0);
                WriteUShort(fs, 0);
                WriteUShort(fs, (ushort)names.Count);
                WriteUShort(fs, (ushort)names.Count);
                WriteUInt(fs, (uint)(centralEnd - centralStart));
                WriteUInt(fs, (uint)centralStart);
                WriteUShort(fs, 0);
            }
        }

        // ---------------- 读 ----------------

        public static Dictionary<string, byte[]> ReadAll(string path)
        {
            Dictionary<string, byte[]> result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                List<Entry> entries = ReadCentralDirectory(fs);
                if (entries == null) throw new FormatException("不是有效的 zip 包");
                for (int i = 0; i < entries.Count; i++)
                {
                    byte[] data = ReadEntryData(fs, entries[i]);
                    if (data != null) result[entries[i].Name] = data;
                }
            }
            return result;
        }

        public static bool TryReadEntry(string path, string name, out byte[] data)
        {
            data = null;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                List<Entry> entries = ReadCentralDirectory(fs);
                if (entries == null) return false;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (!string.Equals(entries[i].Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                    data = ReadEntryData(fs, entries[i]);
                    return data != null;
                }
            }
            return false;
        }

        static List<Entry> ReadCentralDirectory(FileStream fs)
        {
            long length = fs.Length;
            if (length < 22) return null;

            int search = (int)Math.Min(length, 22 + 65535);
            byte[] tail = new byte[search];
            fs.Seek(length - search, SeekOrigin.Begin);
            ReadExact(fs, tail, search);

            int end = -1;
            for (int i = search - 22; i >= 0; i--)
            {
                if (BitConverter.ToUInt32(tail, i) != SignatureEnd) continue;
                end = i;
                break;
            }
            if (end < 0) return null;

            ushort count = BitConverter.ToUInt16(tail, end + 10);
            uint centralSize = BitConverter.ToUInt32(tail, end + 12);
            uint centralOffset = BitConverter.ToUInt32(tail, end + 16);
            if (centralOffset + centralSize > length) return null;

            byte[] central = new byte[centralSize];
            fs.Seek(centralOffset, SeekOrigin.Begin);
            ReadExact(fs, central, central.Length);

            List<Entry> list = new List<Entry>();
            int p = 0;
            for (int i = 0; i < count; i++)
            {
                if (p + 46 > central.Length || BitConverter.ToUInt32(central, p) != SignatureCentral) break;
                Entry entry;
                entry.Method = BitConverter.ToUInt16(central, p + 10);
                entry.CompressedSize = BitConverter.ToUInt32(central, p + 20);
                entry.Size = BitConverter.ToUInt32(central, p + 24);
                ushort nameLength = BitConverter.ToUInt16(central, p + 28);
                ushort extraLength = BitConverter.ToUInt16(central, p + 30);
                ushort commentLength = BitConverter.ToUInt16(central, p + 32);
                entry.Offset = BitConverter.ToUInt32(central, p + 42);
                if (p + 46 + nameLength > central.Length) break;
                entry.Name = Encoding.UTF8.GetString(central, p + 46, nameLength);
                list.Add(entry);
                p += 46 + nameLength + extraLength + commentLength;
            }
            return list;
        }

        static byte[] ReadEntryData(FileStream fs, Entry entry)
        {
            if (entry.Offset + 30 > fs.Length) return null;
            fs.Seek(entry.Offset, SeekOrigin.Begin);
            byte[] header = new byte[30];
            if (ReadExact(fs, header, 30) < 30) return null;
            if (BitConverter.ToUInt32(header, 0) != SignatureLocal) return null;

            ushort nameLength = BitConverter.ToUInt16(header, 26);
            ushort extraLength = BitConverter.ToUInt16(header, 28);
            fs.Seek(nameLength + extraLength, SeekOrigin.Current);

            byte[] compressed = new byte[entry.CompressedSize];
            if (ReadExact(fs, compressed, compressed.Length) < compressed.Length) return null;

            if (entry.Method == 0) return compressed;
            if (entry.Method != 8) return null;

            try
            {
                using (DeflateStream stream = new DeflateStream(new MemoryStream(compressed), CompressionMode.Decompress))
                using (MemoryStream output = new MemoryStream((int)entry.Size))
                {
                    byte[] buffer = new byte[8192];
                    int read;
                    while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                        output.Write(buffer, 0, read);
                    return output.ToArray();
                }
            }
            catch (Exception) { return null; }
        }

        static int ReadExact(Stream stream, byte[] buffer, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, total, count - total);
                if (read <= 0) break;
                total += read;
            }
            return total;
        }

        static void WriteUShort(Stream stream, ushort value)
        {
            stream.WriteByte((byte)(value & 0xFF));
            stream.WriteByte((byte)((value >> 8) & 0xFF));
        }

        static void WriteUInt(Stream stream, uint value)
        {
            stream.WriteByte((byte)(value & 0xFF));
            stream.WriteByte((byte)((value >> 8) & 0xFF));
            stream.WriteByte((byte)((value >> 16) & 0xFF));
            stream.WriteByte((byte)((value >> 24) & 0xFF));
        }

        static ushort DosTime(DateTime time)
        {
            return (ushort)((time.Hour << 11) | (time.Minute << 5) | (time.Second / 2));
        }

        static ushort DosDate(DateTime time)
        {
            int year = time.Year < 1980 ? 1980 : time.Year;
            return (ushort)(((year - 1980) << 9) | (time.Month << 5) | time.Day);
        }
    }
}
