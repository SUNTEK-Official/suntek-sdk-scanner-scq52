# Android SDK API Reference

Package: `com.scanner.hidpos`  
Artifact: `android/libs/hidpos-scanner-1.0.0.jar`  
Compatibility: Android API 24 - 35 (`compileSdk 35`, Java 8+ / Kotlin)

---

## 1. Integration & Manifest Setup

Copy `android/libs/hidpos-scanner-1.0.0.jar` into your app's `libs/` folder:

```groovy
dependencies {
    implementation files('libs/hidpos-scanner-1.0.0.jar')
}
```

Declare USB Host capability in `AndroidManifest.xml`:

```xml
<uses-feature android:name="android.hardware.usb.host" android:required="true" />
```

Optional: add `android:resource="@xml/device_filter"` inside an `android.hardware.usb.action.USB_DEVICE_ATTACHED` intent filter (see `android/sample/src/main/res/xml/device_filter.xml`). If enabling R8/ProGuard when integrating the standalone `.jar`, add:

```proguard
-keep public class com.scanner.hidpos.** {
    public protected *;
}
```

*(When compiling from `android/sdk/` as a Gradle library module, `consumer-rules.pro` applies this rule automatically.)*

---

## 2. Core Classes Overview

| Class / Interface | Role |
| :--- | :--- |
| `HidPosScanner` | Thread-safe USB Host client managing device discovery, permission, read, continuous callback, and trigger writes |
| `ScannerConfig` | Immutable configuration built via `ScannerConfig.defaults()` or `ScannerConfig.Builder` |
| `ScannerDeviceId` | Immutable USB `VID:PID` pair with `defaultIds()` |
| `ScanResult` | Immutable decoded barcode result (`getText()`, `getRawBytes()`, `getSymbologyHeader()`, `getPacketCount()`, `getTimestampMillis()`) |
| `ScannerCallback` | Listener interface for continuous background scanning |
| `TriggerCommand` | Enum: `START_DECODE(1)`, `STOP_DECODE(2)` |
| `ScannerErrorCode` | Unified integer error constants and `describe(int)` helper |
| `HidPosProtocol` | Pure Java 64-byte HID-POS encoder, escape translator, and `ReportAssembler` |

---

## 3. Lifecycle & Call Flow

```mermaid
flowchart LR
    A["new HidPosScanner(context, config)"] --> B["open()"]
    B -->|"ERR_PERMISSION_REQUIRED (-1005)"| C["BroadcastReceiver receives grant"]
    C --> B
    B -->|"OK (0)"| D["read(timeoutMs) or startContinuousRead(callback)"]
    D --> E["triggerStart / triggerStop / sendSerialCommand"]
    E --> F["close()"]
```

---

## 4. `HidPosScanner` Method Reference

### Constructors

```java
public HidPosScanner(Context context)                        // Uses ScannerConfig.defaults()
public HidPosScanner(Context context, ScannerConfig config)  // @since 1.0.0
```

### `open()`

```java
public int open() // @since 1.0.0 | Thread-safe
```

- **Summary**: Discovers the first matching attached HID-POS scanner, checks USB permission, claims the HID interface (preferring `USB_CLASS_HID`), and binds IN/OUT endpoints by direction.
- **Preconditions**: Scanner must be connected in USB HID-POS mode.
- **Parameters**: None.
- **Returns**: `ScannerErrorCode.OK` (`0`), `ERR_PERMISSION_REQUIRED` (`-1005`) after launching the system permission dialog, `ERR_DEVICE_NOT_FOUND` (`-1004`), `ERR_ALREADY_OPEN` (`-1003`), or `ERR_OPEN_FAILED` (`-1006`).

```java
HidPosScanner scanner = new HidPosScanner(context, ScannerConfig.defaults());
int code = scanner.open();
if (code != ScannerErrorCode.OK && code != ScannerErrorCode.ERR_PERMISSION_REQUIRED) {
    Log.e("Scanner", ScannerErrorCode.describe(code));
}
```

### `close()`

```java
public int close() // @since 1.0.0 | Idempotent, thread-safe
```

- **Summary**: Stops any active continuous read thread, releases the claimed USB interface, closes `UsbDeviceConnection`, and resets partial assembly state.
- **Parameters**: None.
- **Returns**: `ScannerErrorCode.OK` (`0`).

```java
scanner.close();
```

### `requestPermission()`

```java
public int requestPermission() // @since 1.0.0 | Thread-safe
```

- **Summary**: Explicitly requests USB permission for the first matching connected scanner using an explicit-package `PendingIntent` (`FLAG_MUTABLE` on Android 12+).
- **Parameters**: None.
- **Returns**: `OK` (`0`) if already granted, `ERR_PERMISSION_REQUIRED` (`-1005`) if requested, `ERR_DEVICE_NOT_FOUND` (`-1004`), or `ERR_OPEN_FAILED` (`-1006`).

```java
int permCode = scanner.requestPermission();
```

### `isOpen()` / `getConnectedDeviceId()` / `getLastErrorCode()` / `getConfig()`

```java
public boolean isOpen()
public ScannerDeviceId getConnectedDeviceId()
public int getLastErrorCode()
public ScannerConfig getConfig()
```

- **Summary**: Inspect live connection state, matched USB `VID:PID`, last error code from `read(int)` or control methods, and active `ScannerConfig`.
- **Returns**: Current state value (`getConnectedDeviceId()` returns `null` when closed).

```java
if (scanner.isOpen()) {
    ScannerDeviceId id = scanner.getConnectedDeviceId();
}
```

### `read()` / `read(int timeoutMs)`

```java
public ScanResult read()              // Uses ScannerConfig.getDefaultReadTimeoutMs()
public ScanResult read(int timeoutMs) // @since 1.0.0 | Blocking — call off the UI thread
```

- **Summary**: Reads one complete barcode synchronously (automatically reassembling multi-packet transfers). Trigger and serial write calls may run concurrently; fails with `ERR_ALREADY_RUNNING` if continuous mode or another `read()` is active.
- **Preconditions**: Scanner is open and continuous read is stopped.

| Parameter | Type | Required | Range / Default | Description |
| :--- | :--- | :---: | :--- | :--- |
| `timeoutMs` | `int` | Yes | `< 0`, `0`, or `> 0` | `< 0`: wait until data or close; `0`: single immediate poll; `> 0`: wait up to `timeoutMs` ms |

- **Returns**: Completed `ScanResult`, or `null` on timeout/error (check `getLastErrorCode()`).

```java
ScanResult result = scanner.read(2000);
if (result != null) {
    String text = result.getText();
} else {
    int err = scanner.getLastErrorCode();
}
```

### `startContinuousRead(ScannerCallback callback)` / `stopContinuousRead()`

```java
public int startContinuousRead(ScannerCallback callback) // @since 1.0.0 | Starts daemon thread
public int stopContinuousRead()                          // @since 1.0.0 | Joins up to 1000 ms
```

- **Summary**: Starts a background thread invoking `onScanResult`, `onError`, and `onDisconnected` outside internal locks.

| Parameter | Type | Required | Range / Default | Description |
| :--- | :--- | :---: | :--- | :--- |
| `callback` | `ScannerCallback` | Yes | Non-null | Receives decoded results, errors, and disconnect events |

- **Returns**: `OK` (`0`), `ERR_INVALID_ARGUMENT` (`-1001`), `ERR_NOT_CONNECTED` (`-1002`), or `ERR_ALREADY_RUNNING` (`-2006`).

```java
scanner.startContinuousRead(callback);
// Later on teardown:
scanner.stopContinuousRead();
scanner.close();
```

### `triggerStart(int timeoutMs)` / `triggerStop(int timeoutMs)` / `sendTriggerCommand(TriggerCommand command, int timeoutMs)`

```java
public int triggerStart(int timeoutMs)
public int triggerStop(int timeoutMs)
public int sendTriggerCommand(TriggerCommand command, int timeoutMs) // @since 1.0.0
```

- **Summary**: Sends a 64-byte software trigger output report (`0x04`) to start or stop decoding.

| Parameter | Type | Required | Range / Default | Description |
| :--- | :--- | :---: | :--- | :--- |
| `command` | `TriggerCommand` | Yes | `START_DECODE` / `STOP_DECODE` | Trigger action |
| `timeoutMs` | `int` | Yes | `<= 0` uses config default (`1000`) | USB OUT transfer timeout in ms |

- **Returns**: `OK` (`0`), `ERR_INVALID_COMMAND` (`-1007`), `ERR_NOT_CONNECTED` (`-1002`), or `ERR_IO_FAILED` (`-2001`).

```java
int code = scanner.triggerStart(1000);
```

### `sendSerialCommand(String escapedCommand, int timeoutMs)`

```java
public int sendSerialCommand(String escapedCommand, int timeoutMs) // @since 1.0.0
```

- **Summary**: Translates C-style escape sequences and writes a padded 64-byte `0xFD` vendor output report.

| Parameter | Type | Required | Range / Default | Description |
| :--- | :--- | :---: | :--- | :--- |
| `escapedCommand` | `String` | Yes | Translated length `1..62` bytes | Command string supporting `\r`, `\n`, `\t`, `\v`, `\a`, `\\`, `\xHH`, `\ooo` |
| `timeoutMs` | `int` | Yes | `<= 0` uses config default (`1000`) | USB OUT transfer timeout in ms |

- **Returns**: `OK` (`0`), `ERR_INVALID_ARGUMENT` (`-1001`), `ERR_NOT_CONNECTED` (`-1002`), or `ERR_IO_FAILED` (`-2001`).

```java
int code = scanner.sendSerialCommand("\\x16T\\r!", 1000);
```

---

## 5. Supporting Types & `ScannerConfig`

### `ScannerConfig` Constants & Getters

- `DEFAULT_READ_TIMEOUT_MS = 1000`, `DEFAULT_WRITE_TIMEOUT_MS = 1000`, `DEFAULT_MAX_BARCODE_BYTES = 8192`, `DEFAULT_PERMISSION_ACTION = "com.scanner.hidpos.USB_PERMISSION"`
- `ScannerConfig.defaults()`
- `getDeviceIds()`, `getDefaultReadTimeoutMs()`, `getDefaultWriteTimeoutMs()`, `getMaxBarcodeBytes()`, `getPermissionAction()`

### `ScannerConfig.Builder` Options

| Method | Default | Constraint | Description |
| :--- | :--- | :--- | :--- |
| `setDeviceIds(List<ScannerDeviceId>)` | 4 default IDs | Non-empty | Replace supported `VID:PID` list |
| `addDeviceId(ScannerDeviceId)` | - | Non-null | Append an additional `VID:PID` |
| `setDefaultReadTimeoutMs(int)` | `1000` | Any `int` | Default timeout used by `read()` |
| `setDefaultWriteTimeoutMs(int)` | `1000` | `> 0` | Fallback timeout for writes when `timeoutMs <= 0` |
| `setMaxBarcodeBytes(int)` | `8192` | `>= 58` | Maximum assembled barcode payload size |
| `setPermissionAction(String)` | `com.scanner.hidpos.USB_PERMISSION` | Non-empty | Broadcast action string for USB permission intent |

### `ScannerDeviceId`, `ScanResult`, `ScannerCallback`, `TriggerCommand`, `HidPosProtocol`

- `ScannerDeviceId(int vendorId, int productId)` — `getVendorId()`, `getProductId()`, `matches(int vid, int pid)`, `defaultIds()`
- `ScanResult(byte[] rawBytes, byte[] symbologyHeader, int packetCount, long timestampMillis)` — `getRawBytes()`, `getSymbologyHeader()`, `getPacketCount()`, `getTimestampMillis()`, `getText()`
- `ScannerCallback` — `onScanResult(ScanResult result)`, `onError(int errorCode, String message)`, `onDisconnected()`
- `TriggerCommand` — `START_DECODE(1)`, `STOP_DECODE(2)`, `getCode()`, `fromCode(int code)`
- `HidPosProtocol` — `REPORT_SIZE` (`64`), `INPUT_HEADER_SIZE` (`5`), `CONTINUATION_INDEX` (`63`), `MAX_PAYLOAD_PER_REPORT` (`58`), `INPUT_REPORT_ID` (`0x02`), `OUTPUT_REPORT_ID` (`0x04`), `SERIAL_OUTPUT_REPORT_ID` (`0xFD`), `buildTriggerReport(TriggerCommand)`, `translateEscapedCommand(String)`, `buildSerialCommandReport(byte[])`, `ReportAssembler`

---

## 6. Android 12 - 15 (targetSdk 35) Receiver Example

```java
IntentFilter filter = new IntentFilter(ScannerConfig.DEFAULT_PERMISSION_ACTION);
if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
    registerReceiver(usbPermissionReceiver, filter, Context.RECEIVER_NOT_EXPORTED);
} else {
    registerReceiver(usbPermissionReceiver, filter);
}
```
