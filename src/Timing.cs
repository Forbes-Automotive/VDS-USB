// VDS-USB - precise waits on Windows.
// Windows' default 15.6 ms tick is too coarse for KW1281 byte timing, so we ask for a 1 ms scheduler tick and spin for the last couple of milliseconds.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace VdsUsb
{
    static class Timing
    {
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint period);

        static readonly Stopwatch clock = Stopwatch.StartNew();

        public static void Start() { timeBeginPeriod(1); }
        public static void Stop() { timeEndPeriod(1); }

        public static double NowMs { get { return clock.Elapsed.TotalMilliseconds; } }

        public static void WaitUntil(double tMs)
        {
            for (;;)
            {
                double left = tMs - NowMs;
                if (left <= 0) return;
                if (left > 3) Thread.Sleep((int)(left - 2));
                else Thread.SpinWait(40);
            }
        }

        public static void WaitMs(double ms) { if (ms > 0) WaitUntil(NowMs + ms); }
    }
}
