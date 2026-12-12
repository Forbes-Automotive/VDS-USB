// VDS-USB - KW1281 session (VW/Audi K-line protocol, 1990s ECUs and body modules).
//
// Block = [len][counter][title][data...][0x03]; len counts everything after itself.
// Every byte except the final 0x03 is answered by the receiver with its complement.
// Block titles used:
//   00 read ID   04 actuator test   05 clear faults   06 end   07 read faults   08 single value
//   09 ACK   10 coding   11/12 basic setting / read group 0   1B user function
//   21/22/2A adaptation read/test/save   28/29 basic setting / read group   2B login
//   01 RAM read  03 ROM/EEPROM read  19 serial EEPROM read  0C EEPROM write  1A serial EEPROM write
using System;
using System.Collections.Generic;
using System.Text;

namespace VdsUsb
{
    class Block
    {
        public byte Counter;
        public byte Title;
        public byte[] Data;

        public Block(byte counter, byte title, byte[] data) { Counter = counter; Title = title; Data = data; }

        public bool IsAck { get { return Title == 0x09; } }
        public bool IsNak { get { return Title == 0x0A; } }

        public string Hex()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("{0:X2} {1:X2} {2:X2}", Data.Length + 3, Counter, Title);
            foreach (byte b in Data) sb.AppendFormat(" {0:X2}", b);
            sb.Append(" 03");
            return sb.ToString();
        }

        public string Ascii()
        {
            StringBuilder sb = new StringBuilder();
            foreach (byte b in Data) sb.Append(b >= 0x20 && b < 0x7F ? (char)b : '.');
            return sb.ToString();
        }

        public static string TitleName(byte t)
        {
            switch (t)
            {
                case 0x00: return "Read ID";
                case 0x01: return "RAM read";
                case 0x02: return "Data";
                case 0x03: return "ROM/EEPROM read";
                case 0x04: return "Actuator test";
                case 0x05: return "Clear faults";
                case 0x06: return "End output";
                case 0x07: return "Read faults";
                case 0x08: return "Single value";
                case 0x09: return "ACK";
                case 0x0A: return "NAK";
                case 0x0C: return "EEPROM write";
                case 0x10: return "Coding";
                case 0x11: return "Basic setting grp 0";
                case 0x12: return "Read group 0";
                case 0x19: return "Serial EEPROM read";
                case 0x1A: return "Serial EEPROM write";
                case 0x1B: return "User function";
                case 0x21: return "Adaptation read";
                case 0x22: return "Adaptation test";
                case 0x28: return "Basic setting";
                case 0x29: return "Read group";
                case 0x2A: return "Adaptation save";
                case 0x2B: return "Login";
                case 0xE6: return "Adaptation value";
                case 0xE7: return "Group values";
                case 0xEF: return "Memory data";
                case 0xF0: return "Answer";
                case 0xF4: return "Basic setting values";
                case 0xF5: return "Actuator answer";
                case 0xF6: return "ASCII";
                case 0xFB: return "Single value answer";
                case 0xFC: return "Fault codes";
                case 0xFD: return "Memory data";
                case 0xFE: return "Memory data";
                default: return "?";
            }
        }
    }

    class ControlUnitId
    {
        public List<string> Text = new List<string>();      // text blocks in order, as received
        public List<byte[]> Raw = new List<byte[]>();       // every identification block, for reports
        public List<int> PageStart = new List<int> { 0 };   // index in Text where each ID page starts
        public string PageError;      // set when a further ID page could not be read (link re-opened, pages so far kept)
        public bool HasCoding;
        public bool MoreData;         // bit 7 of a text block's first byte: the module has another ID page
        public bool ExtendedCoding;   // 5-byte variant -> 15-bit coding sent with an extra byte
        public int Coding;
        public long Wsc;

        // Same layout as VDS-PRO: text blocks 1-3 form the first 40-character line (part number +
        // component), any further text blocks the second line.
        string Join(int from, int to)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = from; i < to && i < Text.Count; i++) sb.Append(Text[i]);
            string t = sb.ToString();
            return t.Length > 40 ? t.Substring(0, 40) : t;
        }
        public string Line1 { get { return Join(0, 3); } }
        public string Line2 { get { return Join(3, PageStart.Count > 1 ? PageStart[1] : Text.Count); } }

        /// <summary>Further ID pages (one per 00 request after the first), one line each. Comfort
        /// modules answer with one page per door module; clusters with the VIN + immobiliser ID.</summary>
        public List<string> ExtraPages
        {
            get
            {
                List<string> p = new List<string>();
                for (int k = 1; k < PageStart.Count; k++)
                {
                    int end = k + 1 < PageStart.Count ? PageStart[k + 1] : Text.Count;
                    StringBuilder sb = new StringBuilder();
                    for (int i = PageStart[k]; i < end; i++) sb.Append(Text[i]);
                    if (sb.ToString().Trim().Length > 0) p.Add(sb.ToString().Trim());
                }
                return p;
            }
        }

        public string PartNumber { get { return Text.Count > 0 ? Text[0].Trim() : ""; } }
        public string Component
        {
            get
            {
                string l = Line1;
                return Text.Count > 0 && l.Length > Text[0].Length ? l.Substring(Text[0].Length).Trim() : "";
            }
        }

        public override string ToString()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Part number : " + PartNumber);
            sb.AppendLine("Component   : " + Component);
            if (Line2.Trim().Length > 0) sb.AppendLine("            : " + Line2.Trim());
            foreach (string p in ExtraPages) sb.AppendLine("            : " + p);
            if (PageError != null) sb.AppendLine("            : (further ID pages not read: " + PageError + ")");
            if (HasCoding)
            {
                sb.AppendLine(string.Format("Coding      : {0:D5}", Coding));
                sb.AppendLine(string.Format("Workshop    : WSC {0:D5}", Wsc));
            }
            return sb.ToString();
        }
    }

    class Kw1281
    {
        public readonly KLine Io;
        readonly Config cfg;
        byte counter;
        public bool Connected;
        public int Address;
        public int BaudUsed;
        public ControlUnitId Id;
        public bool FaultsRead;          // VDS-PRO refused "clear faults" until they were read
        public bool LoggedIn;            // a login was accepted in this session
        public int LoginCode;            // ...with this code and workshop code, re-sent after a reconnect
        public long LoginWsc;
        public Action<string, Block> OnBlock;   // ("TX"/"RX", block)
        public Action<string> OnInfo;
        public Action AfterReconnect;            // e.g. a module-specific unlock that only lasts one session

        public Kw1281(KLine io, Config cfg) { Io = io; this.cfg = cfg; }

        int Ms(int usec) { return Math.Max(1, usec / 1000); }
        void Info(string s) { if (OnInfo != null) OnInfo(s); }

        // ---------------------------------------------------------------- connect

        /// <summary>
        /// Wake the module up and read its own identification. Further ID pages (a comfort module's
        /// door modules, a cluster's VIN + immobiliser ID) are read on request with function 01
        /// (ReadId): fewer blocks per connect, so the automatic test and reconnects stay short.
        /// </summary>
        public ControlUnitId Connect(int address) { return Connect(address, false); }

        /// <summary>
        /// The connection is made once the module's own ID page is in. Further pages (morePages) are
        /// read afterwards: if one of them drops the link, the module is woken up again and the
        /// pages read so far are kept.
        /// </summary>
        public ControlUnitId Connect(int address, bool morePages)
        {
            ControlUnitId id = WakeAndReadId(address, -1, 0);
            if (morePages && id.MoreData) ReadMorePagesSafe(id);
            return Id;
        }

        const int LineRecoverMs = 180000;    // how long a recovery waits for a held-low K-line
        const string LineLowMsg = "The K-line is held low: no 12 V on it (ignition off, cable not seated), or a module is pulling it down";

        /// <summary>Make sure the K-line is idle high before a wake-up. waitMs = 0: fail at once.</summary>
        void WaitForLine(int waitMs)
        {
            if (Io.LineFree()) return;
            if (waitMs <= 0) throw new LineLowException(LineLowMsg);
            Info(string.Format("  K-line held low - waiting up to {0} s for it to be released...", waitMs / 1000));
            double t0 = Timing.NowMs, end = t0 + waitMs;
            while (Timing.NowMs < end)
            {
                Timing.WaitMs(2000);
                if (Io.LineFree())
                {
                    Info(string.Format("  K-line released after {0:F0} s", (Timing.NowMs - t0) / 1000));
                    Timing.WaitMs(1000);
                    return;
                }
            }
            throw new LineLowException(LineLowMsg + string.Format(" (still low after {0} s)", waitMs / 1000));
        }

        // ---------------------------------------------------------------- another tester on the line

        public double ForeignPeriodMs;   // > 0: another tester wakes modules up every ForeignPeriodMs
        bool foreignReported;

        /// <summary>
        /// Group foreign line breaks into bursts (one 5-baud address = 2 s of bits). Two or more recent
        /// bursts 3-60 s apart = another tester polling the line. Its timer is not steady (it shifts
        /// when it sees our traffic), so only the period and the latest burst are used.
        /// </summary>
        bool ForeignTester(out double lastBurst)
        {
            lastBurst = -1;
            double[] br = Io.ForeignBreaks();
            List<double> bursts = new List<double>();
            foreach (double t in br)
                if (Timing.NowMs - t < 65000 && (bursts.Count == 0 || t - bursts[bursts.Count - 1] > 2500)) bursts.Add(t);
            if (bursts.Count < 2) { ForeignPeriodMs = 0; return false; }
            List<double> d = new List<double>();
            for (int i = 1; i < bursts.Count; i++) d.Add(bursts[i] - bursts[i - 1]);
            d.Sort();
            double p = d[d.Count / 2];
            if (p < 3000 || p > 60000) { ForeignPeriodMs = 0; return false; }
            ForeignPeriodMs = p;
            lastBurst = bursts[bursts.Count - 1];
            return true;
        }

        /// <summary>
        /// If another tester is polling the line, start our wake-up just after one of its bursts:
        /// a wake-up + ID needs about 5 s of quiet line. If that may not fit before its next burst,
        /// wait for the burst to actually appear (not a prediction) and start 2.6 s after it began.
        /// </summary>
        void AvoidForeignTester()
        {
            double last;
            if (!ForeignTester(out last)) return;
            if (!foreignReported)
            {
                foreignReported = true;
                Info(string.Format("  Another tester is on the K-line: it sends a 5-baud wake-up about every {0:F1} s and " +
                    "every session is cut when it does. Wake-ups are timed into its gaps; unplug it for long reads.", ForeignPeriodMs / 1000));
            }
            double now = Timing.NowMs;
            if (now < last + 2600) { Timing.WaitUntil(last + 2600); return; }         // a burst is on the line now
            if (now + 5000 < last + ForeignPeriodMs * 0.9 - 700) return;               // enough quiet time left
            double limit = now + ForeignPeriodMs * 1.5 + 2000;
            Info("  waiting for the other tester's next wake-up to pass...");
            while (Timing.NowMs < limit)
            {
                double[] br = Io.ForeignBreaks();
                if (br.Length > 0 && br[br.Length - 1] > now)
                {
                    Timing.WaitUntil(br[br.Length - 1] + 2600);
                    return;
                }
                Timing.WaitMs(20);
            }
        }

        ControlUnitId WakeAndReadId(int address, int preferBaud, int waitLineMs)
        {
            Address = address & 0x7F;
            List<int> bl = new List<int>(cfg.BaudList);
            if (preferBaud > 0) { bl.Remove(preferBaud); bl.Insert(0, preferBaud); }   // the rate that worked last time first
            int[] bauds = bl.ToArray();
            int tries = Math.Max(1, cfg.ConnectRetries);
            string lastErr = "no answer";
            for (int attempt = 0; attempt < tries; attempt++)
            {
                foreach (int baud in bauds)
                {
                    try
                    {
                        Info(string.Format("Address ${0:X2} at {1} Bd (try {2}/{3})...", Address, baud, attempt + 1, tries));
                        Io.Baud = baud;
                        Timing.WaitMs(Ms(cfg.t_r0_usec));            // K-line idle before stimulation
                        AvoidForeignTester();                        // another tester polling: go in its gap
                        WaitForLine(waitLineMs);                     // throws (not retried) if it stays low
                        Io.FiveBaudAddress(Address);
                        WakeUp();
                        BaudUsed = baud;
                        Connected = true;
                        FaultsRead = false;
                        LoggedIn = false;
                        Id = ReadIdBlocks();
                        return Id;
                    }
                    catch (LineLowException) { Connected = false; throw; }   // no point trying other rates
                    catch (KLineException ex)
                    {
                        lastErr = ex.Message;
                        Info("  " + ex.Message);
                        Connected = false;
                        // let the module time out before the next 5-baud try
                        Timing.WaitMs(Math.Max(Ms(cfg.t_rbmax_usec), 1500));
                        Io.Flush();
                    }
                }
            }
            throw new KLineException("No answer from the control unit (" + lastErr + ")");
        }

        void WakeUp()
        {
            int deadline = Ms(cfg.t_rkmax_usec) + 300;
            double end = Timing.NowMs + deadline;
            int sync = -1;
            while (Timing.NowMs < end)
            {
                int b = Io.Read((int)Math.Max(1, end - Timing.NowMs));
                if (b < 0) break;
                if (b == 0x55) { sync = b; break; }
                // 0x00 / garbage left over from the BREAK bits - skip
            }
            if (sync != 0x55) throw new KLineException("No sync byte 0x55 (wrong baud rate or no module at this address)");
            int kw1 = Io.ReadOrThrow(Ms(cfg.t_r6max_usec), "keyword 1");
            int kw2 = Io.ReadOrThrow(Ms(cfg.t_r6max_usec), "keyword 2");
            Info(string.Format("  sync 55, keywords {0:X2} {1:X2}", kw1, kw2));
            Timing.WaitMs(Ms(cfg.t_r4_usec));
            Io.Write((byte)~kw2);
            counter = 0;
        }

        ControlUnitId ReadIdBlocks()
        {
            ControlUnitId id = new ControlUnitId();
            for (;;)
            {
                Block b = Receive();
                if (b.IsAck) break;          // module is done talking - our turn
                ParseIdBlock(id, b);
                SendAck();
            }
            return id;
        }

        /// <summary>While a page flags more data, ask for the next one with another 00 request.</summary>
        void ReadMoreIdPages(ControlUnitId id)
        {
            for (int page = 0; id.MoreData && page < 8; page++)
            {
                id.MoreData = false;
                List<Block> r = Exchange(0x00, null, false);
                if (r.Count == 0 || r[0].IsNak) break;
                id.PageStart.Add(id.Text.Count);
                foreach (Block b in r) ParseIdBlock(id, b);
            }
        }

        /// <summary>
        /// Read further ID pages; if the link drops on one, wake the module up again (own ID page
        /// only, login re-sent) and keep what was read. Throws only if the module can't be woken again.
        /// </summary>
        void ReadMorePagesSafe(ControlUnitId id)
        {
            try { ReadMoreIdPages(id); }
            catch (KLineException ex)
            {
                int got = id.PageStart.Count - 1;           // further pages read before this one
                id.PageError = string.Format("page {0}: {1} - run 01 again to read the rest", got + 2, ex.Message);
                id.MoreData = false;
                Info("  further ID page: " + ex.Message + " - waking the module up again");
                bool relogin = LoggedIn;
                int code = LoginCode;
                long wsc = LoginWsc;
                Connected = false;
                Timing.WaitMs(Math.Max(Ms(cfg.t_rbmax_usec), 1500));
                Io.Flush();
                WakeAndReadId(Address, BaudUsed, LineRecoverMs);
                if (relogin) { Info(string.Format("  login {0} sent again", code)); Login(code, wsc); }
                if (AfterReconnect != null) AfterReconnect();
            }
            Id = id;
        }

        // Modules write ID text for the VAG 1551/1552 testers' HD44780 display: E1 = ä, EF = ö,
        // F5 = ü, E2 = ß, DF = °. Other bytes above 7F are taken as DOS code page 437 (84 = ä).
        static readonly Encoding Dos = Encoding.GetEncoding(437);

        public static string ModuleText(byte[] t)
        {
            StringBuilder sb = new StringBuilder();
            foreach (byte x in t)
            {
                switch (x)
                {
                    case 0xE1: sb.Append('\u00E4'); break;
                    case 0xEF: sb.Append('\u00F6'); break;
                    case 0xF5: sb.Append('\u00FC'); break;
                    case 0xE2: sb.Append('\u00DF'); break;
                    case 0xDF: sb.Append('\u00B0'); break;
                    default:
                        if (x < 0x20) sb.Append(' ');
                        else if (x < 0x7F) sb.Append((char)x);
                        else sb.Append(Dos.GetString(new byte[] { x }));
                        break;
                }
            }
            return sb.ToString();
        }

        static void ParseIdBlock(ControlUnitId id, Block b)
        {
            if (b.Title != 0xF6 || b.Data.Length == 0) return;
            id.Raw.Add(b.Data);
            if (b.Data[0] != 0x00)
            {
                // Text block (as VDS-PRO: any block not starting with 00 is text, umlauts included).
                // Bit 7 of the first byte flags "more ID data available" (the next page comes with
                // another 00 request); it is not part of the text: B1 = '1' + flag.
                byte[] t = (byte[])b.Data.Clone();
                if (t[0] > 0x7F) { id.MoreData = true; t[0] &= 0x7F; }
                id.Text.Add(ModuleText(t));
                return;
            }
            // Coding block: starts with 00, which is skipped.
            // 5 data bytes -> 15-bit coding (d1<<7 | d2>>1), 4 bytes -> 7-bit coding (d1>>1).
            byte[] d = b.Data;
            int i = 1;
            int coding = 0;
            if (d.Length == 5) { coding = d[i++] << 7; id.ExtendedCoding = true; }
            if (d.Length < i + 3) return;
            coding |= d[i] >> 1;
            long wsc = ((long)(d[i] & 1) << 16) | ((long)d[i + 1] << 8) | d[i + 2];
            id.HasCoding = true;
            id.Coding = coding;
            id.Wsc = wsc;
        }

        // ---------------------------------------------------------------- block level

        public Block Receive()
        {
            int len = Io.ReadOrThrow(Ms(cfg.t_rbmax_usec), "block start");
            if (len < 3) throw new KLineException(string.Format("Bad block length {0:X2}", len));
            byte[] raw = new byte[len];
            int prev = len;
            for (int i = 0; i < len; i++)
            {
                Timing.WaitMs(Ms(cfg.t_r6_usec));
                Io.Write((byte)~prev);                                  // complement of the previous byte
                prev = Io.ReadOrThrow(Ms(cfg.t_r6max_usec), "block byte");
                raw[i] = (byte)prev;
            }
            if (raw[len - 1] != 0x03) throw new KLineException(string.Format("Block end {0:X2} is not 03", raw[len - 1]));
            byte[] data = new byte[len - 3];
            Array.Copy(raw, 2, data, 0, data.Length);
            Block b = new Block(raw[0], raw[1], data);
            counter = raw[0];
            if (OnBlock != null) OnBlock("RX", b);
            return b;
        }

        public void Send(byte title, byte[] data)
        {
            if (data == null) data = new byte[0];
            Timing.WaitMs(Ms(title == 0x09 ? cfg.t_rb_ack_usec : cfg.t_rb_usec));
            counter++;
            Block blk = new Block(counter, title, data);
            if (OnBlock != null) OnBlock("TX", blk);
            byte[] raw = new byte[data.Length + 4];
            raw[0] = (byte)(data.Length + 3);
            raw[1] = counter;
            raw[2] = title;
            Array.Copy(data, 0, raw, 3, data.Length);
            raw[raw.Length - 1] = 0x03;
            int gap = Ms(title == 0x09 ? cfg.t_r6_ack_usec : cfg.t_r6_usec);
            for (int i = 0; i < raw.Length; i++)
            {
                Io.Write(raw[i]);
                if (i == raw.Length - 1) break;                         // 0x03 is not answered
                int c = Io.ReadOrThrow(Ms(cfg.t_r6max_usec), "complement");
                if (c != (byte)~raw[i])
                    throw new KLineException(string.Format("Wrong complement {0:X2} for {1:X2}", c, raw[i]));
                Timing.WaitMs(gap);
            }
        }

        public void SendAck() { Send(0x09, null); }

        /// <summary>Idle keep-alive: our ACK, their ACK.</summary>
        public void KeepAlive()
        {
            SendAck();
            Block b = Receive();
            if (!b.IsAck && OnInfo != null) Info("Unexpected block in idle: " + b.Hex());
        }

        /// <summary>
        /// Send a request and collect the answer. If firstOnly, return after the first non-ACK block
        /// (our turn again, used for measured values). Otherwise ACK each data block until the module ACKs.
        /// </summary>
        public List<Block> Exchange(byte title, byte[] data, bool firstOnly)
        {
            Send(title, data);
            List<Block> res = new List<Block>();
            for (;;)
            {
                Block b = Receive();
                if (b.IsAck) break;
                res.Add(b);
                if (b.IsNak) break;
                if (firstOnly) break;
                SendAck();
            }
            return res;
        }

        public void End()
        {
            if (!Connected) return;
            try { Send(0x06, null); } catch (KLineException) { }
            Connected = false;
        }

        // ---------------------------------------------------------------- functions

        /// <summary>
        /// Function 01. A 00 request in the middle of a session returns the module's NEXT ID page
        /// (comfort module: the door modules one by one; cluster: VIN + immobiliser ID), not its own.
        /// So the module is woken up again, which starts the pages from its own, and the further pages
        /// are read from there (within the limit learnt if one of them knocked the module over).
        /// A login is sent again afterwards.
        /// </summary>
        public ControlUnitId ReadId()
        {
            bool relogin = LoggedIn;
            int code = LoginCode;
            long wsc = LoginWsc;
            End();
            Timing.WaitMs(Math.Max(Ms(cfg.t_rbmax_usec), 1500));
            Io.Flush();
            ControlUnitId id = WakeAndReadId(Address, BaudUsed, LineRecoverMs);
            if (id.MoreData) ReadMorePagesSafe(id);
            if (relogin) { Info(string.Format("  login {0} sent again", code)); Login(code, wsc); }
            return Id;
        }

        public List<Block> ReadFaults()
        {
            List<Block> r = Exchange(0x07, null, false);
            FaultsRead = true;
            return r;
        }

        public List<Block> ClearFaults() { return Exchange(0x05, null, false); }

        public List<Block> ReadGroup(int group, bool basicSetting)
        {
            byte title;
            byte[] d;
            if (group == 0) { title = (byte)(basicSetting ? 0x11 : 0x12); d = null; }
            else { title = (byte)(basicSetting ? 0x28 : 0x29); d = new byte[] { (byte)group }; }
            return Exchange(title, d, true);
        }

        public List<Block> ActuatorStep() { return Exchange(0x04, new byte[] { 0x00 }, true); }

        public List<Block> SingleValue(int channel) { return Exchange(0x08, new byte[] { (byte)channel }, true); }

        public List<Block> AdaptRead(int channel) { return Exchange(0x21, new byte[] { (byte)channel }, true); }

        public List<Block> AdaptTest(int channel, int value)
        {
            return Exchange(0x22, new byte[] { (byte)channel, (byte)(value >> 8), (byte)value }, true);
        }

        public List<Block> AdaptSave(int channel, int value, long wsc)
        {
            return Exchange(0x2A, new byte[] { (byte)channel, (byte)(value >> 8), (byte)value,
                (byte)((wsc >> 16) & 1), (byte)(wsc >> 8), (byte)wsc }, true);
        }

        public List<Block> Login(int code, long wsc)
        {
            List<Block> r = Exchange(0x2B, new byte[] { (byte)(code >> 8), (byte)code,
                (byte)((wsc >> 16) & 1), (byte)(wsc >> 8), (byte)wsc }, false);
            bool nak = false;
            foreach (Block b in r) if (b.IsNak) nak = true;
            if (!nak) { LoggedIn = true; LoginCode = code; LoginWsc = wsc; }
            return r;
        }

        /// <summary>
        /// Wake the same module up again after the link dropped (a login only lasts for one session),
        /// and send the last accepted login again.
        /// </summary>
        public void Reconnect()
        {
            bool relogin = LoggedIn;
            int code = LoginCode;
            long wsc = LoginWsc;
            Connected = false;
            Timing.WaitMs(Math.Max(Ms(cfg.t_rbmax_usec), 1500));        // let the module time out first
            Io.Flush();
            // Own ID page only: further pages were read at Connect, and re-reading them on every
            // link reset would only add another way for the reset to fail.
            ControlUnitId keep = Id;
            WakeAndReadId(Address, BaudUsed, LineRecoverMs);
            if (keep != null && Id != null && keep.PartNumber == Id.PartNumber) Id = keep;
            if (relogin)
            {
                Info(string.Format("  login {0} sent again", code));
                Login(code, wsc);
            }
            if (AfterReconnect != null) AfterReconnect();
        }

        public List<Block> Code(int coding, long wsc)
        {
            List<byte> d = new List<byte>();
            bool ext = Id != null && Id.ExtendedCoding;
            if (ext) d.Add((byte)(coding >> 7));
            d.Add((byte)(((coding << 1) & 0xFF) | (int)((wsc >> 16) & 1)));
            d.Add((byte)(wsc >> 8));
            d.Add((byte)wsc);
            List<Block> r = Exchange(0x10, d.ToArray(), false);
            ControlUnitId id = new ControlUnitId();
            foreach (Block b in r) ParseIdBlock(id, b);
            id.MoreData = false;          // further pages only via function 01 (see ReadId)
            if (id.Text.Count > 0 || id.HasCoding) Id = id;
            return r;
        }

        /// <summary>Memory read: title 01 RAM, 03 ROM/EEPROM, 19 serial EEPROM. [count][addr hi][addr lo].</summary>
        public List<Block> ReadMemory(byte title, int address, int count)
        {
            return Exchange(title, new byte[] { (byte)count, (byte)(address >> 8), (byte)address }, false);
        }

        /// <summary>Memory write: title 0C EEPROM, 1A serial EEPROM. [1][addr hi][addr lo][value].</summary>
        public List<Block> WriteMemory(byte title, int address, byte value)
        {
            return Exchange(title, new byte[] { 0x01, (byte)(address >> 8), (byte)address, value }, false);
        }

        public List<Block> UserFunction(int value)
        {
            return Exchange(0x1B, new byte[] { (byte)(value >> 8), (byte)value }, false);
        }

        public List<Block> Raw(byte title, byte[] data) { return Exchange(title, data, false); }
    }
}
