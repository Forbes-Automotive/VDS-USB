// VDS-USB - turning answer blocks into text (layouts follow VDS-PRO's screen/log strings).
using System;
using System.Collections.Generic;
using System.Text;

namespace VdsUsb
{
    static class Format
    {
        public static string HexBytes(byte[] d)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < d.Length; i++) { if (i > 0) sb.Append(' '); sb.Append(d[i].ToString("X2")); }
            return sb.ToString();
        }

        public static string HexDump(int baseAddr, byte[] d)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < d.Length; i += 16)
            {
                sb.AppendFormat("${0:X4}: ", baseAddr + i);
                for (int k = 0; k < 16; k++) sb.Append(i + k < d.Length ? d[i + k].ToString("X2") + " " : "   ");
                sb.Append(' ');
                for (int k = 0; k < 16 && i + k < d.Length; k++) { byte c = d[i + k]; sb.Append(c >= 0x20 && c < 0x7F ? (char)c : '.'); }
                sb.AppendLine();
            }
            return sb.ToString();
        }

        /// <summary>Fault blocks (title FC): triples code-hi code-lo status. FFFF/88 = no faults.</summary>
        public static string Faults(List<Block> blocks)
        {
            StringBuilder sb = new StringBuilder();
            int n = 0;
            foreach (Block b in blocks)
            {
                if (b.IsNak) { sb.AppendLine("Function not allowed (NAK)."); continue; }
                if (b.Title != 0xFC) { sb.AppendLine(string.Format("[{0:X2}] {1}", b.Title, HexBytes(b.Data))); continue; }
                for (int i = 0; i + 2 < b.Data.Length; i += 3)
                {
                    int code = (b.Data[i] << 8) | b.Data[i + 1];
                    int st = b.Data[i + 2];
                    if (code == 0xFFFF && st == 0x88) continue;
                    n++;
                    sb.AppendLine(string.Format("{0:D5}  status ${1:X2}  elaboration {2:D2}{3}",
                        code, st, st & 0x7F, (st & 0x80) != 0 ? "  (sporadic)" : ""));
                }
            }
            if (n == 0) sb.Insert(0, "No errors identified.\r\n");
            else sb.Insert(0, n + " error(s) identified:\r\n");
            return sb.ToString();
        }

        public static int CountFaults(List<Block> blocks)
        {
            int n = 0;
            foreach (Block b in blocks)
                if (b.Title == 0xFC)
                    for (int i = 0; i + 2 < b.Data.Length; i += 3)
                        if (!((b.Data[i] == 0xFF && b.Data[i + 1] == 0xFF) && b.Data[i + 2] == 0x88)) n++;
            return n;
        }

        /// <summary>One measured-value group answer. E7/F4 with triples -> formulas; otherwise 10 raw columns.</summary>
        public static string[] GroupFields(Block b, int group, bool hexGroup0)
        {
            List<string> f = new List<string>();
            if (IsTriples(b, group))
            {
                byte[] d = b.Data;
                for (int i = 0; i + 2 < d.Length; i += 3)
                {
                    if (d[i] == 0x8D)
                    {
                        // 0x8D = text value: the rest of the block is the text (VDS-PRO FormatText8D)
                        byte[] rest = new byte[d.Length - i - 1];
                        Array.Copy(d, i + 1, rest, 0, rest.Length);
                        StringBuilder t = new StringBuilder();
                        foreach (byte x in rest) t.Append(x >= 0x20 && x < 0x7F ? (char)x : ' ');
                        f.Add(t.ToString().Trim());
                        break;
                    }
                    f.Add(MeasuredValueFormulas.Format(d[i], d[i + 1], d[i + 2]).Trim());
                }
            }
            else
            {
                for (int i = 0; i < b.Data.Length; i++)
                    f.Add(hexGroup0 ? "$" + b.Data[i].ToString("X2") : b.Data[i].ToString("D3"));
            }
            return f.ToArray();
        }

        static bool IsTriples(Block b, int group)
        {
            return (b.Title == 0xE7 || b.Title == 0xF4) && b.Data.Length >= 3 && group != 0;
        }

        public static string GroupLines(Block b, int group, bool hexGroup0)
        {
            string[] f = GroupFields(b, group, hexGroup0);
            StringBuilder sb = new StringBuilder();
            bool triples = IsTriples(b, group);
            for (int i = 0; i < f.Length; i++)
            {
                if (triples && i * 3 + 2 < b.Data.Length && b.Data[i * 3] != 0x8D)
                    sb.AppendLine(string.Format("   {0}. {1,-16} (type ${2:X2} a={3} b={4})", i + 1, f[i], b.Data[i * 3], b.Data[i * 3 + 1], b.Data[i * 3 + 2]));
                else
                    sb.AppendLine(string.Format("   {0,2}. {1}", i + 1, f[i]));
            }
            // Newer modules answer some groups (e.g. 080) with plain text instead of values. VDS-PRO
            // decodes those as values too; show the text underneath so it can be read.
            if (b.Data.Length >= 12)
            {
                bool text = true;
                foreach (byte x in b.Data) if (x < 0x20 || x > 0x7E) { text = false; break; }
                if (text) sb.AppendLine("   text: \"" + Encoding.ASCII.GetString(b.Data) + "\"");
            }
            return sb.ToString();
        }

        /// <summary>Adaptation answer (E6): channel, value hi, value lo -> "ANP ch : value = $hex" like VDS-PRO.</summary>
        public static string Adaptation(Block b)
        {
            if (b.IsNak) return "Not allowed / unknown channel (NAK)";
            if (b.Data.Length >= 3)
            {
                int v = (b.Data[1] << 8) | b.Data[2];
                string s = string.Format("ANP {0,3} : {1,5} = ${2:X4}", b.Data[0], v, v);
                // As VDS-PRO: the channel answer can carry a measured-value block after the value
                // (E7 = triples, decoded like group values; F4 = basic-setting bytes, shown raw).
                if (b.Data.Length > 4 && (b.Data[3] == 0xE7 || b.Data[3] == 0xF4))
                {
                    byte[] rest = new byte[b.Data.Length - 4];
                    Array.Copy(b.Data, 4, rest, 0, rest.Length);
                    if (b.Data[3] == 0xE7) s += "   |  " + string.Join("  |  ", GroupFields(new Block(0, 0xE7, rest), 1, false));
                    else s += "   |  " + HexBytes(rest);
                }
                return s;
            }
            return HexBytes(b.Data);
        }

        public static string Blocks(List<Block> r)
        {
            if (r.Count == 0) return "OK (module answered ACK).\r\n";
            StringBuilder sb = new StringBuilder();
            foreach (Block b in r)
            {
                if (b.IsNak) { sb.AppendLine("Refused (NAK) " + HexBytes(b.Data)); continue; }
                sb.AppendLine(string.Format("[{0:X2} {1}] {2}   {3}", b.Title, Block.TitleName(b.Title), HexBytes(b.Data), b.Ascii()));
            }
            return sb.ToString();
        }
    }
}
