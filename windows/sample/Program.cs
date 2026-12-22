using System;
using HidPosScanner;

namespace HidPosScannerDemo
{
    internal static class Program
    {
        private static int Main()
        {
            Console.WriteLine("HID-POS Barcode Scanner Sample (Windows AnyCPU)");
            using (ScannerClient scanner = new ScannerClient(ScannerConfig.Defaults))
            {
                int scanCount = 0;
                scanner.DataReceived += (sender, e) =>
                {
                    scanCount++;
                    Console.WriteLine($"[{scanCount}] ({e.Result.Length} bytes, {e.Result.PacketCount} pkt) {e.Result.Text}");
                };
                scanner.ErrorOccurred += (sender, e) =>
                {
                    Console.WriteLine($"Error {(int)e.ErrorCode}: {e.Message}");
                };
                scanner.Disconnected += (sender, e) =>
                {
                    Console.WriteLine("Scanner disconnected.");
                };

                ScannerErrorCode openCode = scanner.Open();
                if (openCode != ScannerErrorCode.Ok)
                {
                    Console.WriteLine($"Open failed: {openCode.Describe()} ({(int)openCode})");
                    return 1;
                }

                Console.WriteLine($"Connected: {scanner.ConnectedDeviceId}");
                ScannerErrorCode startCode = scanner.StartContinuousRead();
                if (startCode != ScannerErrorCode.Ok)
                {
                    Console.WriteLine($"StartContinuousRead failed: {startCode.Describe()} ({(int)startCode})");
                    return 1;
                }

                Console.WriteLine("Commands: [t] trigger decode, [s] stop decode, [q] quit");
                while (true)
                {
                    ConsoleKeyInfo key = Console.ReadKey(intercept: true);
                    if (key.Key == ConsoleKey.Q)
                    {
                        break;
                    }
                    if (key.Key == ConsoleKey.T)
                    {
                        ScannerErrorCode code = scanner.TriggerStart(1000);
                        Console.WriteLine($"TriggerStart: {code.Describe()}");
                    }
                    else if (key.Key == ConsoleKey.S)
                    {
                        ScannerErrorCode code = scanner.TriggerStop(1000);
                        Console.WriteLine($"TriggerStop: {code.Describe()}");
                    }
                }
            }
            return 0;
        }
    }
}
