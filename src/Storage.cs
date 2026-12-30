using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace WirelessAdb
{
    internal static class Input
    {
        public static string Ip(string text)
        {
            var parts = text.Trim().Split('.');
            if (parts.Length != 4) return null;
            byte value;
            for (int i = 0; i < 4; ++i)
            {
                if (!Regex.IsMatch(parts[i], @"\A[0-9]{1,3}\z") ||
                    !byte.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out value))
                    return null;
                parts[i] = value.ToString(CultureInfo.InvariantCulture);
            }
            return string.Join(".", parts);
        }

        public static string Port(string text)
        {
            ushort port;
            text = text.Trim();
            if (!Regex.IsMatch(text, @"\A[0-9]{1,5}\z") ||
                !ushort.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port == 0)
                return null;
            return port.ToString(CultureInfo.InvariantCulture);
        }

        public static bool IsCode(string text)
        {
            return Regex.IsMatch(text, @"\A[0-9]{6}\z");
        }
    }

    internal sealed class LocalFiles
    {
        private readonly string root;
        private readonly string ipFile;

        public LocalFiles(string directory)
            : this(directory, "phone-ip.txt") { }

        private LocalFiles(string directory, string name)
        {
            root = directory;
            ipFile = Path.Combine(directory, name);
        }

        public LocalFiles ReceiverPreference()
        {
            return new LocalFiles(root, "receive-ip.txt");
        }

        public bool Clear()
        {
            try { File.Delete(ipFile); return true; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public string ReadIp()
        {
            return Input.Ip(ReadValue() ?? "");
        }

        public string ReadReceiver()
        {
            string saved = ReadValue();
            if (saved == null) return null;
            if (saved.StartsWith("only ", StringComparison.Ordinal))
                return Input.Ip(saved.Substring(5));
            // v1.2 always wrote a bare address while enabled. Adopt the new default
            // once, while keeping explicit single-phone choices in v1.3 and later.
            if (saved == PhoneReceiver.All || Input.Ip(saved) != null) return PhoneReceiver.All;
            return null;
        }

        public bool SaveReceiver(string target)
        {
            if (target == PhoneReceiver.All) return WriteValue(target);
            string ip = Input.Ip(target);
            return ip != null && WriteValue("only " + ip);
        }

        private string ReadValue()
        {
            try
            {
                if (File.Exists(ipFile) && new FileInfo(ipFile).Length <= 64)
                    return File.ReadAllText(ipFile).Trim();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        public bool SaveIp(string address)
        {
            string ip = Input.Ip(address);
            return ip != null && WriteValue(ip);
        }

        private bool WriteValue(string value)
        {
            try
            {
                Directory.CreateDirectory(root);
                File.WriteAllText(ipFile, value);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // Extract only our embedded platform tools. Never run an adb.exe found in the working directory.
        public string PrepareAdb()
        {
            string dir = Path.Combine(root, "platform-tools-35.0.2");
            Directory.CreateDirectory(dir);
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("tools.zip"))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                foreach (var entry in zip.Entries)
                {
                    string path = Path.Combine(dir, entry.Name);
                    if (Matches(entry, path)) continue;
                    string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        using (var source = entry.Open())
                        using (var target = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                            source.CopyTo(target);
                        // Repair an existing cache without requiring permission to change its ACL.
                        if (File.Exists(path)) File.Copy(temp, path, true);
                        else File.Move(temp, path);
                    }
                    catch (IOException)
                    {
                        // Another instance might have prepared the very same file.
                        if (!Matches(entry, path)) throw;
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }
            }
            return Path.Combine(dir, "adb.exe");
        }

        private static bool Matches(ZipArchiveEntry entry, string path)
        {
            if (!File.Exists(path) || new FileInfo(path).Length != entry.Length) return false;
            using (var sha = SHA256.Create())
            using (var local = File.OpenRead(path))
            using (var embedded = entry.Open())
                return sha.ComputeHash(local).SequenceEqual(sha.ComputeHash(embedded));
        }
    }
}
