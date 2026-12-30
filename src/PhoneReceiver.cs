using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WirelessAdb
{
    // Both reception modes use the same one-shot TCP exchange and ADB authorization.
    internal sealed class PhoneReceiver : IDisposable
    {
        internal const string All = "*";
        internal const int ServicePort = 39271;
        private readonly IPAddress local, phone;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly Func<string, string, string, CancellationToken, string> connect;
        private readonly Action<string, string, string> notify;

        public static bool PrivateAddress(IPAddress ip)
        {
            if (ip == null || ip.AddressFamily != AddressFamily.InterNetwork) return false;
            var b = ip.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
        }

        public static IPAddress LocalAddress(string input)
        {
            string address = Input.Ip(input);
            if (address == null) return null;
            IPAddress peer = IPAddress.Parse(address);
            if (!PrivateAddress(peer)) return null;
            var networks = LanNetwork.Available(false);
            if (networks.Any(n => n.Address.Equals(peer))) return null;
            return networks.Where(n => n.Accepts(peer)).Select(n => n.Address).FirstOrDefault();
        }

        public PhoneReceiver(string ip, Func<string, string, string, CancellationToken, string> onConnect,
                             Action<string, string, string> onResult)
        {
            if (ip != All)
            {
                local = LocalAddress(ip);
                if (local == null) throw new ArgumentException(Ui.SameNetwork);
                phone = IPAddress.Parse(Input.Ip(ip));
            }
            connect = onConnect;
            notify = onResult;
            Task.Run((Action)Listen);
        }

        public string ComputerIp { get { return local == null ? LanNetwork.DisplayAddresses() : local.ToString(); } }

        internal static string ReadRequest(Stream stream, Func<string,string,CancellationToken,string> handle,
                                            CancellationToken cancel, out string port)
        {
            port = null;
            var watch = Stopwatch.StartNew();
            var text = new StringBuilder();
            while (text.Length < 80 && watch.ElapsedMilliseconds < 2200)
            {
                cancel.ThrowIfCancellationRequested();
                int next = stream.ReadByte();
                if (next == '\n')
                {
                    var m = Regex.Match(text.ToString(), @"\AWADB1 ([1-9][0-9]{3,4}) ([a-zA-Z0-9_-]{1,63})\z");
                    if (!m.Success) return "INVALID";
                    var value = Input.Port(m.Groups[1].Value);
                    if (value == null || int.Parse(value) < 1024 || value == "5037") return "INVALID";
                    port = value;
                    return handle(value, m.Groups[2].Value, cancel);
                }
                if (next < 32 || next > 126) break;
                text.Append((char)next);
            }
            return "INVALID";
        }

        private void Listen()
        {
            var cancel = lifetime.Token;
            try
            {
                if (phone == null)
                {
                    LanDiscovery.Run(cancel, Exchange);
                    return;
                }
                while (!cancel.IsCancellationRequested)
                {
                    Exchange(local, phone);
                    if (cancel.WaitHandle.WaitOne(1750)) break;
                }
            }
            catch (System.Net.NetworkInformation.NetworkInformationException) { }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            catch (SocketException) { }
            finally
            {
                if (!cancel.IsCancellationRequested) notify(null, null, "STOPPED");
            }
        }

        private void Exchange(IPAddress source, IPAddress peer)
        {
            var cancel = lifetime.Token;
            if (cancel.IsCancellationRequested) return;
            try
            {
                using (var client = new TcpClient(new IPEndPoint(source, 0)))
                using (cancel.Register(client.Close))
                {
                    var ar = client.BeginConnect(peer, ServicePort, null, null);
                    using (var wait = ar.AsyncWaitHandle)
                    {
                        if (!wait.WaitOne(1200)) return;
                        client.EndConnect(ar);
                    }
                    client.ReceiveTimeout = 2000;
                    client.SendTimeout = 1500;
                    var stream = client.GetStream();
                    string port;
                    string target = ((IPEndPoint)client.Client.RemoteEndPoint).Address.ToString();
                    string result = ReadRequest(stream, (p, name, ct) => connect(target, p, name, ct), cancel, out port);
                    if (port != null && !cancel.IsCancellationRequested)
                    {
                        notify(target, port, result);
                        var reply = Encoding.ASCII.GetBytes("WADB1 " + result + "\n");
                        stream.Write(reply, 0, reply.Length);
                    }
                }
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            catch (OperationCanceledException) { }
            catch (SocketException e)
            {
                if (phone != null && e.SocketErrorCode == SocketError.AddressNotAvailable) throw;
            }
        }

        public void Dispose()
        {
            lifetime.Cancel();
        }
    }
}
