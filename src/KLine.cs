// VDS-USB - K-line byte transport over any Windows COM port (USB "KKL" cable, FTDI/CH340/real UART).
//
// What the DOS original did (VDC_E.EXE, Borland C++ 1998):
//   * programmed the 8250/16550 UART registers directly (base+0..6), hooked its IRQ via the 8259 PIC
//   * sent the 5-baud address by toggling the BREAK bit of the line-control register from a
//     reprogrammed timer interrupt (segment 125d), MCR = 0x0A (RTS on, DTR off)
//   * compared every echoed byte with what it sent (segment 12c1)
// None of that is possible on a USB adapter or under Windows. Here the same things are done through
// the Win32 serial API: BREAK on/off for the 5-baud bits, normal reads/writes for everything else.
using System;
using System.IO;
using System.IO.Ports;

namespace VdsUsb
{
    class KLineException : Exception
    {
        public KLineException(string msg) : base(msg) { }
    }

    class KLine : IDisposable
    {
        readonly SerialPort port;
        public bool Echo;

        public KLine(string portName, int baud, bool echo, bool dtr, bool rts)
        {
            Echo = echo;
            port = new SerialPort(portName, baud, Parity.None, 8, StopBits.One);
            port.Handshake = Handshake.None;
            port.ReadBufferSize = 4096;
            port.WriteTimeout = 500;
            port.Open();
            port.DtrEnable = dtr;
            port.RtsEnable = rts;
            port.BreakState = false;
            port.DiscardInBuffer();
        }

        public string PortName { get { return port.PortName; } }

        public int Baud
        {
            get { return port.BaudRate; }
            set { if (port.BaudRate != value) port.BaudRate = value; }
        }

        public void Flush() { port.DiscardInBuffer(); }

        /// <summary>Send a 7-bit address at 5 baud (odd parity) by toggling BREAK. Blocks ~2 s.</summary>
        public void FiveBaudAddress(int address)
        {
            int a = address & 0x7F;
            int ones = 0;
            for (int i = 0; i < 7; i++) if (((a >> i) & 1) != 0) ones++;
            int b = a | ((ones & 1) == 0 ? 0x80 : 0);     // odd parity in bit 7

            // start bit + 8 bits (LSB first) ; a 0 bit = line low = BREAK on
            bool[] low = new bool[9];
            low[0] = true;
            for (int i = 0; i < 8; i++) low[i + 1] = ((b >> i) & 1) == 0;

            double t = Timing.NowMs;
            for (int i = 0; i < 9; i++)
            {
                port.BreakState = low[i];
                t += 200.0;
                Timing.WaitUntil(t);
            }
            port.BreakState = false;                       // stop bit: line back high
            port.DiscardInBuffer();                        // throw away what the BREAK periods produced
        }

        /// <summary>Read one byte; returns -1 on timeout.</summary>
        public int Read(int timeoutMs)
        {
            port.ReadTimeout = Math.Max(1, timeoutMs);
            try { return port.ReadByte(); }
            catch (TimeoutException) { return -1; }
        }

        public int ReadOrThrow(int timeoutMs, string what)
        {
            int v = Read(timeoutMs);
            if (v < 0) throw new KLineException("Timeout waiting for " + what);
            return v;
        }

        /// <summary>Write one byte and swallow its echo (dumb K-line cables see their own TX).</summary>
        public void Write(byte b)
        {
            port.Write(new byte[] { b }, 0, 1);
            if (!Echo) return;
            int e = Read(100);
            if (e < 0) throw new KLineException("No echo from the cable - is the K-line powered (ignition on)? Untick 'cable echoes' if your interface has no echo.");
            if (e != b) throw new KLineException(string.Format("Echo mismatch: sent {0:X2}, read {1:X2} (bus collision)", b, e));
        }

        public void Dispose()
        {
            try { if (port.IsOpen) { port.BreakState = false; port.Close(); } } catch (IOException) { }
            port.Dispose();
        }
    }
}
