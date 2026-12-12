// VDS-USB - comfort module 1C0959799B (address 46) and its door modules: option bits as checkboxes.
// The bits were read from the firmware (tests/rea/ccm_features.md, tests/rea/door_fs.md); only bits whose
// effect is clear from the code are offered (H), plus a few with a clear code path and an inferred name (M).
//
// Route: login 19283 / WSC 222, then title 19 (read) / 1A (write), one byte per request, address
// [module][12-bit offset]: CCM EEPROM $1000-$11FF, driver door (FS) $2000, passenger door (BF) $3000.
//
// CCM option byte k is a triple at $1100+3k (three adjacent copies). The CCM's loader ($69C6) votes:
// highest copy if not FF and equal to one other, else the middle copy if not FF and equal to the lowest,
// else $00. Door coding byte $x01F has copies $x01F/$x04C/$x079 and is majority-voted ($D864).
// Copies are written lowest address first, so after any partial write the vote still gives old or new.
//
// CCM bits that have an adaptation channel (3-9) are changed through the channel: the CCM writes its own
// triple (write engine $94C6) and reloads all options ($69C6, which also rebuilds $1106 from the coding).
// The other CCM bits are written with 1A first, then the CCM is made to reload by saving an unchanged
// channel with its current value. A channel save writes its byte from RAM, so the reload has to come before
// any channel change that shares a byte with a 1A-written bit ($1103: ch 5 + heated mirrors).
// The doors read their coding only at power-up, so door changes take effect after a door restart.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace VdsUsb
{
    class ComfortOption
    {
        public string Group, Text, Hint, Conf;
        public int K = -1;           // CCM: option byte k (EEPROM $1100+3k); -1 for door options
        public int Bit;
        public bool OnWhenClear;     // the feature is ON when the bit is 0
        public int Channel;          // CCM adaptation channel that holds this bit (0 = none)
        public int[] Doors;          // door options: modules to write (2 = FS driver, 3 = BF passenger)
        public bool IsDoor { get { return Doors != null; } }
        public override string ToString() { return Text; }
    }

    class ComfortSettings
    {
        public const int CcmOpt = 0x1100;                 // title-19 address of option triple 0
        public const int CcmLo = 0x1000, CcmHi = 0x11FF;  // whole CCM EEPROM (backup)
        public const int DoorCoding = 0x01F, DoorStride = 45;
        public const int LoginCode = 19283, LoginWsc = 222;
        // Reload = save a channel again with its current value. The channel save writes its own byte from RAM,
        // so that byte must not have been written with 1A just before: Apply never 1A-writes $110C ($1100),
        // Restore writes both, so it reloads through channel 10 ($110F, siren mode, not managed here).
        static readonly int[] ReloadChannels = { 7, 3 };
        static readonly int[] RestoreReloadChannels = { 10 };

        public static readonly ComfortOption[] All =
        {
            new ComfortOption { Group = "Locking", Text = "Auto-lock when driving off", K = 0, Bit = 6, Channel = 3, Conf = "H",
                Hint = "Locks above the coded speed (adaptation channel 3). $1100 bit 6." },
            new ComfortOption { Group = "Locking", Text = "Auto-unlock when the key is pulled", K = 0, Bit = 2, Channel = 4, Conf = "H",
                Hint = "Unlocks the doors that auto-lock locked when the key comes out (channel 4). $1100 bit 2." },
            new ComfortOption { Group = "Locking", Text = "Deadlock (SAFE) on double lock", K = 2, Bit = 6, OnWhenClear = true, Conf = "M",
                Hint = "Clear = deadlocking runs; set = SAFE disabled (also sent to the doors in CAN $293). $1106 bit 6." },
            new ComfortOption { Group = "Locking", Text = "Boot button opens the boot (off = remote only)", K = 6, Bit = 1, OnWhenClear = true, Conf = "M",
                Hint = "Set = the boot button input no longer fires the release, only the remote does. $1112 bit 1." },

            new ComfortOption { Group = "Alarm, horn and lights", Text = "Alarm / interior monitoring armed on lock", K = 1, Bit = 2, Channel = 5, Conf = "H",
                Hint = "Channel 5. $1103 bit 2. Needs interior monitoring fitted ($1103 bit 3)." },
            new ComfortOption { Group = "Alarm, horn and lights", Text = "Horn chirp on lock", K = 4, Bit = 7, Channel = 7, Conf = "H", Hint = "Channel 7. $110C bit 7." },
            new ComfortOption { Group = "Alarm, horn and lights", Text = "Horn chirp on unlock", K = 4, Bit = 6, Channel = 6, Conf = "H", Hint = "Channel 6. $110C bit 6." },
            new ComfortOption { Group = "Alarm, horn and lights", Text = "Indicators flash on lock", K = 4, Bit = 5, Channel = 9, Conf = "H", Hint = "Channel 9. $110C bit 5." },
            new ComfortOption { Group = "Alarm, horn and lights", Text = "Indicators flash on unlock", K = 4, Bit = 4, Channel = 8, Conf = "H", Hint = "Channel 8. $110C bit 4." },

            new ComfortOption { Group = "Windows and convenience", Text = "Convenience open/close (windows by key)", K = 3, Bit = 2, OnWhenClear = true, Conf = "H",
                Hint = "Set = convenience open/close completely off (also sent to the doors in CAN $591). $1109 bit 2." },
            new ComfortOption { Group = "Windows and convenience", Text = "Convenience open/close by holding the remote", K = 3, Bit = 3, OnWhenClear = true, Conf = "H",
                Hint = "Set = the remote button hold no longer opens/closes the windows. $1109 bit 3." },
            new ComfortOption { Group = "Windows and convenience", Text = "Remote hold functions also with the key in", K = 3, Bit = 4, Conf = "H",
                Hint = "Set = convenience open/close and boot hold still work with the key in / ignition on. $1109 bit 4." },

            new ComfortOption { Group = "Mirrors", Text = "Heated mirrors (with the rear window heater)", K = 1, Bit = 6, OnWhenClear = true, Conf = "M",
                Hint = "Clear = the CCM asks the doors to heat the mirrors (CAN $591 byte 0 bit 6) while the ignition and the rear window heater are on. $1103 bit 6." },
            new ComfortOption { Group = "Mirrors", Text = "Mirror fold with the selector (folding mirrors only)", Bit = 2, Doors = new[] { 2, 3 }, Conf = "H",
                Hint = "Door coding $x01F bit 2 in the driver AND passenger door. Needs folding mirrors and their wiring. Takes effect after a door restart." },
            new ComfortOption { Group = "Mirrors", Text = "Passenger mirror adjusts together with the driver's", Bit = 3, Doors = new[] { 2 }, Conf = "H",
                Hint = "Driver door coding $201F bit 3. Takes effect after a door restart." },
        };

        readonly Kw1281 s;
        readonly Config cfg;
        readonly Action<string> say;

        public byte[] Ccm;                                           // $1100-$1117 raw (8 triples)
        public Dictionary<int, byte[]> Door = new Dictionary<int, byte[]>();   // module -> 3 raw copies of $x01F
        public List<string> Problems = new List<string>();

        public ComfortSettings(Kw1281 s, Config cfg, Action<string> say) { this.s = s; this.cfg = cfg; this.say = say; }

        void Say(string t) { if (say != null) say(t + "\r\n"); }

        public static string DoorName(int m) { return m == 2 ? "driver door (FS)" : m == 3 ? "passenger door (BF)" : "door module " + m; }

        // ---------------------------------------------------------------- votes

        /// <summary>The CCM loader's vote for one triple (copies lowest address first). Sets agree = all three equal.</summary>
        public static int VoteCcm(byte lo, byte mid, byte hi, out bool agree)
        {
            agree = lo == mid && mid == hi;
            if (hi != 0xFF && (hi == mid || hi == lo)) return hi;
            if (mid != 0xFF && mid == lo) return mid;
            return 0x00;                                             // default table $D0C4 is 00 for k = 0..7
        }

        /// <summary>Majority of three copies, -1 if all differ.</summary>
        public static int VoteDoor(byte[] c)
        {
            if (c[0] == c[1] || c[0] == c[2]) return c[0];
            if (c[1] == c[2]) return c[1];
            return -1;
        }

        public int CcmByte(int k, out bool agree)
        {
            return VoteCcm(Ccm[3 * k], Ccm[3 * k + 1], Ccm[3 * k + 2], out agree);
        }

        /// <summary>true/false = feature on/off, null = not known (not read, copies disagree, door missing).</summary>
        public bool? State(ComfortOption o)
        {
            bool? r = null;
            if (!o.IsDoor)
            {
                if (Ccm == null) return null;
                bool agree;
                int v = CcmByte(o.K, out agree);
                return (((v >> o.Bit) & 1) == 1) != o.OnWhenClear;
            }
            foreach (int m in o.Doors)
            {
                byte[] c;
                if (!Door.TryGetValue(m, out c)) return null;
                int v = VoteDoor(c);
                if (v < 0) return null;
                bool on = (((v >> o.Bit) & 1) == 1) != o.OnWhenClear;
                if (r != null && r.Value != on) return null;         // driver and passenger differ
                r = on;
            }
            return r;
        }

        // ---------------------------------------------------------------- EEPROM access (title 19 / 1A)

        byte[] Read(int ad, int n)
        {
            for (int tries = 0; tries < 3; tries++)
            {
                try
                {
                    foreach (Block b in s.ReadMemory(0x19, ad, n))
                        if (!b.IsNak && b.Data.Length >= n) { byte[] v = new byte[n]; Array.Copy(b.Data, v, n); return v; }
                    return null;
                }
                catch (KLineException) { s.Reconnect(); }
            }
            return null;
        }

        /// <summary>Write one byte with 1A, then read it back. A missing answer is normal through the gateway:
        /// the read-back decides.</summary>
        bool Write(int ad, byte v)
        {
            for (int tries = 0; tries < 2; tries++)
            {
                try
                {
                    List<Block> r = s.WriteMemory(0x1A, ad, v);
                    if (r.Count == 1 && r[0].IsNak) { Say(string.Format("  write ${0:X4} refused (NAK)", ad)); return false; }
                }
                catch (KLineException) { s.Reconnect(); }
                Timing.WaitMs((ad >> 12) >= 2 ? 300 : 50);           // doors: the write goes over CAN
                byte[] back = Read(ad, 1);
                if (back != null && back[0] == v) return true;
            }
            return false;
        }

        bool EnsureModule()
        {
            if (s.Address != 0x46 || s.Id == null || !s.Id.PartNumber.StartsWith("1C0959799"))
            {
                Say("Connect to address 46 first. This page only knows the comfort module 1C0959799 (this car: 1C0959799B).");
                return false;
            }
            if (!s.LoggedIn || s.LoginCode != LoginCode)
            {
                bool nak = false;
                foreach (Block b in s.Login(LoginCode, LoginWsc)) if (b.IsNak) nak = true;
                if (nak || !s.LoggedIn) { Say("Login 19283 refused - nothing read."); return false; }
            }
            return true;
        }

        /// <summary>Read the CCM option triples and the door coding bytes. false if the CCM part failed.</summary>
        public bool ReadAll()
        {
            Problems.Clear();
            Door.Clear();
            Ccm = null;
            if (!EnsureModule()) return false;
            byte[] c = new byte[24];
            for (int i = 0; i < 24; i += 8)
            {
                byte[] r = Read(CcmOpt + i, 8);
                if (r == null) { Say(string.Format("Read ${0:X4} failed - stopping.", CcmOpt + i)); return false; }
                Array.Copy(r, 0, c, i, 8);
            }
            Ccm = c;
            for (int k = 0; k < 8; k++)
            {
                bool agree;
                int v = CcmByte(k, out agree);
                if (!agree) Problems.Add(string.Format("CCM ${0:X4}: copies {1:X2} {2:X2} {3:X2} differ (the CCM uses ${4:X2}); a write makes them equal.",
                    CcmOpt + 3 * k, c[3 * k], c[3 * k + 1], c[3 * k + 2], v));
            }
            foreach (int m in new[] { 2, 3 })
            {
                byte[] d = new byte[3];
                bool ok = true;
                for (int i = 0; i < 3 && ok; i++)
                {
                    byte[] r = Read((m << 12) | (DoorCoding + i * DoorStride), 1);
                    if (r == null) ok = false; else d[i] = r[0];
                }
                if (!ok) { Problems.Add(DoorName(m) + ": no answer - its options are greyed out."); continue; }
                if (VoteDoor(d) < 0) { Problems.Add(string.Format("{0}: coding copies {1:X2} {2:X2} {3:X2} all differ - not touched.", DoorName(m), d[0], d[1], d[2])); continue; }
                if (d[0] != d[1] || d[1] != d[2]) Problems.Add(string.Format("{0}: coding copies {1:X2} {2:X2} {3:X2} differ; a write makes them equal.", DoorName(m), d[0], d[1], d[2]));
                Door[m] = d;
            }
            return true;
        }

        // ---------------------------------------------------------------- plan

        public class Plan
        {
            public Dictionary<int, int> CcmBytes = new Dictionary<int, int>();     // k -> new value (1A-written bits)
            public Dictionary<int, int> Channels = new Dictionary<int, int>();     // channel -> new value 0/1
            public Dictionary<int, int> DoorBytes = new Dictionary<int, int>();    // module -> new coding byte
            public List<ComfortOption> Changed = new List<ComfortOption>();
            public bool Empty { get { return Changed.Count == 0; } }
        }

        static int SetBit(int v, int bit, bool one) { return one ? v | (1 << bit) : v & ~(1 << bit); }

        /// <summary>What has to be written for the wanted states. null + why if not possible.</summary>
        public Plan MakePlan(Dictionary<ComfortOption, bool> want, out string why)
        {
            why = null;
            Plan p = new Plan();
            foreach (var kv in want)
            {
                ComfortOption o = kv.Key;
                bool? now = State(o);
                if (now == null) { why = "'" + o.Text + "' could not be read - read the settings again."; return null; }
                if (now.Value == kv.Value) continue;
                p.Changed.Add(o);
                bool bitOne = kv.Value != o.OnWhenClear;
                if (o.IsDoor)
                {
                    foreach (int m in o.Doors)
                    {
                        int v;
                        if (!p.DoorBytes.TryGetValue(m, out v)) v = VoteDoor(Door[m]);
                        p.DoorBytes[m] = SetBit(v, o.Bit, bitOne);
                    }
                }
                else if (o.Channel > 0) p.Channels[o.Channel] = bitOne ? 1 : 0;
                else
                {
                    int v; bool agree;
                    if (!p.CcmBytes.TryGetValue(o.K, out v)) v = CcmByte(o.K, out agree);
                    p.CcmBytes[o.K] = SetBit(v, o.Bit, bitOne);
                }
            }
            return p;
        }

        /// <summary>The exact writes, for the confirmation dialog.</summary>
        public string Describe(Plan p)
        {
            StringBuilder sb = new StringBuilder();
            foreach (ComfortOption o in p.Changed) sb.AppendLine((State(o) == true ? "OFF: " : "ON:  ") + o.Text);
            sb.AppendLine();
            foreach (var kv in p.CcmBytes)
            {
                int a = CcmOpt + 3 * kv.Key;
                sb.AppendLine(string.Format("CCM ${0:X4}/${1:X4}/${2:X4}: {3:X2} {4:X2} {5:X2} -> {6:X2} {6:X2} {6:X2} (title 1A)",
                    a, a + 1, a + 2, Ccm[3 * kv.Key], Ccm[3 * kv.Key + 1], Ccm[3 * kv.Key + 2], kv.Value));
            }
            if (p.CcmBytes.Count > 0) sb.AppendLine("CCM reload: adaptation channel " + ReloadChannels[0] + " saved again with its current value");
            foreach (var kv in p.Channels) sb.AppendLine(string.Format("CCM adaptation channel {0} := {1} (test, then save)", kv.Key, kv.Value));
            foreach (var kv in p.DoorBytes)
            {
                int m = kv.Key; byte[] c = Door[m];
                sb.AppendLine(string.Format("{0} ${1:X4}/${2:X4}/${3:X4}: {4:X2} {5:X2} {6:X2} -> {7:X2} {7:X2} {7:X2} (title 1A)",
                    DoorName(m), (m << 12) | DoorCoding, (m << 12) | (DoorCoding + DoorStride), (m << 12) | (DoorCoding + 2 * DoorStride),
                    c[0], c[1], c[2], kv.Value));
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- apply

        /// <summary>Back up a module's whole EEPROM window ($m000-$m1FF). null if a byte could not be read.</summary>
        string Backup(int m)
        {
            int keep = cfg.MemChunk;
            cfg.MemChunk = 8;
            try
            {
                Dumper d = new Dumper(s, cfg);
                bool[] ok;
                byte[] cur = d.ReadRange(0x19, m << 12, (m << 12) | 0x1FF, out ok);
                foreach (bool o in ok) if (!o) return null;
                string tag = m == 1 ? "COMFORT_M1" : "DOOR_M" + m;
                return d.SaveBin(backupDir, string.Format("{0}_EEPROM_{1:X4}-{2:X4}_BACKUP_before_settings", tag, m << 12, (m << 12) | 0x1FF), m << 12, cur, ok);
            }
            finally { cfg.MemChunk = keep; }
        }

        string backupDir;

        bool WriteTriple(string what, int[] addrs, byte v)
        {
            foreach (int a in addrs)                                 // lowest address first
            {
                byte[] cur = Read(a, 1);
                if (cur != null && cur[0] == v) continue;
                if (!Write(a, v)) { Say(string.Format("  FAIL {0} ${1:X4} := {2:X2} (read-back differs)", what, a, v)); return false; }
                Say(string.Format("  OK   {0} ${1:X4} := {2:X2}", what, a, v));
            }
            return true;
        }

        static int[] CcmCopies(int k) { int a = CcmOpt + 3 * k; return new[] { a, a + 1, a + 2 }; }
        static int[] DoorCopies(int m) { int a = (m << 12) | DoorCoding; return new[] { a, a + DoorStride, a + 2 * DoorStride }; }

        int AdaptValue(List<Block> r)
        {
            foreach (Block b in r) if (!b.IsNak && b.Data.Length >= 3) return (b.Data[1] << 8) | b.Data[2];
            return -1;
        }

        bool SaveChannel(int ch, int v)
        {
            List<Block> t = s.AdaptTest(ch, v);
            if (AdaptValue(t) != v) { Say(string.Format("  channel {0} test with {1} refused: {2}", ch, v, Format.Blocks(t).Trim())); return false; }
            List<Block> r = s.AdaptSave(ch, v, LoginWsc);
            int got = AdaptValue(r);
            if (got != v) { Say(string.Format("  channel {0} save refused: {1}", ch, Format.Blocks(r).Trim())); return false; }
            Say(string.Format("  OK   channel {0} := {1} (saved)", ch, v));
            return true;
        }

        /// <summary>Read fresh, check the writes are exactly the approved ones, back up, write, reload, verify.
        /// Each step stops on the first failure.</summary>
        public void Apply(Dictionary<ComfortOption, bool> want, string approved)
        {
            Say("Reading the current values again...");
            if (!ReadAll()) return;
            string why;
            Plan p = MakePlan(want, out why);
            if (p == null) { Say("Nothing written: " + why); return; }
            if (p.Empty) { Say("Nothing to change."); return; }
            if (Describe(p) != approved)
            {
                Say("Nothing written: the car's values are not the ones shown when you confirmed. Read the settings again.");
                return;
            }

            Dumper dd = new Dumper(s, cfg);
            backupDir = dd.ModuleFolder();
            List<int> mods = new List<int> { 1 };
            foreach (int m in p.DoorBytes.Keys) mods.Add(m);
            foreach (int m in mods)
            {
                Say("Backup of the " + (m == 1 ? "comfort module" : DoorName(m)) + " EEPROM...");
                string f = Backup(m);
                if (f == null) { Say("STOP: backup incomplete - nothing written."); return; }
                Say("  " + f);
            }

            bool ok = true;
            if (p.CcmBytes.Count > 0)
            {
                Say("Comfort module option bytes (1A):");
                foreach (var kv in p.CcmBytes)
                    if (!WriteTriple("CCM", CcmCopies(kv.Key), (byte)kv.Value)) { ok = false; break; }
                if (ok)
                {
                    int ch = -1, cur = -1;
                    foreach (int c in ReloadChannels)
                    {
                        cur = AdaptValue(s.AdaptRead(c));
                        if (cur >= 0) { ch = c; break; }
                    }
                    if (ch < 0) { Say("  No channel answered for the reload: the change is in the EEPROM and takes effect at the next CCM restart."); }
                    else
                    {
                        Say(string.Format("CCM reload (channel {0} saved again with its value {1}):", ch, cur));
                        if (!SaveChannel(ch, cur)) Say("  Reload failed: the change takes effect at the next CCM restart.");
                    }
                }
            }
            if (ok && p.Channels.Count > 0)
            {
                Say("Comfort module adaptation channels:");
                foreach (var kv in p.Channels) if (!SaveChannel(kv.Key, kv.Value)) { ok = false; break; }
            }
            if (ok && p.DoorBytes.Count > 0)
            {
                Say("Door coding bytes (1A through the comfort module):");
                foreach (var kv in p.DoorBytes)
                    if (!WriteTriple(DoorName(kv.Key), DoorCopies(kv.Key), (byte)kv.Value)) { ok = false; break; }
            }

            Say("Checking...");
            if (!ReadAll()) return;
            int good = 0;
            foreach (ComfortOption o in p.Changed)
            {
                bool? st = State(o);
                bool hit = st != null && st.Value == want[o];
                if (hit) good++;
                Say(string.Format("  {0} {1}: now {2}", hit ? "OK  " : "FAIL", o.Text, st == null ? "unknown" : st.Value ? "ON" : "OFF"));
            }
            Say(string.Format("{0} of {1} change(s) done.{2}", good, p.Changed.Count, ok ? "" : " Stopped at the first failure (see above)."));
            if (p.DoorBytes.Count > 0)
                Say("Doors read their coding only at power-up: pull the door fuses (or the battery) for about 10 s, then test.");
            Say("Backups: " + backupDir + "  (Restore backup... puts these option bytes back).");
        }

        // ---------------------------------------------------------------- restore

        /// <summary>Module number from a backup made by this page or a mapped door dump: "_M1_", "_M2_", "_M3_".</summary>
        public static int BackupModule(string file, byte[] d)
        {
            if (d == null || d.Length != 0x200) return -1;
            string n = Path.GetFileName(file).ToUpperInvariant();
            for (int m = 1; m <= 3; m++) if (n.Contains("_M" + m + "_")) return m;
            return -1;
        }

        /// <summary>Addresses this page manages in module m (only these are restored).</summary>
        public static List<int> Managed(int m)
        {
            List<int> l = new List<int>();
            if (m == 1)
            {
                SortedSet<int> ks = new SortedSet<int>();
                foreach (ComfortOption o in All) if (!o.IsDoor) ks.Add(o.K);
                foreach (int k in ks) l.AddRange(CcmCopies(k));
            }
            else l.AddRange(DoorCopies(m));
            return l;
        }

        public string DescribeRestore(int m, byte[] bak)
        {
            StringBuilder sb = new StringBuilder();
            foreach (int a in Managed(m))
            {
                byte[] cur = Read(a, 1);
                byte want = bak[a & 0x1FF];
                sb.AppendLine(string.Format("${0:X4}: {1} -> {2:X2}{3}", a, cur == null ? "??" : cur[0].ToString("X2"), want, cur != null && cur[0] == want ? "  (same)" : ""));
            }
            return sb.ToString();
        }

        public void Restore(int m, byte[] bak)
        {
            if (!EnsureModule()) return;
            Say("Restoring the option bytes of the " + (m == 1 ? "comfort module" : DoorName(m)) + ":");
            bool ok = true;
            foreach (int a in Managed(m))                            // each address gets its own backup byte, lowest first
            {
                byte want = bak[a & 0x1FF];
                byte[] cur = Read(a, 1);
                if (cur != null && cur[0] == want) continue;
                if (!Write(a, want)) { Say(string.Format("  FAIL ${0:X4} := {1:X2} (read-back differs) - stopped", a, want)); ok = false; break; }
                Say(string.Format("  OK   ${0:X4} := {1:X2}", a, want));
            }
            if (ok && m == 1)
            {
                foreach (int c in RestoreReloadChannels)
                {
                    int cur = AdaptValue(s.AdaptRead(c));
                    if (cur < 0) continue;
                    Say(string.Format("CCM reload (channel {0} saved again with its value {1}):", c, cur));
                    SaveChannel(c, cur);
                    break;
                }
            }
            if (ok && m != 1) Say("Pull the door fuse (or the battery) for about 10 s so the door loads it.");
            Say(ok ? "Restore done." : "Restore stopped.");
        }
    }
}
