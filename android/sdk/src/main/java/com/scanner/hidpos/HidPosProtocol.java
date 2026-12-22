package com.scanner.hidpos;

import java.io.ByteArrayOutputStream;
import java.nio.charset.StandardCharsets;
import java.util.Arrays;

/**
 * Pure Java encoder, decoder, and multi-packet assembler for the 64-byte USB HID-POS protocol.
 */
public final class HidPosProtocol {
    public static final int REPORT_SIZE = 64;
    public static final int INPUT_HEADER_SIZE = 5;
    public static final int CONTINUATION_INDEX = 63;
    public static final int MAX_PAYLOAD_PER_REPORT = REPORT_SIZE - INPUT_HEADER_SIZE - 1; // 58 bytes

    public static final byte INPUT_REPORT_ID = 0x02;
    public static final byte OUTPUT_REPORT_ID = 0x04;
    public static final byte SERIAL_OUTPUT_REPORT_ID = (byte) 0xFD;

    private static final byte[] CMD_START_DECODE = {0x16, 0x54, 0x0D, 0x21}; // SYN T CR !
    private static final byte[] CMD_STOP_DECODE = {0x16, 0x55, 0x0D, 0x21};  // SYN U CR !

    private HidPosProtocol() {
    }

    /**
     * Builds a 64-byte HID-POS output report for a software trigger command.
     */
    public static byte[] buildTriggerReport(TriggerCommand command) {
        if (command == null) {
            throw new IllegalArgumentException("command must not be null");
        }
        byte[] payload = command == TriggerCommand.START_DECODE ? CMD_START_DECODE : CMD_STOP_DECODE;
        byte[] report = new byte[REPORT_SIZE];
        report[0] = OUTPUT_REPORT_ID;
        report[1] = (byte) payload.length;
        System.arraycopy(payload, 0, report, 2, payload.length);
        return report;
    }

    /**
     * Translates C-style escape sequences (\r, \n, \t, \v, \a, \\, \ooo, \xHH) into raw bytes.
     */
    public static byte[] translateEscapedCommand(String input) {
        if (input == null || input.isEmpty()) {
            throw new IllegalArgumentException("command must not be null or empty");
        }
        ByteArrayOutputStream out = new ByteArrayOutputStream(input.length());
        int i = 0;
        int n = input.length();
        while (i < n) {
            char ch = input.charAt(i);
            if (ch == '\\' && i + 1 < n) {
                char next = input.charAt(i + 1);
                if (next == 'r') {
                    out.write(0x0D);
                    i += 2;
                } else if (next == 'n') {
                    out.write(0x0A);
                    i += 2;
                } else if (next == 't') {
                    out.write(0x09);
                    i += 2;
                } else if (next == 'v') {
                    out.write(0x0B);
                    i += 2;
                } else if (next == 'a') {
                    out.write(0x07);
                    i += 2;
                } else if (next == '\\') {
                    out.write('\\');
                    i += 2;
                } else if (next == 'x' && i + 3 < n) {
                    int parsed = parseHexByte(input.charAt(i + 2), input.charAt(i + 3));
                    if (parsed >= 0) {
                        out.write(parsed);
                        i += 4;
                    } else {
                        out.write('\\');
                        i += 2;
                    }
                } else if (isOctalDigit(next) && i + 3 < n
                        && isOctalDigit(input.charAt(i + 2))
                        && isOctalDigit(input.charAt(i + 3))) {
                    int val = ((next - '0') << 6)
                            | ((input.charAt(i + 2) - '0') << 3)
                            | (input.charAt(i + 3) - '0');
                    out.write(val & 0xFF);
                    i += 4;
                } else {
                    out.write('\\');
                    i += 2;
                }
            } else {
                byte[] utf8 = String.valueOf(ch).getBytes(StandardCharsets.UTF_8);
                out.write(utf8, 0, utf8.length);
                i++;
            }
        }
        return out.toByteArray();
    }

    /**
     * Wraps translated serial command bytes into a padded 64-byte vendor output report (0xFD).
     */
    public static byte[] buildSerialCommandReport(byte[] payload) {
        if (payload == null || payload.length == 0) {
            throw new IllegalArgumentException("payload must not be null or empty");
        }
        int maxLen = REPORT_SIZE - 2;
        if (payload.length > maxLen) {
            throw new IllegalArgumentException("payload exceeds maximum report capacity (" + maxLen + " bytes)");
        }
        byte[] report = new byte[REPORT_SIZE];
        report[0] = SERIAL_OUTPUT_REPORT_ID;
        report[1] = (byte) payload.length;
        System.arraycopy(payload, 0, report, 2, payload.length);
        return report;
    }

    private static boolean isOctalDigit(char c) {
        return c >= '0' && c <= '7';
    }

    private static int parseHexByte(char hi, char lo) {
        int h = Character.digit(hi, 16);
        int l = Character.digit(lo, 16);
        if (h < 0 || l < 0) {
            return -1;
        }
        return (h << 4) | l;
    }

    /**
     * Stateful assembler that validates individual 64-byte HID-POS input reports and
     * concatenates continuation packets until byte 63 is 0x00.
     */
    public static final class ReportAssembler {
        private final int maxBarcodeBytes;
        private final ByteArrayOutputStream buffer = new ByteArrayOutputStream();
        private byte[] symbologyHeader = new byte[3];
        private int packetCount = 0;

        public ReportAssembler(int maxBarcodeBytes) {
            if (maxBarcodeBytes < MAX_PAYLOAD_PER_REPORT) {
                throw new IllegalArgumentException("maxBarcodeBytes too small: " + maxBarcodeBytes);
            }
            this.maxBarcodeBytes = maxBarcodeBytes;
        }

        /**
         * Resets any partial multi-packet state.
         */
        public void reset() {
            buffer.reset();
            Arrays.fill(symbologyHeader, (byte) 0);
            packetCount = 0;
        }

        /**
         * Appends a single HID-POS input report.
         *
         * @return a completed {@link ScanResult} when the final packet arrives, or {@code null}
         *         if more continuation packets are required.
         * @throws ProtocolException if the report is malformed or exceeds {@code maxBarcodeBytes}.
         */
        public ScanResult append(byte[] report, int length, long timestampMillis) throws ProtocolException {
            if (report == null || length < INPUT_HEADER_SIZE + 1 || length > report.length) {
                reset();
                throw new ProtocolException(ScannerErrorCode.ERR_PROTOCOL_ERROR,
                        "Invalid HID-POS input report length: " + length);
            }
            int payloadLen = report[1] & 0xFF;
            int maxAvailable = Math.min(length - INPUT_HEADER_SIZE, MAX_PAYLOAD_PER_REPORT);
            if (payloadLen > maxAvailable) {
                reset();
                throw new ProtocolException(ScannerErrorCode.ERR_PROTOCOL_ERROR,
                        "Declared payload length " + payloadLen + " exceeds packet capacity " + maxAvailable);
            }
            if (payloadLen > maxBarcodeBytes - buffer.size()) {
                reset();
                throw new ProtocolException(ScannerErrorCode.ERR_BUFFER_OVERFLOW,
                        "Barcode payload exceeds configured maximum of " + maxBarcodeBytes + " bytes");
            }
            if (packetCount == 0) {
                symbologyHeader[0] = report[2];
                symbologyHeader[1] = report[3];
                symbologyHeader[2] = report[4];
            }
            if (payloadLen > 0) {
                buffer.write(report, INPUT_HEADER_SIZE, payloadLen);
            }
            packetCount++;

            boolean hasMore = length > CONTINUATION_INDEX && report[CONTINUATION_INDEX] != 0;
            if (hasMore) {
                return null;
            }
            byte[] completed = buffer.toByteArray();
            byte[] headerCopy = Arrays.copyOf(symbologyHeader, symbologyHeader.length);
            int count = packetCount;
            reset();
            return new ScanResult(completed, headerCopy, count, timestampMillis);
        }
    }

    /**
     * Checked internal exception carrying a {@link ScannerErrorCode} value.
     */
    public static final class ProtocolException extends Exception {
        private static final long serialVersionUID = 1L;
        private final int errorCode;

        public ProtocolException(int errorCode, String message) {
            super(message);
            this.errorCode = errorCode;
        }

        public int getErrorCode() {
            return errorCode;
        }
    }
}
