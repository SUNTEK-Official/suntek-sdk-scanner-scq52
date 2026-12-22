package com.scanner.hidpos;

/**
 * Software trigger commands supported by the HID-POS scanner interface.
 */
public enum TriggerCommand {
    START_DECODE(1),
    STOP_DECODE(2);

    private final int code;

    TriggerCommand(int code) {
        this.code = code;
    }

    public int getCode() {
        return code;
    }

    public static TriggerCommand fromCode(int code) {
        for (TriggerCommand cmd : values()) {
            if (cmd.code == code) {
                return cmd;
            }
        }
        return null;
    }
}
