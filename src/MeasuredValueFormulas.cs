// MeasuredValueFormulas.cs
// KW1281 measured values: type byte + two data bytes (a, b) -> display text.
// Units, rounding and layout are kept the same as VDS-PRO, which this program is modelled on.
// Inputs: a = 1st data byte, b = 2nd data byte of a measured value (both 0..255).
// All arithmetic is 32-bit signed integer, truncating toward zero (C# '/' and '%' on long),
// printed with fixed field widths and padding.
// Not covered: the optional curve interpolation some modules send with a value.
// C# 5 compatible (.NET Framework 4 csc).
//
// Characters: ° is the degree sign; "<°" is the angle unit (types 0x03, 0x09, 0x84).
// "v.OT" = "vor OT" = before TDC (BTDC); "n.OT" = "nach OT" = after TDC (ATDC).
// "°KW" = "Grad Kurbelwelle" = crank-angle degrees. "Mon" = months. "WSC" = workshop code.
using System;
using System.Globalization;
using System.Text;

namespace VdsUsb
{
    public static class MeasuredValueFormulas
    {
        // Returns the display text for type t and data bytes a, b.
        // Types 0x00 and 0x3F show nothing: "" is returned.
        // Type 0x8D needs the raw text bytes of the block, see FormatText8D(); Format() returns a blank field.
        public static string Format(byte t, byte a, byte b)
        {
            long A = a;
            long B = b;
            long v;
            switch (t)
            {
                case 0x00: // 0x00  shows nothing
                    return "";
                case 0x01: // 0x01  engine speed: v = ((a*b+25)/50)*10 = a*b/5 rounded to 10, max 9999 -> /min
                    v = D(A * B + 25, 50) * 10;
                    if (v > 9999) v = 9999;
                    return P(" %4ld/min ", v);
                case 0x02: // 0x02  v = a*b/500 -> %
                    v = D(A * B, 500);
                    return P("  %3ld %%   ", v);
                case 0x03: // 0x03  v = a*b/500 -> angle "<°"
                    v = D(A * B, 500);
                    return P("  %3ld <\u00B0  ", v);
                case 0x04: // 0x04  v = (b-127)*a/10 tenths, clamp -999..999; v<0 -> |v| "v.OT" (BTDC) else "n.OT" (ATDC)
                    v = D((B - 127) * A, 10);
                    if (v > 999) v = 999;
                    if (v < -999) v = -999;
                    if (v < 0) return P("%2ld.%01ld\u00B0v.OT ", D(-v, 10), M(-v, 10));
                    return P("%2ld.%01ld\u00B0n.OT ", D(v, 10), M(v, 10));
                case 0x05: // 0x05  temperature: v = a*(b-100) tenths °C, clamp -999..9999
                    v = A * (B - 100);
                    if (v > 9999) v = 9999;
                    if (v < -999) v = -999;
                    if (v < 0) return P(" %c%2ld.%01ld \u00B0C ", Sg(v), D(Abs(v), 10), M(Abs(v), 10));
                    return P(" %3ld.%01ld \u00B0C ", D(v, 10), M(v, 10));
                case 0x06: // 0x06  voltage: v = a*b/100 tenths -> V
                    v = D(A * B, 100);
                    return P(" %2ld.%01ld V   ", D(v, 10), M(v, 10));
                case 0x07: // 0x07  speed: v = a*b/100 -> km/h
                    v = D(A * B, 100);
                    return P(" %3ld km/h ", v);
                case 0x08: // 0x08  v = a*b/10, no unit
                    v = D(A * B, 10);
                    return P("  %4ld    ", v);
                case 0x09: // 0x09  angle: v = (b-127)*a/5 tenths, signed -> "<°"
                    v = D((B - 127) * A, 5);
                    return P("%c%3ld.%01ld <\u00B0 ", Sg(v), D(Abs(v), 10), M(Abs(v), 10));
                case 0x0A: // 0x0A  b < a -> "cold" else "warm"
                    if (B < A) return "   cold   ";
                    return "   warm   ";
                case 0x0B: // 0x0B  factor: v = (b-128)*a/100 + 100 hundredths, clamp -999..999 -> sign + x.xx
                    v = D((B - 128) * A, 100) + 100;
                    if (v > 999) v = 999;
                    if (v < -999) v = -999;
                    return P("  %c%1ld.%02ld   ", Sg(v), D(Abs(v), 100), M(Abs(v), 100));
                case 0x0C: // 0x0C  resistance: v = a*b/100 tenths -> Ohm
                    v = D(A * B, 100);
                    return P(" %2ld.%01ld Ohm ", D(v, 10), M(v, 10));
                case 0x0D: // 0x0D  distance: v = (b-127)*a/100 tenths, signed -> mm
                    v = D((B - 127) * A, 100);
                    return P(" %c%2ld.%01ld mm ", Sg(v), D(Abs(v), 10), M(Abs(v), 10));
                case 0x0E: // 0x0E  pressure: v = a*b/200 -> bar
                    v = D(A * B, 200);
                    return P(" %3ld bar  ", v);
                case 0x0F: // 0x0F  time: v = a*b/10 tenths -> ms
                    v = D(A * B, 10);
                    return P(" %3ld.%01ld ms ", D(v, 10), M(v, 10));
                case 0x10: // 0x10  bit display: for bit 7..0, a=mask (' ' if not valid), b=value ('1'/'0')
                    return Bits(a, b);
                case 0x11: // 0x11  two ASCII chars a,b (non-printable -> ' ')
                    return "    " + Printable(a) + Printable(b) + "    ";
                case 0x12: // 0x12  pressure: v = a*b/25 -> mbar
                    v = D(A * B, 25);
                    return P("%4ld mbar ", v);
                case 0x13: // 0x13  volume: v = a*b/100 -> l
                    v = D(A * B, 100);
                    return P("  %3ld l   ", v);
                case 0x14: // 0x14  v = (b-128)*a*10/128 tenths, signed -> %
                    v = D((B - 128) * A * 10, 128);
                    return P(" %c%3ld.%01ld %% ", Sg(v), D(Abs(v), 10), M(Abs(v), 10));
                case 0x15: // 0x15  voltage: v = a*b thousandths -> V
                    v = A * B;
                    return P(" %2ld.%03ld V ", D(v, 1000), M(v, 1000));
                case 0x16: // 0x16  time: v = a*b/10 hundredths -> ms
                    v = D(A * B, 10);
                    return P(" %2ld.%02ld ms ", D(v, 100), M(v, 100));
                case 0x17: // 0x17  v = a*b/256 -> %
                    v = D(A * B, 256);
                    return P("  %3ld %%   ", v);
                case 0x18: // 0x18  current: v = a*b thousandths -> A
                    v = A * B;
                    return P(" %2ld.%03ld A ", D(v, 1000), M(v, 1000));
                case 0x19: // 0x19  air mass: v = (b*256+a)/18 tenths -> g/s
                    v = D((B << 8) + A, 18);
                    return P("%3ld.%01ld g/s ", D(v, 10), M(v, 10));
                case 0x1A: // 0x1A  temperature: v = b-a, signed -> °C
                    v = B - A;
                    return P(" %c%3ld \u00B0C  ", Sg(v), Abs(v));
                case 0x1B: // 0x1B  v = (b-128)*a/10 tenths, clamp -999..999; v<0 -> |v| "n.OT" (ATDC) else "v.OT" (BTDC)
                    v = D((B - 128) * A, 10);
                    if (v > 999) v = 999;
                    if (v < -999) v = -999;
                    if (v < 0) return P("%2ld.%01ld\u00B0n.OT ", D(-v, 10), M(-v, 10));
                    return P("%2ld.%01ld\u00B0v.OT ", D(v, 10), M(v, 10));
                case 0x1C: // 0x1C  v = b-a, signed, no unit
                    v = B - A;
                    return P("  %c%3ld    ", Sg(v), Abs(v));
                case 0x1D: // 0x1D  b < a -> "1. P.curve" else "2. P.curve" (characteristic map 1/2)
                    if (B < A) return "1. P.curve";
                    return "2. P.curve";
                case 0x1E: // 0x1E  v = a*b*10/12 tenths, max 999 -> °KW (crank degrees)
                    v = D(A * B * 10, 12);
                    if (v > 999) v = 999;
                    return P(" %2ld.%01ld \u00B0KW ", D(v, 10), M(v, 10));
                case 0x1F: // 0x1F  v = a*b*10/256 hundredths, no unit
                    v = D(A * B * 10, 256);
                    return P("  %2ld.%02ld   ", D(v, 100), M(v, 100));
                case 0x20: // 0x20  v = b as signed byte (b>128 -> b-256; note b=128 stays +128), no unit
                    v = B;
                    if (v > 128) v = v - 256;
                    return P("  %c%3ld    ", Sg(v), Abs(v));
                case 0x21: // 0x21  v = b*1000/a tenths (a=0 treated as 1), max 9999 -> %
                    if (A == 0) A = 1;
                    v = D(B * 1000, A);
                    if (v > 9999) v = 9999;
                    return P("  %3ld.%01ld %% ", D(v, 10), M(v, 10));
                case 0x22: // 0x22  v = (b-128)*a/10 tenths, clamp -999..999, signed -> °KW
                    v = D((B - 128) * A, 10);
                    if (v > 999) v = 999;
                    if (v < -999) v = -999;
                    return P(" %c%2ld.%01ld\u00B0KW ", Sg(v), D(Abs(v), 10), M(Abs(v), 10));
                case 0x23: // 0x23  fuel flow: v = a*b hundredths, max 9999 -> l/h
                    v = A * B;
                    if (v > 9999) v = 9999;
                    return P("%2ld.%02ld l/h ", D(v, 100), M(v, 100));
                case 0x24: // 0x24  mileage: v = (a*256+b)*10 -> km
                    v = ((A << 8) + B) * 10;
                    return P("%6ld km ", v);
                case 0x25: // 0x25  text from built-in table, key = a*256+b (unknown key -> " -------- ")
                    return P("%-10s", Lookup25((int)((A << 8) + B)));
                case 0x26: // 0x26  v = (b-128)*a/10 hundredths, signed -> °KW
                    v = D((B - 128) * A, 10);
                    return P("%c%2ld.%02ld\u00B0KW ", Sg(v), D(Abs(v), 100), M(Abs(v), 100));
                case 0x27: // 0x27  v = a*b*10/255 tenths, max 999 -> mg/H (mg/stroke)
                    v = D(A * B * 10, 255);
                    if (v > 999) v = 999;
                    return P("%2ld.%01ld mg/H ", D(v, 10), M(v, 10));
                case 0x28: // 0x28  current: v = a*255+b-4000 tenths (full 32-bit add, no 16-bit wrap) -> A
                    v = A * 255 + B - 4000;
                    if (v < 0) return P("%c%3ld.%01ld A  ", Sg(v), D(Abs(v), 10), M(Abs(v), 10));
                    return P("%4ld.%01ld A  ", D(v, 10), M(v, 10));
                case 0x29: // 0x29  capacity: v = a*255+b -> Ah
                    v = A * 255 + B;
                    return P(" %5ld Ah ", v);
                case 0x2A: // 0x2A  power: v = a*255+b-4000 tenths (32-bit) -> kW
                    v = A * 255 + B - 4000;
                    if (v < 0) return P("%c%3ld.%01ld kW ", Sg(v), D(Abs(v), 10), M(Abs(v), 10));
                    return P("%4ld.%01ld kW ", D(v, 10), M(v, 10));
                case 0x2B: // 0x2B  voltage: v = a*255+b tenths, max 9999 -> V
                    v = A * 255 + B;
                    if (v > 9999) v = 9999;
                    return P(" %3ld.%01ld V  ", D(v, 10), M(v, 10));
                case 0x2C: // 0x2C  time h:mm: hours = a, minutes = min(b,99); a>99 uses "%3ld" else "%02ld"
                    v = B;
                    if (v > 99) v = 99;
                    if (A > 99) return P(" %3ld:%02ld h ", A, v);
                    return P("  %02ld:%02ld h ", A, v);
                case 0x2D: // 0x2D  consumption: v = a*b tenths, max 9999 -> l/100 (km)
                    v = A * B;
                    if (v > 9999) v = 9999;
                    return P("%3ld.%01ldl/100", D(v, 10), M(v, 10));
                case 0x2E: // 0x2E  v = (a*256+b-32768)*275/10 ten-thousandths, clamp -99999..99999, signed -> °KW
                    v = D(((A << 8) + B - 32768) * 275, 10);
                    if (v > 99999) v = 99999;
                    if (v < -99999) v = -99999;
                    return P("%c%1ld.%04ld\u00B0KW", Sg(v), D(Abs(v), 10000), M(Abs(v), 10000));
                case 0x2F: // 0x2F  time: v = (b-128)*a, clamp -9999..9999, signed -> ms
                    v = (B - 128) * A;
                    if (v < -9999) v = -9999;
                    if (v > 9999) v = 9999;
                    return P(" %c%4ld ms ", Sg(v), Abs(v));
                case 0x30: // 0x30  v = a*255+b, no unit
                    v = A * 255 + B;
                    return P("  %5ld   ", v);
                case 0x31: // 0x31  v = a*b/40 -> mg/H (mg/stroke)
                    v = D(A * B, 40);
                    return P("%4ld mg/H ", v);
                case 0x32: // 0x32  pressure: v = (b-128)*100/a (a=0 treated as 1), clamp -999..999, signed -> mbar
                    if (A == 0) A = 1;
                    v = D((B - 128) * 100, A);
                    if (v > 999) v = 999;
                    if (v < -999) v = -999;
                    return P("%c%3ld mbar ", Sg(v), Abs(v));
                case 0x33: // 0x33  v = (b-128)*a*100/255 hundredths, clamp -9999..9999, signed -> mg/H
                    v = D((B - 128) * A * 100, 255);
                    if (v < -9999) v = -9999;
                    if (v > 9999) v = 9999;
                    return P("%c%2ld.%02ldmg/H", Sg(v), D(Abs(v), 100), M(Abs(v), 100));
                case 0x34: // 0x34  torque: v = (b-50)*a/50, max 999, signed -> Nm
                    v = D((B - 50) * A, 50);
                    if (v > 999) v = 999;
                    return P(" %c%3ld Nm  ", Sg(v), Abs(v));
                case 0x35: // 0x35  air mass: v = ((b-128)*256+a)*10/18 hundredths, signed -> g/s
                    v = D((((B - 128) << 8) + A) * 10, 18);
                    return P("%c%3ld.%02ldg/s", Sg(v), D(Abs(v), 100), M(Abs(v), 100));
                case 0x36: // 0x36  v = a*256+b (16-bit count), no unit
                    v = (A << 8) | B;
                    return P("  %5ld   ", v);
                case 0x37: // 0x37  time: v = a*b/20 tenths -> s
                    v = D(A * B, 20);
                    return P("  %3ld.%ld s ", D(v, 10), M(v, 10));
                case 0x38: // 0x38  workshop code: v = a*256+b, 5 digits zero-padded
                    v = (A << 8) | B;
                    return P("WSC %05ld ", v);
                case 0x39: // 0x39  workshop code: v = (a*256+b) | 0x10000 (the "or 1" hits the HIGH word), unsigned
                    v = ((A << 8) | B) | 0x10000;
                    return P("WSC%6lu ", v);
                case 0x3A: // 0x3A  v = (signed byte b)*1023/100 tenths, signed -> /s
                    v = B;
                    if ((v & 0x80) != 0) v = v - 256;
                    v = D(v * 1023, 100);
                    return P("%c%3ld.%ld /s ", Sg(v), D(Abs(v), 10), M(Abs(v), 10));
                case 0x3B: // 0x3B  v = ((a*256+b)*10000) >> 15 ten-thousandths (logical shift), no unit
                    v = (((A << 8) | B) * 10000) >> 15;
                    return P("  %1ld.%04ld  ", D(v, 10000), M(v, 10000));
                case 0x3C: // 0x3C  time: v = a*256+b hundredths -> s
                    v = (A << 8) | B;
                    return P(" %3ld.%02ld s ", D(v, 100), M(v, 100));
                case 0x3D: // 0x3D  v = (b-128)*1000/a thousandths (a=0 treated as 1), clamp -9999..9999, signed, no unit
                    if (A == 0) A = 1;
                    v = D((B - 128) * 1000, A);
                    if (v > 9999) v = 9999;
                    if (v < -9999) v = -9999;
                    return P(" %c%1ld.%03ld   ", Sg(v), D(Abs(v), 1000), M(Abs(v), 1000));
                case 0x3E: // 0x3E  time: v = (a*b*256)/1000 -> s
                    v = D((A * B) << 8, 1000);
                    return P(" %5ld s  ", v);
                case 0x3F: // 0x3F  shows nothing (text type, filled in elsewhere)
                    return "";
                case 0x40: // 0x40  resistance: v = a+b -> Ohm
                    v = B + A;
                    return P("  %3ld Ohm ", v);
                case 0x41: // 0x41  distance: v = (b-127)*a/100, signed -> mm
                    v = D((B - 127) * A, 100);
                    return P(" %c%3ld mm  ", Sg(v), Abs(v));
                case 0x42: // 0x42  voltage: v = a*b*100/512 hundredths -> V
                    v = D(A * B * 100, 512);
                    return P("%3ld.%02ld V  ", D(v, 100), M(v, 100));
                case 0x43: // 0x43  angle: v = ((signed byte a)*256+b)*25 tenths, clamp -99999..99999, signed -> °
                    v = A;
                    if ((v & 0x80) != 0) v = v - 256;
                    v = ((v << 8) + B) * 25;
                    if (v > 99999) v = 99999;
                    if (v < -99999) v = -99999;
                    return P(" %c%4ld.%ld\u00B0 ", Sg(v), D(Abs(v), 10), M(Abs(v), 10));
                case 0x44: // 0x44  yaw rate: v = ((signed byte a)*256+b)*1358/100 hundredths, clamp -9999..9999 -> °/s
                    v = A;
                    if ((v & 0x80) != 0) v = v - 256;
                    v = D(((v << 8) + B) * 1358, 100);
                    if (v > 9999) v = 9999;
                    if (v < -9999) v = -9999;
                    return P("%c%2ld.%02ld\u00B0/s ", Sg(v), D(Abs(v), 100), M(Abs(v), 100));
                case 0x45: // 0x45  pressure: v = ((signed byte a)*256+b)*3255/1000 tenths, clamp -9999..9999 -> bar
                    v = A;
                    if ((v & 0x80) != 0) v = v - 256;
                    v = D(((v << 8) + B) * 3255, 1000);
                    if (v > 9999) v = 9999;
                    if (v < -9999) v = -9999;
                    return P("%c%3ld.%ldbar ", Sg(v), D(Abs(v), 10), M(Abs(v), 10));
                case 0x46: // 0x46  acceleration: v = ((signed byte a)*256+b)*192/10 hundredths, clamp -9999..9999 -> m/s2
                    v = A;
                    if ((v & 0x80) != 0) v = v - 256;
                    v = D(((v << 8) + B) * 192, 10);
                    if (v > 9999) v = 9999;
                    if (v < -9999) v = -9999;
                    return P("%c%2ld.%02ldm/s2", Sg(v), D(Abs(v), 100), M(Abs(v), 100));
                case 0x47: // 0x47  distance: v = a*b, max 999 -> cm
                    v = A * B;
                    if (v > 999) v = 999;
                    return P("  %3ld cm  ", v);
                case 0x48: // 0x48  voltage: a' = min(a,211); v = (a'*100 + b*(211-a')*100/255)/16 hundredths -> V
                    if (A > 211) A = 211;
                    v = D(A * 100 + D(B * (211 - A) * 100, 255), 16);
                    return P("  %2ld.%02ld V ", D(v, 100), M(v, 100));
                case 0x49: // 0x49  resistance: v = a*b hundredths, max 9999 -> Ohm
                    v = A * B;
                    if (v > 9999) v = 9999;
                    return P("%2ld.%02ld Ohm ", D(v, 100), M(v, 100));
                case 0x4A: // 0x4A  months: v = a*b/10; v==0 -> blank number ("      Mon ")
                    v = D(A * B, 10);
                    if (v != 0) return P(" %4ld Mon ", v);
                    return "      Mon ";
                case 0x4B: // 0x4B  v = a*256+b, no unit
                    v = (A << 8) | B;
                    return P("  %5ld   ", v);
                case 0x80: // 0x80  engine speed: v = a*b/10, max 999, printed with a literal trailing 0 -> /min
                    v = D(A * B, 10);
                    if (v > 999) v = 999;
                    return P(" %3ld0/min ", v);
                case 0x81: // 0x81  v = (a*b+128)/256 (rounded) -> %
                    v = D(A * B + 128, 256);
                    return P("  %3ld %%   ", v);
                case 0x82: // 0x82  current: v = a*b*100/256 thousandths -> A
                    v = D(A * B * 100, 256);
                    return P(" %2ld.%03ld A ", D(v, 1000), M(v, 1000));
                case 0x83: // 0x83  v = a*b*5-300 tenths, clamp -999..999; v<0 -> |v| "v.OT" (BTDC) else "n.OT" (ATDC)
                    v = A * B * 5 - 300;
                    if (v > 999) v = 999;
                    if (v < -999) v = -999;
                    if (v < 0) return P("%2ld.%01ld\u00B0v.OT ", D(-v, 10), M(-v, 10));
                    return P("%2ld.%01ld\u00B0n.OT ", D(v, 10), M(v, 10));
                case 0x84: // 0x84  angle: v = a*b*5 tenths, max 9999 -> "<°"
                    v = A * B * 5;
                    if (v > 9999) v = 9999;
                    return P(" %3lu.%01lu <\u00B0 ", D(v, 10), M(v, 10));
                case 0x85: // 0x85  voltage: v = a*b*100/256 hundredths, max 9999 -> V
                    v = D(A * B * 100, 256);
                    if (v > 9999) v = 9999;
                    return P(" %2ld.%02ld V  ", D(v, 100), M(v, 100));
                case 0x86: // 0x86  speed: v = a*b, max 999 -> km/h
                    v = A * B;
                    if (v > 999) v = 999;
                    return P(" %3ld km/h ", v);
                case 0x87: // 0x87  v = a*b, no unit
                    v = A * B;
                    return P("  %5ld   ", v);
                case 0x88: // 0x88  bit display, identical to 0x10
                    return Bits(a, b);
                case 0x89: // 0x89  time: v = a*b hundredths -> ms
                    v = A * B;
                    return P("%3ld.%02ld ms ", D(v, 100), M(v, 100));
                case 0x8A: // 0x8A  voltage peak-peak: v = a*b thousandths, max 9999 -> Vss
                    v = A * B;
                    if (v > 9999) v = 9999;
                    return P("%1ld.%03ld Vss ", D(v, 1000), M(v, 1000));
                case 0x8B: // 0x8B  engine speed: v = a*b/10, max 999, literal trailing 0 -> /min
                    v = D(A * B, 10);
                    if (v > 999) v = 999;
                    return P(" %3ld0/min ", v);
                case 0x8C: // 0x8C  temperature: v = b-a, min -99; v<0 -> "-NN", else "NNN" -> °C
                    v = B - A;
                    if (v < -99) v = -99;
                    if (v < 0) return P("  %c%2ld \u00B0C  ", Sg(v), Abs(v));
                    return P("  %3ld \u00B0C  ", v);
                case 0x8D: // 0x8D  ASCII text from the block's raw bytes, see FormatText8D (needs the data bytes)
                    return FormatText8DField0(b);
                case 0x8E: // 0x8E  one ASCII char b (non-printable -> ' ')
                    return "    " + Printable(b) + "     ";
                case 0x8F: // 0x8F  v = (b-128)*a/10 tenths, clamp -999..999; v<0 -> |v| "n.OT" (ATDC) else "v.OT" (BTDC)
                    v = D((B - 128) * A, 10);
                    if (v > 999) v = 999;
                    if (v < -999) v = -999;
                    if (v < 0) return P("%2ld.%01ld\u00B0n.OT ", D(-v, 10), M(-v, 10));
                    return P("%2ld.%01ld\u00B0v.OT ", D(v, 10), M(v, 10));
                case 0x90: // 0x90  fuel flow: v = a*b hundredths, max 9999 -> l/h
                    v = A * B;
                    if (v > 9999) v = 9999;
                    return P("%2ld.%02ld l/h ", D(v, 100), M(v, 100));
                case 0x91: // 0x91  consumption: v = a*b hundredths, max 9999 -> l/100 (km)
                    v = A * B;
                    if (v > 9999) v = 9999;
                    return P("%2ld.%02ldl/100", D(v, 100), M(v, 100));
                case 0x92: // 0x92  factor: v = (b-128)*a/100 + 100 hundredths, clamp -999..999 (same as 0x0B)
                    v = D((B - 128) * A, 100) + 100;
                    if (v > 999) v = 999;
                    if (v < -999) v = -999;
                    return P("  %c%1ld.%02ld   ", Sg(v), D(Abs(v), 100), M(Abs(v), 100));
                case 0x93: // 0x93  v = b-a, min -99; v<0 -> "-NN %" else "NNN %"
                    v = B - A;
                    if (v < -99) v = -99;
                    if (v < 0) return P("  %c%2ld %%   ", Sg(v), Abs(v));
                    return P("  %3ld %%   ", v);
                case 0x94: // 0x94  engine speed delta: v = (b-128)*a/4, signed -> /min
                    v = D((B - 128) * A, 4);
                    return P("%c%4ld/min ", Sg(v), Abs(v));
                case 0x95: // 0x95  temperature: v = a*(b-100) tenths °C, clamp -999..9999 (same as 0x05)
                    v = A * (B - 100);
                    if (v > 9999) v = 9999;
                    if (v < -999) v = -999;
                    if (v < 0) return P(" %c%2ld.%01ld \u00B0C ", Sg(v), D(Abs(v), 10), M(Abs(v), 10));
                    return P(" %3ld.%01ld \u00B0C ", D(v, 10), M(v, 10));
                case 0x96: // 0x96  air mass: v = (b*256+a)/18 tenths -> g/s (same as 0x19, other spacing)
                    v = D((B << 8) + A, 18);
                    return P("%3ld.%ld g/s ", D(v, 10), M(v, 10));
                case 0x97: // 0x97  v = (b-128)*a/10 tenths, clamp -999..999, signed -> °KW (same as 0x22)
                    v = D((B - 128) * A, 10);
                    if (v > 999) v = 999;
                    if (v < -999) v = -999;
                    return P(" %c%2ld.%01ld\u00B0KW ", Sg(v), D(Abs(v), 10), M(Abs(v), 10));
                case 0x98: // 0x98  v = a*b/40 -> mg/H (same as 0x31)
                    v = D(A * B, 40);
                    return P("%4ld mg/H ", v);
                case 0x99: // 0x99  v = (b-128)*a*100/255 hundredths, clamp -9999..9999, signed -> mg/H (same as 0x33)
                    v = D((B - 128) * A * 100, 255);
                    if (v > 9999) v = 9999;
                    if (v < -9999) v = -9999;
                    return P("%c%2ld.%02ldmg/H", Sg(v), D(Abs(v), 100), M(Abs(v), 100));
                default: // 0x4C..0x7F, 0x9A..0xFF  raw fallback: both bytes in hex
                    return P("nw%02lX mw%02lX ", A, B);
            }
        }

        // ---- Type 0x8D: ASCII text taken from the measured-value block's raw bytes ----
        // A 0x8D value carries n raw bytes, and
        // b selects a text segment: the bytes are split into segments by the byte 0x03,
        // segment number b (0-based) is shown. Characters 0x20..0x7E are copied, anything else becomes
        // ' '. At most 40 characters are shown, spread over 10-character display fields starting at the
        // current field index (0..3) and continuing in the following fields up to
        // field 3. The last partly used field is padded with spaces to 10 chars.
        // If segment b does not exist, the current field becomes 10 spaces.
        // Returns an array of 4 fields; null = field not written (keeps its old text).
        public static string[] FormatText8D(byte b, byte[] data, int firstField)
        {
            string[] f = new string[4];
            int count = data.Length;
            int p = 0;
            int seg = b;
            while (seg != 0)
            {
                int c0 = count;
                count--;
                if (c0 == 0) break;
                if (data[p++] == 3) seg--;
            }
            if (seg != 0)
            {
                f[firstField] = "          ";
                return f;
            }
            if (count > 40) count = 40;
            int fld = firstField;
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                int c0 = count;
                count--;
                if (c0 == 0) break;
                if (data[p] == 3) break;
                sb.Append(Printable(data[p]));
                p++;
                if (sb.Length == 10)
                {
                    f[fld] = sb.ToString();
                    sb.Length = 0;
                    if (fld == 3) break;
                    fld++;
                }
            }
            if (sb.Length != 0) f[fld] = sb.ToString().PadRight(10);
            return f;
        }

        // Format() has no access to the raw text bytes of a 0x8D block: behave as if there were none.
        private static string FormatText8DField0(byte b)
        {
            string[] r = FormatText8D(b, new byte[0], 0);
            return r[0] == null ? "" : r[0];
        }

        // ---- helpers ----

        // Signed 32-bit division, truncating toward zero (same as C# long / and %).
        private static long D(long x, long y) { return x / y; }
        private static long M(long x, long y) { return x % y; }

        // Sign character for "%c": '-' if negative else ' '.
        private static char Sg(long v) { return v < 0 ? '-' : ' '; }

        // Absolute value
        private static long Abs(long v) { return v < 0 ? -v : v; }

        // Character filter used by 0x11 / 0x8E / 0x8D: printable ASCII 0x20..0x7E, else space.
        private static char Printable(byte x) { return (x >= 0x20 && x <= 0x7E) ? (char)x : ' '; }

        // 0x10 / 0x88: ' ' + 8 chars for bit 7..0 + ' '.
        // Bit not set in mask a -> ' ', else bit of b -> '1' / '0'.
        private static string Bits(byte a, byte b)
        {
            StringBuilder sb = new StringBuilder(10);
            sb.Append(' ');
            for (int mask = 0x80; mask != 0; mask >>= 1)
            {
                if ((a & mask) == 0) sb.Append(' ');
                else sb.Append((b & mask) != 0 ? '1' : '0');
            }
            sb.Append(' ');
            return sb.ToString();
        }

        // Minimal C printf subset used by the format strings: %[-][0][width][l]{d,u,X,c,s} and %%.
        private static string P(string fmt, params object[] args)
        {
            StringBuilder sb = new StringBuilder();
            int ai = 0;
            for (int i = 0; i < fmt.Length; i++)
            {
                char c = fmt[i];
                if (c != '%') { sb.Append(c); continue; }
                i++;
                if (fmt[i] == '%') { sb.Append('%'); continue; }
                bool left = false;
                bool zero = false;
                while (fmt[i] == '-' || fmt[i] == '0')
                {
                    if (fmt[i] == '-') left = true; else zero = true;
                    i++;
                }
                int width = 0;
                while (fmt[i] >= '0' && fmt[i] <= '9') { width = width * 10 + (fmt[i] - '0'); i++; }
                while (fmt[i] == 'l') i++;
                char conv = fmt[i];
                object arg = args[ai++];
                string sign = "";
                string body;
                switch (conv)
                {
                    case 'd':
                        {
                            long n = Convert.ToInt64(arg);
                            if (n < 0) { sign = "-"; n = -n; }
                            body = n.ToString(CultureInfo.InvariantCulture);
                            break;
                        }
                    case 'u':
                        body = unchecked((uint)Convert.ToInt64(arg)).ToString(CultureInfo.InvariantCulture);
                        break;
                    case 'X':
                        body = unchecked((uint)Convert.ToInt64(arg)).ToString("X", CultureInfo.InvariantCulture);
                        break;
                    case 'c':
                        body = Convert.ToChar(arg).ToString();
                        zero = false;
                        break;
                    case 's':
                        body = (string)arg;
                        zero = false;
                        break;
                    default:
                        throw new FormatException("unsupported conversion %" + conv);
                }
                int pad = width - sign.Length - body.Length;
                if (pad <= 0) sb.Append(sign).Append(body);
                else if (left) sb.Append(sign).Append(body).Append(' ', pad);
                else if (zero) sb.Append(sign).Append('0', pad).Append(body);
                else sb.Append(' ', pad).Append(sign).Append(body);
            }
            return sb.ToString();
        }

        // ---- Type 0x25: status texts ----
        // 16-bit key a*256+b -> fixed 10-character status text (idling, part load, ADP OK ...).
        // Keys 84, 88, 89, 177 and 254, and every key above 424, have no text and show " -------- ".
        private static string Lookup25(int code)
        {
            if (code >= 0 && code < T25.Length) return T25[code];
            return " -------- ";
        }

        private static readonly string[] T25 = new string[]
        {
            "          ", "ADP run   ", "ADP OK    ", "O2SCtl OFF", "O2SCtl ON ", "idling    ",
            "part load ", "full load ", "enhancem. ", " thrust   ", "gear ON   ", " level N  ",
            "motorgrip ", " A/C-High ", " A/C-Low  ", "compr.ON  ", "compr.OFF ", "TE active ",
            "TE n.activ", " AIR ON   ", " AIR OFF  ", "EVAPAV op.", "EVAPAV cl.", " SU-V on  ",
            " SU-V off ", "EGR active", "EGR n.act.", "O2S-adapt.", "EOP 1<min ", "EOP 1 OK  ",
            "EOP 2<min ", "EOP 2 OK  ", "MIN key   ", "STD key   ", "T-KM key  ", " MFD sp 1 ",
            " MFD sp 2 ", "MFD RESET ", " MFD MODE ", "          ", "          ", "motor     ",
            "gearbox   ", "motor+gear", " TWC ON   ", " TWC OFF  ", "airste.YES", "airste.NO ",
            "Losfahrsch", "CLP.15 on ", "CLP.15 off", "CLP.50 on ", "CLP.50 off", "Nutzb.ZUL.",
            "Nutzb.GESP", "high-pushb", "back-pushb", "M-Switch  ", " brake    ", "kick down ",
            " WK open  ", " WK close ", " A/C KD   ", "PN active ", "PN deactiv", "pedal ope ",
            "rate and  ", "keep ...  ", "          ", "unfix peda", "l; FR+FL e", "xhaustersc",
            "rew UP <>", "apply peda", "l 10x;    ", "exhausters", "crew CL<>", "part venti",
            "lation end", " ...      ", " STOP     ", " please wa", "it ... (10", " sec.)    ",
            " -------- ", "switch out", "let valves", " ...      ", " -------- ", " -------- ",
            "ERROR     ", " to small ", " correct  ", " to large ", "EndpGround", "Endp.Plus ",
            "CLP.30 ON ", "CLP.30 OFF", " BLS ON   ", " BLS OFF  ", " DHDL.ON  ", " DHDL.OFF ",
            "PS-Airbag ", "activated ", "de-activ. ", "Hecks.ON  ", "Hecks.OFF ", "  ---   ",
            "old key n ", "umber:    ", "new key n ", "pump ON   ", "pump OFF  ", "relay ON  ",
            "relay OFF ", " invalid  ", "ASR aktiv.", " Vers. GRA", " WK-Regel.", "ASRn.activ",
            "kein Eingr", "NW-V1 ON  ", "NW-V1 OFF ", "NW-V2 ON  ", "NW-V2 OFF ", " engaged  ",
            " n.engaged", "girdle:YES", "girdle:NO ", "n. defin. ", " verpolt  ", "sensitivit",
            "y in %    ", " early    ", " late     ", " on       ", " off      ", "tankdonor ",
            "tankvolume", "act. value", "bas. value", " oil  in 1", " insp.in 1", "000 km    ",
            "000 miles ", "0 days    ", " language ", "consumptio", "n display ", "kilometers",
            "     miles", "          ", "factor for", "speedometr", " way      ", " blocked  ",
            " bus OK   ", " bus nOK  ", " driver   ", "driv.+pas.", "passenger ", " rl       ",
            " rl+rr    ", " rr       ", " memory   ", "bolt      ", "debolt    ", " not activ",
            " turns    ", " stands   ", " open     ", " close    ", "door open ", "door close",
            "control un", "it do not ", "respond   ", " -------- ", "bolted    ", "debolted  ",
            " safe     ", " not safe ", " pos. X+  ", " pos. X-  ", " pos. Y+  ", " pos. Y-  ",
            " left     ", " right    ", "exfold    ", "snap. out ", "snapped in", " yes      ",
            " no       ", " applied  ", " OK       ", " nOK      ", "k.value   ", "key       ",
            "O2Scor1 ON", "O2Scor1OFF", "O2Scor2 ON", "O2Scor2OFF", "B1-S1 ON  ", "B1-S1 OFF ",
            "B2-S1 ON  ", "B2-S1 OFF ", "B1-S2 ON  ", "B1-S2 OFF ", "B1-S2 nOK ", "B1-S2 OK  ",
            "B2-S2 ON  ", "B2-S2 OFF ", "B2-S2 nOK ", "B2-S2 OK  ", "htr.bC.ON ", "htr.bC.OFF",
            "htr.aC.ON ", "htr.aC.OFF", "TWC B1 nOK", " TWC B1 OK", "TWC B2 nOK", " TWC B2 OK",
            " TEV nOK  ", " TEV OK   ", "measuring ", "measur.end", "sys.test  ", " sys. nOK ",
            " sys.  OK ", " fineleak ", " big leak ", " cancel   ", " I-EV OK  ", " I-EV nOK ",
            " test ON  ", " test OFF ", "B1-S1 nOK ", " B1-S1 OK ", "B2-S1 nOK ", " B2-S1 OK ",
            " spk.front", " spk.rear ", "short circ", " interrupt", " antenna  ", " telephone",
            "cd-connect", "ext.-displ", "not inst. ", "Leitungsbe", "NW-Ctl ON ", "NW-Ctl OFF",
            " Ber. nOK ", " Ber. OK  ", " -------- ", "fill      ", " lower  > ", " lower >> ",
            " lower  > ", "basic set.", "basic set.", "insp1 in 1", "insp2 in 2", "insp5 in 5",
            "00 km     ", "00 miles  ", " ays      ", " onth     ", " oil  in 5", "doesnt fit",
            "Oktanzahl ", "1. p.curve", "2. p.curve", "  passive ", "  active  ", "heating ON",
            "heatingOFF", " add. heat", " air      ", " heat     ", "blower ON ", "blower OFF",
            "automatic ", "manually  ", "louder >> ", " sp. ex > ", " start    ", " after run",
            "ctl pause ", " failure  ", "undervolta", "ge discon ", "nection   ", "new value ",
            "adaptation", " at batt. ", " END      ", " reed open", " reed clos", " sp. ex >>",
            " sp.open >", "sp.open >>", " radio    ", " transmit.", "alignment ", "enkw.-sens",
            "breath sys", "system    ", " wait     ", "further on", "basic sett", "ing 2     ",
            "ctl pos.  ", " learned  ", " lift     ", " lower    ", " control  ", "flap open ",
            "flap close", "adjust hea", "dlights   ", " level    ", " hill     ", " tone on  ",
            " tone off ", " back.YES ", " back.NO  ", " Anh.YES  ", " Anh. NO  ", " in     10",
            " km       ", " miles    ", "O2Scor1 OK", "O2Scor1nOK", "O2Scor2 OK", "O2Scor2nOK",
            " ahead    ", " back     ", " Abw. by  ", " forward  ", " backward ", " any      ",
            "n.recogn. ", "auto.open ", "auto.close", " man.open ", " man.close", "HDF appld ",
            "HD-Gr.app.", " auto-lock", "/unlock   ", " interior ", "supervis. ", " system   ",
            "supervis. ", " wheel fl ", " wheel fr ", " wheel rl ", " wheel rr ", "sparewheel",
            " TV-ant.1 ", " TV-ant.2 ", " TV-ant.3 ", " TV-ant.4 ", " navigat.-", "connection",
            "backw.on  ", "back.off  ", " GPS-ant. ", " data bus ", " motor 0  ", " motor 1  ",
            " ABS 0    ", " ABS 1    ", " gear. 0  ", " gear. 1  ", " combi 0  ", " combi 1  ",
            "D-pump 0  ", "D-pump 1  ", "steer.sh.0", "steer.sh.1", "distance 0", "distance 1",
            " hybrid   ", " diesel   ", " electric ", "TDI-start ", " ABS      ", " switch   ",
            " gear     ", " synchr.1 ", " synchr.2 ", " E. free  ", " G. free  ", " G. on    ",
            " spk fl   ", " spk fr   ", " spk rl   ", " spk rr   ", " tweeter  ", " woofer   ",
            " AF fl    ", " AF fr    ", " AF rl    ", " AF rr    ", " AF left  ", " AF right ",
            " sound    ", "ltg.B-part", "     key: ", " tone     ", " blinking ", " airbag 0 ",
            " airbag 1 ", " el. SWB 0", " el. SWB 1", " A/C 0    ", " A/C 1    ", " clutch 0 ",
            " clutch 1 ", " 4w drv 0 ", " 4w drv 1 ", "regulator0", "regulator1"
        };
    }
}
