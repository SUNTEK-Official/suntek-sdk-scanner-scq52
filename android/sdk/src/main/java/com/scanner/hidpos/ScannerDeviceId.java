package com.scanner.hidpos;

import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/**
 * Immutable USB Vendor ID and Product ID pair identifying a supported HID-POS scanner.
 */
public final class ScannerDeviceId {
    private static final List<ScannerDeviceId> DEFAULT_IDS = Collections.unmodifiableList(Arrays.asList(
            new ScannerDeviceId(0x0C2E, 0x0967),
            new ScannerDeviceId(0x0C2E, 0x0B93),
            new ScannerDeviceId(0x060E, 0x0960),
            new ScannerDeviceId(0x060E, 0x0967)
    ));

    private final int vendorId;
    private final int productId;

    public ScannerDeviceId(int vendorId, int productId) {
        if (vendorId < 0 || vendorId > 0xFFFF) {
            throw new IllegalArgumentException("vendorId out of range: " + vendorId);
        }
        if (productId < 0 || productId > 0xFFFF) {
            throw new IllegalArgumentException("productId out of range: " + productId);
        }
        this.vendorId = vendorId;
        this.productId = productId;
    }

    public int getVendorId() {
        return vendorId;
    }

    public int getProductId() {
        return productId;
    }

    public boolean matches(int vid, int pid) {
        return this.vendorId == vid && this.productId == pid;
    }

    public static List<ScannerDeviceId> defaultIds() {
        return DEFAULT_IDS;
    }

    @Override
    public boolean equals(Object other) {
        if (this == other) {
            return true;
        }
        if (!(other instanceof ScannerDeviceId)) {
            return false;
        }
        ScannerDeviceId that = (ScannerDeviceId) other;
        return vendorId == that.vendorId && productId == that.productId;
    }

    @Override
    public int hashCode() {
        return Objects.hash(vendorId, productId);
    }

    @Override
    public String toString() {
        return String.format("0x%04X:0x%04X", vendorId, productId);
    }
}
