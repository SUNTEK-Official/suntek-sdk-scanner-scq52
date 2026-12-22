package com.scanner.hidpos;

/**
 * Unified error codes returned by HID-POS scanner operations.
 */
public final class ScannerErrorCode {
    public static final int OK = 0;

    // Configuration and state errors (-1001 .. -1099)
    public static final int ERR_INVALID_ARGUMENT = -1001;
    public static final int ERR_NOT_CONNECTED = -1002;
    public static final int ERR_ALREADY_OPEN = -1003;
    public static final int ERR_DEVICE_NOT_FOUND = -1004;
    public static final int ERR_PERMISSION_REQUIRED = -1005;
    public static final int ERR_OPEN_FAILED = -1006;
    public static final int ERR_INVALID_COMMAND = -1007;
    public static final int ERR_UNSUPPORTED_PLATFORM = -1008;

    // Runtime I/O and protocol errors (-2001 .. -2099)
    public static final int ERR_IO_FAILED = -2001;
    public static final int ERR_TIMEOUT = -2002;
    public static final int ERR_PROTOCOL_ERROR = -2003;
    public static final int ERR_BUFFER_OVERFLOW = -2004;
    public static final int ERR_DISCONNECTED = -2005;
    public static final int ERR_ALREADY_RUNNING = -2006;

    private ScannerErrorCode() {
    }

    public static String describe(int code) {
        switch (code) {
            case OK:
                return "Success";
            case ERR_INVALID_ARGUMENT:
                return "Invalid argument";
            case ERR_NOT_CONNECTED:
                return "Scanner is not connected";
            case ERR_ALREADY_OPEN:
                return "Scanner is already open";
            case ERR_DEVICE_NOT_FOUND:
                return "No matching HID-POS scanner found";
            case ERR_PERMISSION_REQUIRED:
                return "USB permission requested; waiting for user grant";
            case ERR_OPEN_FAILED:
                return "Failed to open scanner interface or endpoints";
            case ERR_INVALID_COMMAND:
                return "Unsupported trigger command";
            case ERR_UNSUPPORTED_PLATFORM:
                return "Platform does not support native HID access";
            case ERR_IO_FAILED:
                return "USB/HID I/O transfer failed";
            case ERR_TIMEOUT:
                return "Operation timed out";
            case ERR_PROTOCOL_ERROR:
                return "Malformed HID-POS report";
            case ERR_BUFFER_OVERFLOW:
                return "Decoded barcode exceeds maximum buffer size";
            case ERR_DISCONNECTED:
                return "Scanner disconnected";
            case ERR_ALREADY_RUNNING:
                return "Continuous read loop is already running";
            default:
                return "Unknown error (" + code + ")";
        }
    }
}
