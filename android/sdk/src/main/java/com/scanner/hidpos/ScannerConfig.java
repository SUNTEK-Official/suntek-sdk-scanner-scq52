package com.scanner.hidpos;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/**
 * Immutable configuration options for {@link HidPosScanner}.
 */
public final class ScannerConfig {
    public static final int DEFAULT_READ_TIMEOUT_MS = 1000;
    public static final int DEFAULT_WRITE_TIMEOUT_MS = 1000;
    public static final int DEFAULT_MAX_BARCODE_BYTES = 8192;
    public static final String DEFAULT_PERMISSION_ACTION = "com.scanner.hidpos.USB_PERMISSION";

    private final List<ScannerDeviceId> deviceIds;
    private final int defaultReadTimeoutMs;
    private final int defaultWriteTimeoutMs;
    private final int maxBarcodeBytes;
    private final String permissionAction;

    private ScannerConfig(Builder builder) {
        this.deviceIds = Collections.unmodifiableList(new ArrayList<>(builder.deviceIds));
        this.defaultReadTimeoutMs = builder.defaultReadTimeoutMs;
        this.defaultWriteTimeoutMs = builder.defaultWriteTimeoutMs;
        this.maxBarcodeBytes = builder.maxBarcodeBytes;
        this.permissionAction = builder.permissionAction;
    }

    public List<ScannerDeviceId> getDeviceIds() {
        return deviceIds;
    }

    public int getDefaultReadTimeoutMs() {
        return defaultReadTimeoutMs;
    }

    public int getDefaultWriteTimeoutMs() {
        return defaultWriteTimeoutMs;
    }

    public int getMaxBarcodeBytes() {
        return maxBarcodeBytes;
    }

    public String getPermissionAction() {
        return permissionAction;
    }

    public static ScannerConfig defaults() {
        return new Builder().build();
    }

    public static final class Builder {
        private List<ScannerDeviceId> deviceIds = new ArrayList<>(ScannerDeviceId.defaultIds());
        private int defaultReadTimeoutMs = DEFAULT_READ_TIMEOUT_MS;
        private int defaultWriteTimeoutMs = DEFAULT_WRITE_TIMEOUT_MS;
        private int maxBarcodeBytes = DEFAULT_MAX_BARCODE_BYTES;
        private String permissionAction = DEFAULT_PERMISSION_ACTION;

        public Builder setDeviceIds(List<ScannerDeviceId> deviceIds) {
            if (deviceIds == null || deviceIds.isEmpty()) {
                throw new IllegalArgumentException("deviceIds must not be null or empty");
            }
            this.deviceIds = new ArrayList<>(deviceIds);
            return this;
        }

        public Builder addDeviceId(ScannerDeviceId deviceId) {
            if (deviceId == null) {
                throw new IllegalArgumentException("deviceId must not be null");
            }
            this.deviceIds.add(deviceId);
            return this;
        }

        public Builder setDefaultReadTimeoutMs(int timeoutMs) {
            this.defaultReadTimeoutMs = timeoutMs;
            return this;
        }

        public Builder setDefaultWriteTimeoutMs(int timeoutMs) {
            if (timeoutMs <= 0) {
                throw new IllegalArgumentException("defaultWriteTimeoutMs must be > 0");
            }
            this.defaultWriteTimeoutMs = timeoutMs;
            return this;
        }

        public Builder setMaxBarcodeBytes(int maxBarcodeBytes) {
            if (maxBarcodeBytes < HidPosProtocol.MAX_PAYLOAD_PER_REPORT) {
                throw new IllegalArgumentException("maxBarcodeBytes must be >= " + HidPosProtocol.MAX_PAYLOAD_PER_REPORT);
            }
            this.maxBarcodeBytes = maxBarcodeBytes;
            return this;
        }

        public Builder setPermissionAction(String permissionAction) {
            if (permissionAction == null || permissionAction.trim().isEmpty()) {
                throw new IllegalArgumentException("permissionAction must not be empty");
            }
            this.permissionAction = permissionAction.trim();
            return this;
        }

        public ScannerConfig build() {
            return new ScannerConfig(this);
        }
    }
}
