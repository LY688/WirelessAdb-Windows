using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WirelessAdb
{
    // One discovery request per local network. We never enumerate remote hosts.
    internal sealed class LanNetwork
    {
        public readonly IPAddress Address, Broadcast;
        public readonly string Label;
        private readonly byte[] mask, network;
        public int Specificity { get { return mask.Sum(b => (int)b); } }

        internal LanNetwork(IPAddress address, IPAddress subnetMask, string label)
        {
            Address = address;
            Label = label;
            mask = subnetMask.GetAddressBytes();
            var bytes = address.GetAddressBytes();
            network = new byte[4];
            for (int i = 0; i < 4; ++i)
            {
                network[i] = (byte)(bytes[i] & mask[i]);
                bytes[i] = (byte)(bytes[i] | ~mask[i]);
            }
            Broadcast = new IPAddress(bytes);
        }

        public bool Accepts(IPAddress peer)
        {
            if (!PhoneReceiver.PrivateAddress(peer) || Address.Equals(peer) || Broadcast.Equals(peer)) return false;
            var b = peer.GetAddressBytes();
            for (int i = 0; i < 4; ++i)
                if ((b[i] & mask[i]) != network[i]) return false;
            return !b.SequenceEqual(network);
        }

        public static LanNetwork[] Available(bool discovery)
        {
            var networks = new List<LanNetwork>();
            foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (card.OperationalStatus != OperationalStatus.Up ||
                    card.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    card.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                var properties = card.GetIPProperties();
                bool wifi = card.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                if (discovery && !wifi && properties.GatewayAddresses.Count == 0 &&
                    (card.Description.IndexOf("virtual", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     card.Description.IndexOf("VMware", StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                foreach (var item in properties.UnicastAddresses)
                {
                    if (!PhoneReceiver.PrivateAddress(item.Address) || item.IPv4Mask == null ||
                        item.IPv4Mask.GetAddressBytes()[0] == 0) continue;
                    string label = AdapterLabel(card.NetworkInterfaceType, properties.GatewayAddresses.Count > 0, card.Name);
                    var lan = new LanNetwork(item.Address, item.IPv4Mask, label);
                    if (lan.Broadcast.Equals(lan.Address) || !PhoneReceiver.PrivateAddress(lan.Broadcast)) continue;
                    networks.Add(lan);
                }
            }
            return networks.OrderByDescending(n => n.Specificity).ToArray();
        }

        internal static string AdapterLabel(NetworkInterfaceType type, bool hasGateway, string name)
        {
            if (type == NetworkInterfaceType.Wireless80211 && !hasGateway) return Ui.Hotspot;
            if (type == NetworkInterfaceType.Ethernet || type == NetworkInterfaceType.GigabitEthernet)
                return Ui.Ethernet;
            return type == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : name;
        }

        public static string DisplayAddresses()
        {
            var networks = Available(true);
            return networks.Length == 0 ? Ui.WaitingForNetwork :
                string.Join("\n", networks.Select(n => n.Address + "   ·   " + n.Label));
        }
    }

    internal static class LanDiscovery
    {
        internal const int Port = 39272;
        private const int Interval = 1800;

        internal static bool ValidOffer(LanNetwork lan, IPEndPoint from, string nonce, byte[] data)
        {
            return from.Port == Port && lan.Accepts(from.Address) && data.Length == 44 &&
                   Encoding.ASCII.GetString(data) == "WADB2 OFFER " + nonce;
        }

        public static void Run(CancellationToken cancel, Action<IPAddress, IPAddress> contact)
        {
            var active = new Dictionary<IPAddress, Task>();
            var sockets = new Dictionary<Socket, LanNetwork>();
            try
            {
                while (!cancel.IsCancellationRequested)
                {
                    var clock = Stopwatch.StartNew();
                    var networks = LanNetwork.Available(true);
                    string nonce = Guid.NewGuid().ToString("N");
                    byte[] message = Encoding.ASCII.GetBytes("WADB2 DISCOVER " + nonce);
                    foreach (var lan in networks)
                    {
                        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                        try
                        {
                            socket.EnableBroadcast = true;
                            socket.Bind(new IPEndPoint(lan.Address, 0));
                            socket.SendTo(message, new IPEndPoint(lan.Broadcast, Port));
                            sockets.Add(socket, lan);
                        }
                        catch (SocketException) { socket.Dispose(); }
                    }

                    foreach (var done in active.Where(p => p.Value.IsCompleted).Select(p => p.Key).ToArray())
                        active.Remove(done);
                    // A valid UDP reply only invites a TCP handshake. The subsequent
                    // TCP peer supplies the port, never the target IP or a command.
                    int offers = 0;
                    var packet = new byte[128];
                    while (clock.ElapsedMilliseconds < Interval && sockets.Count != 0 && offers < 32)
                    {
                        if (cancel.IsCancellationRequested) return;
                        var ready = sockets.Keys.ToList();
                        Socket.Select(ready, null, null, 120000);
                        foreach (var socket in ready)
                        {
                            EndPoint sender = new IPEndPoint(IPAddress.Any, 0);
                            int size;
                            try { size = socket.ReceiveFrom(packet, ref sender); }
                            catch (SocketException) { continue; }
                            offers++;
                            var lan = sockets[socket];
                            var peer = (IPEndPoint)sender;
                            if (size != 44 || !ValidOffer(lan, peer, nonce, packet.Take(size).ToArray()) ||
                                networks.Any(n => n.Address.Equals(peer.Address)) ||
                                active.Count >= 8 || active.ContainsKey(peer.Address)) continue;
                            active.Add(peer.Address, Task.Run(() => contact(lan.Address, peer.Address), cancel));
                        }
                    }
                    foreach (var socket in sockets.Keys) socket.Dispose();
                    sockets.Clear();
                    int remaining = Interval - (int)clock.ElapsedMilliseconds;
                    if (remaining > 0 && cancel.WaitHandle.WaitOne(remaining)) break;
                }
            }
            finally
            {
                foreach (var socket in sockets.Keys) socket.Dispose();
            }
        }
    }
}
