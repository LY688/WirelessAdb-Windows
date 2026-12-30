using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WirelessAdb
{
    internal enum Operation { Connect, Pair, Disconnect }

    internal sealed class AdbDevice
    {
        public string Serial { get; private set; }
        public string Model { get; private set; }
        public string State { get; private set; }
        public string TransportId { get; private set; }
        public bool CanDisconnect { get; private set; }
        public string DisconnectName { get { return Ui.DisconnectLabel + " " + Serial; } }
        public bool Online { get { return State == "device"; } }
        public string Type { get; private set; }
        public string Status
        {
            get
            {
                switch (State)
                {
                    case "device": return Ui.Online;
                    case "unauthorized": return Ui.Unauthorized;
                    case "offline": return Ui.Offline;
                    case "authorizing": return Ui.Authorizing;
                    case "connecting": return Ui.Connecting;
                    case "recovery": return Ui.Recovery;
                    case "bootloader": return Ui.Bootloader;
                    case "sideload": return Ui.Sideload;
                    default: return Ui.Unavailable;
                }
            }
        }

        private static string Attribute(string[] parts, string key)
        {
            var token = parts.Skip(2).FirstOrDefault(p => p.StartsWith(key + ":", StringComparison.Ordinal));
            return token == null ? "" : token.Substring(key.Length + 1);
        }

        // adb disconnect with no argument affects every TCP transport. Accept only
        // a single network endpoint or an ADB service name from the device list.
        public static bool IsNetworkTarget(string serial)
        {
            if (string.IsNullOrEmpty(serial) || serial.Length > 255) return false;
            if (Regex.IsMatch(serial, @"\A[A-Za-z0-9_][A-Za-z0-9_.-]*\._adb(?:-tls-connect)?\._tcp(?:\.local)?\.?\z",
                              RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return true;
            int sep = serial.LastIndexOf(':');
            if (sep < 1 || Input.Port(serial.Substring(sep + 1)) != serial.Substring(sep + 1)) return false;
            string host = serial.Substring(0, sep);
            if (Regex.IsMatch(host, @"\A[A-Za-z0-9][A-Za-z0-9_.-]*\z")) return true;
            IPAddress address;
            return Regex.IsMatch(host, @"\A\[[0-9a-fA-F:.]+(?:%[0-9]+)?\]\z") &&
                   IPAddress.TryParse(host.Substring(1, host.Length - 2), out address);
        }

        public static AdbDevice[] Parse(string output)
        {
            var result = new List<AdbDevice>();
            bool header = false;
            foreach (string raw in output.Split('\n'))
            {
                var line = raw.Trim();
                if (line == "List of devices attached") { header = true; continue; }
                if (!header || line.Length == 0 || line.StartsWith("*")) continue;
                var parts = Regex.Split(line, @"\s+");
                if (parts.Length < 2 || parts[0].StartsWith("adb:")) continue;
                string serial = parts[0];
                string model = Attribute(parts, "model").Replace('_', ' ');
                bool emulator = serial.StartsWith("emulator-", StringComparison.Ordinal);
                bool network = !emulator && Attribute(parts, "usb") == "" && IsNetworkTarget(serial);
                string kind = network ? Ui.Wireless : emulator ? Ui.Emulator : "USB";
                result.Add(new AdbDevice {
                    Serial = serial, State = parts[1], TransportId = Attribute(parts, "transport_id"),
                    Model = !string.IsNullOrEmpty(model) ? model : emulator ? kind : network ? Ui.WirelessDevice : Ui.UsbDevice,
                    Type = kind, CanDisconnect = network
                });
            }
            if (!header) throw new InvalidDataException(Ui.NoDeviceList);
            return result.OrderByDescending(d => d.CanDisconnect).ThenByDescending(d => d.Online).ToArray();
        }
    }

    // Run on a worker thread. A failed command can return zero, so check the response too.
    internal sealed class AdbClient
    {
        private readonly string executable;
        private readonly int timeoutMs;

        public AdbClient(string path, int timeout = 20000)
        {
            executable = path;
            timeoutMs = timeout;
        }

        private sealed class Reply
        {
            public int ExitCode;
            public string Output;
            public string Error;

            public bool Has(string text)
            {
                return Output.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 ||
                       Error.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        private Reply Run(string arguments, string code, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            var info = new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = Path.GetDirectoryName(executable),
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (var child = Process.Start(info))
            {
                var timer = Stopwatch.StartNew();
                try
                {
                    var output = child.StandardOutput.ReadToEndAsync();
                    var error = child.StandardError.ReadToEndAsync();
                    using (var input = child.StandardInput)
                    {
                        if (code != null) input.Write(code + "\n");
                    }
                    while (!child.WaitForExit(80))
                    {
                        cancel.ThrowIfCancellationRequested();
                        if (timer.ElapsedMilliseconds >= timeoutMs) throw new TimeoutException();
                    }
                    cancel.ThrowIfCancellationRequested();
                    if (!Task.WaitAll(new Task[] { output, error }, 2000)) throw new TimeoutException();
                    return new Reply { ExitCode = child.ExitCode, Output = output.Result.Trim(),
                                       Error = error.Result.Trim() };
                }
                finally
                {
                    // Only stop this command. The shared server and other devices stay connected.
                    if (!child.HasExited)
                    {
                        try { child.Kill(); }
                        catch (InvalidOperationException) { }
                    }
                }
            }
        }

        public AdbDevice[] Devices(CancellationToken cancel)
        {
            var reply = Run("devices -l", null, cancel);
            if (reply.ExitCode != 0) throw new IOException(Ui.ReadError);
            return AdbDevice.Parse(reply.Output);
        }

        public string ConnectFromPhone(string ip, string port, string service, CancellationToken cancel)
        {
            // The same ADB transport may already be present under its mDNS name.
            string alias = service + "._adb-tls-connect._tcp";
            if (Devices(cancel).Any(d => d.Online && (d.Serial == ip + ":" + port ||
                 (service != "-" && d.Serial.TrimEnd('.') == alias)))) return "ONLINE";
            bool needsPairing;
            string error = Execute(Operation.Connect, ip, port, null, cancel, out needsPairing);
            return error == null ? "OK" : needsPairing ? "PAIR" : "FAILED";
        }

        public string Disconnect(string serial, string transportId, CancellationToken cancel)
        {
            if (!AdbDevice.IsNetworkTarget(serial)) throw new ArgumentException(Ui.BadTarget);
            var current = Devices(cancel).FirstOrDefault(d => d.Serial == serial);
            if (current == null) return null;
            if (!current.CanDisconnect || (!string.IsNullOrEmpty(transportId) && current.TransportId != transportId))
                return Ui.DeviceChanged;
            var reply = Run("disconnect " + serial, null, cancel);
            for (int i = 0; i < 3; ++i)
            {
                if (i != 0 && cancel.WaitHandle.WaitOne(200)) cancel.ThrowIfCancellationRequested();
                if (!Devices(cancel).Any(d => d.Serial == serial)) return null;
            }
            return reply.ExitCode == 0 && reply.Has("disconnected ")
                ? Ui.DeviceReconnected
                : Ui.DeviceDisconnectFailed;
        }

        // Return a user-facing error, or null on success. Never echo the pairing code.
        public string Execute(Operation action, string ip, string port, string code, CancellationToken cancel)
        {
            bool needsPairing;
            return Execute(action, ip, port, code, cancel, out needsPairing);
        }

        private string Execute(Operation action, string ip, string port, string code, CancellationToken cancel, out bool needsPairing)
        {
            needsPairing = false;
            ip = Input.Ip(ip);
            port = Input.Port(port);
            if (ip == null || port == null) throw new ArgumentException(Ui.BadAddress);
            string target = ip + ":" + port;
            if (action == Operation.Pair)
            {
                if (!Input.IsCode(code)) throw new ArgumentException(Ui.InvalidCode);
                var pair = Run("pair " + target, code, cancel);
                if (pair.ExitCode == 0 && pair.Has("Successfully paired to ")) return null;
                return Ui.PairFailed;
            }
            if (action == Operation.Disconnect)
                return Disconnect(target, null, cancel);

            var connected = Run("connect " + target, null, cancel);
            needsPairing = connected.Has("authenticate") || connected.Has("unauthorized");
            if (needsPairing) return Ui.NeedsPairing;
            if (connected.ExitCode != 0 || !connected.Has("connected to " + target))
            {
                if (connected.Has("daemon") && connected.Has("failed to start"))
                    return Ui.AdbStartFailed;
                return Ui.ConnectFailed;
            }

            // The transport may briefly appear offline while the phone finishes authorizing.
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (attempt != 0 && cancel.WaitHandle.WaitOne(450))
                    cancel.ThrowIfCancellationRequested();
                var state = Run("-s " + target + " get-state", null, cancel);
                if (state.ExitCode == 0 && state.Output == "device") return null;
                needsPairing = state.Has("unauthorized") || state.Has("authenticate");
                if (needsPairing) return Ui.NeedsPairing;
            }
            return Ui.PhoneOffline;
        }

    }
}
