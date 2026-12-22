<div align="center">
  <a href="https://www.suntekai.com">
    <picture>
      <source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/SUNTEK-Official/.github/main/profile/assets/logo-dark.png">
      <source media="(prefers-color-scheme: light)" srcset="https://raw.githubusercontent.com/SUNTEK-Official/.github/main/profile/assets/logo-light.png">
      <img alt="SUNTEK Technology Co., Ltd." src="https://raw.githubusercontent.com/SUNTEK-Official/.github/main/profile/assets/logo-light.png" height="44">
    </picture>
  </a>

  <h1>SUNTEK SCQ-52 Barcode Scanner SDK</h1>

  <p>
    <strong>Cross-Platform USB HID-POS SDK &amp; Protocol Documentation</strong> &middot; <em>Enjoy Smarter Service</em><br>
    Official Android and Windows SDK packages, clean reference samples, and protocol manuals from <strong>SUNTEK Technology Co., Ltd.</strong> for the <strong>SCQ-52</strong> 2D barcode scanner.
  </p>

  <p>
    <a href="./LICENSE"><img src="https://img.shields.io/badge/License-Commercial_SDK-172A88?style=for-the-badge" alt="License"></a>
    <a href="https://github.com/SUNTEK-Official/suntek-sdk-scanner-scq52/releases"><img src="https://img.shields.io/badge/Version-v1.0.0-F39800?style=for-the-badge" alt="Release"></a>
    <img src="https://img.shields.io/badge/Android-API_24--35-2563EB?style=for-the-badge" alt="Android API">
    <img src="https://img.shields.io/badge/Windows-AnyCPU_(x86%2Fx64)-0F766E?style=for-the-badge" alt="Windows AnyCPU">
    <a href="https://www.suntekai.com"><img src="https://img.shields.io/badge/Website-suntekai.com-18339F?style=for-the-badge" alt="Official Website"></a>
    <a href="mailto:support@suntekai.com"><img src="https://img.shields.io/badge/Support-support%40suntekai.com-0B1437?style=for-the-badge" alt="Support"></a>
  </p>

  <p>
    <a href="#hardware-compatibility">Compatibility</a> &nbsp;&bull;&nbsp;
    <a href="#downloads">Downloads</a> &nbsp;&bull;&nbsp;
    <a href="#architecture--key-capabilities">Architecture</a> &nbsp;&bull;&nbsp;
    <a href="#repository-directory-layout">Layout</a> &nbsp;&bull;&nbsp;
    <a href="#5-minute-quick-start">Quick Start</a> &nbsp;&bull;&nbsp;
    <a href="#documentation-index">Docs</a> &nbsp;&bull;&nbsp;
    <a href="#troubleshooting--faq">FAQ</a> &nbsp;&bull;&nbsp;
    <a href="#support--contact">Support</a>
  </p>

  <img src="https://raw.githubusercontent.com/SUNTEK-Official/.github/main/profile/assets/banner-product-family.webp" alt="SUNTEK Commercial Hardware" width="100%">
</div>

---

## Hardware Compatibility

The SCQ-52 SDK communicates over standard **64-byte USB HID-POS** reports. Before calling either SDK, switch the barcode scanner to **USB HID-POS mode** using [`docs/mode-configuration.md`](./docs/mode-configuration.md).

| Product Model | Platform | Runtime / Target | Interface | Default Supported USB IDs (`VID:PID`) | SDK Artifact | Status |
| :--- | :--- | :--- | :--- | :--- | :--- | :---: |
| **SCQ-52** | Android | API 24 - 35 (Java 8+ / Kotlin) | USB Host (HID-POS) | `0x0C2E:0x0967`, `0x0C2E:0x0B93`, `0x060E:0x0960`, `0x060E:0x0967` | `android/libs/hidpos-scanner-1.0.0.jar` | Supported |
| **SCQ-52** | Windows | Windows 10 / 11 (`netstandard2.0`, x86 & x64) | Native HID (Driverless) | `0x0C2E:0x0967`, `0x0C2E:0x0B93`, `0x060E:0x0960`, `0x060E:0x0967` | `windows/libs/HidPosScanner.dll` | Supported |

> [!NOTE]
> Both SDKs use clean, self-contained package and API names (`com.scanner.hidpos.*` on Android and `HidPosScanner.*` on Windows). Custom `VID:PID` pairs can be supplied at runtime via `ScannerConfig`.

---

## Downloads

Prebuilt SDK packages and checksums are published on [GitHub Releases (`v1.0.0`)](https://github.com/SUNTEK-Official/suntek-sdk-scanner-scq52/releases/tag/v1.0.0):

| Asset | Platform | Contents |
| :--- | :--- | :--- |
| [`hidpos-scanner-android-v1.0.0.zip`](https://github.com/SUNTEK-Official/suntek-sdk-scanner-scq52/releases/download/v1.0.0/hidpos-scanner-android-v1.0.0.zip) | Android (API 24–35) | Prebuilt `hidpos-scanner-1.0.0.jar`, library source, sample app, and docs |
| [`hidpos-scanner-1.0.0.jar`](https://github.com/SUNTEK-Official/suntek-sdk-scanner-scq52/releases/download/v1.0.0/hidpos-scanner-1.0.0.jar) | Android (API 24–35) | Standalone library JAR ready for `app/libs/` |
| [`hidpos-scanner-windows-v1.0.0.zip`](https://github.com/SUNTEK-Official/suntek-sdk-scanner-scq52/releases/download/v1.0.0/hidpos-scanner-windows-v1.0.0.zip) | Windows 10 / 11 (x86 & x64) | Prebuilt `HidPosScanner.dll` + XML docs, source, tests, sample, and docs |
| [`SHA256SUMS.txt`](https://github.com/SUNTEK-Official/suntek-sdk-scanner-scq52/releases/download/v1.0.0/SHA256SUMS.txt) | All | SHA-256 verification digests for every release asset |

---

## Architecture & Key Capabilities

- **Unified 64-Byte HID-POS Protocol**: Identical framing, unsigned length decoding, multi-packet reassembly, trigger commands (`START_DECODE` / `STOP_DECODE`), and `0xFD` escaped serial command passthrough on Android and Windows.
- **Zero Native Wrapper Dependency on Windows**: Pure managed `netstandard2.0` library calling OS `hid.dll`, `setupapi.dll`, and `kernel32.dll` directly with pinned overlapped I/O buffers — works cleanly in **AnyCPU**, **x86**, and **x64** processes across `.NET Framework 4.6.2+`, `.NET Framework 4.8`, and `.NET 6/8+`.
- **Modern Android USB Host Support**: Automatic HID interface and endpoint direction discovery, explicit-package `PendingIntent.FLAG_MUTABLE` permission handling for Android 12–15 (`targetSdk 35`), and lock-free background callback delivery.
- **Consistent Segmented Error Codes**: Shared numeric ranges (`0`, `-1001..-1008`, `-2001..-2006`) across both platforms.

```mermaid
flowchart LR
    A["Host Application (Android / Windows)"] --> B["SDK Client (HidPosScanner / ScannerClient)"]
    B --> C["Protocol Core (64-Byte HID-POS Framing & Assembler)"]
    C --> D["OS Transport (Android UsbManager / Windows HID API)"]
    D --> E["SCQ-52 Barcode Scanner (USB HID-POS Mode)"]
```

---

## Repository Directory Layout

```text
suntek-sdk-scanner-scq52/
├── android/
│   ├── libs/
│   │   └── hidpos-scanner-1.0.0.jar         # Prebuilt Android SDK library (API 24-35)
│   ├── sdk/                                 # Android library source & protocol tests
│   └── sample/                              # Android sample project
├── windows/
│   ├── libs/
│   │   ├── HidPosScanner.dll                # Prebuilt AnyCPU netstandard2.0 SDK DLL
│   │   └── HidPosScanner.xml                # IntelliSense XML API documentation
│   ├── HidPosScanner/                       # Windows SDK library source
│   ├── HidPosScanner.Tests/                 # Protocol unit tests (net8.0)
│   ├── sample/                              # Windows console sample project
│   └── HidPosScanner.sln                    # Visual Studio / dotnet solution
├── docs/
│   ├── images/                              # Clean mode-switching configuration barcodes
│   ├── mode-configuration.md                # Factory reset & USB HID-POS switch guide
│   ├── hid-pos-protocol.md                  # 64-byte HID-POS packet & command spec
│   ├── android-sdk-reference.md             # Android SDK API reference
│   ├── windows-sdk-reference.md             # Windows SDK API reference
│   └── error-codes-and-troubleshooting.md   # Error codes & troubleshooting guide
├── CHANGELOG.md
├── LICENSE
├── SECURITY.md
├── THIRD_PARTY_NOTICES.md
└── README.md
```

---

## Prerequisites

- **Hardware**: SCQ-52 scanner configured in **USB HID-POS mode** (see [`docs/mode-configuration.md`](./docs/mode-configuration.md)).
- **Android**: `minSdk 24`, `compileSdk 35`, `targetSdk 35`, Java 8+ or Kotlin, `<uses-feature android:name="android.hardware.usb.host" android:required="true" />`.
- **Windows**: Windows 10 / 11 (x86 or x64), `.NET Framework 4.6.2+` / `4.8` or `.NET 6 / 8+`. No third-party driver installation is required.

---

## 5-Minute Quick Start

### Android (`com.scanner.hidpos`)

Copy `android/libs/hidpos-scanner-1.0.0.jar` into your app's `libs/` directory and add `implementation files('libs/hidpos-scanner-1.0.0.jar')` to `build.gradle`.

```java
HidPosScanner scanner = new HidPosScanner(context, ScannerConfig.defaults());
int code = scanner.open();
if (code == ScannerErrorCode.OK) {
    scanner.startContinuousRead(new ScannerCallback() {
        @Override
        public void onScanResult(ScanResult result) {
            String barcode = result.getText();
            // Process decoded barcode string
        }

        @Override
        public void onError(int errorCode, String message) {
            // Handle protocol or I/O error
        }

        @Override
        public void onDisconnected() {
            // Handle scanner detach
        }
    });
} else if (code == ScannerErrorCode.ERR_PERMISSION_REQUIRED) {
    // Wait for com.scanner.hidpos.USB_PERMISSION broadcast, then call open() again
}
```

### Windows (`HidPosScanner`)

Reference `windows/libs/HidPosScanner.dll` (or `windows/HidPosScanner/HidPosScanner.csproj`).

```csharp
using (var scanner = new ScannerClient(ScannerConfig.Defaults))
{
    scanner.DataReceived += (sender, e) => Console.WriteLine(e.Result.Text);
    scanner.ErrorOccurred += (sender, e) => Console.WriteLine($"{(int)e.ErrorCode}: {e.Message}");

    ScannerErrorCode openCode = scanner.Open();
    if (openCode == ScannerErrorCode.Ok)
    {
        scanner.StartContinuousRead();
        scanner.TriggerStart(1000);
        Console.ReadLine();
        scanner.StopContinuousRead();
    }
}
```

### Run Protocol Unit Tests

```bash
# Windows SDK protocol tests (requires .NET 8 SDK; runs restore on first run)
dotnet run --project windows/HidPosScanner.Tests/HidPosScanner.Tests.csproj -c Release

# Android SDK standalone protocol self-test (Java 8+, no JUnit dependency)
javac -source 8 -target 8 -cp android/libs/hidpos-scanner-1.0.0.jar:<android-35/android.jar> -d /tmp/hidpos-tests android/sdk/src/test/java/com/scanner/hidpos/HidPosProtocolTest.java
java -cp /tmp/hidpos-tests:android/libs/hidpos-scanner-1.0.0.jar com.scanner.hidpos.HidPosProtocolTest
```

---

## Documentation Index

| Guide | Description |
| :--- | :--- |
| [`docs/mode-configuration.md`](./docs/mode-configuration.md) | Step-by-step configuration barcodes to reset and enable USB HID-POS mode |
| [`docs/hid-pos-protocol.md`](./docs/hid-pos-protocol.md) | USB `VID:PID` table, 64-byte input/output report formats, and `0xFD` serial commands |
| [`docs/android-sdk-reference.md`](./docs/android-sdk-reference.md) | Full Android API reference (`HidPosScanner`, `ScannerConfig`, `ScanResult`, callbacks) |
| [`docs/windows-sdk-reference.md`](./docs/windows-sdk-reference.md) | Full Windows API reference (`ScannerClient`, `ScannerConfig`, events, lifecycle) |
| [`docs/error-codes-and-troubleshooting.md`](./docs/error-codes-and-troubleshooting.md) | Shared error code table, common failure causes, and diagnostic steps |

---

## Troubleshooting & FAQ

<details>
<summary><b>open() / Open() returns DeviceNotFound (-1004)</b></summary>
<p>Verify the SCQ-52 scanner is switched to <b>USB HID-POS mode</b> rather than USB HID Keyboard or Virtual COM mode. See <a href="./docs/mode-configuration.md">docs/mode-configuration.md</a>. If your firmware uses a custom <code>VID:PID</code>, register it using <code>ScannerConfig.Builder.addDeviceId(...)</code>.</p>
</details>

<details>
<summary><b>Android returns ERR_PERMISSION_REQUIRED (-1005) on first open()</b></summary>
<p>Register a <code>BroadcastReceiver</code> for <code>com.scanner.hidpos.USB_PERMISSION</code> (with <code>Context.RECEIVER_NOT_EXPORTED</code> on Android 13+) and call <code>open()</code> again after <code>UsbManager.EXTRA_PERMISSION_GRANTED</code> returns <code>true</code>.</p>
</details>

<details>
<summary><b>Does Windows require a separate x86 DLL or driver?</b></summary>
<p>No. <code>HidPosScanner.dll</code> is an AnyCPU <code>netstandard2.0</code> assembly that communicates directly through built-in Windows HID APIs on both x86 and x64 systems.</p>
</details>

---

## Support & Contact

- **Release History**: [`CHANGELOG.md`](./CHANGELOG.md)
- **Third-Party Notices**: [`THIRD_PARTY_NOTICES.md`](./THIRD_PARTY_NOTICES.md)
- **Security Policy**: [`SECURITY.md`](./SECURITY.md)
- **Technical Support**: [support@suntekai.com](mailto:support@suntekai.com) &middot; [www.suntekai.com](https://www.suntekai.com)

---

<div align="center">
  <img src="https://raw.githubusercontent.com/SUNTEK-Official/.github/main/profile/assets/banner-about-factory.webp" alt="SUNTEK Smart Manufacturing Facility" width="100%">
  <br><br>
  <strong>SUNTEK Technology Co., Ltd.</strong> &mdash; <em>Smart Commercial Terminal Hardware Manufacturer Since 2010</em><br>
  <sub>80+ Export Countries &middot; 5,000,000+ Terminals Shipped &middot; 500+ ODM Projects &middot; ISO 9001 / ISO 14001 / ISO 27001 / CE / RoHS</sub><br>
  <sub><a href="https://www.suntekai.com">www.suntekai.com</a> &middot; Copyright &copy; 2026 SUNTEK Technology Co., Ltd. All rights reserved.</sub>
</div>
