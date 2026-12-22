package com.scanner.hidpos;

import java.nio.charset.StandardCharsets;
import java.util.Arrays;

/**
 * Immutable decoded barcode result returned by a single or multi-packet HID-POS transfer.
 */
public final class ScanResult {
    private final byte[] rawBytes;
    private final byte[] symbologyHeader;
    private final int packetCount;
    private final long timestampMillis;
    private final String text;

    public ScanResult(byte[] rawBytes, byte[] symbologyHeader, int packetCount, long timestampMillis) {
        this.rawBytes = rawBytes == null ? new byte[0] : Arrays.copyOf(rawBytes, rawBytes.length);
        this.symbologyHeader = symbologyHeader == null ? new byte[3] : Arrays.copyOf(symbologyHeader, symbologyHeader.length);
        this.packetCount = packetCount;
        this.timestampMillis = timestampMillis;
        this.text = new String(this.rawBytes, StandardCharsets.UTF_8);
    }

    public byte[] getRawBytes() {
        return Arrays.copyOf(rawBytes, rawBytes.length);
    }

    public byte[] getSymbologyHeader() {
        return Arrays.copyOf(symbologyHeader, symbologyHeader.length);
    }

    public int getPacketCount() {
        return packetCount;
    }

    public long getTimestampMillis() {
        return timestampMillis;
    }

    public String getText() {
        return text;
    }

    @Override
    public String toString() {
        return "ScanResult{length=" + rawBytes.length + ", packets=" + packetCount + ", text='" + text + "'}";
    }
}
