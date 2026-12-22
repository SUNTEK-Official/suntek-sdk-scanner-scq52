package com.scanner.hidpos;

import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.hardware.usb.UsbConstants;
import android.hardware.usb.UsbDevice;
import android.hardware.usb.UsbDeviceConnection;
import android.hardware.usb.UsbEndpoint;
import android.hardware.usb.UsbInterface;
import android.hardware.usb.UsbManager;
import android.os.Build;
import android.util.Log;

import java.util.Map;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicBoolean;

/**
 * Thread-safe Android USB Host client for 64-byte HID-POS barcode scanners.
 */
public class HidPosScanner {
    private static final String LOG_TAG = "HidPosScanner";
    private static final int POLL_SLICE_MS = 200;

    private final Context appContext;
    private final ScannerConfig config;
    private final Object lock = new Object();

    private Session currentSession;
    private volatile int lastErrorCode = ScannerErrorCode.OK;

    /**
     * Per-open connection session isolating handles, assembler state, and reader thread lifetime
     * so stale threads from a closed session can never affect a newly opened session.
     */
    private static final class Session {
        final UsbManager manager;
        final UsbDevice device;
        final UsbInterface hidInterface;
        final UsbDeviceConnection connection;
        final UsbEndpoint endpointIn;
        final UsbEndpoint endpointOut;
        final ScannerDeviceId deviceId;
        final HidPosProtocol.ReportAssembler assembler;
        final AtomicBoolean closing = new AtomicBoolean(false);
        final AtomicBoolean stopReadRequested = new AtomicBoolean(false);

        boolean syncReadActive = false;
        boolean continuousActive = false;
        Thread readerThread = null;
        int activeOps = 0;
        boolean resourcesReleased = false;

        Session(
                UsbManager manager,
                UsbDevice device,
                UsbInterface hidInterface,
                UsbDeviceConnection connection,
                UsbEndpoint endpointIn,
                UsbEndpoint endpointOut,
                ScannerDeviceId deviceId,
                int maxBarcodeBytes) {
            this.manager = manager;
            this.device = device;
            this.hidInterface = hidInterface;
            this.connection = connection;
            this.endpointIn = endpointIn;
            this.endpointOut = endpointOut;
            this.deviceId = deviceId;
            this.assembler = new HidPosProtocol.ReportAssembler(maxBarcodeBytes);
        }

        void releaseResources() {
            if (resourcesReleased) {
                return;
            }
            resourcesReleased = true;
            connection.releaseInterface(hidInterface);
            connection.close();
            assembler.reset();
        }
    }

    public HidPosScanner(Context context) {
        this(context, ScannerConfig.defaults());
    }

    public HidPosScanner(Context context, ScannerConfig config) {
        if (context == null) {
            throw new IllegalArgumentException("context must not be null");
        }
        if (config == null) {
            throw new IllegalArgumentException("config must not be null");
        }
        this.appContext = context.getApplicationContext();
        this.config = config;
    }

    /**
     * Finds the first attached matching HID-POS scanner, requests USB permission if needed,
     * claims a HID interface exposing both IN and OUT endpoints, and opens a new session.
     */
    public int open() {
        synchronized (lock) {
            if (currentSession != null) {
                return setLastError(ScannerErrorCode.ERR_ALREADY_OPEN);
            }
            UsbManager manager = (UsbManager) appContext.getSystemService(Context.USB_SERVICE);
            if (manager == null) {
                return setLastError(ScannerErrorCode.ERR_OPEN_FAILED);
            }

            UsbDevice target = findMatchingDevice(manager);
            if (target == null) {
                return setLastError(ScannerErrorCode.ERR_DEVICE_NOT_FOUND);
            }

            if (!manager.hasPermission(target)) {
                requestPermissionInternal(manager, target);
                return setLastError(ScannerErrorCode.ERR_PERMISSION_REQUIRED);
            }

            InterfaceBinding binding = selectHidInterface(target);
            if (binding == null) {
                return setLastError(ScannerErrorCode.ERR_OPEN_FAILED);
            }

            UsbDeviceConnection conn = manager.openDevice(target);
            if (conn == null) {
                return setLastError(ScannerErrorCode.ERR_OPEN_FAILED);
            }
            if (!conn.claimInterface(binding.hidInterface, true)) {
                conn.close();
                return setLastError(ScannerErrorCode.ERR_OPEN_FAILED);
            }

            ScannerDeviceId deviceId = new ScannerDeviceId(target.getVendorId(), target.getProductId());
            currentSession = new Session(
                    manager,
                    target,
                    binding.hidInterface,
                    conn,
                    binding.endpointIn,
                    binding.endpointOut,
                    deviceId,
                    config.getMaxBarcodeBytes());
            return setLastError(ScannerErrorCode.OK);
        }
    }

    /**
     * Stops any active continuous read loop, detaches the current session, and releases
     * the USB interface and connection once in-flight transfers exit.
     */
    public int close() {
        Session session;
        Thread threadToJoin;
        synchronized (lock) {
            session = currentSession;
            if (session == null) {
                return setLastError(ScannerErrorCode.OK);
            }
            currentSession = null;
            session.closing.set(true);
            session.stopReadRequested.set(true);
            threadToJoin = session.readerThread;
        }

        if (threadToJoin != null && threadToJoin != Thread.currentThread()) {
            try {
                threadToJoin.join(1000);
            } catch (InterruptedException ignored) {
                Thread.currentThread().interrupt();
            }
        }

        // Skip waiting when close() is invoked from the reader callback itself; releaseOp() will clean up.
        boolean onReaderThread = (threadToJoin == Thread.currentThread());
        synchronized (lock) {
            if (!onReaderThread) {
                long waitDeadline = System.nanoTime() + TimeUnit.MILLISECONDS.toNanos(1000);
                while (session.activeOps > 0) {
                    long remainingNanos = waitDeadline - System.nanoTime();
                    if (remainingNanos <= 0) {
                        break;
                    }
                    long remainingMs = (remainingNanos + 999_999L) / 1_000_000L;
                    try {
                        lock.wait(remainingMs);
                    } catch (InterruptedException ignored) {
                        Thread.currentThread().interrupt();
                        break;
                    }
                }
            }
            if (session.activeOps == 0) {
                session.releaseResources();
            }
            // If an op is still blocked past the join grace window (or on callback thread), releaseOp() cleans up.
            return setLastError(ScannerErrorCode.OK);
        }
    }

    /**
     * Requests USB permission explicitly for the first matching connected scanner.
     */
    public int requestPermission() {
        synchronized (lock) {
            UsbManager manager = (UsbManager) appContext.getSystemService(Context.USB_SERVICE);
            if (manager == null) {
                return setLastError(ScannerErrorCode.ERR_OPEN_FAILED);
            }
            UsbDevice target = findMatchingDevice(manager);
            if (target == null) {
                return setLastError(ScannerErrorCode.ERR_DEVICE_NOT_FOUND);
            }
            if (manager.hasPermission(target)) {
                return setLastError(ScannerErrorCode.OK);
            }
            requestPermissionInternal(manager, target);
            return setLastError(ScannerErrorCode.ERR_PERMISSION_REQUIRED);
        }
    }

    public boolean isOpen() {
        synchronized (lock) {
            return currentSession != null && !currentSession.closing.get();
        }
    }

    public ScannerDeviceId getConnectedDeviceId() {
        synchronized (lock) {
            return currentSession != null ? currentSession.deviceId : null;
        }
    }

    public int getLastErrorCode() {
        return lastErrorCode;
    }

    public ScannerConfig getConfig() {
        return config;
    }

    /**
     * Reads a single complete barcode synchronously using {@link ScannerConfig#getDefaultReadTimeoutMs()}.
     */
    public ScanResult read() {
        return read(config.getDefaultReadTimeoutMs());
    }

    /**
     * Reads a single complete barcode synchronously.
     *
     * @param timeoutMs {@code < 0} waits until data arrives or the device closes;
     *                  {@code == 0} performs one immediate poll attempt;
     *                  {@code > 0} waits up to {@code timeoutMs} milliseconds.
     * @return decoded {@link ScanResult}, or {@code null} on timeout/error (inspect {@link #getLastErrorCode()}).
     */
    public ScanResult read(int timeoutMs) {
        Session session;
        synchronized (lock) {
            session = currentSession;
            if (session == null || session.closing.get()) {
                setLastError(ScannerErrorCode.ERR_NOT_CONNECTED);
                return null;
            }
            if (session.continuousActive || session.syncReadActive || session.readerThread != null) {
                setLastError(ScannerErrorCode.ERR_ALREADY_RUNNING);
                return null;
            }
            session.syncReadActive = true;
            session.activeOps++;
        }

        boolean completed = false;
        try {
            byte[] packet = new byte[HidPosProtocol.REPORT_SIZE];
            long deadlineNanos = timeoutMs > 0
                    ? System.nanoTime() + TimeUnit.MILLISECONDS.toNanos(timeoutMs)
                    : 0L;

            while (true) {
                if (session.closing.get()) {
                    setLastError(ScannerErrorCode.ERR_NOT_CONNECTED);
                    return null;
                }

                int sliceTimeout;
                if (timeoutMs < 0) {
                    sliceTimeout = POLL_SLICE_MS;
                } else if (timeoutMs == 0) {
                    sliceTimeout = 1;
                } else {
                    long remainingNanos = deadlineNanos - System.nanoTime();
                    if (remainingNanos <= 0) {
                        setLastError(ScannerErrorCode.ERR_TIMEOUT);
                        return null;
                    }
                    long remainingMs = (remainingNanos + 999_999L) / 1_000_000L;
                    sliceTimeout = (int) Math.min(remainingMs, POLL_SLICE_MS);
                }

                int bytesRead = session.connection.bulkTransfer(session.endpointIn, packet, packet.length, sliceTimeout);
                if (bytesRead > 0) {
                    try {
                        ScanResult result;
                        synchronized (lock) {
                            result = session.assembler.append(packet, bytesRead, System.currentTimeMillis());
                        }
                        if (result != null) {
                            completed = true;
                            setLastError(ScannerErrorCode.OK);
                            return result;
                        }
                        continue;
                    } catch (HidPosProtocol.ProtocolException ex) {
                        setLastError(ex.getErrorCode());
                        return null;
                    }
                }

                if (timeoutMs == 0) {
                    setLastError(ScannerErrorCode.ERR_TIMEOUT);
                    return null;
                }
                if (bytesRead < 0) {
                    if (session.closing.get()) {
                        setLastError(ScannerErrorCode.ERR_NOT_CONNECTED);
                        return null;
                    }
                    if (!isDeviceStillAttached(session)) {
                        detachDisconnectedSession(session);
                        setLastError(ScannerErrorCode.ERR_DISCONNECTED);
                        return null;
                    }
                    if (timeoutMs > 0 && deadlineNanos - System.nanoTime() <= 0) {
                        setLastError(ScannerErrorCode.ERR_TIMEOUT);
                        return null;
                    }
                } else if (timeoutMs > 0 && deadlineNanos - System.nanoTime() <= 0) {
                    setLastError(ScannerErrorCode.ERR_TIMEOUT);
                    return null;
                }
            }
        } finally {
            if (!completed) {
                synchronized (lock) {
                    session.assembler.reset();
                }
            }
            releaseOp(session, true, false);
        }
    }

    /**
     * Starts a background thread that delivers complete barcodes to {@code callback}.
     * Trigger and serial write calls may execute concurrently while continuous reading is active.
     */
    public int startContinuousRead(final ScannerCallback callback) {
        if (callback == null) {
            return setLastError(ScannerErrorCode.ERR_INVALID_ARGUMENT);
        }
        synchronized (lock) {
            final Session session = currentSession;
            if (session == null || session.closing.get()) {
                return setLastError(ScannerErrorCode.ERR_NOT_CONNECTED);
            }
            if (session.continuousActive || session.syncReadActive || session.readerThread != null) {
                return setLastError(ScannerErrorCode.ERR_ALREADY_RUNNING);
            }
            Thread thread = new Thread(() -> runContinuousLoop(session, callback), "HidPosScanner-Reader");
            thread.setDaemon(true);
            session.stopReadRequested.set(false);
            session.continuousActive = true;
            session.activeOps++;
            session.readerThread = thread;
            try {
                thread.start();
            } catch (RuntimeException ex) {
                session.continuousActive = false;
                session.readerThread = null;
                session.activeOps--;
                throw ex;
            }
            return setLastError(ScannerErrorCode.OK);
        }
    }

    /**
     * Stops the continuous reader thread and waits up to 1000 ms for clean exit.
     */
    public int stopContinuousRead() {
        Session session;
        Thread threadToJoin;
        synchronized (lock) {
            session = currentSession;
            if (session == null) {
                return setLastError(ScannerErrorCode.OK);
            }
            session.stopReadRequested.set(true);
            session.continuousActive = false;
            threadToJoin = session.readerThread;
        }
        if (threadToJoin != null && threadToJoin != Thread.currentThread()) {
            try {
                threadToJoin.join(1000);
            } catch (InterruptedException ignored) {
                Thread.currentThread().interrupt();
            }
        }
        synchronized (lock) {
            if (session.readerThread != null && !session.readerThread.isAlive()) {
                session.readerThread = null;
            }
            if (session.readerThread == null) {
                session.stopReadRequested.set(false);
                session.assembler.reset();
            }
        }
        return setLastError(ScannerErrorCode.OK);
    }

    public int triggerStart(int timeoutMs) {
        return sendTriggerCommand(TriggerCommand.START_DECODE, timeoutMs);
    }

    public int triggerStop(int timeoutMs) {
        return sendTriggerCommand(TriggerCommand.STOP_DECODE, timeoutMs);
    }

    /**
     * Sends a software trigger command report (0x04) over the USB OUT endpoint.
     */
    public int sendTriggerCommand(TriggerCommand command, int timeoutMs) {
        if (command == null) {
            return setLastError(ScannerErrorCode.ERR_INVALID_COMMAND);
        }
        byte[] report = HidPosProtocol.buildTriggerReport(command);
        return writeReport(report, timeoutMs);
    }

    /**
     * Translates an escaped serial command string and writes it as a 0xFD HID output report.
     */
    public int sendSerialCommand(String escapedCommand, int timeoutMs) {
        if (escapedCommand == null || escapedCommand.isEmpty()) {
            return setLastError(ScannerErrorCode.ERR_INVALID_ARGUMENT);
        }
        try {
            byte[] payload = HidPosProtocol.translateEscapedCommand(escapedCommand);
            byte[] report = HidPosProtocol.buildSerialCommandReport(payload);
            return writeReport(report, timeoutMs);
        } catch (IllegalArgumentException ex) {
            return setLastError(ScannerErrorCode.ERR_INVALID_ARGUMENT);
        }
    }

    private int writeReport(byte[] report, int timeoutMs) {
        int effectiveTimeout = timeoutMs > 0 ? timeoutMs : config.getDefaultWriteTimeoutMs();
        Session session;
        synchronized (lock) {
            session = currentSession;
            if (session == null || session.closing.get()) {
                return setLastError(ScannerErrorCode.ERR_NOT_CONNECTED);
            }
            session.activeOps++;
        }
        try {
            int written = session.connection.bulkTransfer(session.endpointOut, report, report.length, effectiveTimeout);
            if (written != report.length) {
                Log.w(LOG_TAG, "HID write incomplete: written=" + written + ", expected=" + report.length);
                return setLastError(ScannerErrorCode.ERR_IO_FAILED);
            }
            return setLastError(ScannerErrorCode.OK);
        } finally {
            releaseOp(session, false, false);
        }
    }

    private void runContinuousLoop(Session session, ScannerCallback callback) {
        try {
            byte[] packet = new byte[HidPosProtocol.REPORT_SIZE];
            while (!session.closing.get() && !session.stopReadRequested.get()) {
                int bytesRead = session.connection.bulkTransfer(session.endpointIn, packet, packet.length, POLL_SLICE_MS);
                if (session.closing.get() || session.stopReadRequested.get()) {
                    return;
                }
                if (bytesRead > 0) {
                    try {
                        ScanResult result;
                        synchronized (lock) {
                            result = session.assembler.append(packet, bytesRead, System.currentTimeMillis());
                        }
                        if (result != null) {
                            callback.onScanResult(result);
                        }
                    } catch (HidPosProtocol.ProtocolException ex) {
                        setLastError(ex.getErrorCode());
                        callback.onError(ex.getErrorCode(), ex.getMessage());
                    }
                } else if (bytesRead < 0) {
                    if (!isDeviceStillAttached(session)) {
                        boolean notify = detachDisconnectedSession(session);
                        if (notify) {
                            setLastError(ScannerErrorCode.ERR_DISCONNECTED);
                            callback.onDisconnected();
                        }
                        return;
                    }
                    // Guard against tight-spin loops when bulkTransfer fails immediately while still attached.
                    try {
                        Thread.sleep(10);
                    } catch (InterruptedException ignored) {
                        Thread.currentThread().interrupt();
                        return;
                    }
                }
            }
        } finally {
            releaseOp(session, false, true);
        }
    }

    private boolean detachDisconnectedSession(Session session) {
        synchronized (lock) {
            if (currentSession == session) {
                currentSession = null;
                session.closing.set(true);
                session.stopReadRequested.set(true);
                return true;
            }
            return false;
        }
    }

    private void releaseOp(Session session, boolean isSyncRead, boolean isContinuousThread) {
        synchronized (lock) {
            if (isSyncRead) {
                session.syncReadActive = false;
            }
            if (isContinuousThread) {
                session.continuousActive = false;
                if (session.readerThread == Thread.currentThread()) {
                    session.readerThread = null;
                }
            }
            session.activeOps--;
            if (session.closing.get() && session.activeOps == 0) {
                session.releaseResources();
            }
            lock.notifyAll();
        }
    }

    private UsbDevice findMatchingDevice(UsbManager manager) {
        Map<String, UsbDevice> devices = manager.getDeviceList();
        if (devices == null) {
            return null;
        }
        for (ScannerDeviceId candidate : config.getDeviceIds()) {
            for (UsbDevice device : devices.values()) {
                if (candidate.matches(device.getVendorId(), device.getProductId())) {
                    return device;
                }
            }
        }
        return null;
    }

    private static final class InterfaceBinding {
        final UsbInterface hidInterface;
        final UsbEndpoint endpointIn;
        final UsbEndpoint endpointOut;

        InterfaceBinding(UsbInterface hidInterface, UsbEndpoint endpointIn, UsbEndpoint endpointOut) {
            this.hidInterface = hidInterface;
            this.endpointIn = endpointIn;
            this.endpointOut = endpointOut;
        }
    }

    private InterfaceBinding selectHidInterface(UsbDevice device) {
        InterfaceBinding fallback = null;
        for (int i = 0; i < device.getInterfaceCount(); i++) {
            UsbInterface intf = device.getInterface(i);
            UsbEndpoint inEp = null;
            UsbEndpoint outEp = null;
            for (int j = 0; j < intf.getEndpointCount(); j++) {
                UsbEndpoint ep = intf.getEndpoint(j);
                if (ep.getDirection() == UsbConstants.USB_DIR_IN && inEp == null) {
                    inEp = ep;
                } else if (ep.getDirection() == UsbConstants.USB_DIR_OUT && outEp == null) {
                    outEp = ep;
                }
            }
            if (inEp != null && outEp != null) {
                InterfaceBinding candidate = new InterfaceBinding(intf, inEp, outEp);
                if (intf.getInterfaceClass() == UsbConstants.USB_CLASS_HID) {
                    return candidate;
                }
                if (fallback == null) {
                    fallback = candidate;
                }
            }
        }
        return fallback;
    }

    private void requestPermissionInternal(UsbManager manager, UsbDevice device) {
        Intent intent = new Intent(config.getPermissionAction());
        intent.setPackage(appContext.getPackageName());
        int flags = PendingIntent.FLAG_UPDATE_CURRENT;
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            flags |= PendingIntent.FLAG_MUTABLE;
        }
        PendingIntent pendingIntent = PendingIntent.getBroadcast(appContext, 0, intent, flags);
        manager.requestPermission(device, pendingIntent);
    }

    private boolean isDeviceStillAttached(Session session) {
        Map<String, UsbDevice> list = session.manager.getDeviceList();
        if (list == null) {
            return false;
        }
        String name = session.device.getDeviceName();
        for (UsbDevice dev : list.values()) {
            if (dev.getDeviceName().equals(name)) {
                return true;
            }
        }
        return false;
    }

    private int setLastError(int code) {
        lastErrorCode = code;
        return code;
    }
}
