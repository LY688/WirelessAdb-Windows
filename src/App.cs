using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Path = System.IO.Path;

[assembly: AssemblyTitle("无线调试")]
[assembly: AssemblyProduct("无线调试")]
[assembly: AssemblyDescription("Android 无线调试连接与设备配对")]
[assembly: AssemblyVersion("1.5.0.0")]

namespace WirelessAdb
{
    internal static class App
    {
        [STAThread]
        public static void Main()
        {
            try
            {
                var app = new Application();
                var files = new LocalFiles(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WirelessAdb"));
                var ui = new PhoneWindow(files, () => new AdbClient(files.PrepareAdb()));
                app.Run(ui.View);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Ui.StartupFailure + "\n" + ex.GetBaseException().Message,
                                Ui.AppTitle, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    internal sealed class PhoneWindow
    {
        public readonly Window View;
        private readonly LocalFiles files;
        private readonly Lazy<AdbClient> adb;
        private readonly RadioButton connectTab, pairTab, devicesTab;
        private readonly RadioButton receiveTab;
        private readonly FrameworkElement receivePanel;
        private readonly TextBox allowedIp;
        private readonly CheckBox allowAll;
        private string lastAllowedIp;
        private bool AllPhones { get { return allowAll.IsChecked == true; } }
        private readonly TextBlock computerIp, receiveStatus;
        private readonly Button receiveButton;
        private readonly System.Windows.Shapes.Ellipse receiveDot;
        private readonly LocalFiles preference;
        private PhoneReceiver receiver;
        private bool ReceiveMode { get { return receiveTab.IsChecked == true; } }
        private readonly FrameworkElement fields, connectFields, pairFields, editor, devicePanel, emptyList;
        private readonly TextBox ip, port, pairPort, code;
        private readonly TextBlock memory, status;
        private readonly Button action, refresh;
        private readonly TextBlock badge, summary, emptyLabel, deviceStatus;
        private readonly ItemsControl rows;
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        private readonly Border notice;
        private readonly System.Windows.Shapes.Path mark;
        private string savedIp;
        private bool connected, closeRequested;
        private volatile CancellationTokenSource pending;
        private CancellationTokenSource scan;
        private bool readFailed;
        private bool ListMode { get { return devicesTab.IsChecked == true; } }
        private bool PairMode { get { return pairTab.IsChecked == true; } }
        private TextBox CurrentPort { get { return PairMode ? pairPort : port; } }

        public PhoneWindow(LocalFiles store, Func<AdbClient> openAdb)
        {
            files = store;
            adb = new Lazy<AdbClient>(openAdb, LazyThreadSafetyMode.PublicationOnly);
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("window.xaml"))
                View = (Window)XamlReader.Load(xaml);
            Ui.Apply(View);
            connectTab = (RadioButton)View.FindName("ConnectTab");
            pairTab = (RadioButton)View.FindName("PairTab");
            devicesTab = (RadioButton)View.FindName("DevicesTab");
            receiveTab = (RadioButton)View.FindName("ReceiveTab");
            receivePanel = (FrameworkElement)View.FindName("ReceivePanel");
            receiveDot = (System.Windows.Shapes.Ellipse)View.FindName("ReceiveDot");
            receiveButton = (Button)View.FindName("ReceiveButton");
            allowedIp = (TextBox)View.FindName("AllowedIp");
            allowAll = (CheckBox)View.FindName("AllowAllIp");
            computerIp = (TextBlock)View.FindName("ComputerIp");
            receiveStatus = (TextBlock)View.FindName("ReceiveStatus");
            preference = files.ReceiverPreference();
            editor = (FrameworkElement)View.FindName("Editor");
            devicePanel = (FrameworkElement)View.FindName("DevicePanel");
            rows = (ItemsControl)View.FindName("DeviceRows");
            refresh = (Button)View.FindName("Refresh");
            badge = (TextBlock)View.FindName("Badge");
            summary = (TextBlock)View.FindName("DeviceSummary");
            emptyList = (FrameworkElement)View.FindName("EmptyList");
            emptyLabel = (TextBlock)View.FindName("EmptyLabel");
            deviceStatus = (TextBlock)View.FindName("DeviceStatus");
            fields = (FrameworkElement)View.FindName("Fields");
            connectFields = (FrameworkElement)View.FindName("ConnectFields");
            pairFields = (FrameworkElement)View.FindName("PairFields");
            ip = (TextBox)View.FindName("Ip");
            port = (TextBox)View.FindName("Port");
            pairPort = (TextBox)View.FindName("PairPort");
            code = (TextBox)View.FindName("Code");
            memory = (TextBlock)View.FindName("Memory");
            status = (TextBlock)View.FindName("Status");
            action = (Button)View.FindName("ActionButton");
            notice = (Border)View.FindName("Notice");
            mark = (System.Windows.Shapes.Path)View.FindName("Mark");
            savedIp = files.ReadIp();
            ip.Text = savedIp ?? "";

            connectTab.Checked += SwitchMode;
            pairTab.Checked += SwitchMode;
            devicesTab.Checked += SwitchMode;
            receiveTab.Checked += SwitchMode;
            allowAll.Checked += delegate { UpdatePhoneChoice(); };
            allowAll.Unchecked += delegate { UpdatePhoneChoice(); };
            allowedIp.TextChanged += delegate { ShowLocalAddress(); };
            UpdatePhoneChoice();
            allowedIp.PreviewKeyDown += (sender, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                if (!e.IsRepeat && receiver == null) EnableReceiver();
            };
            receiveButton.Click += delegate
            {
                if (receiver == null && preference.ReadReceiver() == null) EnableReceiver();
                else StopReceiver();
            };
            rows.AddHandler(Button.ClickEvent, new RoutedEventHandler(DisconnectRow));
            refresh.Click += delegate { RefreshDevices(); };
            View.PreviewKeyDown += (sender, e) =>
            {
                if (e.Key == Key.F5 && ListMode) { e.Handled = true; RefreshDevices(); }
            };
            foreach (var box in new[] { ip, port, pairPort, code })
            {
                box.TextChanged += delegate { ResetMessage(); };
                box.PreviewKeyDown += OnKey;
            }
            ip.LostKeyboardFocus += delegate { SaveIp(); };
            action.Click += delegate { Submit(); };
            timer.Tick += delegate
            {
                if (View.IsActive && ListMode) RefreshDevices();
                if (View.IsActive && ReceiveMode && AllPhones) ShowLocalAddress();
            };
            View.Activated += delegate { if (timer.IsEnabled) RefreshDevices(); };
            View.ContentRendered += delegate
            {
                if (!ListMode && !ReceiveMode) FocusInput();
                var remembered = preference.ReadReceiver();
                if (remembered != null && receiver == null)
                {
                    lastAllowedIp = preference.ReadIp() ?? savedIp;
                    allowAll.IsChecked = remembered == PhoneReceiver.All;
                    if (!AllPhones) allowedIp.Text = remembered;
                    EnableReceiver();
                }
                timer.Start();
                RefreshDevices();
            };
            View.Closing += (sender, args) =>
            {
                closeRequested = true;
                timer.Stop();
                if (receiver != null) { receiver.Dispose(); receiver = null; }
                CancelScan();
                SaveIp();
                if (pending == null) return;
                args.Cancel = true;
                pending.Cancel();
            };
            // Returning manual users can still enter the port immediately.
            if (savedIp != null && preference.ReadReceiver() == null)
                connectTab.IsChecked = true;
            else
                receiveTab.IsChecked = true;
        }

        private void SaveIp()
        {
            string address = Input.Ip(ip.Text);
            if (address == null || address == savedIp) return;
            if (files.SaveIp(address))
            {
                savedIp = address;
                memory.Text = Ui.Saved;
            }
            else memory.Text = Ui.SaveError;
        }

        private void FocusInput()
        {
            TextBox box = Input.Ip(ip.Text) == null ? ip : CurrentPort;
            box.Focus();
            box.SelectAll();
        }

        private void SwitchMode(object sender, RoutedEventArgs e)
        {
            editor.Visibility = action.Visibility = notice.Visibility = (ListMode || ReceiveMode) ? Visibility.Collapsed : Visibility.Visible;
            devicePanel.Visibility = ListMode ? Visibility.Visible : Visibility.Collapsed;
            receivePanel.Visibility = ReceiveMode ? Visibility.Visible : Visibility.Collapsed;
            connectFields.Visibility = PairMode ? Visibility.Collapsed : Visibility.Visible;
            pairFields.Visibility = PairMode ? Visibility.Visible : Visibility.Collapsed;
            if (!PairMode)
            {
                code.Clear();
                pairPort.Clear();
            }
            ResetMessage();
            if (ReceiveMode)
            {
                if (receiver == null && preference.ReadReceiver() == null)
                {
                    UpdatePhoneChoice();
                    ShowLocalAddress();
                    if (AllPhones) receiveButton.Focus();
                    else { allowedIp.Focus(); allowedIp.SelectAll(); }
                }
                else if (AllPhones) ShowLocalAddress();
            }
            else if (ListMode)
            {
                ListHint();
                RefreshDevices();
            }
            else FocusInput();
        }

        private void UpdatePhoneChoice()
        {
            if (receiver != null) return;
            allowedIp.IsEnabled = !AllPhones;
            allowedIp.Tag = AllPhones ? Ui.PhoneAuto : Ui.IpExample;
            if (AllPhones)
            {
                lastAllowedIp = Input.Ip(allowedIp.Text) ?? lastAllowedIp;
                allowedIp.Clear();
            }
            else if (allowedIp.Text.Length == 0) allowedIp.Text = lastAllowedIp ?? Input.Ip(ip.Text) ?? savedIp ?? "";
            ShowLocalAddress();
        }

        private void ShowLocalAddress()
        {
            if (receiver != null && !AllPhones) return;
            try
            {
                if (AllPhones) computerIp.Text = LanNetwork.DisplayAddresses();
                else
                {
                    var local = PhoneReceiver.LocalAddress(allowedIp.Text);
                    computerIp.Text = local == null ? Ui.WaitingForMatch : local.ToString();
                }
            }
            catch (System.Net.NetworkInformation.NetworkInformationException)
            {
                computerIp.Text = Ui.NoPcAddress;
            }
            if (receiver == null && allowAll.IsEnabled)
                ReceiveInfo(AllPhones ? Ui.ReceiveAllHint : Ui.ReceiveOneHint, Tone.Info);
        }

        private void ReceiveInfo(string text, Tone tone)
        {
            receiveStatus.Text = text;
            receiveStatus.Foreground = ColorBrush(tone == Tone.Success ? "#116647" :
                                                 tone == Tone.Error ? "#AB3529" : "#4C607D");
        }

        private void EnableReceiver()
        {
            string chosen = AllPhones ? PhoneReceiver.All : Input.Ip(allowedIp.Text);
            try
            {
                PhoneReceiver active = null;
                active = new PhoneReceiver(chosen ?? "", (target, number, service, cancel) =>
                {
                    if (pending != null) return "BUSY";
                    try { return adb.Value.ConnectFromPhone(target, number, service, cancel); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception) { return "FAILED"; }
                }, (target, number, result) =>
                {
                    if (View.Dispatcher.HasShutdownStarted) return;
                    View.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (receiver != active || closeRequested) return;
                        if (result == "STOPPED")
                        {
                            StopReceiver();
                            ReceiveInfo(Ui.ReceiveInterrupted, Tone.Error);
                            return;
                        }
                        bool ok = result == "OK" || result == "ONLINE";
                        string hint = ok ? Ui.ReceiveConnected(target + ":" + number) :
                            result == "PAIR" ? Ui.ReceiveNeedsPairing :
                            result == "BUSY" ? Ui.Busy :
                            Ui.ReceiveFailed;
                        ReceiveInfo(hint, ok ? Tone.Success : Tone.Error);
                        CancelScan();
                        RefreshDevices();
                    }));
                });
                receiver = active;
                computerIp.Text = receiver.ComputerIp;
                allowedIp.IsEnabled = false;
                allowAll.IsEnabled = false;
                receiveButton.Content = Ui.StopReceiving;
                receiveButton.Background = ColorBrush("#455972");
                receiveDot.Fill = ColorBrush("#16A672");
                bool saved = preference.SaveReceiver(chosen);
                ReceiveInfo(Ui.Receiving(AllPhones, saved), Tone.Success);
            }
            catch (Exception ex)
            {
                if (receiver != null) { receiver.Dispose(); receiver = null; }
                if (preference.ReadReceiver() != null)
                {
                    receiveButton.Content = Ui.CancelAuto;
                    allowedIp.IsEnabled = false;
                    allowAll.IsEnabled = false;
                }
                receiveDot.Fill = ColorBrush("#D17829");
                ReceiveInfo(ex is ArgumentException ? Ui.BadPhoneAddress :
                    Ui.CannotReceive, Tone.Error);
            }
        }

        private void StopReceiver()
        {
            if (receiver != null) { receiver.Dispose(); receiver = null; }
            allowAll.IsEnabled = true;
            allowedIp.IsEnabled = !AllPhones;
            receiveDot.Fill = ColorBrush("#A9B6C8");
            receiveButton.Background = ColorBrush("#1D5EE0");
            receiveButton.Content = Ui.StartReceiving;
            ShowLocalAddress();
            if (!preference.Clear()) ReceiveInfo(Ui.CannotClear, Tone.Error);
        }

        private void ListHint()
        {
            ListMessage(Ui.DeviceHint);
        }

        private void ListMessage(string text, Tone tone = Tone.Info)
        {
            deviceStatus.Foreground = ColorBrush(tone == Tone.Error ? "#AB3529" :
                                                tone == Tone.Success ? "#116647" : "#4C607D");
            deviceStatus.Text = text;
        }

        private void CancelScan()
        {
            if (scan == null) return;
            scan.Cancel();
            scan = null;
        }

        private async void RefreshDevices()
        {
            if (pending != null || scan != null || closeRequested) return;
            var request = scan = new CancellationTokenSource();
            refresh.IsEnabled = false;
            try
            {
                var snapshot = await Task.Run(() => adb.Value.Devices(request.Token));
                if (scan != request) return;
                // Preserve keyboard focus and scroll position when the list hasn't changed.
                var previous = rows.ItemsSource as AdbDevice[];
                if (previous == null || previous.Length != snapshot.Length ||
                    previous.Where((d, i) => d.Serial != snapshot[i].Serial || d.TransportId != snapshot[i].TransportId ||
                                d.State != snapshot[i].State || d.Model != snapshot[i].Model || d.Type != snapshot[i].Type).Any())
                    rows.ItemsSource = snapshot;
                int count = snapshot.Count(d => d.Online);
                badge.Text = count.ToString();
                summary.Text = Ui.DeviceSummary(count, snapshot.Length);
                emptyList.Visibility = snapshot.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                emptyLabel.Text = Ui.DeviceEmpty;
                if (readFailed) ListHint();
                readFailed = false;
            }
            catch (Exception)
            {
                if (scan != request) return;
                readFailed = true;
                rows.ItemsSource = null;
                badge.Text = "–";
                summary.Text = Ui.DeviceError;
                emptyList.Visibility = Visibility.Visible;
                emptyLabel.Text = Ui.DeviceUnavailable;
                ListMessage(Ui.DeviceRetry, Tone.Error);
            }
            finally
            {
                if (scan == request)
                {
                    scan = null;
                    refresh.IsEnabled = true;
                }
                request.Dispose();
            }
        }

        private async void DisconnectRow(object sender, RoutedEventArgs e)
        {
            var button = e.OriginalSource as Button;
            var device = button == null ? null : button.DataContext as AdbDevice;
            if (!ListMode || pending != null || device == null || !device.CanDisconnect) return;
            CancelScan();
            pending = new CancellationTokenSource();
            var token = pending.Token;
            fields.IsEnabled = false;
            ListMessage(Ui.Disconnecting(device.Model));
            try
            {
                string error = await Task.Run(() => adb.Value.Disconnect(device.Serial, device.TransportId, token));
                if (error == null) ListMessage(Ui.Disconnected(device.Serial), Tone.Success);
                else ListMessage(error, Tone.Error);
            }
            catch (OperationCanceledException) { }
            catch (TimeoutException) { ListMessage(Ui.DisconnectTimeout, Tone.Error); }
            catch (Exception) { ListMessage(Ui.DisconnectUnknown, Tone.Error); }
            finally
            {
                pending.Dispose();
                pending = null;
                fields.IsEnabled = true;
            }
            if (closeRequested) { View.Close(); return; }
            RefreshDevices();
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (e.IsRepeat || pending != null) return;
            if (sender == ip && Input.Ip(ip.Text) != null)
                FocusInput();
            else if (sender == pairPort && Input.Port(pairPort.Text) != null && code.Text.Length == 0)
                code.Focus();
            else if (!connected)
                Submit();
        }

        private enum Tone { Info, Success, Error }

        private static Brush ColorBrush(string value)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }

        private void Message(string text, Tone tone = Tone.Info)
        {
            bool ok = tone == Tone.Success, error = tone == Tone.Error;
            notice.Background = ColorBrush(ok ? "#EAF8F2" : error ? "#FFF1EE" : "#F2F6FC");
            status.Foreground = ColorBrush(ok ? "#116647" : error ? "#AB3529" : "#4C607D");
            mark.Data = Geometry.Parse(ok ? "M4.4,8 L7,10.6 L11.9,5.6" :
                                       error ? "M8,4 L8,8.6 M8,11.7 L8,11.8" :
                                               "M8,7.5 L8,11.7 M8,4.4 L8,4.5");
            status.Text = text;
        }

        private void ResetMessage()
        {
            if (pending != null) return;
            connected = false;
            memory.Text = savedIp != null && savedIp == Input.Ip(ip.Text) ? Ui.Saved : Ui.AutoSave;
            action.Background = ColorBrush("#1D5EE0");
            action.Content = PairMode ? Ui.PairLabel : Ui.ConnectLabel;
            if (PairMode)
                Message(Ui.PairHint);
            else if (savedIp == null)
                Message(Ui.ConnectFirstHint);
            else
                Message(Ui.ConnectSavedHint);
        }

        private void Invalid(TextBox box, string text)
        {
            Message(text, Tone.Error);
            box.Focus();
            box.SelectAll();
        }

        private async void Submit()
        {
            if (ListMode || ReceiveMode) return;
            if (pending != null)
            {
                pending.Cancel();
                action.IsEnabled = false;
                return;
            }
            string address = Input.Ip(ip.Text);
            string number = Input.Port(CurrentPort.Text);
            string digits = PairMode ? code.Text.Trim() : null;
            if (address == null)
            {
                Invalid(ip, Ui.InvalidIp);
                return;
            }
            SaveIp();
            if (number == null)
            {
                Invalid(CurrentPort, PairMode ? Ui.InvalidPairPort : Ui.InvalidConnectPort);
                return;
            }
            if (PairMode && !Input.IsCode(digits))
            {
                Invalid(code, Ui.InvalidCode);
                return;
            }

            Operation op = PairMode ? Operation.Pair : connected ? Operation.Disconnect : Operation.Connect;
            CancelScan();
            pending = new CancellationTokenSource();
            CancellationToken token = pending.Token;
            fields.IsEnabled = false;
            code.Clear();
            action.Content = Ui.CancelAction(op);
            Message(Ui.Progress(op, address + ":" + number));
            string error = null;
            try
            {
                error = await Task.Run(() => adb.Value.Execute(op, address, number, digits, token));
            }
            catch (OperationCanceledException) { }
            catch (TimeoutException)
            {
                error = Ui.TimedOut(op);
            }
            catch (IOException)
            {
                error = Ui.FileError;
            }
            catch (UnauthorizedAccessException)
            {
                error = Ui.AccessError;
            }
            catch (Exception ex)
            {
                error = Ui.AdbError + "\n" + ex.GetBaseException().Message;
            }
            finally
            {
                pending.Dispose();
                pending = null;
                fields.IsEnabled = true;
                action.IsEnabled = true;
            }
            if (closeRequested) { View.Close(); return; }
            RefreshDevices();
            ResetMessage();
            FocusInput();
            if (token.IsCancellationRequested) Message(Ui.Canceled);
            else if (error != null) Message(error, Tone.Error);
            else if (op == Operation.Pair)
            {
                connectTab.IsChecked = true;
                Message(Ui.PairSuccess, Tone.Success);
            }
            else if (op == Operation.Disconnect)
            {
                Message(Ui.DisconnectSuccess, Tone.Success);
            }
            else
            {
                connected = true;
                action.Content = Ui.DisconnectAction;
                action.Background = ColorBrush("#455972");
                Message(Ui.Connected(address + ":" + number), Tone.Success);
            }
        }
    }
}
