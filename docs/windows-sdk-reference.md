# Windows SDK API Reference

Namespace: `HidPosScanner`  
Assembly: `windows/libs/HidPosScanner.dll` (`netstandard2.0`, AnyCPU for x86 and x64)  
Compatibility: Windows 10 / 11 (`.NET Framework 4.6.2+`, `.NET Framework 4.8`, `.NET 6 / 8+`)

---

## 1. Integration

Add a reference to `windows/libs/HidPosScanner.dll` (alongside `HidPosScanner.xml` for IntelliSense) or include `windows/HidPosScanner/HidPosScanner.csproj` directly in your solution.

No external native DLL or vendor driver installation is required. The library calls standard Windows `hid.dll`, `setupapi.dll`, and `kernel32.dll` APIs using Unicode (`CharSet.Unicode`), pinned overlapped I/O buffers, and architecture-safe `SP_DEVICE_INTERFACE_DETAIL_DATA` sizing (`cbSize = 8` on x64, `6` on x86).

> [!NOTE]
> On non-Windows platforms, protocol types (`HidPosProtocol`, `ScannerDeviceId`, `ScannerConfig`, `ScanResult`) remain fully usable for unit testing, while hardware I/O methods return `ScannerErrorCode.UnsupportedPlatform` (`-1008`).

---

## 2. Core Types Overview

| Type | Role |
| :--- | :--- |
| `ScannerClient` | Thread-safe `IDisposable` HID-POS client for sync read, continuous events, triggers, and serial commands |
| `ScannerConfig` | Immutable configuration built via `ScannerConfig.Defaults` or `ScannerConfig.Builder` |
| `ScannerDeviceId` | Immutable USB `VID:PID` pair with `DefaultIds` |
| `ScanResult` | Immutable decoded result (`Text`, `Length`, `PacketCount`, `Timestamp`, `GetRawBytes()`, `GetSymbologyHeader()`) |
| `ScanDataEventArgs` | Event payload containing `Result` |
| `ScannerErrorEventArgs` | Event payload containing `ErrorCode` and `Message` |
| `TriggerCommand` | Enum: `StartDecode = 1`, `StopDecode = 2` |
| `ScannerErrorCode` | Enum matching Android numeric codes + `Describe()` extension method |
| `HidPosProtocol` | Static 64-byte report builder, escape translator, 65-byte offset detector, and `ReportAssembler` |

---

## 3. Lifecycle & Call Flow

```mermaid
flowchart LR
    A["new ScannerClient(config)"] --> B["Open()"]
    B -->|"Ok (0)"| C["Read(...) or StartContinuousRead()"]
    C --> D["TriggerStart / TriggerStop / SendSerialCommand"]
    D --> E["StopContinuousRead() + Dispose()"]
```

---

## 4. `ScannerClient` Member Reference

### Constructors

```csharp
public ScannerClient()                      // Uses ScannerConfig.Defaults
public ScannerClient(ScannerConfig config)  // @since 1.0.0
```

### Properties & Events

```csharp
public bool IsOpen { get; }
public ScannerDeviceId ConnectedDeviceId { get; }
public ScannerConfig Config { get; }

public event EventHandler<ScanDataEventArgs> DataReceived;
public event EventHandler<ScannerErrorEventArgs> ErrorOccurred;
public event EventHandler Disconnected;
```

- Events are raised from the background reader thread **without** holding internal locks. Update UI controls via `Invoke` / `Dispatcher.Invoke` in WinForms or WPF apps.

### `Open()`

```csharp
public ScannerErrorCode Open() // @since 1.0.0 | Thread-safe
```

- **Summary**: Enumerates connected Windows HID devices, matches the first `VID:PID` in `Config.DeviceIds` with `InputReportByteLength >= 64`, configures input buffer count, and opens an overlapped handle.
- **Parameters**: None.
- **Returns**: `Ok` (`0`), `DeviceNotFound` (`-1004`), `AlreadyOpen` (`-1003`), `OpenFailed` (`-1006`), or `UnsupportedPlatform` (`-1008`).

```csharp
ScannerClient scanner = new ScannerClient(ScannerConfig.Defaults);
ScannerErrorCode code = scanner.Open();
```

### `Close()` / `Dispose()`

```csharp
public ScannerErrorCode Close() // @since 1.0.0 | Idempotent, thread-safe
public void Dispose()
```

- **Summary**: Signals cancellation, cancels pending overlapped I/O via `CancelIoEx`, waits for the reader thread to exit (up to 1500 ms), releases the device handle, and resets assembler state.
- **Returns**: `Ok` (`0`) for `Close()`.

```csharp
scanner.Close();
scanner.Dispose();
```

### `Read(out ScanResult result)` / `Read(int timeoutMs, out ScanResult result)`

```csharp
public ScannerErrorCode Read(out ScanResult result)                // Uses Config.DefaultReadTimeoutMs
public ScannerErrorCode Read(int timeoutMs, out ScanResult result) // @since 1.0.0 | Blocking
```

- **Summary**: Synchronously reads and reassembles one complete barcode. Trigger and serial writes may run concurrently; returns `AlreadyRunning` if continuous read or another `Read()` is active.

| Parameter | Type | Required | Range / Default | Description |
| :--- | :--- | :---: | :--- | :--- |
| `timeoutMs` | `int` | Yes | `< 0`, `0`, or `> 0` | `< 0`: wait until data or close; `0`: single immediate poll; `> 0`: wait up to `timeoutMs` ms |
| `result` | `out ScanResult` | Yes | Output | Populated on `Ok`; `null` otherwise |

- **Returns**: `Ok` (`0`), `UnsupportedPlatform` (`-1008`), `NotConnected` (`-1002`), `AlreadyRunning` (`-2006`), `Timeout` (`-2002`), `Disconnected` (`-2005`), `ProtocolError` (`-2003`), `BufferOverflow` (`-2004`), or `IoFailed` (`-2001`).

```csharp
ScannerErrorCode code = scanner.Read(2000, out ScanResult result);
if (code == ScannerErrorCode.Ok)
{
    Console.WriteLine(result.Text);
}
```

### `StartContinuousRead()` / `StopContinuousRead()`

```csharp
public ScannerErrorCode StartContinuousRead() // @since 1.0.0
public ScannerErrorCode StopContinuousRead()  // @since 1.0.0
```

- **Summary**: Starts or stops the dedicated background reader thread that raises `DataReceived`, `ErrorOccurred`, and `Disconnected`.
- **Returns**: `Ok` (`0`), `NotConnected` (`-1002`), `AlreadyRunning` (`-2006`), or `UnsupportedPlatform` (`-1008`).

```csharp
scanner.DataReceived += (s, e) => Console.WriteLine(e.Result.Text);
scanner.StartContinuousRead();
// Later:
scanner.StopContinuousRead();
```

### `TriggerStart(int timeoutMs)` / `TriggerStop(int timeoutMs)` / `SendTriggerCommand(TriggerCommand command, int timeoutMs)`

```csharp
public ScannerErrorCode TriggerStart(int timeoutMs)
public ScannerErrorCode TriggerStop(int timeoutMs)
public ScannerErrorCode SendTriggerCommand(TriggerCommand command, int timeoutMs) // @since 1.0.0
```

- **Summary**: Sends a padded 64-byte HID Output Report (`0x04`) over overlapped `WriteFile`.

| Parameter | Type | Required | Range / Default | Description |
| :--- | :--- | :---: | :--- | :--- |
| `command` | `TriggerCommand` | Yes | `StartDecode` / `StopDecode` | Trigger action |
| `timeoutMs` | `int` | Yes | `<= 0` uses config default (`1000`) | Write timeout in ms |

- **Returns**: `Ok` (`0`), `UnsupportedPlatform` (`-1008`), `InvalidCommand` (`-1007`), `NotConnected` (`-1002`), `Timeout` (`-2002`), `Disconnected` (`-2005`), or `IoFailed` (`-2001`).

```csharp
ScannerErrorCode code = scanner.TriggerStart(1000);
```

### `SendSerialCommand(string escapedCommand, int timeoutMs)`

```csharp
public ScannerErrorCode SendSerialCommand(string escapedCommand, int timeoutMs) // @since 1.0.0
```

- **Summary**: Translates C-style escape sequences and writes a padded `0xFD` vendor output report.

| Parameter | Type | Required | Range / Default | Description |
| :--- | :--- | :---: | :--- | :--- |
| `escapedCommand` | `string` | Yes | Translated length `1..62` bytes | Command string supporting `\r`, `\n`, `\t`, `\v`, `\a`, `\\`, `\xHH`, `\ooo` |
| `timeoutMs` | `int` | Yes | `<= 0` uses config default (`1000`) | Write timeout in ms |

- **Returns**: `Ok` (`0`), `UnsupportedPlatform` (`-1008`), `InvalidArgument` (`-1001`), `NotConnected` (`-1002`), `Timeout` (`-2002`), `Disconnected` (`-2005`), or `IoFailed` (`-2001`).

```csharp
ScannerErrorCode code = scanner.SendSerialCommand("\\x16T\\r!", 1000);
```

---

## 5. Supporting Types & `ScannerConfig`

### `ScannerConfig` Constants & Properties

- `StandardReadTimeoutMs = 1000`, `StandardWriteTimeoutMs = 1000`, `StandardMaxBarcodeBytes = 8192`, `StandardInputBufferCount = 64`
- `ScannerConfig.Defaults`
- `DeviceIds`, `DefaultReadTimeoutMs`, `DefaultWriteTimeoutMs`, `MaxBarcodeBytes`, `InputBufferCount`

### `ScannerConfig.Builder` Options

| Method | Default | Constraint | Description |
| :--- | :--- | :--- | :--- |
| `SetDeviceIds(IEnumerable<ScannerDeviceId>)` | 4 default IDs | Non-empty, no nulls | Replace supported `VID:PID` list |
| `AddDeviceId(ScannerDeviceId)` | - | Non-null | Append an additional `VID:PID` |
| `SetDefaultReadTimeoutMs(int)` | `1000` | Any `int` | Default timeout used by `Read(out ScanResult)` |
| `SetDefaultWriteTimeoutMs(int)` | `1000` | `> 0` | Fallback timeout for writes when `timeoutMs <= 0` |
| `SetMaxBarcodeBytes(int)` | `8192` | `>= 58` | Maximum assembled barcode payload size |
| `SetInputBufferCount(uint)` | `64` | `>= 2` | Windows HID driver input queue depth |

### `ScannerDeviceId`, `ScanResult`, Events, `TriggerCommand`, `HidPosProtocol`

- `ScannerDeviceId(int vendorId, int productId)` — `VendorId`, `ProductId`, `DefaultIds`, `Matches(int vendorId, int productId)`
- `ScanResult(byte[] rawBytes, byte[] symbologyHeader, int packetCount, DateTimeOffset timestamp)` — `GetRawBytes()`, `GetSymbologyHeader()`, `Length`, `PacketCount`, `Timestamp`, `Text`
- `ScanDataEventArgs(ScanResult result)` — `Result`
- `ScannerErrorEventArgs(ScannerErrorCode errorCode, string message)` — `ErrorCode`, `Message`
- `TriggerCommand` — `StartDecode = 1`, `StopDecode = 2`
- `HidPosProtocol` — `ReportSize` (`64`), `InputHeaderSize` (`5`), `ContinuationIndex` (`63`), `MaxPayloadPerReport` (`58`), `InputReportId` (`0x02`), `OutputReportId` (`0x04`), `SerialOutputReportId` (`0xFD`), `BuildTriggerReport(TriggerCommand)`, `TranslateEscapedCommand(string)`, `BuildSerialCommandReport(byte[])`, `GetReportOffset(byte[], int, int)`, `ReportAssembler`

---

## 6. Build & Run Tests

```bash
dotnet build windows/HidPosScanner.sln -c Release
dotnet run --project windows/HidPosScanner.Tests/HidPosScanner.Tests.csproj -c Release
```
