// VDS-USB - VDO cluster (address 17, VWK503MH family, ROM id 00AE): EEPROM patch upload and key learning.
// Same steps as tools/kltest (vdopatch / vdokeys), proven on the car on 2026-12-12:
//   unlock: 1B 80 01 02 03 04, 1B 84 xx (version), 1B 9D <code> (kw1281test table), 1B 96 04 level, seed/key to 7
//   EEPROM: read title 19, write title 1A (max 8 bytes), patch area $04F6-$07FF only
//   upload: backup -> disable ($04F6 := $04F7) -> changed bytes, each read back -> verify -> checksum byte last
// Key learning: login with the SKC once, adaptation channel 21 (number of keys): Test = gate check, Save = learn.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace VdsUsb
{
    class VdoCluster
    {
        public const int PatchLo = 0x04F6, PatchHi = 0x07FF;

        readonly Kw1281 s;
        readonly Config cfg;
        readonly Action<string> say;
        byte[] unlockCode;
        bool seedKey;

        public VdoCluster(Kw1281 s, Config cfg, Action<string> say) { this.s = s; this.cfg = cfg; this.say = say; }

        void Say(string t) { if (say != null) say(t + "\r\n"); }

        List<Block> Custom(params byte[] d) { return s.Raw(0x1B, d); }

        // ---------------------------------------------------------------- image rules (bank 2 loader $E493)

        /// <summary>The cluster's patch loader rules. null = OK, else the reason.</summary>
        public static string ImageProblem(byte[] img)
        {
            if (img.Length < 8) return "image shorter than the 6-byte header";
            if (img.Length > PatchHi - PatchLo + 1) return "image longer than $04F6-$07FF";
            int h1 = img[1] & 0x7F, h2 = img[2], h3 = img[3];
            if (img[0] == img[1]) return "header bytes 0 and 1 are equal (the 'no patch' form)";
            int len = h1 + h2 + h3 * 256;
            if (len == 0 || (len & 1) != 0) return "payload length " + len + " is zero or odd";
            if (len > 0x157C - 0x0E83) return "payload does not fit patch RAM $0E83-$157B";
            if (6 + len > img.Length) return "header length is longer than the image";
            if ((h1 & 3) != 2) return "table length byte must be 4N+2";
            if ((h1 >> 2) > 6) return "more than 6 patch slots (this cluster has 6)";
            int c = Checksum(img);
            if (c != img[0]) return string.Format("checksum ${0:X2} in the image, loader computes ${1:X2}", img[0], c);
            int n = h1 >> 2, tbl = 6 + h2 + h3 * 256;
            if ((img[tbl + 4 * n + 1] & 1) == 0) return "trailer has no master-enable bit";
            return null;
        }

        static int Checksum(byte[] img)
        {
            int h1 = img[1] & 0x7F, len = h1 + img[2] + img[3] * 256;
            int sum = img[5] + img[4] + img[3] + img[2] + h1;
            for (int i = 0; i < len && 6 + i < img.Length; i++) sum += img[6 + i];
            int c = sum & 0xFF;
            if (c == h1) c ^= 0xFF;
            return c;
        }

        /// <summary>After changing bytes inside the image (welcome text), make the checksum match again.</summary>
        public static void FixChecksum(byte[] img) { img[0] = (byte)Checksum(img); }

        public static string Sha8(byte[] d)
        {
            using (var h = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(d)).Replace("-", "").Substring(0, 8);
        }

        /// <summary>SKC from a full EEPROM dump: words at $010A/$010C/$010E, low byte first, 2 of 3 must agree.
        /// -1 if they do not or the value is not 0-9999.</summary>
        public static int SkcFromDump(byte[] ee)
        {
            if (ee == null || ee.Length < 0x110) return -1;
            int a = ee[0x10A] | ee[0x10B] << 8, b = ee[0x10C] | ee[0x10D] << 8, c = ee[0x10E] | ee[0x10F] << 8;
            int skc = a == b || a == c ? a : b == c ? b : -1;
            return skc >= 0 && skc < 10000 ? skc : -1;
        }

        // ---------------------------------------------------------------- unlock

        int Level()
        {
            foreach (Block b in Custom(0x96, 0x04)) if (!b.IsNak && b.Data.Length > 0) return b.Data[0];
            return -1;
        }

        int SeedKey()
        {
            byte[] seed = null;
            foreach (Block b in Custom(0x96, 0x01)) if (!b.IsNak && b.Data.Length > 0) seed = b.Data;
            if (seed == null) return -1;
            byte[] body = seed;
            if (seed.Length == 11) { body = new byte[10]; Array.Copy(seed, 1, body, 0, 10); }
            if (body.Length != 10) return -1;
            List<byte> k = new List<byte> { 0x96, 0x02 };
            k.AddRange(VdoKey.FindKey(body, 7));
            Custom(k.ToArray());
            return Level();
        }

        void Reunlock()
        {
            Custom(0x80, 0x01, 0x02, 0x03, 0x04);
            if (unlockCode != null) { List<byte> c = new List<byte> { 0x9D }; c.AddRange(unlockCode); Custom(c.ToArray()); }
            if (seedKey) SeedKey();
        }

        /// <summary>Unlock to access level 7 (needed for EEPROM writes). Re-unlocks by itself after a link reset.</summary>
        public bool Unlock()
        {
            Custom(0x80, 0x01, 0x02, 0x03, 0x04);
            byte[] ver = null;
            foreach (Block b in Custom(0x84, 0x00)) if (!b.IsNak) ver = b.Data;
            if (ver == null || ver.Length < 9 || ver.Length > 10) { Say("No VDO software version (1B 84) - not a cluster this function knows."); return false; }
            string vs = Encoding.ASCII.GetString(ver, 0, ver.Length - 2) + " " + ver[ver.Length - 1].ToString("X2") + "." + ver[ver.Length - 2].ToString("X2");
            Say("Cluster software: " + vs);
            List<byte[]> codes = new List<byte[]>();
            byte[] known;
            if (VdoCodes.Known.TryGetValue(vs, out known)) codes.Add(known); else codes.AddRange(VdoCodes.All);
            for (int i = 0; i < codes.Count && unlockCode == null; i++)
            {
                List<byte> c = new List<byte> { 0x9D }; c.AddRange(codes[i]);
                List<Block> r;
                try { r = Custom(c.ToArray()); }
                catch (KLineException) { s.Reconnect(); Custom(0x80, 0x01, 0x02, 0x03, 0x04); i--; continue; }
                if (r.Count == 0) unlockCode = codes[i];
                else if (!(r.Count == 1 && r[0].IsNak)) { Say("Unlock answered with something other than ACK/NAK - stopping."); return false; }
            }
            if (unlockCode == null) { Say("No unlock code accepted."); return false; }
            int lvl = Level();
            if (lvl >= 0 && lvl < 7)
            {
                try { lvl = SeedKey(); }
                catch (KLineException) { s.Reconnect(); lvl = SeedKey(); }
                seedKey = lvl == 7;
            }
            s.AfterReconnect = Reunlock;
            Say("Access level " + lvl + (lvl == 7 ? " (EEPROM writes allowed)" : ""));
            return lvl == 7;
        }

        // ---------------------------------------------------------------- EEPROM (title 19 read / 1A write)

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

        bool Write(int ad, byte[] v)
        {
            for (int tries = 0; tries < 2; tries++)
            {
                List<byte> d = new List<byte> { (byte)v.Length, (byte)(ad >> 8), (byte)ad };
                d.AddRange(v);
                try
                {
                    List<Block> r = s.Raw(0x1A, d.ToArray());
                    if (r.Count == 1 && r[0].IsNak) { Say(string.Format("Write ${0:X4} refused (NAK).", ad)); return false; }
                }
                catch (KLineException) { s.Reconnect(); }
                Timing.WaitMs(50);
                byte[] back = Read(ad, v.Length);
                bool same = back != null;
                if (same) for (int i = 0; i < v.Length; i++) if (back[i] != v[i]) same = false;
                if (same) return true;
            }
            return false;
        }

        /// <summary>Back up $04F6-$07FF to the module's dump folder. null if a byte could not be read.</summary>
        public byte[] Backup(out string file)
        {
            file = null;
            int keep = cfg.MemChunk;
            cfg.MemChunk = 16;
            try
            {
                Dumper d = new Dumper(s, cfg);
                bool[] ok;
                byte[] cur = d.ReadRange(0x19, PatchLo, PatchHi, out ok);
                foreach (bool o in ok) if (!o) return null;
                file = d.SaveBin(d.ModuleFolder(), "VDO_EEPROM_0004F6-0007FF_BACKUP_before_patch", PatchLo, cur, ok);
                return cur;
            }
            finally { cfg.MemChunk = keep; }
        }

        /// <summary>
        /// Write a patch image (or a full 778-byte backup when restore is set). Returns true when done. The patch is
        /// switched off first and its checksum byte written last, so a stopped upload leaves the cluster on stock code.
        /// The new patch loads at the next CPU reset (cluster fuse or battery off for about 10 s).
        /// </summary>
        public bool Upload(byte[] img, bool restore, Func<bool> cancelled)
        {
            string why = ImageProblem(img);
            if (why != null && !(restore && img.Length == PatchHi - PatchLo + 1)) { Say("Image refused: " + why); return false; }
            if (s.Address != 0x17) { Say("Patch upload is only for the instrument cluster, address 17."); return false; }
            if (!Unlock()) { Say("STOP: not at access level 7 - nothing written."); return false; }

            string bak;
            byte[] cur = Backup(out bak);
            if (cur == null) { Say("STOP: backup read incomplete - nothing written."); return false; }
            Say("Backup: " + bak + "   (to undo: Restore backup... with this file)");
            if (ImageProblem(cur) == null && !restore && (cur[4] != img[4] || cur[5] != img[5]))
            { Say(string.Format("STOP: the cluster's patch is for ROM id {0:X2}{1:X2}, this image for {2:X2}{3:X2} - nothing written.", cur[4], cur[5], img[4], img[5])); return false; }
            int diff = 0;
            for (int i = 0; i < img.Length; i++) if (img[i] != cur[i]) diff++;
            Say(diff + " byte(s) to change.");
            if (diff == 0) { Say("Already in the cluster - nothing written."); return true; }

            byte b1 = cur[1];
            if (img[1] != cur[1])
            {
                if (!Write(PatchLo, new[] { cur[1] })) { Say("STOP at the disable step - the old patch is unchanged."); return false; }
                if (!Write(PatchLo + 1, new[] { img[1] })) { Say("STOP writing $04F7 - the patch is switched off (cluster runs stock)."); return false; }
                b1 = img[1];
            }
            if (!Write(PatchLo, new[] { b1 })) { Say("STOP at the disable step - the old patch is unchanged."); return false; }
            Say("Patch switched off while writing.");

            int written = 0;
            for (int i = 2; i < img.Length; )
            {
                if (cancelled != null && cancelled()) { Say("Stopped: the patch stays switched off (cluster runs stock). Run again to finish."); return false; }
                if (img[i] == cur[i]) { i++; continue; }
                int ad = PatchLo + i, j = i;
                while (j < img.Length && j - i < 8 && ((PatchLo + j) >> 3) == (ad >> 3)) j++;
                byte[] v = new byte[j - i];
                Array.Copy(img, i, v, 0, v.Length);
                if (!Write(ad, v)) { Say(string.Format("STOP at ${0:X4}: the patch stays switched off. Run again to continue.", ad)); return false; }
                written += v.Length;
                i = j;
                if (written % 64 < v.Length) Say("  " + written + " bytes written");
            }
            for (int i = 2; i < img.Length; i += 16)
            {
                int n = Math.Min(16, img.Length - i);
                byte[] r = Read(PatchLo + i, n);
                if (r == null) { Say("STOP: verify read failed - the patch stays switched off."); return false; }
                for (int k = 0; k < n; k++)
                    if (r[k] != img[i + k]) { Say(string.Format("STOP: verify differs at ${0:X4} - the patch stays switched off.", PatchLo + i + k)); return false; }
            }
            if (!Write(PatchLo, new[] { img[0] })) { Say("STOP writing the checksum byte - the patch stays switched off."); return false; }
            Say("DONE: " + (written + 2) + " bytes written and read back.");
            Say("The cluster loads the patch only at a CPU reset: pull the cluster fuse (or the battery) for about 10 s.");
            return true;
        }

        /// <summary>Switch every patch off: $04F6 := $04F7 (the loader's 'no patch' form). Backup first.</summary>
        public bool SwitchOff()
        {
            if (s.Address != 0x17 || !Unlock()) { Say("STOP: not at access level 7 - nothing written."); return false; }
            string bak;
            byte[] cur = Backup(out bak);
            if (cur == null) { Say("STOP: backup read incomplete - nothing written."); return false; }
            Say("Backup: " + bak);
            if (cur[0] == cur[1]) { Say("No patch is active - nothing written."); return true; }
            if (!Write(PatchLo, new[] { cur[1] })) { Say("Write refused."); return false; }
            Say("All patches switched off (stock cluster after the next power-down). Restore the backup to bring them back.");
            return true;
        }

        // ---------------------------------------------------------------- key learning (adaptation channel 21)

        /// <summary>
        /// keys = 0: check only (login, read channel 21, Test with the current count; nothing saved).
        /// keys 1-8: learn: Test, then Save that count. The cluster then waits for the keys (status 7).
        /// The login is sent once: each wrong SKC counts toward the cluster's lock-out.
        /// </summary>
        public bool Keys(int skc, int keys)
        {
            if (s.Address != 0x17) { Say("Key learning is done in the instrument cluster, address 17."); return false; }
            bool pre = cfg.NewMWGroupPreAck, needAck = false;
            foreach (int g in new[] { 24, 25, 22, 23 })
            {
                if (needAck && pre) s.KeepAlive();
                foreach (Block b in s.ReadGroup(g, false)) if (!b.IsNak) Say(Format.GroupLines(b, g, cfg.HexMWDisplay).TrimEnd());
                needAck = true;
            }
            Say("(Group 024: login lock timers, must be 0. Group 025 field 1: engine ECU found, 0 = none.)");
            List<Block> lr = s.Login(skc, 0);
            bool nak = lr.Count == 1 && lr[0].IsNak;
            if (nak || !s.LoggedIn) { Say("Login REFUSED - not retried (each wrong code counts toward the lock-out). Check the SKC and group 024."); return false; }
            Say("Login accepted.");
            int cur = -1;
            foreach (Block b in s.AdaptRead(21)) if (!b.IsNak && b.Data.Length >= 3 && b.Data[0] == 21) cur = (b.Data[1] << 8) | b.Data[2];
            Say("Channel 21 (number of keys): " + (cur < 0 ? "not read" : cur.ToString()));
            int test = keys > 0 ? keys : cur;
            if (test < 0 || test > 8) { Say("STOP: channel 21 not read - nothing sent."); return false; }
            List<Block> tr = s.AdaptTest(21, test);
            bool open = tr.Count > 0 && !tr[0].IsNak;
            Say(open ? "Key learning gate: OPEN (test accepted)."
                     : "Key learning gate: REFUSED. With no engine ECU the cluster needs a patch with key learning ticked.");
            if (keys == 0 || !open) return open;
            List<Block> sr = s.AdaptSave(21, keys, 0);
            if (sr.Count == 0 || sr[0].IsNak) { Say("Save refused or lost. Read channel 21 again before anything else."); return false; }
            Say("SAVED: the cluster is learning " + keys + " key(s); the learned count starts at 0.");
            Say("NOW: ignition off and on with the key in the lock, then each other key in turn");
            Say("(ignition off, insert, ignition on about 3 s). Keep gaps short (about 30 s per key).");
            Say("Then run Check: group 022 field 4 = " + keys + " and group 023 field 4 = 6 when done.");
            return true;
        }
    }
}
