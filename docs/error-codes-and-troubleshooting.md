# Error Codes & Troubleshooting Guide

Both the Android SDK (`com.scanner.hidpos.ScannerErrorCode`) and the Windows SDK (`HidPosScanner.ScannerErrorCode`) share identical numeric error codes.

---

## 1. Unified Error Code Table

| Code | Constant (Android / Windows) | Trigger Condition | Recommended Developer Action |
| :---: | :--- | :--- | :--- |
| `0` | `OK` / `Ok` | Operation succeeded | Proceed normally |
| `-1001` | `ERR_INVALID_ARGUMENT` / `InvalidArgument` | Null callback, empty command string, or payload exceeds `62` bytes | Validate input arguments before calling |
| `-1002` | `ERR_NOT_CONNECTED` / `NotConnected` | Read, continuous read, or write called before `open()` / `Open()` succeeded | Call `open()` / `Open()` and verify `OK` first |
| `-1003` | `ERR_ALREADY_OPEN` / `AlreadyOpen` | `open()` / `Open()` called on an already open client | Check `isOpen()` / `IsOpen` or call `close()` first |
| `-1004` | `ERR_DEVICE_NOT_FOUND` / `DeviceNotFound` | No attached HID device matched `ScannerConfig` `VID:PID` entries | Confirm cable connection, HID-POS mode, or add custom `VID:PID` |
| `-1005` | `ERR_PERMISSION_REQUIRED` / `PermissionRequired` | Android USB permission not yet granted; permission dialog launched | Listen for `com.scanner.hidpos.USB_PERMISSION` and retry `open()` |
| `-1006` | `ERR_OPEN_FAILED` / `OpenFailed` | Interface claim failed, missing IN/OUT endpoints, or OS rejected handle | Close competing apps, inspect USB descriptors, or reconnect device |
| `-1007` | `ERR_INVALID_COMMAND` / `InvalidCommand` | Null or unrecognized `TriggerCommand` | Use `START_DECODE` or `STOP_DECODE` |
| `-1008` | `ERR_UNSUPPORTED_PLATFORM` / `UnsupportedPlatform` | Windows native HID API invoked on non-Windows OS | Run hardware I/O on Windows 10/11 |
| `-2001` | `ERR_IO_FAILED` / `IoFailed` | Incomplete USB bulk transfer or Win32 I/O error | Check cable/power stability and retry or reopen |
| `-2002` | `ERR_TIMEOUT` / `Timeout` | No barcode received or write did not complete within `timeoutMs` | Increase timeout or wait for user scan |
| `-2003` | `ERR_PROTOCOL_ERROR` / `ProtocolError` | Malformed input report (`length < 6` or `payloadLen > min(length - 5, 58)`) | Confirm scanner is in USB HID-POS mode, not another HID profile |
| `-2004` | `ERR_BUFFER_OVERFLOW` / `BufferOverflow` | Multi-packet barcode exceeded `maxBarcodeBytes` (default `8192`) | Raise `maxBarcodeBytes` via `ScannerConfig.Builder` |
| `-2005` | `ERR_DISCONNECTED` / `Disconnected` | Scanner unplugged or handle invalidated during I/O | Update UI state and prompt reconnect / retry `open()` |
| `-2006` | `ERR_ALREADY_RUNNING` / `AlreadyRunning` | `read()` or `startContinuousRead()` called while continuous loop is active | Call `stopContinuousRead()` before switching read modes |

---

## 2. Common Troubleshooting Scenarios

### Scanner Types Into Text Fields Instead of Triggering SDK Callbacks

The module is still in **USB HID Keyboard** mode. Scan both configuration barcodes in [`mode-configuration.md`](./mode-configuration.md) to switch it to **USB HID-POS mode**.

### `open()` / `Open()` Returns `-1004` (`DeviceNotFound`)

1. Verify the USB cable is firmly connected and supports data (not charge-only).
2. Confirm the scanner is configured in **USB HID-POS mode** (not Keyboard or Virtual COM).
3. Inspect the attached device's `VID:PID`:
   - Windows: Device Manager -> Human Interface Devices -> Details -> Hardware Ids.
   - Android: Iterate `UsbManager.getDeviceList().values()` and log `getVendorId()` / `getProductId()`.
4. If the firmware uses a different `VID:PID`, register it via `ScannerConfig.Builder.addDeviceId(new ScannerDeviceId(vid, pid))`.

### Android Permission Dialog Does Not Appear or Crashes on Android 12 - 15 (targetSdk 35)

- Confirm `android.hardware.usb.host` is declared in `AndroidManifest.xml`.
- Register your `BroadcastReceiver` for `com.scanner.hidpos.USB_PERMISSION` with `Context.RECEIVER_NOT_EXPORTED` on Android 13+.
- Wait for the broadcast extra `UsbManager.EXTRA_PERMISSION_GRANTED` before calling `open()` a second time.

### Multi-Packet Barcodes Appear Truncated or Fail With `-2004`

Increase `maxBarcodeBytes` via `ScannerConfig.Builder.setMaxBarcodeBytes(...)` (or `SetMaxBarcodeBytes(...)` on Windows) if your application decodes very large PDF417 or QR payloads above `8192` bytes.
