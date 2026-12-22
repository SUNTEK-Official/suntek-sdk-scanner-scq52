package com.scanner.hidpos.sample;

import android.app.Activity;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.hardware.usb.UsbManager;
import android.os.Build;
import android.os.Bundle;
import android.widget.Button;
import android.widget.TextView;

import com.scanner.hidpos.HidPosScanner;
import com.scanner.hidpos.ScanResult;
import com.scanner.hidpos.ScannerCallback;
import com.scanner.hidpos.ScannerConfig;
import com.scanner.hidpos.ScannerErrorCode;

/**
 * Minimal sample demonstrating USB permission handling, trigger control,
 * and continuous HID-POS barcode decoding.
 */
public class MainActivity extends Activity {
    private HidPosScanner scanner;
    private TextView statusView;
    private TextView outputView;
    private int scanCount = 0;

    private final BroadcastReceiver usbPermissionReceiver = new BroadcastReceiver() {
        @Override
        public void onReceive(Context context, Intent intent) {
            if (!ScannerConfig.DEFAULT_PERMISSION_ACTION.equals(intent.getAction())) {
                return;
            }
            boolean granted = intent.getBooleanExtra(UsbManager.EXTRA_PERMISSION_GRANTED, false);
            if (granted) {
                openScanner();
            } else {
                statusView.setText("Status: USB permission denied");
            }
        }
    };

    private final ScannerCallback callback = new ScannerCallback() {
        @Override
        public void onScanResult(ScanResult result) {
            runOnUiThread(() -> {
                scanCount++;
                outputView.append("[" + scanCount + "] " + result.getText() + "\n");
                statusView.setText("Status: Received " + result.getRawBytes().length + " bytes");
            });
        }

        @Override
        public void onError(int errorCode, String message) {
            runOnUiThread(() -> statusView.setText("Error " + errorCode + ": " + message));
        }

        @Override
        public void onDisconnected() {
            runOnUiThread(() -> statusView.setText("Status: Scanner disconnected"));
        }
    };

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_main);

        statusView = findViewById(R.id.tv_status);
        outputView = findViewById(R.id.tv_output);
        scanner = new HidPosScanner(this, ScannerConfig.defaults());

        IntentFilter filter = new IntentFilter(ScannerConfig.DEFAULT_PERMISSION_ACTION);
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            registerReceiver(usbPermissionReceiver, filter, Context.RECEIVER_NOT_EXPORTED);
        } else {
            registerReceiver(usbPermissionReceiver, filter);
        }

        Button openBtn = findViewById(R.id.btn_open);
        Button startBtn = findViewById(R.id.btn_trigger_start);
        Button stopBtn = findViewById(R.id.btn_trigger_stop);
        Button closeBtn = findViewById(R.id.btn_close);

        openBtn.setOnClickListener(v -> openScanner());
        startBtn.setOnClickListener(v -> {
            int code = scanner.triggerStart(1000);
            statusView.setText("Trigger start: " + ScannerErrorCode.describe(code));
        });
        stopBtn.setOnClickListener(v -> {
            int code = scanner.triggerStop(1000);
            statusView.setText("Trigger stop: " + ScannerErrorCode.describe(code));
        });
        closeBtn.setOnClickListener(v -> {
            scanner.close();
            statusView.setText("Status: Closed");
        });
    }

    private void openScanner() {
        int code = scanner.open();
        if (code == ScannerErrorCode.OK) {
            int startCode = scanner.startContinuousRead(callback);
            statusView.setText("Status: Connected (" + scanner.getConnectedDeviceId() + "), read="
                    + ScannerErrorCode.describe(startCode));
        } else {
            statusView.setText("Status: " + ScannerErrorCode.describe(code) + " (" + code + ")");
        }
    }

    @Override
    protected void onDestroy() {
        super.onDestroy();
        try {
            unregisterReceiver(usbPermissionReceiver);
        } catch (IllegalArgumentException ignored) {
        }
        scanner.close();
    }
}
