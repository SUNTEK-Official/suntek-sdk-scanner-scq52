using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace HidPosScanner
{
    /// <summary>
    /// Managed AnyCPU (x86/x64) Windows HID-POS barcode scanner client with overlapped I/O,
    /// pinned buffers, per-session handle lifetime, and thread-safe event delivery.
    /// </summary>
    public sealed class ScannerClient : IDisposable
    {
        private const int PollSliceMs = 200;

        private readonly ScannerConfig _config;
        private readonly object _stateLock = new object();

        private Session _currentSession;
        private bool _disposed;

        /// <summary>
        /// Per-open connection session isolating handles, stop events, assembler state, and
        /// reader thread lifetime. Resources are disposed strictly when Closing is true and ActiveOps reaches 0.
        /// </summary>
        private sealed class Session
        {
            public readonly SafeFileHandle Handle;
            public readonly ScannerDeviceId DeviceId;
            public readonly int InputReportLength;
            public readonly int OutputReportLength;
            public readonly HidPosProtocol.ReportAssembler Assembler;
            public readonly ManualResetEvent StopEvent = new ManualResetEvent(false);

            public bool Closing;
            public bool StopReadRequested;
            public bool SyncReadActive;
            public bool ContinuousActive;
            public Thread ReaderThread;
            public int ActiveOps;
            public bool ResourcesReleased;

            public Session(
                SafeFileHandle handle,
                ScannerDeviceId deviceId,
                int inputReportLength,
                int outputReportLength,
                int maxBarcodeBytes)
            {
                Handle = handle;
                DeviceId = deviceId;
                InputReportLength = inputReportLength;
                OutputReportLength = outputReportLength;
                Assembler = new HidPosProtocol.ReportAssembler(maxBarcodeBytes);
            }

            public void ReleaseResourcesLocked()
            {
                if (ResourcesReleased)
                {
                    return;
                }
                ResourcesReleased = true;
                Handle.Dispose();
                StopEvent.Dispose();
                Assembler.Reset();
            }
        }

        /// <summary>Raised on the background reader thread when a complete barcode is decoded.</summary>
        public event EventHandler<ScanDataEventArgs> DataReceived;

        /// <summary>Raised on the background reader thread when a protocol or I/O error occurs.</summary>
        public event EventHandler<ScannerErrorEventArgs> ErrorOccurred;

        /// <summary>Raised on the background reader thread if the scanner disconnects unexpectedly.</summary>
        public event EventHandler Disconnected;

        /// <summary>Initializes a new client using <see cref="ScannerConfig.Defaults"/>.</summary>
        public ScannerClient() : this(ScannerConfig.Defaults)
        {
        }

        /// <summary>Initializes a new client using the supplied <paramref name="config"/>.</summary>
        public ScannerClient(ScannerConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }

        /// <summary>Gets whether a scanner session is currently open.</summary>
        public bool IsOpen
        {
            get
            {
                lock (_stateLock)
                {
                    return _currentSession != null && !_currentSession.Closing;
                }
            }
        }

        /// <summary>Gets the matched USB VID:PID of the open scanner, or <c>null</c> when closed.</summary>
        public ScannerDeviceId ConnectedDeviceId
        {
            get
            {
                lock (_stateLock)
                {
                    return _currentSession != null ? _currentSession.DeviceId : null;
                }
            }
        }

        /// <summary>Gets the immutable configuration bound to this client.</summary>
        public ScannerConfig Config => _config;

        /// <summary>
        /// Enumerates connected Windows HID devices, opens the first matching HID-POS scanner,
        /// and configures its input buffer count.
        /// </summary>
        public ScannerErrorCode Open()
        {
            ThrowIfDisposed();
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return ScannerErrorCode.UnsupportedPlatform;
            }

            lock (_stateLock)
            {
                if (_currentSession != null)
                {
                    return ScannerErrorCode.AlreadyOpen;
                }

                ScannerErrorCode findResult = TryOpenMatchingDevice(
                    out SafeFileHandle handle,
                    out ScannerDeviceId matchedId,
                    out int inputLen,
                    out int outputLen);

                if (findResult != ScannerErrorCode.Ok)
                {
                    return findResult;
                }

                _currentSession = new Session(handle, matchedId, inputLen, outputLen, _config.MaxBarcodeBytes);
                return ScannerErrorCode.Ok;
            }
        }

        /// <summary>
        /// Detaches the active session, signals cancellation to in-flight reads, joins the reader
        /// thread if present, and releases OS handles once all active operations on the session exit.
        /// </summary>
        public ScannerErrorCode Close()
        {
            Session session;
            Thread toJoin;
            lock (_stateLock)
            {
                session = _currentSession;
                if (session == null)
                {
                    return ScannerErrorCode.Ok;
                }
                _currentSession = null;
                session.Closing = true;
                session.StopReadRequested = true;
                session.StopEvent.Set();
                toJoin = session.ReaderThread;
            }

            if (toJoin != null && toJoin != Thread.CurrentThread)
            {
                toJoin.Join(1500);
            }

            // Skip waiting when Close() is invoked from the reader callback itself; ReleaseOp() will clean up.
            bool onReaderThread = ReferenceEquals(toJoin, Thread.CurrentThread);
            lock (_stateLock)
            {
                if (!onReaderThread)
                {
                    long waitTicks = (long)(Stopwatch.Frequency * 1.5);
                    Stopwatch sw = Stopwatch.StartNew();
                    while (session.ActiveOps > 0 && sw.ElapsedTicks < waitTicks)
                    {
                        Monitor.Wait(_stateLock, 50);
                    }
                }
                if (session.ActiveOps == 0)
                {
                    session.ReleaseResourcesLocked();
                }
                // Any operation still unwinding (or running on callback thread) frees session resources in ReleaseOp().
            }
            return ScannerErrorCode.Ok;
        }

        /// <summary>
        /// Synchronously reads one complete barcode using <see cref="ScannerConfig.DefaultReadTimeoutMs"/>.
        /// </summary>
        public ScannerErrorCode Read(out ScanResult result)
        {
            return Read(_config.DefaultReadTimeoutMs, out result);
        }

        /// <summary>
        /// Synchronously reads and reassembles one complete barcode.
        /// </summary>
        /// <param name="timeoutMs">
        /// Less than 0 waits until data arrives or close; 0 performs one immediate poll;
        /// greater than 0 waits up to <paramref name="timeoutMs"/> milliseconds.
        /// </param>
        /// <param name="result">Populated on <see cref="ScannerErrorCode.Ok"/>; otherwise <c>null</c>.</param>
        public ScannerErrorCode Read(int timeoutMs, out ScanResult result)
        {
            result = null;
            ThrowIfDisposed();
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return ScannerErrorCode.UnsupportedPlatform;
            }

            Session session;
            lock (_stateLock)
            {
                session = _currentSession;
                if (session == null || session.Closing)
                {
                    return ScannerErrorCode.NotConnected;
                }
                if (session.ContinuousActive || session.SyncReadActive || session.ReaderThread != null)
                {
                    return ScannerErrorCode.AlreadyRunning;
                }
                session.SyncReadActive = true;
                session.StopEvent.Reset();
                session.ActiveOps++;
            }

            bool completed = false;
            try
            {
                Stopwatch sw = timeoutMs > 0 ? Stopwatch.StartNew() : null;
                long deadlineTicks = timeoutMs > 0
                    ? (long)Math.Ceiling((double)timeoutMs * Stopwatch.Frequency / 1000.0)
                    : 0L;

                while (true)
                {
                    lock (_stateLock)
                    {
                        if (session.Closing)
                        {
                            return ScannerErrorCode.NotConnected;
                        }
                    }

                    int sliceMs;
                    if (timeoutMs < 0)
                    {
                        sliceMs = PollSliceMs;
                    }
                    else if (timeoutMs == 0)
                    {
                        sliceMs = 1;
                    }
                    else
                    {
                        long remainingTicks = deadlineTicks - sw.ElapsedTicks;
                        if (remainingTicks <= 0)
                        {
                            return ScannerErrorCode.Timeout;
                        }
                        long remainingMs = (long)Math.Ceiling((double)remainingTicks * 1000.0 / Stopwatch.Frequency);
                        sliceMs = (int)Math.Min(Math.Max(remainingMs, 1L), PollSliceMs);
                    }

                    byte[] buffer = new byte[Math.Max(session.InputReportLength, HidPosProtocol.ReportSize)];
                    ScannerErrorCode ioCode = ReadReportOverlapped(
                        session,
                        buffer,
                        (uint)buffer.Length,
                        sliceMs,
                        out int bytesRead,
                        out bool canceled,
                        out _);

                    if (canceled)
                    {
                        lock (_stateLock)
                        {
                            return session.Closing ? ScannerErrorCode.NotConnected : ScannerErrorCode.Timeout;
                        }
                    }

                    if (ioCode == ScannerErrorCode.Ok && bytesRead > 0)
                    {
                        int offset = HidPosProtocol.GetReportOffset(buffer, bytesRead, session.InputReportLength);
                        try
                        {
                            ScanResult assembled;
                            lock (_stateLock)
                            {
                                assembled = session.Assembler.Append(buffer, offset, bytesRead - offset, DateTimeOffset.UtcNow);
                            }
                            if (assembled != null)
                            {
                                completed = true;
                                result = assembled;
                                return ScannerErrorCode.Ok;
                            }
                            continue;
                        }
                        catch (HidPosProtocol.ProtocolException ex)
                        {
                            return ex.ErrorCode;
                        }
                    }

                    if (ioCode == ScannerErrorCode.Disconnected)
                    {
                        DetachDisconnectedSession(session);
                        return ScannerErrorCode.Disconnected;
                    }
                    if (ioCode == ScannerErrorCode.Timeout)
                    {
                        if (timeoutMs == 0 || (timeoutMs > 0 && sw.ElapsedTicks >= deadlineTicks))
                        {
                            return ScannerErrorCode.Timeout;
                        }
                        continue;
                    }
                    return ioCode;
                }
            }
            finally
            {
                if (!completed)
                {
                    lock (_stateLock)
                    {
                        session.Assembler.Reset();
                    }
                }
                ReleaseOp(session, isSyncRead: true, isContinuousThread: false);
            }
        }

        /// <summary>
        /// Starts a background reader thread raising <see cref="DataReceived"/>, <see cref="ErrorOccurred"/>,
        /// and <see cref="Disconnected"/>. Trigger and serial writes may run concurrently.
        /// </summary>
        public ScannerErrorCode StartContinuousRead()
        {
            ThrowIfDisposed();
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return ScannerErrorCode.UnsupportedPlatform;
            }

            lock (_stateLock)
            {
                Session session = _currentSession;
                if (session == null || session.Closing)
                {
                    return ScannerErrorCode.NotConnected;
                }
                if (session.ContinuousActive || session.SyncReadActive || session.ReaderThread != null)
                {
                    return ScannerErrorCode.AlreadyRunning;
                }
                Thread thread = new Thread(() => RunContinuousLoop(session))
                {
                    IsBackground = true,
                    Name = "HidPosScanner-Reader"
                };
                session.StopReadRequested = false;
                session.StopEvent.Reset();
                session.ContinuousActive = true;
                session.ActiveOps++;
                session.ReaderThread = thread;
                try
                {
                    thread.Start();
                }
                catch
                {
                    session.ContinuousActive = false;
                    session.ReaderThread = null;
                    session.ActiveOps--;
                    throw;
                }
                return ScannerErrorCode.Ok;
            }
        }

        /// <summary>
        /// Stops the background reader thread without closing the open scanner session.
        /// </summary>
        public ScannerErrorCode StopContinuousRead()
        {
            Session session;
            Thread toJoin;
            lock (_stateLock)
            {
                session = _currentSession;
                if (session == null || (!session.ContinuousActive && session.ReaderThread == null))
                {
                    return ScannerErrorCode.Ok;
                }
                session.StopReadRequested = true;
                session.ContinuousActive = false;
                session.StopEvent.Set();
                toJoin = session.ReaderThread;
            }

            if (toJoin != null && toJoin != Thread.CurrentThread)
            {
                toJoin.Join(1500);
            }

            lock (_stateLock)
            {
                if (session.ReaderThread != null && !session.ReaderThread.IsAlive)
                {
                    session.ReaderThread = null;
                }
                if (session.ReaderThread == null && !session.Closing)
                {
                    session.StopReadRequested = false;
                    session.StopEvent.Reset();
                    session.Assembler.Reset();
                }
            }
            return ScannerErrorCode.Ok;
        }

        /// <summary>Sends a software trigger start report (<see cref="TriggerCommand.StartDecode"/>).</summary>
        public ScannerErrorCode TriggerStart(int timeoutMs)
        {
            return SendTriggerCommand(TriggerCommand.StartDecode, timeoutMs);
        }

        /// <summary>Sends a software trigger stop report (<see cref="TriggerCommand.StopDecode"/>).</summary>
        public ScannerErrorCode TriggerStop(int timeoutMs)
        {
            return SendTriggerCommand(TriggerCommand.StopDecode, timeoutMs);
        }

        /// <summary>Sends a 64-byte HID-POS software trigger output report (<c>0x04</c>).</summary>
        public ScannerErrorCode SendTriggerCommand(TriggerCommand command, int timeoutMs)
        {
            ThrowIfDisposed();
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return ScannerErrorCode.UnsupportedPlatform;
            }
            if (command != TriggerCommand.StartDecode && command != TriggerCommand.StopDecode)
            {
                return ScannerErrorCode.InvalidCommand;
            }
            byte[] report = HidPosProtocol.BuildTriggerReport(command);
            return WriteReport(report, timeoutMs);
        }

        /// <summary>
        /// Translates C-style escape sequences and writes a padded <c>0xFD</c> vendor output report.
        /// </summary>
        public ScannerErrorCode SendSerialCommand(string escapedCommand, int timeoutMs)
        {
            ThrowIfDisposed();
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return ScannerErrorCode.UnsupportedPlatform;
            }
            if (string.IsNullOrEmpty(escapedCommand))
            {
                return ScannerErrorCode.InvalidArgument;
            }
            try
            {
                byte[] payload = HidPosProtocol.TranslateEscapedCommand(escapedCommand);
                byte[] report = HidPosProtocol.BuildSerialCommandReport(payload);
                return WriteReport(report, timeoutMs);
            }
            catch (ArgumentException)
            {
                return ScannerErrorCode.InvalidArgument;
            }
        }

        /// <summary>Closes the active scanner session and marks this client as disposed.</summary>
        public void Dispose()
        {
            lock (_stateLock)
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;
            }
            Close();
        }

        private void RunContinuousLoop(Session session)
        {
            int consecutiveIoErrors = 0;
            try
            {
                while (true)
                {
                    lock (_stateLock)
                    {
                        if (session.Closing || session.StopReadRequested)
                        {
                            return;
                        }
                    }

                    byte[] buffer = new byte[Math.Max(session.InputReportLength, HidPosProtocol.ReportSize)];
                    ScannerErrorCode ioCode = ReadReportOverlapped(
                        session,
                        buffer,
                        (uint)buffer.Length,
                        PollSliceMs,
                        out int bytesRead,
                        out bool canceled,
                        out int win32Error);

                    if (canceled)
                    {
                        return;
                    }

                    if (ioCode == ScannerErrorCode.Ok && bytesRead > 0)
                    {
                        consecutiveIoErrors = 0;
                        int offset = HidPosProtocol.GetReportOffset(buffer, bytesRead, session.InputReportLength);
                        try
                        {
                            ScanResult assembled;
                            lock (_stateLock)
                            {
                                assembled = session.Assembler.Append(buffer, offset, bytesRead - offset, DateTimeOffset.UtcNow);
                            }
                            if (assembled != null)
                            {
                                DataReceived?.Invoke(this, new ScanDataEventArgs(assembled));
                            }
                        }
                        catch (HidPosProtocol.ProtocolException ex)
                        {
                            ErrorOccurred?.Invoke(this, new ScannerErrorEventArgs(ex.ErrorCode, ex.Message));
                        }
                    }
                    else if (ioCode == ScannerErrorCode.Disconnected)
                    {
                        if (DetachDisconnectedSession(session))
                        {
                            Disconnected?.Invoke(this, EventArgs.Empty);
                        }
                        return;
                    }
                    else if (ioCode == ScannerErrorCode.Timeout)
                    {
                        consecutiveIoErrors = 0;
                    }
                    else
                    {
                        consecutiveIoErrors++;
                        bool keepReporting;
                        lock (_stateLock)
                        {
                            keepReporting = !session.Closing && !session.StopReadRequested;
                        }
                        if (keepReporting)
                        {
                            string msg = win32Error != 0
                                ? ioCode.Describe() + " (Win32 error " + win32Error + ")"
                                : ioCode.Describe();
                            ErrorOccurred?.Invoke(this, new ScannerErrorEventArgs(ioCode, msg));
                            // Prevent 100%-CPU error storms on persistent USB/HID driver errors.
                            if (session.StopEvent.WaitOne(50))
                            {
                                return;
                            }
                            if (consecutiveIoErrors >= 5)
                            {
                                if (DetachDisconnectedSession(session))
                                {
                                    Disconnected?.Invoke(this, EventArgs.Empty);
                                }
                                return;
                            }
                        }
                    }
                }
            }
            finally
            {
                ReleaseOp(session, isSyncRead: false, isContinuousThread: true);
            }
        }

        private bool DetachDisconnectedSession(Session session)
        {
            lock (_stateLock)
            {
                if (ReferenceEquals(_currentSession, session))
                {
                    _currentSession = null;
                    session.Closing = true;
                    session.StopReadRequested = true;
                    session.StopEvent.Set();
                    return true;
                }
                return false;
            }
        }

        private void ReleaseOp(Session session, bool isSyncRead, bool isContinuousThread)
        {
            lock (_stateLock)
            {
                if (isSyncRead)
                {
                    session.SyncReadActive = false;
                }
                if (isContinuousThread)
                {
                    session.ContinuousActive = false;
                    if (ReferenceEquals(session.ReaderThread, Thread.CurrentThread))
                    {
                        session.ReaderThread = null;
                    }
                    if (!session.Closing)
                    {
                        session.StopReadRequested = false;
                        session.StopEvent.Reset();
                        session.Assembler.Reset();
                    }
                }
                session.ActiveOps--;
                if (session.Closing && session.ActiveOps == 0)
                {
                    session.ReleaseResourcesLocked();
                }
                Monitor.PulseAll(_stateLock);
            }
        }

        private ScannerErrorCode WriteReport(byte[] report, int timeoutMs)
        {
            Session session;
            lock (_stateLock)
            {
                session = _currentSession;
                if (session == null || session.Closing)
                {
                    return ScannerErrorCode.NotConnected;
                }
                if (session.OutputReportLength <= 0)
                {
                    return ScannerErrorCode.IoFailed;
                }
                session.ActiveOps++;
            }

            try
            {
                int targetSize = Math.Max(session.OutputReportLength, report.Length);
                byte[] padded = new byte[targetSize];
                Buffer.BlockCopy(report, 0, padded, 0, report.Length);
                int effectiveTimeout = timeoutMs > 0 ? timeoutMs : _config.DefaultWriteTimeoutMs;
                ScannerErrorCode writeCode = WriteReportOverlapped(session.Handle, padded, (uint)padded.Length, effectiveTimeout);
                if (writeCode == ScannerErrorCode.Disconnected)
                {
                    DetachDisconnectedSession(session);
                }
                return writeCode;
            }
            finally
            {
                ReleaseOp(session, isSyncRead: false, isContinuousThread: false);
            }
        }

        private ScannerErrorCode TryOpenMatchingDevice(
            out SafeFileHandle matchedHandle,
            out ScannerDeviceId matchedId,
            out int inputLen,
            out int outputLen)
        {
            matchedHandle = null;
            matchedId = null;
            inputLen = 0;
            outputLen = 0;

            NativeHidApi.HidD_GetHidGuid(out Guid hidGuid);
            IntPtr infoSet = NativeHidApi.SetupDiGetClassDevsW(
                ref hidGuid,
                IntPtr.Zero,
                IntPtr.Zero,
                NativeHidApi.DIGCF_PRESENT | NativeHidApi.DIGCF_DEVICEINTERFACE);

            if (infoSet == NativeHidApi.InvalidHandleValue)
            {
                return ScannerErrorCode.OpenFailed;
            }

            try
            {
                SafeFileHandle fallbackHandle = null;
                ScannerDeviceId fallbackId = null;
                int fallbackIn = 0;
                int fallbackOut = 0;
                try
                {
                    foreach (ScannerDeviceId candidate in _config.DeviceIds)
                    {
                        uint index = 0;
                        while (true)
                        {
                            NativeHidApi.SP_DEVICE_INTERFACE_DATA ifaceData = new NativeHidApi.SP_DEVICE_INTERFACE_DATA();
                            ifaceData.cbSize = (uint)Marshal.SizeOf(typeof(NativeHidApi.SP_DEVICE_INTERFACE_DATA));
                            if (!NativeHidApi.SetupDiEnumDeviceInterfaces(infoSet, IntPtr.Zero, ref hidGuid, index, ref ifaceData))
                            {
                                break;
                            }
                            index++;

                            NativeHidApi.SetupDiGetDeviceInterfaceDetailW(infoSet, ref ifaceData, IntPtr.Zero, 0, out uint requiredSize, IntPtr.Zero);
                            if (requiredSize == 0)
                            {
                                continue;
                            }

                            IntPtr detailBuffer = Marshal.AllocHGlobal((int)requiredSize);
                            try
                            {
                                // Windows x64 requires cbSize = 8; x86 Unicode requires cbSize = 6.
                                Marshal.WriteInt32(detailBuffer, IntPtr.Size == 8 ? 8 : 6);
                                if (!NativeHidApi.SetupDiGetDeviceInterfaceDetailW(
                                        infoSet,
                                        ref ifaceData,
                                        detailBuffer,
                                        requiredSize,
                                        out _,
                                        IntPtr.Zero))
                                {
                                    continue;
                                }

                                string devicePath = Marshal.PtrToStringUni(IntPtr.Add(detailBuffer, 4));
                                SafeFileHandle handle = NativeHidApi.CreateFileW(
                                    devicePath,
                                    NativeHidApi.GENERIC_READ | NativeHidApi.GENERIC_WRITE,
                                    NativeHidApi.FILE_SHARE_READ | NativeHidApi.FILE_SHARE_WRITE,
                                    IntPtr.Zero,
                                    NativeHidApi.OPEN_EXISTING,
                                    NativeHidApi.FILE_FLAG_OVERLAPPED,
                                    IntPtr.Zero);

                                if (handle == null || handle.IsInvalid)
                                {
                                    handle?.Dispose();
                                    continue;
                                }

                                NativeHidApi.HIDD_ATTRIBUTES attrs = new NativeHidApi.HIDD_ATTRIBUTES();
                                attrs.Size = (uint)Marshal.SizeOf(typeof(NativeHidApi.HIDD_ATTRIBUTES));
                                if (NativeHidApi.HidD_GetAttributes(handle, ref attrs)
                                    && candidate.Matches(attrs.VendorID, attrs.ProductID)
                                    && TryReadCaps(handle, out int capsIn, out int capsOut)
                                    && capsIn >= HidPosProtocol.ReportSize)
                                {
                                    // Prefer bidirectional HID-POS collections (capsOut >= 64) over input-only collections.
                                    if (capsOut >= HidPosProtocol.ReportSize)
                                    {
                                        fallbackHandle?.Dispose();
                                        NativeHidApi.HidD_SetNumInputBuffers(handle, _config.InputBufferCount);
                                        matchedHandle = handle;
                                        matchedId = candidate;
                                        inputLen = capsIn;
                                        outputLen = capsOut;
                                        return ScannerErrorCode.Ok;
                                    }
                                    if (fallbackHandle == null)
                                    {
                                        fallbackHandle = handle;
                                        fallbackId = candidate;
                                        fallbackIn = capsIn;
                                        fallbackOut = capsOut;
                                        continue;
                                    }
                                }

                                handle.Dispose();
                            }
                            finally
                            {
                                Marshal.FreeHGlobal(detailBuffer);
                            }
                        }
                    }
                    if (fallbackHandle != null)
                    {
                        NativeHidApi.HidD_SetNumInputBuffers(fallbackHandle, _config.InputBufferCount);
                        matchedHandle = fallbackHandle;
                        fallbackHandle = null;
                        matchedId = fallbackId;
                        inputLen = fallbackIn;
                        outputLen = fallbackOut;
                        return ScannerErrorCode.Ok;
                    }
                    return ScannerErrorCode.DeviceNotFound;
                }
                finally
                {
                    fallbackHandle?.Dispose();
                }
            }
            finally
            {
                NativeHidApi.SetupDiDestroyDeviceInfoList(infoSet);
            }
        }

        private static bool TryReadCaps(SafeFileHandle handle, out int inputLen, out int outputLen)
        {
            inputLen = 0;
            outputLen = 0;
            if (!NativeHidApi.HidD_GetPreparsedData(handle, out IntPtr preparsed))
            {
                return false;
            }
            try
            {
                if (NativeHidApi.HidP_GetCaps(preparsed, out NativeHidApi.HIDP_CAPS caps) < 0)
                {
                    return false;
                }
                inputLen = caps.InputReportByteLength;
                outputLen = caps.OutputReportByteLength;
                return true;
            }
            finally
            {
                NativeHidApi.HidD_FreePreparsedData(preparsed);
            }
        }

        private static ScannerErrorCode ReadReportOverlapped(
            Session session,
            byte[] buffer,
            uint length,
            int timeoutMs,
            out int bytesRead,
            out bool canceled,
            out int win32Error)
        {
            bytesRead = 0;
            canceled = false;
            win32Error = 0;
            using (ManualResetEvent ioEvent = new ManualResetEvent(false))
            {
                bool refAdded = false;
                bool ioPending = false;
                GCHandle pinned = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                NativeOverlapped overlapped = default(NativeOverlapped);
                try
                {
                    ioEvent.SafeWaitHandle.DangerousAddRef(ref refAdded);
                    overlapped.EventHandle = ioEvent.SafeWaitHandle.DangerousGetHandle();

                    bool ok = NativeHidApi.ReadFile(
                        session.Handle,
                        pinned.AddrOfPinnedObject(),
                        length,
                        out uint readNow,
                        ref overlapped);
                    if (ok)
                    {
                        bytesRead = (int)readNow;
                        return ScannerErrorCode.Ok;
                    }

                    int err = Marshal.GetLastWin32Error();
                    if (err != NativeHidApi.ERROR_IO_PENDING)
                    {
                        win32Error = err;
                        return MapWin32Error(err);
                    }

                    ioPending = true;
                    int signaled = WaitHandle.WaitAny(new WaitHandle[] { session.StopEvent, ioEvent }, timeoutMs);
                    if (signaled == 1)
                    {
                        ioPending = false;
                        if (NativeHidApi.GetOverlappedResult(session.Handle, ref overlapped, out uint completed, false))
                        {
                            bytesRead = (int)completed;
                            return ScannerErrorCode.Ok;
                        }
                        int getErr = Marshal.GetLastWin32Error();
                        win32Error = getErr;
                        return MapWin32Error(getErr);
                    }

                    // Rescue packets that completed between WaitAny timeout and CancelIoEx.
                    ioPending = false;
                    NativeHidApi.CancelIoEx(session.Handle, ref overlapped);
                    if (NativeHidApi.GetOverlappedResult(session.Handle, ref overlapped, out uint drainedBytes, true) && drainedBytes > 0)
                    {
                        bytesRead = (int)drainedBytes;
                        return ScannerErrorCode.Ok;
                    }
                    canceled = signaled == 0;
                    return ScannerErrorCode.Timeout;
                }
                finally
                {
                    if (ioPending)
                    {
                        // Always drain pending kernel I/O before unpinning buffer or unwinding NativeOverlapped.
                        NativeHidApi.CancelIoEx(session.Handle, ref overlapped);
                        NativeHidApi.GetOverlappedResult(session.Handle, ref overlapped, out _, true);
                    }
                    if (refAdded)
                    {
                        ioEvent.SafeWaitHandle.DangerousRelease();
                    }
                    pinned.Free();
                }
            }
        }

        private static ScannerErrorCode WriteReportOverlapped(SafeFileHandle handle, byte[] buffer, uint length, int timeoutMs)
        {
            using (ManualResetEvent ioEvent = new ManualResetEvent(false))
            {
                bool refAdded = false;
                bool ioPending = false;
                GCHandle pinned = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                NativeOverlapped overlapped = default(NativeOverlapped);
                try
                {
                    ioEvent.SafeWaitHandle.DangerousAddRef(ref refAdded);
                    overlapped.EventHandle = ioEvent.SafeWaitHandle.DangerousGetHandle();

                    bool ok = NativeHidApi.WriteFile(handle, pinned.AddrOfPinnedObject(), length, out uint writtenNow, ref overlapped);
                    if (ok)
                    {
                        return writtenNow == length ? ScannerErrorCode.Ok : ScannerErrorCode.IoFailed;
                    }

                    int err = Marshal.GetLastWin32Error();
                    if (err != NativeHidApi.ERROR_IO_PENDING)
                    {
                        return MapWin32Error(err);
                    }

                    ioPending = true;
                    if (ioEvent.WaitOne(timeoutMs))
                    {
                        ioPending = false;
                        if (NativeHidApi.GetOverlappedResult(handle, ref overlapped, out uint completed, false))
                        {
                            return completed == length ? ScannerErrorCode.Ok : ScannerErrorCode.IoFailed;
                        }
                        return MapWin32Error(Marshal.GetLastWin32Error());
                    }

                    return ScannerErrorCode.Timeout;
                }
                finally
                {
                    if (ioPending)
                    {
                        NativeHidApi.CancelIoEx(handle, ref overlapped);
                        NativeHidApi.GetOverlappedResult(handle, ref overlapped, out _, true);
                    }
                    if (refAdded)
                    {
                        ioEvent.SafeWaitHandle.DangerousRelease();
                    }
                    pinned.Free();
                }
            }
        }

        private static ScannerErrorCode MapWin32Error(int win32Error)
        {
            switch (win32Error)
            {
                case NativeHidApi.ERROR_FILE_NOT_FOUND:
                case NativeHidApi.ERROR_INVALID_HANDLE:
                case NativeHidApi.ERROR_NOT_READY:
                case NativeHidApi.ERROR_BAD_COMMAND:
                case NativeHidApi.ERROR_GEN_FAILURE:
                case NativeHidApi.ERROR_DEV_NOT_EXIST:
                case NativeHidApi.ERROR_NO_SUCH_DEVICE:
                case NativeHidApi.ERROR_IO_DEVICE:
                case NativeHidApi.ERROR_DEVICE_NOT_CONNECTED:
                case NativeHidApi.ERROR_NOT_FOUND:
                    return ScannerErrorCode.Disconnected;
                case NativeHidApi.ERROR_OPERATION_ABORTED:
                    return ScannerErrorCode.Timeout;
                default:
                    return ScannerErrorCode.IoFailed;
            }
        }

        private void ThrowIfDisposed()
        {
            lock (_stateLock)
            {
                if (_disposed)
                {
                    throw new ObjectDisposedException(nameof(ScannerClient));
                }
            }
        }
    }
}
