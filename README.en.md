# Wireless Debugging · Windows

[简体中文](README.md) · **English**

Pair, connect to, and manage Android devices over Wi-Fi with a single Windows executable. Save your phone’s IP address once. Next time, enter the port and press Enter to connect. With the companion Android app, you can also start the connection from your phone.

**[Download 无线调试.exe](https://github.com/LY688/WirelessAdb-Windows/raw/refs/heads/main/dist/%E6%97%A0%E7%BA%BF%E8%B0%83%E8%AF%95.exe)** · [Android companion app](https://github.com/LY688/WirelessAdb-Android/blob/main/README.en.md) · [View the executable](dist/无线调试.exe)

The current version is **1.5.0**. We recommend Windows 10 or 11 with .NET Framework 4.8. The EXE includes Android Debug Bridge (ADB) and its required DLLs, so you can copy it to another PC and run it there. Manual connections work without the companion app.

The app follows your Windows display language. It appears as **无线调试** in Chinese and **Wireless Debugging** in English. Other languages default to English. Reopen the app after changing the Windows display language.

## Pair your phone for the first time

1. Connect your PC and your phone running Android 11 or later to the same local network. Make sure the devices can reach each other. You can also connect your phone to a hotspot hosted by your PC.
2. On your phone, go to **Developer options → Wireless debugging** and turn on wireless debugging. Tap **Pair device with pairing code** and leave the dialog open.
3. On your PC, open **Pair**. Enter the phone’s IP address, pairing port, and six-digit code from the dialog. Click **Pair**.
4. Once pairing succeeds, choose either connection method below.

**Pairing and connecting use different ports.** The pairing dialog shows the pairing port. To find the connection port, go back to the main **Wireless debugging** screen and look for the number after the colon in **IP address & port**. This port can change when you turn wireless debugging off and on again.

## Connect to your phone

### Start the connection from your phone

1. On your PC, open **Receive** and click **Start receiving**. By default, **Allow all IPs** is checked, so multiple phones on your local network can send requests. Each phone still needs to pair with the PC through ADB.
2. Open [Wireless Debugging for Android](https://github.com/LY688/WirelessAdb-Android/blob/main/README.en.md). From the addresses shown in the Windows app, enter the PC’s IPv4 address on the same subnet as your phone. If your phone uses the PC’s hotspot, choose the hotspot address. If the PC connects to your router by cable, you can use its Ethernet address.
3. The Android app tries to detect the phone’s debugging port. Check the port or enter it manually if detection fails, then tap **Connect to PC**.

The Windows app keeps listening while minimized. Closing it stops the listener. If you leave listening enabled, the app resumes listening the next time it opens. To accept requests from a single phone, click **Stop receiving**, clear **Allow all IPs**, enter the phone’s IP address, and start listening again.

### Connect manually from your PC

Open **Connect**, enter the phone’s IP address and connection port, then press Enter or click **Connect**. The app remembers the IP address. If automatic listening is off, the cursor goes straight to the port field the next time you open the app. Check the IP address again if your phone changes networks.

## View and disconnect devices

Open **Devices** to see each device’s model, address, and connection status. The list refreshes every five seconds. Press `F5` to refresh it immediately. Click **Disconnect** in a row to end just that wireless connection. The phone stays paired. For USB devices and emulators, you can only view the status.

| Receive | Connect |
| :---: | :---: |
| ![Allowing phones to request a connection and finding the PC address](docs/en/receiver.png) | ![Entering only the port on the next launch](docs/en/return.png) |
| **Pair** | **Devices** |
| ![Entering a pairing port and code](docs/en/pair.png) | ![Disconnecting one device by address](docs/en/devices.png) |

The screenshots use simulated device data.

## Frequently asked questions

- **Do I need to pair every time?** Pairing lets the phone remember your PC’s ADB identity. Once paired, you can connect directly. Pair again if you switch PCs, reset your ADB keys, or remove the PC from your phone’s paired devices.
- **Why does a connection from my phone time out?** Check that the PC is listening, that you entered the correct PC address, and that your network allows devices to reach each other. If the network blocks broadcasts, specify the phone’s IP address in the Windows app or connect manually.
- **Why is my phone still connected after I stop listening?** The listener only handles new requests. To end an active connection, disconnect it in the device list. To revoke ongoing authorization, go to **Wireless debugging → Paired devices** on your phone, select the PC, and tap **Forget**.

## Local files and network access

The app stores the phone’s IP address in `%LOCALAPPDATA%\WirelessAdb\phone-ip.txt` and listening preferences in `receive-ip.txt` in the same folder. It never writes pairing codes to disk. When needed, it extracts the bundled Android Platform-Tools 35.0.2 into the `platform-tools-35.0.2` subfolder. See [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) for third-party notices.

While listening with **Allow all IPs** enabled, the app uses UDP port 39272 to discover phones requesting a connection on the local subnet. If you specify a phone’s IP address, the app contacts that phone directly. The PC retrieves the debugging port from the phone over TCP port 39271, then runs ADB to connect. Use this feature only on trusted local networks. Click **Stop receiving** when you no longer need it.

## Build and test from source

On Windows, install PowerShell 5.1, .NET Framework 4.8, and the full Android Platform-Tools 35.0.2 package for Windows. Run the following command from the project root, replacing the example path with your own.

```powershell
.\build.ps1 -PlatformTools 'C:\Android\platform-tools' -Test
```

If you omit `-PlatformTools`, the script checks `PATH`, `ANDROID_HOME`, and `ANDROID_SDK_ROOT` in that order. It writes the executable to `dist\无线调试.exe`. Tests use simulated devices to check pairing, connecting, disconnecting, saved settings, local network discovery, and UI interactions. After the build and tests finish, you can run additional window focus and keyboard tests in an interactive desktop session.

```powershell
& "$env:TEMP\WirelessAdb-build\Checks.exe" "$env:TEMP\WirelessAdb-build" --window
```

## Verify your download

The current EXE has no Windows code signature. Open PowerShell in your download folder, run `Get-FileHash -Algorithm SHA256 .\无线调试.exe`, and compare the result with the SHA-256 hash for this version.

```text
0B7CDA3B3FA82A57BEB0C4C187FC1BFF731EE8CCD46A51C3904D3C53972ECAA4
```
