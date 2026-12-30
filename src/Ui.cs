using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace WirelessAdb
{
    // Keep display strings separate from ADB output, protocol tokens and saved settings.
    internal static class Ui
    {
        internal static bool Chinese
        {
            get { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh"; }
        }

        private static string Pick(string chinese, string english)
        {
            return Chinese ? chinese : english;
        }

        // Loose XAML resolves these dynamic resources before the first layout pass.
        public static void Apply(Window window)
        {
            window.Language = XmlLanguage.GetLanguage(Chinese ? "zh-CN" : "en-US");
            if (!Chinese)
            {
                window.Width = 466;
                ((FrameworkElement)window.Content).MaxWidth = 400;
            }
            var resources = window.Resources;
            resources["AppTitle"] = AppTitle;
            resources["ReceiveTabLabel"] = Pick("接收连接", "Receive");
            resources["ConnectTabLabel"] = Pick("手动连接", "Connect");
            resources["PairTabLabel"] = Pick("设备配对", "Pair");
            resources["DevicesTabLabel"] = Pick("设备列表", "Devices");
            resources["ConnectedCount"] = Pick("已连接数量", "Connected devices");
            resources["PhoneIp"] = Pick("手机 IP 地址", "Phone IP address");
            resources["AutoSave"] = AutoSave;
            resources["IpExample"] = IpExample;
            resources["ConnectionPort"] = Pick("连接端口", "Connection port");
            resources["ConnectionHint"] = Pick("输入端口，按回车连接", "Enter the port and press Enter to connect");
            resources["PairingPort"] = Pick("配对端口", "Pairing port");
            resources["PairingHint"] = Pick("弹窗中的端口", "Port in the dialog");
            resources["PairingCode"] = Pick("配对码", "Pairing code");
            resources["CodeHint"] = Pick("6 位数字", "6 digits");
            resources["RefreshHint"] = Pick("刷新设备列表 (F5)", "Refresh device list (F5)");
            resources["RefreshList"] = Pick("刷新设备列表", "Refresh device list");
            resources["RefreshLabel"] = Pick("刷新", "Refresh");
            resources["LoadingDevices"] = Pick("正在读取设备…", "Loading devices…");
            resources["DisconnectLabel"] = DisconnectLabel;
            resources["AllowedPhone"] = Pick("允许连接的手机 IP", "Allowed phone IP");
            resources["AllowAll"] = Pick("允许所有 IP", "Allow all IPs");
            resources["PcAddressHint"] = Pick("电脑 IP · 手机端填同一网段的地址", "PC IP address · Use one on your phone’s network");
            resources["WaitingForAddress"] = Pick("等待获取电脑 IP", "Looking up this PC’s IP address…");
            resources["PcAddress"] = Pick("电脑 IP", "PC IP address");
            resources["StartReceiving"] = StartReceiving;
            resources["ConnectLabel"] = ConnectLabel;
        }

        public static string AppTitle { get { return Pick("无线调试", "Wireless Debugging"); } }
        public static string AutoSave { get { return Pick("自动保存", "Saved automatically"); } }
        public static string IpExample { get { return Pick("例如 192.168.1.100", "e.g. 192.168.1.100"); } }
        public static string StartReceiving { get { return Pick("启用接收", "Start receiving"); } }
        public static string ConnectLabel { get { return Pick("连接", "Connect"); } }
        public static string DisconnectLabel { get { return Pick("断开", "Disconnect"); } }
        public static string StartupFailure { get { return Pick("无法启动无线调试。", "Couldn’t start Wireless Debugging."); } }
        public static string Saved { get { return Pick("已保存", "Saved"); } }
        public static string SaveError { get { return Pick("无法保存 IP", "Couldn’t save IP"); } }
        public static string PhoneAuto { get { return Pick("自动识别，无需填写手机 IP", "Detect phones automatically"); } }
        public static string WaitingForMatch { get { return Pick("等待匹配同一局域网", "Waiting for a matching local network…"); } }
        public static string NoPcAddress { get { return Pick("暂时无法获取电脑 IP", "Couldn’t get this PC’s IP address."); } }

        public static string ReceiveAllHint
        {
            get { return Pick("启用后，在手机端点「连接电脑」即可发起请求。首次连接请先完成设备配对。",
                              "Pair your phone first. Click Start receiving here.\nThen tap Connect to PC on your phone."); }
        }

        public static string ReceiveOneHint
        {
            get { return Pick("仅接收指定手机的请求。启用后会记住设置，下次打开程序时自动接收。",
                              "Only this phone can send requests. The app will start receiving automatically next time."); }
        }

        public static string ReceiveInterrupted
        {
            get { return Pick("接收已中断，请确认电脑和手机的网络后重新启用。",
                              "Receiving stopped. Check the network on both devices and start receiving again."); }
        }

        public static string ReceiveNeedsPairing
        {
            get { return Pick("手机尚未授权，请先完成设备配对。",
                              "Your phone hasn’t authorized this PC. Open Pair to pair the devices first."); }
        }

        public static string Busy
        {
            get { return Pick("其他操作正在进行，请稍后在手机端重试。",
                              "Another operation is in progress. Try again on your phone in a moment."); }
        }

        public static string ReceiveFailed
        {
            get { return Pick("已收到手机请求。请核对无线调试端口和配对状态后重试。",
                              "Request received. Check the debugging port and pairing status on your phone, then try again."); }
        }
        public static string StopReceiving { get { return Pick("停止接收", "Stop receiving"); } }
        public static string CancelAuto { get { return Pick("取消自动接收", "Turn off auto-receive"); } }

        public static string BadPhoneAddress
        {
            get { return Pick("请填写同一局域网内手机的 IPv4 地址，并确认两端网络已连接。",
                              "Enter the phone’s IPv4 address. Make sure both devices are on the same local network."); }
        }

        public static string CannotReceive
        {
            get { return Pick("无法启用接收。请检查两端局域网设置。",
                              "Couldn’t start receiving. Check the local network settings on both devices."); }
        }

        public static string CannotClear
        {
            get { return Pick("接收已停止，但未能清除自动接收设置。",
                              "Receiving stopped, but the app couldn’t clear the auto-receive setting."); }
        }

        public static string DeviceHint
        {
            get { return Pick("仅断开所选无线连接，保留配对记录。USB 设备和模拟器仅显示状态。",
                              "Disconnecting keeps your phone paired. USB devices and emulators only show their status."); }
        }

        public static string DeviceEmpty
        {
            get { return Pick("暂无设备，请先连接手机",
                              "No devices yet. Connect your phone to get started."); }
        }
        public static string DeviceError { get { return Pick("读取失败", "Couldn’t load devices"); } }
        public static string DeviceUnavailable { get { return Pick("暂时无法获取设备列表", "Device list unavailable"); } }

        public static string DeviceRetry
        {
            get { return Pick("请检查 ADB 服务是否正常，然后点击「刷新」重试。",
                              "Check that the ADB server is running, then click Refresh to try again."); }
        }

        public static string DisconnectTimeout
        {
            get { return Pick("断开超时，请刷新列表确认设备状态。",
                              "Disconnect timed out. Refresh the list to check the device status."); }
        }

        public static string DisconnectUnknown
        {
            get { return Pick("未能确认断开结果，请刷新列表检查设备状态。",
                              "Couldn’t confirm disconnection. Refresh the list to check the device status."); }
        }
        public static string PairLabel { get { return Pick("配对", "Pair"); } }

        public static string PairHint
        {
            get { return Pick("在手机「无线调试」中点「使用配对码配对设备」，填写弹窗中的端口和 6 位配对码。",
                              "In Wireless debugging, tap Pair device with pairing code. Enter the port and six-digit code here."); }
        }

        public static string ConnectFirstHint
        {
            get { return Pick("手机和电脑需在同一局域网。新电脑请先配对，已配对可直接用「无线调试」首页的端口连接。",
                              "Use the same local network on both devices. Pair this PC once, then enter the port shown in Wireless debugging."); }
        }

        public static string ConnectSavedHint
        {
            get { return Pick("打开手机「无线调试」首页，在「IP 地址和端口」中查看冒号后的连接端口。",
                              "In Wireless debugging on your phone, find IP address & port. Enter the number after the colon."); }
        }

        public static string InvalidIp
        {
            get { return Pick("请输入完整的手机 IPv4 地址，例如 192.168.1.100。",
                              "Enter your phone’s full IPv4 address, for example 192.168.1.100."); }
        }

        public static string InvalidPairPort
        {
            get { return Pick("请输入 1 到 65535 之间的配对端口。",
                              "Enter a pairing port from 1 to 65535."); }
        }

        public static string InvalidConnectPort
        {
            get { return Pick("请输入 1 到 65535 之间的连接端口。",
                              "Enter a connection port from 1 to 65535."); }
        }

        public static string InvalidCode
        {
            get { return Pick("请输入手机配对弹窗中的 6 位数字配对码。",
                              "Enter the six-digit pairing code shown on your phone."); }
        }

        public static string FileError
        {
            get { return Pick("无法读取或写入 ADB 文件。请检查本机可用空间和用户目录权限。",
                              "Couldn’t read or write the ADB files. Check free disk space and your user folder permissions."); }
        }

        public static string AccessError
        {
            get { return Pick("当前用户无法写入本地应用数据目录，无法准备 ADB。",
                              "Couldn’t set up ADB. Your account needs write access to the local app data folder."); }
        }
        public static string AdbError { get { return Pick("无法运行 ADB。", "Couldn’t run ADB."); } }
        public static string Canceled { get { return Pick("已取消本次操作。", "Operation canceled."); } }

        public static string PairSuccess
        {
            get { return Pick("配对成功。请返回手机「无线调试」首页，输入连接端口后按回车。",
                              "Paired successfully. Go back to Wireless debugging on your phone, enter the connection port here and press Enter."); }
        }

        public static string DisconnectSuccess
        {
            get { return Pick("已断开连接，手机仍会记住这台电脑。",
                              "Disconnected. Your phone will remember this PC."); }
        }
        public static string DisconnectAction { get { return Pick("断开连接", "Disconnect"); } }
        public static string Online { get { return Pick("已连接", "Connected"); } }
        public static string Unauthorized { get { return Pick("未授权", "Unauthorized"); } }
        public static string Offline { get { return Pick("离线", "Offline"); } }
        public static string Authorizing { get { return Pick("授权中", "Authorizing"); } }
        public static string Connecting { get { return Pick("连接中", "Connecting"); } }
        public static string Recovery { get { return Pick("恢复模式", "Recovery"); } }
        public static string Bootloader { get { return Pick("引导模式", "Bootloader"); } }
        public static string Sideload { get { return Pick("侧载模式", "Sideload"); } }
        public static string Unavailable { get { return Pick("不可用", "Unavailable"); } }
        public static string Wireless { get { return Pick("无线", "Wireless"); } }
        public static string WirelessDevice { get { return Pick("无线设备", "Wireless device"); } }
        public static string UsbDevice { get { return Pick("USB 设备", "USB device"); } }
        public static string Emulator { get { return Pick("模拟器", "Emulator"); } }
        public static string NoDeviceList { get { return Pick("ADB 未返回设备列表。", "ADB didn’t return a device list."); } }
        public static string ReadError { get { return Pick("无法读取 ADB 设备列表。", "Couldn’t read the ADB device list."); } }
        public static string BadTarget { get { return Pick("无效的 ADB 设备地址。", "Invalid ADB target."); } }
        public static string BadAddress { get { return Pick("无效的设备地址。", "Invalid device address."); } }

        public static string DeviceChanged
        {
            get { return Pick("设备连接已变化，请核对列表后重试。",
                              "The device connection changed. Check the list and try again."); }
        }

        public static string DeviceReconnected
        {
            get { return Pick("设备仍在列表中，可能已自动重连。请检查手机的无线调试开关。",
                              "The device may have reconnected automatically. Check Wireless debugging on your phone."); }
        }

        public static string DeviceDisconnectFailed
        {
            get { return Pick("未能断开所选设备，请刷新列表后重试。",
                              "Couldn’t disconnect the selected device. Refresh the list and try again."); }
        }

        public static string PairFailed
        {
            get { return Pick("配对失败。请重新打开手机上的配对弹窗，输入新的配对端口和配对码。",
                              "Pairing failed. Reopen the pairing dialog on your phone and enter the new port and code."); }
        }

        public static string AdbStartFailed
        {
            get { return Pick("ADB 服务启动失败，请检查本机的 5037 端口是否被占用。",
                              "Couldn’t start the ADB server. Check whether another app is using port 5037 on this PC."); }
        }

        public static string ConnectFailed
        {
            get { return Pick("连接失败。请确认两台设备在同一局域网，并核对「无线调试」首页的 IP 和连接端口。",
                              "Connection failed. Check that both devices are on the same local network and verify the IP address and port under Wireless debugging."); }
        }

        public static string PhoneOffline
        {
            get { return Pick("手机仍处于离线状态。请确认无线调试已开启，必要时重新配对。",
                              "Your phone is still offline. Turn on Wireless debugging and pair again if needed."); }
        }

        public static string NeedsPairing
        {
            get { return Pick("手机尚未授权。请在手机上确认调试授权，或切换到「设备配对」重新配对。",
                              "Authorize debugging on your phone or open Pair to pair this PC again."); }
        }
        public static string Hotspot { get { return Pick("电脑热点", "PC hotspot"); } }
        public static string Ethernet { get { return Pick("以太网", "Ethernet"); } }
        public static string WaitingForNetwork { get { return Pick("等待连接局域网", "Waiting for a local network…"); } }

        public static string SameNetwork
        {
            get { return Pick("手机和电脑需要连接同一局域网。",
                              "Connect your phone and PC to the same local network."); }
        }

        public static string ReceiveConnected(string target)
        {
            return string.Format(Pick("手机已连接 {0}。可在「设备列表」中查看或断开。",
                "Connected to {0}. Open Devices to view or disconnect it."), target);
        }

        public static string Receiving(bool all, bool saved)
        {
            string state = all
                ? Pick("正在接收所有局域网 IP 的请求。", "Receiving from all local IPs. ")
                : Pick("正在接收指定手机的请求。", "Receiving from this phone only. ");
            return state + (saved
                ? Pick("请在手机端点「连接电脑」。停止接收后可修改设置。", "Tap Connect to PC on your phone. Stop receiving to change settings.")
                : Pick("本次启用未能保存。", "Couldn’t save this setting."));
        }

        public static string DeviceSummary(int online, int total)
        {
            var summary = string.Format(Pick("已连接 {0} 台", "{0} connected"), online);
            return online == total ? summary : summary + string.Format(Pick("   ·   共 {0} 台", "   ·   {0} total"), total);
        }

        public static string Disconnecting(string model)
        {
            return string.Format(Pick("正在断开 {0}…", "Disconnecting {0}…"), model);
        }

        public static string Disconnected(string serial)
        {
            return string.Format(Pick("已断开 {0}，配对记录已保留。", "Disconnected {0}. Pairing saved."), serial);
        }

        public static string Connected(string target)
        {
            return string.Format(Pick("已连接 {0}。\n现在可以关闭窗口，调试连接会保留。",
                "Connected to {0}.\nYou can close this window and stay connected."), target);
        }

        public static string CancelAction(Operation operation)
        {
            switch (operation)
            {
                case Operation.Pair: return Pick("正在配对…  点击取消", "Pairing… Click to cancel");
                case Operation.Disconnect: return Pick("正在断开…  点击取消", "Disconnecting… Click to cancel");
                default: return Pick("正在连接…  点击取消", "Connecting… Click to cancel");
            }
        }

        public static string Progress(Operation operation, string target)
        {
            string format;
            switch (operation)
            {
                case Operation.Pair: format = Pick("正在配对 {0}，请稍候。", "Pairing with {0}…"); break;
                case Operation.Disconnect: format = Pick("正在断开 {0}，请稍候。", "Disconnecting from {0}…"); break;
                default: format = Pick("正在连接 {0}，请稍候。", "Connecting to {0}…"); break;
            }
            return string.Format(format, target);
        }

        public static string TimedOut(Operation operation)
        {
            string message;
            switch (operation)
            {
                case Operation.Pair: message = Pick("配对超时，", "Pairing timed out. "); break;
                case Operation.Disconnect: message = Pick("断开超时，", "Disconnect timed out. "); break;
                default: message = Pick("连接超时，", "Connection timed out. "); break;
            }
            return message + Pick("请确认手机和电脑在同一局域网，并检查端口是否已变化。",
                "Check that both devices are on the same local network and the port is still correct.");
        }
    }
}
