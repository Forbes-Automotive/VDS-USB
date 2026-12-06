// VDS-USB - settings, stored in the same "Key   Value" text format as the DOS VD.CFG.
// Keys and defaults come from VDS-PRO (VDC_E.EXE string table + the shipped VD.CFG).
// German booleans JA/NEIN are kept so an old VD.CFG can be read as-is.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace VdsUsb
{
    class Config
    {
        // --- connection ---
        public string ComPort = "";            // DOS: COMPort 1..4. Now a Windows port name (COM7).
        public bool BaudAuto = true;           // StartBaud AutoDetect | Fixed
        public int BaudFixed = 9600;
        public int[] BaudTry = new int[] { 9600, 10400, 4800, 0, 0, 0 };
        public int StartAddress = 0x01;
        public int ConnectRetries = 3;
        public bool KLineEcho = true;          // new: dumb K-line cables echo every byte sent
        public bool Dtr = false;               // VDS-PRO wrote MCR = 0x0A: DTR off,
        public bool Rts = true;                //   RTS on, OUT2 on (IRQ enable)

        // --- KW1281 timing, microseconds (DOS names kept) ---
        public int t_r0_usec = 600000;         // idle before the 5-baud address (>= 400 ms)
        public int t_r4_usec = 40000;          // wait before answering keyword 2 (25..50 ms)
        public int t_r6_usec = 1024;           // inter-byte time (1..50 ms)
        public int t_r6_ack_usec = 1024;       // inter-byte time in ACK blocks
        public int t_r6max_usec = 150000;      // data timeout inside a block (<= 200 ms)
        public int t_rb_usec = 60000;          // inter-block time
        public int t_rb_ack_usec = 30000;      // inter-block time before an ACK block
        public int t_rb_idle_usec = 600000;    // gap between keep-alive ACKs when idle
        public int t_rbmax_usec = 1100000;     // inter-block timeout
        public int t_rkmax_usec = 800000;      // timeout for the sync byte after the address (>= 231 ms)

        // --- display / log ---
        public bool NewMWGroupPreAck = true;   // send ACK between different measured-value groups
        public bool HugeMWDisplay = true;
        public bool HexMWDisplay = true;       // group 0 in hex
        public string LogTimeStamp = "Sec100"; // NoStamp | Sec100 | Minutes | DateTime
        public string LogMode = "HexDump";     // HexDump | Symbolic
        public string LogFileMode = "Overwrite"; // Overwrite | Append
        public int MemChunk = 8;               // new: bytes per memory-read request
        public string DumpFolder = "";         // new: where dumps go ("" = Dumps next to the exe)

        public string Path;

        public static string DefaultPath
        {
            get { return System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VDS-USB.cfg"); }
        }

        public static Config Load()
        {
            Config c = new Config();
            c.Path = DefaultPath;
            string src = c.Path;
            if (!File.Exists(src))
            {
                // First start: take over an old VD.CFG sitting next to the exe, if there is one.
                string old = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VD.CFG");
                if (File.Exists(old)) src = old; else return c;
            }
            foreach (string raw in File.ReadAllLines(src, Encoding.GetEncoding(437)))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";")) continue;
                int sp = line.IndexOfAny(new char[] { ' ', '\t' });
                if (sp < 0) continue;
                c.Set(line.Substring(0, sp), line.Substring(sp).Trim());
            }
            return c;
        }

        static bool Bool(string v) { v = v.ToUpperInvariant(); return v == "JA" || v == "YES" || v == "1" || v == "TRUE"; }
        static string Bool(bool b) { return b ? "JA" : "NEIN"; }
        static int Int(string v, int def)
        {
            int r;
            if (v.StartsWith("$")) return int.TryParse(v.Substring(1), NumberStyles.HexNumber, null, out r) ? r : def;
            return int.TryParse(v, out r) ? r : def;
        }

        void Set(string k, string v)
        {
            switch (k)
            {
                case "COMPort":
                    int n;
                    ComPort = int.TryParse(v, out n) ? "COM" + n : v; break;
                case "StartBaud": BaudAuto = !v.Equals("Fixed", StringComparison.OrdinalIgnoreCase); break;
                case "BaudFixed": BaudFixed = Int(v, BaudFixed); break;
                case "StartAddress": // address words are hex ("00000001", "$46", "46")
                    int h;
                    if (int.TryParse(v.TrimStart('$'), NumberStyles.HexNumber, null, out h)) StartAddress = h & 0x7F;
                    break;
                case "ConnectRetries": ConnectRetries = Int(v, ConnectRetries); break;
                case "KLineEcho": KLineEcho = Bool(v); break;
                case "DTR": Dtr = Bool(v); break;
                case "RTS": Rts = Bool(v); break;
                case "t_r0_usec": t_r0_usec = Int(v, t_r0_usec); break;
                case "t_r4_usec": t_r4_usec = Int(v, t_r4_usec); break;
                case "t_r6_usec": t_r6_usec = Int(v, t_r6_usec); break;
                case "t_r6_ack_usec": t_r6_ack_usec = Int(v, t_r6_ack_usec); break;
                case "t_r6max_usec": t_r6max_usec = Int(v, t_r6max_usec); break;
                case "t_rb_usec": t_rb_usec = Int(v, t_rb_usec); break;
                case "t_rb_ack_usec": t_rb_ack_usec = Int(v, t_rb_ack_usec); break;
                case "t_rb_idle_usec": t_rb_idle_usec = Int(v, t_rb_idle_usec); break;
                case "t_rbmax_usec": t_rbmax_usec = Int(v, t_rbmax_usec); break;
                case "t_rkmax_usec": t_rkmax_usec = Int(v, t_rkmax_usec); break;
                case "NewMWGroupPreAck": NewMWGroupPreAck = Bool(v); break;
                case "HugeMWDisplay": HugeMWDisplay = Bool(v); break;
                case "HexMWDisplay": HexMWDisplay = Bool(v); break;
                case "LogTimeStamp": LogTimeStamp = v; break;
                case "LogMode": LogMode = v; break;
                case "LogFileMode": LogFileMode = v; break;
                case "MemChunk": MemChunk = Math.Max(1, Math.Min(64, Int(v, MemChunk))); break;
                case "DumpFolder": DumpFolder = v; break;
                default:
                    if (k.StartsWith("BaudTry_"))
                    {
                        int i = Int(k.Substring(8), 0) - 1;
                        if (i >= 0 && i < BaudTry.Length) BaudTry[i] = Int(v, 0);
                    }
                    break;
            }
        }

        public void Save()
        {
            StringBuilder sb = new StringBuilder();
            Action<string, string> w = delegate(string k, string v) { sb.Append(k.PadRight(17)).Append(v).Append("\r\n"); };
            w("COMPort", ComPort);
            w("StartBaud", BaudAuto ? "AutoDetect" : "Fixed");
            w("BaudFixed", BaudFixed.ToString());
            for (int i = 0; i < BaudTry.Length; i++) w("BaudTry_" + (i + 1), BaudTry[i].ToString());
            w("t_r0_usec", t_r0_usec.ToString());
            w("t_r4_usec", t_r4_usec.ToString());
            w("t_r6_usec", t_r6_usec.ToString());
            w("t_r6_ack_usec", t_r6_ack_usec.ToString());
            w("t_r6max_usec", t_r6max_usec.ToString());
            w("t_rb_usec", t_rb_usec.ToString());
            w("t_rb_ack_usec", t_rb_ack_usec.ToString());
            w("t_rb_idle_usec", t_rb_idle_usec.ToString());
            w("t_rbmax_usec", t_rbmax_usec.ToString());
            w("t_rkmax_usec", t_rkmax_usec.ToString());
            w("StartAddress", "$" + StartAddress.ToString("X2"));
            w("ConnectRetries", ConnectRetries.ToString());
            w("KLineEcho", Bool(KLineEcho));
            w("DTR", Bool(Dtr));
            w("RTS", Bool(Rts));
            w("NewMWGroupPreAck", Bool(NewMWGroupPreAck));
            w("HugeMWDisplay", Bool(HugeMWDisplay));
            w("HexMWDisplay", Bool(HexMWDisplay));
            w("LogTimeStamp", LogTimeStamp);
            w("LogMode", LogMode);
            w("LogFileMode", LogFileMode);
            w("MemChunk", MemChunk.ToString());
            w("DumpFolder", DumpFolder);
            File.WriteAllText(Path ?? DefaultPath, sb.ToString(), Encoding.ASCII);
        }

        public string DumpRoot
        {
            get
            {
                return DumpFolder.Length > 0 ? DumpFolder
                    : System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Dumps");
            }
        }

        public int[] BaudList
        {
            get
            {
                if (!BaudAuto) return new int[] { BaudFixed };
                List<int> l = new List<int>();
                foreach (int b in BaudTry) if (b > 0 && !l.Contains(b)) l.Add(b);
                if (l.Count == 0) l.Add(10400);
                return l.ToArray();
            }
        }
    }
}
