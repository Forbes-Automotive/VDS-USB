// VDS-USB - memory dumper and full-module dump (new; VDS-PRO only had single memory reads).
//
// KW1281 memory reads carry a 16-bit address, so one title reaches at most 64 KB.
// A module may refuse some areas (NAK) or need a login (function 11) first - refused bytes are
// filled with 0xFF in the .bin and listed in the .map file so REA/Ghidra work knows what is real.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace VdsUsb
{
    class Dumper
    {
        readonly Kw1281 s;
        readonly Config cfg;
        public Action<string> Progress;      // text line
        public Func<bool> Cancelled;

        public Dumper(Kw1281 session, Config cfg) { s = session; this.cfg = cfg; }

        void P(string t) { if (Progress != null) Progress(t); }
        bool Stop() { return Cancelled != null && Cancelled(); }

        // A module that stops answering one request takes the whole link down with it. Instead of
        // ending the dump there, wake the module up again (and log in again) and carry on, unless it
        // keeps happening.
        const int MaxFailsInRow = 3;
        int failsInRow;
        public int LinkResets;
        public string Aborted;               // set when ReadRange stopped because the link was lost

        void Recover(string what, KLineException ex)
        {
            failsInRow++;
            LinkResets++;
            P(string.Format("{0}: {1} - reconnecting", what, ex.Message));
            if (failsInRow > MaxFailsInRow)
                throw new KLineException(string.Format("Gave up after {0} link drops in a row ({1})", failsInRow, ex.Message));
            s.Reconnect();
        }

        /// <summary>Run one request; on a link drop reconnect and return null (the item is skipped).</summary>
        List<Block> Try(string what, Func<List<Block>> req)
        {
            try { List<Block> r = req(); failsInRow = 0; return r; }
            catch (KLineException ex) { Recover(what, ex); return null; }
        }

        public static string TitleFileTag(byte title)
        {
            switch (title)
            {
                case 0x01: return "RAM";
                case 0x03: return "ROM";
                case 0x19: return "SEEPROM";
                default: return "MEM" + title.ToString("X2");
            }
        }

        /// <summary>Read [start, end] inclusive. Returns bytes; okMap[i] says whether byte i was read.</summary>
        public byte[] ReadRange(byte title, int start, int end, out bool[] okMap)
        {
            int total = end - start + 1;
            byte[] buf = new byte[total];
            okMap = new bool[total];
            for (int i = 0; i < total; i++) buf[i] = 0xFF;
            int chunk = Math.Max(1, cfg.MemChunk);
            int addr = start;
            double t0 = Timing.NowMs;
            int lastPct = -1;
            while (addr <= end)
            {
                if (Stop()) { P("Stopped by user."); break; }
                int n = Math.Min(chunk, end - addr + 1);
                try
                {
                    byte[] got = TryRead(title, addr, n);
                    if (got == null && n > 1)
                    {
                        // refused as a whole - try byte by byte so we keep what is readable
                        for (int k = 0; k < n; k++)
                        {
                            byte[] one = TryRead(title, addr + k, 1);
                            if (one != null && one.Length > 0) { buf[addr + k - start] = one[0]; okMap[addr + k - start] = true; }
                        }
                    }
                    else if (got != null)
                    {
                        for (int k = 0; k < n && k < got.Length; k++) { buf[addr + k - start] = got[k]; okMap[addr + k - start] = true; }
                    }
                }
                catch (KLineException ex)
                {
                    // keep what was read so far; the caller saves it and then reports the lost link
                    Aborted = ex.Message;
                    P(string.Format("Link lost at ${0:X4}: {1}", addr, ex.Message));
                    break;
                }
                addr += n;
                int pct = (int)((long)(addr - start) * 100 / total);
                if (pct != lastPct)
                {
                    lastPct = pct;
                    double el = (Timing.NowMs - t0) / 1000.0;
                    double eta = pct > 0 ? el * (100 - pct) / pct : 0;
                    P(string.Format("{0} ${1:X4}  {2,3}%   {3:F0} s left", TitleFileTag(title), Math.Min(addr, end), pct, eta));
                }
            }
            return buf;
        }

        byte[] TryRead(byte title, int addr, int n)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                List<Block> r;
                try { r = s.ReadMemory(title, addr, n); failsInRow = 0; }
                catch (KLineException ex) { Recover(string.Format("{0} ${1:X4}", TitleFileTag(title), addr), ex); continue; }
                List<byte> data = new List<byte>();
                bool nak = false;
                foreach (Block b in r)
                {
                    if (b.IsNak) { nak = true; continue; }
                    data.AddRange(b.Data);
                }
                if (!nak && data.Count >= n) return data.GetRange(data.Count - n, n).ToArray();
                if (!nak && data.Count > 0) return data.ToArray();
                if (nak) return null;
            }
            return null;
        }

        public string SaveBin(string folder, string baseName, int start, byte[] buf, bool[] ok)
        {
            Directory.CreateDirectory(folder);
            string bin = Path.Combine(folder, baseName + ".bin");
            File.WriteAllBytes(bin, buf);
            // .map: readable / refused ranges
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# " + baseName + ".bin  base address $" + start.ToString("X4") + "  (file offset 0 = $" + start.ToString("X4") + ")");
            sb.AppendLine("# refused bytes are 0xFF in the .bin");
            int i = 0;
            int good = 0;
            while (i < ok.Length)
            {
                int j = i;
                while (j < ok.Length && ok[j] == ok[i]) j++;
                sb.AppendLine(string.Format("${0:X4}-${1:X4}  {2}", start + i, start + j - 1, ok[i] ? "read" : "REFUSED"));
                if (ok[i]) good += j - i;
                i = j;
            }
            sb.AppendLine(string.Format("# {0} of {1} bytes read", good, ok.Length));
            File.WriteAllText(Path.ChangeExtension(bin, ".map"), sb.ToString());
            return bin;
        }

        static string Safe(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Trim().Replace(' ', '_');
        }

        public string ModuleFolder()
        {
            string pn = s.Id != null && s.Id.PartNumber.Length > 0 ? Safe(s.Id.PartNumber) : "unknown";
            string dir = Path.Combine(cfg.DumpRoot, string.Format("{0}_addr{1:X2}_{2:yyyyMMdd_HHmmss}", pn, s.Address, DateTime.Now));
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>Everything the module will give: ID, faults, groups 0-255, adaptation 1-99, memory.
        /// report.txt is written even if the dump is stopped or the link is lost part way.</summary>
        public string FullDump(bool includeMemory)
        {
            string dir = ModuleFolder();
            StringBuilder rep = new StringBuilder();
            rep.AppendLine("VDS-USB full module dump  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            rep.AppendLine(string.Format("Address ${0:X2}, {1} Bd, port {2}", s.Address, s.BaudUsed, s.Io.PortName));
            if (s.LoggedIn) rep.AppendLine(string.Format("Login {0} (WSC {1:D5}) accepted before the dump", s.LoginCode, s.LoginWsc));
            rep.AppendLine();
            try
            {
                Body(dir, rep, includeMemory);
            }
            catch (KLineException ex)
            {
                rep.AppendLine();
                rep.AppendLine("== STOPPED: " + ex.Message + " ==");
                File.WriteAllText(Path.Combine(dir, "report.txt"), rep.ToString());
                P("Partial report saved to " + dir);
                throw;
            }
            if (LinkResets > 0) rep.AppendLine(string.Format("Note: the link dropped {0} time(s) and was re-opened; items marked 'link reset' were skipped.", LinkResets));
            if (Stop()) rep.AppendLine("Stopped by user.");
            File.WriteAllText(Path.Combine(dir, "report.txt"), rep.ToString());
            P("Saved to " + dir);
            return dir;
        }

        void Body(string dir, StringBuilder rep, bool includeMemory)
        {
            rep.AppendLine("== 01 Control unit identification ==");
            if (s.Id != null) rep.Append(s.Id.ToString());
            if (s.Id != null) foreach (byte[] r in s.Id.Raw) rep.AppendLine("  raw: " + Format.HexBytes(r));
            rep.AppendLine();

            P("Reading fault codes...");
            rep.AppendLine("== 02 Fault codes ==");
            List<Block> f = Try("Fault codes", () => s.ReadFaults());
            rep.Append(f != null ? Format.Faults(f) : "(link reset)\r\n");
            rep.AppendLine();

            P("Reading measured-value groups 0-255...");
            rep.AppendLine("== 08 Measured-value groups (raw triples: type a b -> value) ==");
            bool needAck = false;
            for (int g = 0; g <= 255 && !Stop(); g++)
            {
                int grp = g;
                List<Block> r = Try("Group " + g, () =>
                {
                    if (cfg.NewMWGroupPreAck && needAck) s.KeepAlive();
                    return s.ReadGroup(grp, false);
                });
                needAck = r != null;
                if (r == null) { rep.AppendLine(string.Format("Group {0:D3}  (link reset)", g)); continue; }
                foreach (Block b in r)
                {
                    if (b.IsNak) continue;
                    rep.AppendLine(string.Format("Group {0:D3}  [{1:X2}] {2}", g, b.Title, Format.HexBytes(b.Data)));
                    rep.Append(Format.GroupLines(b, g, cfg.HexMWDisplay));
                }
                if (g % 16 == 0) P(string.Format("  group {0}/255", g));
            }
            if (needAck) Try("Keep-alive", () => { s.KeepAlive(); return new List<Block>(); });
            rep.AppendLine();

            P("Reading adaptation channels 1-99...");
            rep.AppendLine("== 10 Adaptation channels (read only) ==");
            for (int ch = 1; ch <= 99 && !Stop(); ch++)
            {
                int c = ch;
                List<Block> r = Try("Channel " + ch, () => { List<Block> x = s.AdaptRead(c); s.KeepAlive(); return x; });
                if (r == null) { rep.AppendLine(string.Format("Channel {0:D2}  (link reset)", ch)); continue; }
                foreach (Block b in r)
                {
                    if (b.IsNak) continue;
                    rep.AppendLine(string.Format("Channel {0:D2}  [{1:X2}] {2}   {3}", ch, b.Title, Format.HexBytes(b.Data), Format.Adaptation(b)));
                }
            }
            rep.AppendLine();

            if (includeMemory && !Stop())
            {
                // Some modules only allow memory reads straight after the login - send it again here.
                if (s.LoggedIn) Try("Login", () => s.Login(s.LoginCode, s.LoginWsc));
                byte[] titles = new byte[] { 0x19, 0x03, 0x01 };
                foreach (byte t in titles)
                {
                    if (Stop()) break;
                    P("Probing " + TitleFileTag(t) + " read...");
                    if (TryRead(t, 0x0000, 1) == null && TryRead(t, 0x8000, 1) == null)
                    {
                        rep.AppendLine("== " + TitleFileTag(t) + ": refused at $0000 and $8000 ==");
                        continue;
                    }
                    bool[] ok;
                    int end = t == 0x19 ? 0x07FF : 0xFFFF;    // serial EEPROMs are small
                    byte[] buf = ReadRange(t, 0x0000, end, out ok);
                    string bin = SaveBin(dir, TitleFileTag(t), 0x0000, buf, ok);
                    rep.AppendLine("== " + TitleFileTag(t) + " saved: " + Path.GetFileName(bin) + " ==");
                    if (Aborted != null) throw new KLineException(Aborted);
                }
                if (!s.LoggedIn)
                    rep.AppendLine("No login was sent. Some modules only allow memory reads after one (function 11).");
            }
        }
    }
}
