using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WirelessAdb
{
    internal static class Checks
    {
        private static string build, fake, listFile, previews;
        private static bool chinese;
        private static int total;
        private static bool native;
        private static readonly CancellationToken Never = CancellationToken.None;

        private static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("FAILED: " + name);
            ++total;
            Console.WriteLine("OK " + name);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                build = args[0];
                if (args.Length == 3 && (args[1] == "--phone" || args[1] == "--discover"))
                    return CheckPhone(args[2], args[1] == "--discover");
                native = args.Length > 1 && args[1] == "--window";
                fake = Path.Combine(build, "FakeAdb.exe");
                listFile = Path.Combine(build, "fake-" + Guid.NewGuid().ToString("N") + ".txt");
                Environment.SetEnvironmentVariable("WIRELESS_ADB_FAKE_LIST", listFile);
                Check(Input.Ip(" 192.168.001.010 ") == "192.168.1.10", "canonical IPv4");
                Check(new[] {"a", "127.1", "-1.2.3.4", "1.2.3.256", "1.2.3.4:5555",
                    "1.2.3.4 & exit", "1.2.3.4 extra"}.All(x => Input.Ip(x) == null), "reject malformed IPv4");
                Check(Input.Port("1") == "1" && Input.Port("65535") == "65535" &&
                    new[] { "0", "-1", "65536", "cmd", "80;echo", "5 5" }.All(x => Input.Port(x) == null),
                    "TCP port validation");
                Check(Input.IsCode("002233") && !Input.IsCode("12345") && !Input.IsCode("12345a"), "pair code format");
                CheckBundle();
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                foreach (var language in new[] { "zh-TW", "de-DE" })
                {
                    Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                    Check(Ui.AppTitle == (language == "zh-TW" ? "无线调试" : "Wireless Debugging"),
                          language + " language fallback");
                }
                foreach (var language in new[] { "zh-CN", "en-US" })
                {
                    Console.WriteLine("Testing " + language);
                    chinese = language == "zh-CN";
                    CultureInfo.DefaultThreadCurrentUICulture = Thread.CurrentThread.CurrentUICulture =
                        CultureInfo.GetCultureInfo(language);
                    previews = Path.Combine(build, native ? "window" : "preview", language);
                    Directory.CreateDirectory(previews);
                    File.WriteAllText(listFile, "");
                    CheckAdb();
                    CheckDevices();
                    CheckRequests();
                    CheckDiscovery();
                    CheckScreen();
                }
                app.Shutdown();
                Console.WriteLine("PASS " + total);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        private static int CheckPhone(string target, bool discover)
        {
            var files = new LocalFiles(Path.Combine(build, "portable test"));
            var adb = new AdbClient(files.PrepareAdb());
            using (var finished = new ManualResetEvent(false))
            using (var receiver = new PhoneReceiver(discover ? PhoneReceiver.All : target, (peer, port, instance, token) =>
                   peer == target ? adb.ConnectFromPhone(peer, port, instance, token) : "DENIED",
                   (peer, port, result) => { Console.WriteLine("Mobile request " + result); if (peer == target) finished.Set(); }))
            {
                Console.WriteLine("Waiting on chosen LAN interface " + receiver.ComputerIp);
                if (!finished.WaitOne(18000)) return 2;
                Thread.Sleep(400);
            }
            return 0;
        }

        private static void CheckDiscovery()
        {
            Check(LanNetwork.AdapterLabel(NetworkInterfaceType.Wireless80211, false, "test") == (chinese ? "电脑热点" : "PC hotspot") &&
                  LanNetwork.AdapterLabel(NetworkInterfaceType.Ethernet, true, "test") == (chinese ? "以太网" : "Ethernet"),
                  "localized adapter names");
            var lan = new LanNetwork(IPAddress.Parse("10.20.30.1"), IPAddress.Parse("255.255.255.0"), "Hotspot");
            Check(lan.Broadcast.ToString() == "10.20.30.255", "broadcast stays on local subnet");
            var nonce = Guid.NewGuid().ToString("N");
            var offer = System.Text.Encoding.ASCII.GetBytes("WADB2 OFFER " + nonce);
            Func<string, int, bool> allowed = (ip, port) => LanDiscovery.ValidOffer(lan, new IPEndPoint(IPAddress.Parse(ip),port), nonce,offer);
            Check(allowed("10.20.30.11",39272) && allowed("10.20.30.12",39272), "accept multiple phones without configured IP");
            Check(!allowed("10.20.30.11",39273) &&
                  new[]{"10.20.30.0","10.20.30.1","10.20.30.255","10.20.31.2","8.8.8.8","127.0.0.1"}
                  .All(s => !allowed(s,39272)), "reject unexpected source port, local and off-subnet offers");
            var endpoint = new IPEndPoint(IPAddress.Parse("10.20.30.12"),39272);
            Check(!LanDiscovery.ValidOffer(lan,endpoint,Guid.NewGuid().ToString("N"),offer) &&
                !LanDiscovery.ValidOffer(lan,endpoint,nonce,offer.Take(43).ToArray()), "reject stale or truncated offers");
            var data = new LocalFiles(Path.Combine(build,"preference-" + Guid.NewGuid().ToString("N")));
            var pref = data.ReceiverPreference();
            Check(pref.ReadReceiver() == null && pref.SaveIp("192.168.1.20") && pref.ReadReceiver() == PhoneReceiver.All,
                  "new default on legacy enabled settings without enabling stopped receivers");
            Check(pref.SaveReceiver("192.168.1.20") && pref.ReadReceiver() == "192.168.1.20", "remember deliberate single-phone restriction");
            Check(pref.SaveReceiver(PhoneReceiver.All) && pref.ReadReceiver() == PhoneReceiver.All && data.ReadIp() == null,
                  "allow-all setting stored separately from manual connection IP");
            Check(pref.Clear() && pref.ReadReceiver() == null, "turning receiver off clears auto-start");
        }

        private static void CheckRequests()
        {
            var adb = new AdbClient(fake);
            int called = 0;
            Func<string, string> run = request =>
            {
                string port;
                using (var memory = new MemoryStream(System.Text.Encoding.ASCII.GetBytes(request)))
                    return PhoneReceiver.ReadRequest(memory, (p, name, ct) => {
                        called++;
                        return adb.ConnectFromPhone("192.168.0.42", p, name, ct);
                    }, Never, out port);
            };
            Check(PhoneReceiver.LocalAddress("127.0.0.1") == null && PhoneReceiver.LocalAddress("8.8.8.8") == null,
                  "reject loopback and public IP");
            Check(new[]{"", "WADB1 80 -\n", "WADB1 5037 -\n", "WADB1 65536 -\n", "WADB1 1234 host command\n",
                 "WADB1 1234 ;cmd\n", "WADB1 12345 -", "WADB1 12345 " + new string('a', 100) + "\n"}
                 .All(s => run(s) == "INVALID") && called == 0, "reject malformed data before ADB");
            Check(run("WADB1 37000 -\n") == "OK" && adb.Devices(Never).Single().Serial == "192.168.0.42:37000",
                  "phone-initiated ADB connect to configured peer only");
            Check(run("WADB1 37000 -\n") == "ONLINE", "phone retry detects active transport");
            File.WriteAllText(listFile, SampleRows[2]);
            Check(run("WADB1 37000 adb-TEST-G1t7F\n") == "ONLINE" && adb.Devices(Never).Length == 1,
                "mDNS match prevents duplicate transport");
            Check(run("WADB1 37002 -\n") == "FAILED", "phone sees failed connection");
            Check(run("WADB1 37006 -\n") == "PAIR", "phone sees missing authorization");
            File.WriteAllText(listFile, "");
        }

        private static readonly string[] SampleRows = {
            "192.168.0.42:37000    device product:p model:Pixel_8 device:x transport_id:7",
            "192.168.0.42:37001\tdevice model:Pixel_8 transport_id:8",
            "adb-TEST-G1t7F._adb-tls-connect._tcp. device model:Galaxy_S23 transport_id:9",
            "192.168.0.44:37003 offline transport_id:12",
            "LF0981ABC  device usb:2-1 model:OnePlus_12 transport_id:11",
            "emulator-5554 device model:sdk_gphone64_x86_64 transport_id:4",
            "192.168.0.45:37006 unauthorized transport_id:15"
        };

        private static void CheckDevices()
        {
            var adb = new AdbClient(fake);
            File.WriteAllLines(listFile, SampleRows);
            var devices = adb.Devices(Never);
            Check(devices.Length == 7 && devices.Count(d => d.Online) == 5 && devices.Count(d => d.CanDisconnect) == 5,
                "wireless, USB and emulator counts");
            Check(devices[0].Model == "Pixel 8" && devices[0].TransportId == "7" &&
                devices.Any(d => d.Status == (chinese ? "离线" : "Offline")) &&
                devices.Any(d => d.Status == (chinese ? "未授权" : "Unauthorized")), "parse model and states");
            Check(devices.Any(d => d.Type == (chinese ? "模拟器" : "Emulator")) &&
                  devices.Any(d => d.Model == (chinese ? "无线设备" : "Wireless device")),
                  "localized device types and missing model names");
            Check(!AdbDevice.IsNetworkTarget(" ") && !AdbDevice.IsNetworkTarget("") &&
                  !AdbDevice.IsNetworkTarget("192.168.0.1:1 192.168.0.2:2") && !AdbDevice.IsNetworkTarget("emulator-5554") &&
                  !AdbDevice.IsNetworkTarget("192.168.0.1:0") && AdbDevice.IsNetworkTarget("[fd00::5]:5555"),
                  "reject broad or unsafe disconnect targets");
            Check(adb.Disconnect(devices[0].Serial, "999", Never) != null &&
                File.ReadAllLines(listFile).SequenceEqual(SampleRows), "stale transport cannot disconnect a replacement device");
            Check(adb.Disconnect(devices[2].Serial, "9", Never) == null &&
                File.ReadAllLines(listFile).SequenceEqual(SampleRows.Where((row,i) => i != 2)), "precise mDNS disconnect");
            File.WriteAllText(listFile, "192.168.0.42:37007 device model:Test_Phone transport_id:21");
            Check(adb.Disconnect("192.168.0.42:37007", "21", Never) != null, "verify removal despite success reply");
            File.WriteAllText(listFile, "");
            Check(adb.Devices(Never).Length == 0, "empty list");
        }

        private static void CheckBundle()
        {
            var files = new LocalFiles(Path.Combine(build, "portable test"));
            string path = files.PrepareAdb();
            var info = new ProcessStartInfo(path, "version") { WorkingDirectory = Path.GetDirectoryName(path),
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            info.EnvironmentVariables["PATH"] = Environment.SystemDirectory;
            using (var child = Process.Start(info))
            {
                Check(child.WaitForExit(5000) && child.ExitCode == 0 && child.StandardOutput.ReadToEnd().Contains("35.0.2"),
                    "embedded adb version with clean PATH");
            }
            var modified = File.GetLastWriteTimeUtc(path);
            Check(files.PrepareAdb() == path && File.GetLastWriteTimeUtc(path) == modified, "reuse installed tools");
            string props = Path.Combine(Path.GetDirectoryName(path), "source.properties");
            File.WriteAllBytes(props, new byte[new FileInfo(props).Length]);
            files.PrepareAdb();
            Check(File.ReadAllText(props).Contains("35.0.2"), "restore damaged file of identical size");
        }

        private static void CheckAdb()
        {
            var adb = new AdbClient(fake);
            string ip = "192.168.0.42";
            Check(adb.Execute(Operation.Connect, ip, "37000", null, Never) == null, "connect and verify online");
            Check(adb.Execute(Operation.Connect, ip, "37001", null, Never) == null, "already connected");
            Check(adb.Execute(Operation.Connect, ip, "37002", null, Never) != null, "failure despite exit code 0");
            Check(adb.Execute(Operation.Connect, ip, "37003", null, Never).Contains(chinese ? "离线" : "offline"), "offline detection");
            Check(adb.Execute(Operation.Connect, ip, "37006", null, Never).Contains(chinese ? "授权" : "Authorize"), "unauthorized detection");
            Check(adb.Execute(Operation.Pair, ip, "37000", "001234", Never) == null, "pair code via stdin");
            Check(adb.Execute(Operation.Pair, ip, "37005", "111111", Never).Contains(chinese ? "配对失败" : "Pairing failed"), "pairing failure");
            Check(adb.Execute(Operation.Disconnect, ip, "37000", null, Never) == null, "disconnect exact device");
            bool timeout = false;
            try { new AdbClient(fake, 300).Execute(Operation.Connect, ip, "37004", null, Never); }
            catch (TimeoutException) { timeout = true; }
            Check(timeout, "client timeout");
            bool cancelled = false;
            using (var cts = new CancellationTokenSource(300))
            {
                try { adb.Execute(Operation.Pair, ip, "37004", "001234", cts.Token); }
                catch (OperationCanceledException) { cancelled = true; }
            }
            Check(cancelled, "cancel a running operation");
        }

        private static void StartWindow(Window window)
        {
            if (!native) return;
            window.ShowInTaskbar = false;
            window.Opacity = 0;
            window.Show();
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
        }

        private static void Draw(Window window, string file)
        {
            var page = (FrameworkElement)window.Content;
            // Keep local adapter names and addresses out of shareable previews.
            if (file == "first" || file.StartsWith("receiver", StringComparison.Ordinal))
                ((TextBlock)window.FindName("ComputerIp")).Text = file == "receiver-one" ? "192.168.0.2" :
                    "192.168.0.2   ·   " + Ui.Ethernet + "\n10.20.30.1   ·   " + Ui.Hotspot;
            if (!native)
            {
                double availableWidth = page.MaxWidth + 50;
                page.Measure(new Size(availableWidth, double.PositiveInfinity));
                page.Arrange(new Rect(0, 0, availableWidth, page.DesiredSize.Height));
            }
            page.UpdateLayout();
            int height = (int)Math.Ceiling(page.ActualHeight + page.Margin.Top + page.Margin.Bottom);
            int width = (int)Math.Ceiling(page.ActualWidth + page.Margin.Left + page.Margin.Right);
            Check(page.ActualWidth <= page.MaxWidth + 1 && page.ActualWidth >= 340 && height < 480, file + " layout " + width + "x" + height);
            var render = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            var scene = new DrawingVisual();
            using (var ctx = scene.RenderOpen())
            {
                ctx.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
                ctx.DrawRectangle(new VisualBrush(page), null,
                    new Rect(page.Margin.Left, page.Margin.Top, page.ActualWidth, page.ActualHeight));
            }
            render.Render(scene);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(render));
            using (var output = File.Create(Path.Combine(previews, file + ".png"))) png.Save(output);
            if (native) return;
            // Exercise the same controls with only 340 DIPs available for content.
            page.Measure(new Size(390, double.PositiveInfinity));
            page.Arrange(new Rect(0, 0, 390, page.DesiredSize.Height));
            page.UpdateLayout();
            CheckLayout(page);
        }

        private static void CheckLayout(DependencyObject visual)
        {
            var element = visual as FrameworkElement;
            if (element != null && element.Visibility != Visibility.Visible) return;
            var text = visual as TextBlock;
            if (text != null && text.TextTrimming == TextTrimming.None && !string.IsNullOrEmpty(text.Text))
            {
                if (!chinese && text.Text.Any(c => c >= '\u4e00' && c <= '\u9fff'))
                    throw new Exception("Unexpected Chinese text in English UI: " + text.Text);
                if (System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(text) != null)
                    throw new Exception("Clipped text: " + text.Text);
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
                CheckLayout(VisualTreeHelper.GetChild(visual, i));
        }

        private static void Click(Window window, TextBox enterIn = null)
        {
            var button = (Button)window.FindName("ActionButton");
            if (enterIn == null) button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else
            {
                var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(enterIn),
                                           Environment.TickCount, Key.Enter);
                key.RoutedEvent = Keyboard.PreviewKeyDownEvent;
                enterIn.RaiseEvent(key);
                Check(key.Handled, "Enter handled by " + enterIn.Name);
            }
            WaitReady(window);
        }

        private static void WaitReady(Window window)
        {
            var fields = (FrameworkElement)window.FindName("Fields");
            var refresh = (Button)window.FindName("Refresh");
            var watch = Stopwatch.StartNew();
            while ((!fields.IsEnabled || !refresh.IsEnabled) && watch.ElapsedMilliseconds < 5000)
            {
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(delegate { }));
                Thread.Sleep(10);
            }
            if (!fields.IsEnabled || !refresh.IsEnabled) throw new TimeoutException("UI did not finish");
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(delegate { }));
        }

        private static Button RowButton(DependencyObject parent)
        {
            var button = parent as Button;
            if (button != null) return button;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); ++i)
            {
                var child = RowButton(VisualTreeHelper.GetChild(parent,i));
                if (child != null) return child;
            }
            return null;
        }

        private static void CheckListTab(Window window)
        {
            var rows = (ItemsControl)window.FindName("DeviceRows");
            var refresh = (Button)window.FindName("Refresh");
            var badge = (TextBlock)window.FindName("Badge");
            var deviceTab = (RadioButton)window.FindName("DevicesTab");
            deviceTab.IsChecked = true;
            WaitReady(window);
            Check(rows.Items.Count == 0 && badge.Text == "0", "empty list after main disconnect");
            Draw(window, "empty");
            File.WriteAllLines(listFile, SampleRows);
            refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitReady(window);
            Check(rows.Items.Count == 7 && badge.Text == "5", "refresh imports externally connected devices");
            Draw(window, "devices");
            var usb = RowButton(rows.ItemContainerGenerator.ContainerFromIndex(5));
            Check(usb != null && !usb.IsEnabled && usb.Visibility == Visibility.Collapsed, "USB has no disconnect action");
            var button = RowButton(rows.ItemContainerGenerator.ContainerFromIndex(1));
            Check(button != null && button.IsEnabled && ((AdbDevice)button.DataContext).Serial == "192.168.0.42:37001",
                  "same-model rows identify the exact port");
            Check((string)button.Content == (chinese ? "断开" : "Disconnect") &&
                  AutomationProperties.GetName(button) == button.Content + " 192.168.0.42:37001",
                  "localized disconnect button and precise accessible name");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitReady(window);
            Check(File.ReadAllLines(listFile).SequenceEqual(SampleRows.Where((s,i) => i != 1)), "clicked target alone is removed");
            Check(rows.Items.Count == 6 && badge.Text == "4" && ((TextBlock)window.FindName("DeviceStatus")).Text.Contains(chinese ? "已断开" : "Disconnected"),
                  "refresh after individual disconnect");
            Draw(window, "removed");
            ((RadioButton)window.FindName("ConnectTab")).IsChecked = true;
            if (native) Check(((TextBox)window.FindName("Port")).IsKeyboardFocused, "return to port after list tab");
        }

        private static void CheckScreen()
        {

            string dir = Path.Combine(build, "settings-" + Guid.NewGuid().ToString("N"));
            var files = new LocalFiles(dir);
            Func<AdbClient> open = () => new AdbClient(fake);
            var window = new PhoneWindow(files, open).View;
            Check(window.Title == (chinese ? "无线调试" : "Wireless Debugging"), "Windows title");
            var status = (TextBlock)window.FindName("Status");
            var ip = (TextBox)window.FindName("Ip");
            var port = (TextBox)window.FindName("Port");
            var pairing = (RadioButton)window.FindName("PairTab");
            var pairPort = (TextBox)window.FindName("PairPort");
            var code = (TextBox)window.FindName("Code");
            StartWindow(window);
            Check(((RadioButton)window.FindName("ReceiveTab")).IsChecked == true &&
                  ((FrameworkElement)window.FindName("ReceivePanel")).Visibility == Visibility.Visible,
                  "first launch shows the receiver tab");
            Draw(window, "first");
            var tabs = (Panel)((RadioButton)window.FindName("ConnectTab")).Parent;
            Check(tabs.Children.Cast<FrameworkElement>().Select(t => t.Name).SequenceEqual(
                  new[] { "ReceiveTab", "ConnectTab", "PairTab", "DevicesTab" }), "receiver first and device list last");
            Check(tabs.Children.Cast<FrameworkElement>().Select(t => AutomationProperties.GetName(t))
                  .SequenceEqual(chinese ? new[] { "接收连接", "手动连接", "设备配对", "设备列表" } :
                       new[] { "Receive", "Connect", "Pair", "Devices" }), "tab names match visible navigation");
            ((RadioButton)window.FindName("ReceiveTab")).IsChecked = true;
            var allowed = (TextBox)window.FindName("AllowedIp");
            var all = (CheckBox)window.FindName("AllowAllIp");
            Check(all.IsChecked == true && !allowed.IsEnabled && allowed.Text == "", "allow all is checked without an IP by default");
            Check((string)all.Content == (chinese ? "允许所有 IP" : "Allow all IPs") &&
                  (string)((Button)window.FindName("ReceiveButton")).Content == (chinese ? "启用接收" : "Start receiving") &&
                  ((TextBlock)window.FindName("ReceiveStatus")).Text.Contains(chinese ? "连接电脑" : "Connect to PC"),
                  "localized receiver controls and guidance");
            Check(AutomationProperties.GetName(ip) == (chinese ? "手机 IP 地址" : "Phone IP address") &&
                  AutomationProperties.GetName(port) == (chinese ? "连接端口" : "Connection port") &&
                  AutomationProperties.GetName(pairPort) == (chinese ? "配对端口" : "Pairing port") &&
                  AutomationProperties.GetName(code) == (chinese ? "配对码" : "Pairing code") &&
                  AutomationProperties.GetName(all) == (string)all.Content, "localized accessible names");
            Draw(window, "receiver");
            all.IsChecked = false;
            Check(allowed.IsEnabled, "uncheck to manually specify IP");
            Check(Ui.StopReceiving == (chinese ? "停止接收" : "Stop receiving") &&
                  Ui.Receiving(true, true).Contains(chinese ? "连接电脑" : "Connect to PC") &&
                  Ui.Receiving(false, false).Contains(chinese ? "未能保存" : "save this setting"),
                  "localized active receiver states");
            allowed.Text = "192.168.0.42";
            Draw(window, "receiver-one");
            all.IsChecked = true;
            Check(!allowed.IsEnabled && allowed.Text == "", "allow all ignores previous input");
            all.IsChecked = false;
            Check(allowed.IsEnabled && allowed.Text == "192.168.0.42", "restore typed address on uncheck");
            ((RadioButton)window.FindName("ConnectTab")).IsChecked = true;
            if (native) Check(ip.IsKeyboardFocused, "manual tab focuses IP when not yet saved");
            Click(window);
            Check(status.Text.Contains("IPv4"), "empty IP validation in UI");
            ip.Text = "192.168.0.42";
            if (native)
            {
                Click(window, ip);
                Check(port.IsKeyboardFocused, "Enter after IP goes to port");
            }
            port.Text = "65536";
            Click(window);
            Check(status.Text.Contains("65535") && status.Text.Contains(chinese ? "连接端口" : "connection port"),
                  "port validation in UI");
            port.Clear();
            pairing.IsChecked = true;
            Draw(window, "pair");
            if (native) Check(pairPort.IsKeyboardFocused && code.TranslatePoint(new Point(code.ActualWidth, 0),
                window).X < window.ActualWidth, "pairing fields fit inside the window");
            Click(window);
            Check(status.Text.Contains(chinese ? "配对端口" : "pairing port"), "pairing port validation in UI");
            pairPort.Text = "37000";
            Click(window);
            Check(status.Text.Contains(chinese ? "配对码" : "pairing code"), "pairing code validation in UI");
            code.Text = "001234";
            Click(window, native ? code : null);
            Check(status.Text.Contains(chinese ? "配对成功" : "Paired successfully") && pairing.IsChecked == false &&
                code.Text == "" && pairPort.Text == "" && port.Text == "", "pair, clear secrets, return to connect");
            if (native) Check(port.IsKeyboardFocused, "focus after pairing");
            port.Text = "37000";
            Click(window);
            Check(status.Text.Contains(chinese ? "已连接" : "Connected"), "successful UI connection");
            Check(((TextBlock)window.FindName("Badge")).Text == "1", "badge reflects successful connection");
            Draw(window, "connected");
            Click(window);
            Check(status.Text.Contains(chinese ? "已断开" : "Disconnected"), "disconnect button");
            CheckListTab(window);
            ((RadioButton)window.FindName("ReceiveTab")).IsChecked = true;
            allowed.Text = "127.0.0.1";
            ((Button)window.FindName("ReceiveButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(((TextBlock)window.FindName("ReceiveStatus")).Text.Contains(chinese ? "局域网" : "local network") &&
                  files.ReceiverPreference().ReadIp() == null, "invalid address cannot start or persist receiver");
            ((RadioButton)window.FindName("ConnectTab")).IsChecked = true;
            ip.Text = "192.168.0.43";
            window.Close();
            Check(Directory.GetFiles(dir).Length == 1 && File.ReadAllText(Path.Combine(dir, "phone-ip.txt")) == "192.168.0.43",
                  "only IP is persisted on close");
            var reopen = new PhoneWindow(files, open).View;
            StartWindow(reopen);
            Check(((RadioButton)reopen.FindName("ConnectTab")).IsChecked == true, "returning manual user lands on manual tab");
            if (native)
            {
                WaitReady(reopen);
                Check(((TextBlock)reopen.FindName("Badge")).Text == "4", "reload existing devices on startup");
            }
            Check(((TextBox)reopen.FindName("Ip")).Text == "192.168.0.43" &&
                ((TextBox)reopen.FindName("Port")).Text == "" && ((TextBox)reopen.FindName("Code")).Text == "",
                "new launch has saved IP and blank port");
            Draw(reopen, "return");
            if (native)
            {
                var next = (TextBox)reopen.FindName("Port");
                Check(next.IsKeyboardFocused, "relaunch puts keyboard on port");
                next.Text = "37001";
                Click(reopen, next);
                Check(((TextBlock)reopen.FindName("Status")).Text.Contains(chinese ? "已连接" : "Connected"), "relaunch and press Enter to connect");
            }
            reopen.Close();
            files.ReceiverPreference().SaveReceiver(PhoneReceiver.All);
            var receiving = new PhoneWindow(files, open).View;
            Check(((RadioButton)receiving.FindName("ReceiveTab")).IsChecked == true &&
                  ((FrameworkElement)receiving.FindName("ReceivePanel")).Visibility == Visibility.Visible,
                  "remembered reception starts on the first tab even with a saved manual IP");
            receiving.Close();
        }
    }
}
