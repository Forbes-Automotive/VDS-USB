// VDS-USB - diagnosis log file (VDS-PRO "Log open/close/comments", HexDump or Symbolic).
using System;
using System.IO;

namespace VdsUsb
{
    class ProtocolLog : IDisposable
    {
        readonly StreamWriter w;
        readonly Config cfg;
        readonly double t0 = Timing.NowMs;
        public readonly string Path;

        public ProtocolLog(string path, Config cfg)
        {
            this.cfg = cfg;
            Path = path;
            bool append = cfg.LogFileMode.Equals("Append", StringComparison.OrdinalIgnoreCase);
            w = new StreamWriter(path, append);
            w.AutoFlush = true;
            w.WriteLine("START: " + DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss"));
        }

        string Stamp()
        {
            switch (cfg.LogTimeStamp)
            {
                case "NoStamp": return "";
                case "Minutes": return DateTime.Now.ToString("HH:mm:ss") + " ";
                case "DateTime": return DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss") + " ";
                default:
                    double s = (Timing.NowMs - t0) / 1000.0;   // Sec100: seconds with hundredths
                    return s.ToString("00000.00") + " ";
            }
        }

        public void WriteBlock(string dir, Block b)
        {
            if (cfg.LogMode.Equals("Symbolic", StringComparison.OrdinalIgnoreCase))
                w.WriteLine("{0}{1} {2,-22} {3}  {4}", Stamp(), dir, Block_Name(b), Format.HexBytes(b.Data), b.Ascii());
            else
                w.WriteLine("{0}{1} {2}", Stamp(), dir, b.Hex());
        }

        static string Block_Name(Block b) { return Block.TitleName(b.Title); }

        public void Text(string s) { w.WriteLine(Stamp() + "; " + s); }

        public void Dispose()
        {
            try { w.WriteLine("STOP:  " + DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss")); w.Dispose(); } catch (IOException) { }
        }
    }
}
