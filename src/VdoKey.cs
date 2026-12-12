// VDO cluster seed/key (custom 1B 96 01 / 96 02), ported to C# 5 from kw1281test by Greg Menounos,
// MIT licence: https://github.com/gmenounos/kw1281test (Cluster/VdoKeyFinder.cs). Tables generated from that file.
using System;
namespace VdsUsb
{
    static class VdoKey
    {
        static readonly byte[][] Secrets0100 = {
            new byte[] { 0xe5, 0x7c, 0x20, 0xb3 },
            new byte[] { 0x67, 0xb8, 0xf0, 0xe2 },
            new byte[] { 0x59, 0xd0, 0x4f, 0xcb },
            new byte[] { 0x46, 0x83, 0xb6, 0x27 },
            new byte[] { 0xc9, 0xde, 0xe3, 0xca },
            new byte[] { 0x7f, 0x50, 0x44, 0xbc },
            new byte[] { 0x4b, 0xd0, 0x7f, 0xad },
            new byte[] { 0x55, 0x16, 0xa8, 0x94 },
        };
        static readonly byte[][] Secrets0300 = {
            new byte[] { 0x4c, 0x29, 0x92, 0x1b },
            new byte[] { 0x42, 0x0a, 0x0b, 0x66 },
            new byte[] { 0x1c, 0x4c, 0x91, 0x4d },
            new byte[] { 0xe2, 0xfd, 0xa2, 0x28 },
            new byte[] { 0x48, 0x34, 0x58, 0x71 },
            new byte[] { 0xb1, 0xf5, 0xd0, 0xb8 },
            new byte[] { 0xac, 0xfc, 0x5e, 0x6c },
            new byte[] { 0x98, 0xe1, 0x56, 0x5f },
        };
        static readonly byte[][] Secrets0600 = {
            new byte[] { 0x00, 0x00, 0x00, 0x00 },
            new byte[] { 0x00, 0x00, 0x00, 0x00 },
            new byte[] { 0x00, 0x00, 0x00, 0x00 },
            new byte[] { 0x00, 0x00, 0x00, 0x00 },
            new byte[] { 0x00, 0x00, 0x00, 0x00 },
            new byte[] { 0x00, 0x00, 0x00, 0x00 },
            new byte[] { 0x00, 0x00, 0x00, 0x00 },
            new byte[] { 0x2b, 0x3a, 0x58, 0x41 },
        };
        static readonly byte[][] Secrets0900 = {
            new byte[] { 0xa7, 0xd2, 0xe9, 0x8d },
            new byte[] { 0xe6, 0xfa, 0x9e, 0xba },
            new byte[] { 0x63, 0x92, 0xe3, 0x08 },
            new byte[] { 0x55, 0x3e, 0x68, 0x24 },
            new byte[] { 0x03, 0x2a, 0x70, 0xdc },
            new byte[] { 0xe7, 0xb4, 0x71, 0x86 },
            new byte[] { 0x4f, 0x58, 0xcd, 0x81 },
            new byte[] { 0xfd, 0x8e, 0x31, 0x96 },
        };
        static readonly byte[][] Secrets0B00 = {
            new byte[] { 0x47, 0x36, 0x9a, 0xbb },
            new byte[] { 0xad, 0x4e, 0x61, 0x44 },
            new byte[] { 0xd3, 0xd6, 0x42, 0x59 },
            new byte[] { 0x13, 0x6f, 0x43, 0x74 },
            new byte[] { 0xfc, 0xb8, 0x59, 0x2e },
            new byte[] { 0x09, 0x58, 0x9d, 0x7f },
            new byte[] { 0x24, 0x27, 0xc3, 0x9d },
            new byte[] { 0x87, 0xed, 0x34, 0x63 },
        };
        static readonly byte[][] Secrets0D00 = {
            new byte[] { 0xc9, 0x18, 0xe6, 0x6e },
            new byte[] { 0x69, 0xc3, 0x08, 0xcd },
            new byte[] { 0x37, 0x15, 0xd3, 0x23 },
            new byte[] { 0xe1, 0xe1, 0xa9, 0x3b },
            new byte[] { 0x19, 0x74, 0x72, 0x18 },
            new byte[] { 0x08, 0x2b, 0x49, 0x1a },
            new byte[] { 0x82, 0xd1, 0x7d, 0x50 },
            new byte[] { 0x0a, 0x5b, 0x41, 0x4f },
        };

        /// <summary>10-byte seed + access level -> 7-byte key block (level, k0, k1, 0, k2, 0, k3).</summary>
        public static byte[] FindKey(byte[] seed, int level)
        {
            if (seed.Length != 10) throw new InvalidOperationException("Unexpected seed length " + seed.Length + " (expected 10)");
            byte[][] t;
            if (seed[9] != 0x00) t = Secrets0100;
            else switch (seed[8])
            {
                case 0x01: t = Secrets0100; break;
                case 0x03: t = Secrets0300; break;
                case 0x06: t = Secrets0600; break;
                case 0x09: t = Secrets0900; break;
                case 0x0B: t = Secrets0B00; break;
                case 0x0D: t = Secrets0D00; break;
                default: t = Secrets0100; break;     // as kw1281test: "try something"
            }
            byte[] k = CalculateKey(new byte[] { seed[1], seed[3], seed[5], seed[7] }, t[level]);
            return new byte[] { (byte)level, k[0], k[1], 0x00, k[2], 0x00, k[3] };
        }

        static byte[] CalculateKey(byte[] seed, byte[] secret)
        {
            byte[] work = { seed[0], seed[1], seed[2], seed[3], 0, 0 };
            byte[] sb = (byte[])secret.Clone();
            Scramble(work);
            int y = work[0] & 0x07;
            int temp = y + 1;
            byte a = LRot(0x01, y);
            do
            {
                bool set = ((sb[0] ^ sb[1] ^ sb[2] ^ sb[3]) & 0x40) != 0;
                sb[3] = set ? (byte)(sb[3] | a) : (byte)(sb[3] & (byte)(a ^ 0xFF));
                RRot4(sb);
                temp--;
            } while (temp != 0);
            for (int x = 0; x < 2; x++)
            {
                work[4] = work[0]; work[0] ^= work[2];
                work[5] = work[1]; work[1] ^= work[3];
                work[3] = work[5]; work[2] = work[4];
                LRot2(work, work[2] & 0x07);
                y = x << 1;
                bool carry = true;
                work[0] = Sbc(work[0], sb[y], ref carry);
                work[1] = Sbc(work[1], sb[y + 1], ref carry);
            }
            Scramble(work);
            return new byte[] { work[0], work[1], work[2], work[3] };
        }

        static byte Sbc(byte m, byte s, ref bool carry)
        {
            int r = m - s - (carry ? 0 : 1);
            carry = r >= 0;
            return (byte)r;
        }

        static void Scramble(byte[] w) { w[4] = w[0]; w[0] = w[1]; w[1] = w[3]; w[3] = w[2]; w[2] = w[4]; }

        static byte RR(byte v, ref bool carry) { bool nc = (v & 1) != 0; v = (byte)((v >> 1) | (carry ? 0x80 : 0)); carry = nc; return v; }
        static byte RL(byte v, ref bool carry) { bool nc = (v & 0x80) != 0; v = (byte)((v << 1) | (carry ? 1 : 0)); carry = nc; return v; }

        static void RRot4(byte[] b)
        {
            bool c = (b[0] & 0x01) != 0;
            b[3] = RR(b[3], ref c); b[2] = RR(b[2], ref c); b[1] = RR(b[1], ref c); b[0] = RR(b[0], ref c);
        }

        static void LRot2(byte[] w, int count)
        {
            while (count > 0)
            {
                bool c = (w[1] & 0x80) != 0;
                w[0] = RL(w[0], ref c); w[1] = RL(w[1], ref c);
                count--;
            }
        }

        static byte LRot(byte v, int count)
        {
            while (count != 0) { bool c = (v & 0x80) != 0; v = RL(v, ref c); count--; }
            return v;
        }

        /// <summary>kw1281test's real captured seed/key pairs (Audi C5, table 0600, level 7).</summary>
        public static bool SelfTest()
        {
            byte[][] seeds = {
                new byte[] { 0x22, 0xDB, 0x00, 0x73, 0x64, 0x6C, 0x33, 0x37, 0x06, 0x00 },
                new byte[] { 0x98, 0xD9, 0xC6, 0xAB, 0x4D, 0xE6, 0xEE, 0x73, 0x06, 0x00 },
                new byte[] { 0x3D, 0x6D, 0x05, 0xD3, 0xE5, 0xF3, 0xFD, 0x11, 0x06, 0x00 },
                new byte[] { 0x82, 0xE2, 0x8C, 0xBB, 0x0B, 0xFF, 0xCD, 0x72, 0x06, 0x00 } };
            byte[][] keys = {
                new byte[] { 0x07, 0xBE, 0x59, 0x00, 0xBE, 0x00, 0xA0 },
                new byte[] { 0x07, 0xA1, 0x27, 0x00, 0x50, 0x00, 0xF2 },
                new byte[] { 0x07, 0xC0, 0x92, 0x00, 0xBB, 0x00, 0x55 },
                new byte[] { 0x07, 0xA6, 0xE7, 0x00, 0x31, 0x00, 0x2A } };
            for (int i = 0; i < seeds.Length; i++)
            {
                byte[] k = FindKey(seeds[i], 7);
                for (int j = 0; j < 7; j++) if (k[j] != keys[i][j]) return false;
            }
            return true;
        }
    }
}
