package com.scanner.hidpos;

/**
 * Callback interface invoked from the background reader thread during continuous scanning.
 * Callbacks are never invoked while internal scanner locks are held.
 */
public interface ScannerCallback {
    void onScanResult(ScanResult result);

    void onError(int errorCode, String message);

    void onDisconnected();
}
