import sys, random, struct
sys.argv = ['x', 'MeasuredValueFormulas.cs']
src = open('verify.py').read().split("tab, gt = pickle.load")[0]
exec(src)
import emu
from unicorn.x86_const import *
emu.newmu()
mu = emu.mu; ds = emu.dsbase
def run8d(b, data, k):
    for i in range(4):
        base = 0xb58c + i * 0x116
        mu.mem_write(ds + base, bytes(0x116))
        mu.mem_write(ds + base + 0x106, b'SENTINEL\0')
    base = 0xb58c + k * 0x116
    mu.mem_write(ds + base, bytes([0, 0, 0x8d, 0, b, len(data)] + list(data)))
    emu.w16(0xb586, k)
    emu.w16(0xb588, base); emu.w16(0xb58a, emu.DSEG)
    off = 0x2c53
    if off not in emu.STUBS:
        mu.mem_write(emu.STUB * 16 + off, b'\x9a' + struct.pack('<HH', off, emu.CS) + b'\xf4'); emu.STUBS.add(off)
    mu.reg_write(UC_X86_REG_SS, emu.STK); mu.reg_write(UC_X86_REG_SP, 0xfff0)
    mu.reg_write(UC_X86_REG_DS, emu.DSEG); mu.reg_write(UC_X86_REG_ES, emu.DSEG)
    mu.reg_write(UC_X86_REG_CS, emu.STUB); mu.reg_write(UC_X86_REG_IP, off)
    mu.emu_start(emu.STUB * 16 + off, emu.STUB * 16 + off + 5, count=200000)
    out = []
    for i in range(4):
        s = bytes(mu.mem_read(ds + 0xb58c + i * 0x116 + 0x106, 64))
        s = s[:s.index(0)].decode('cp437')
        out.append(None if s == 'SENTINEL' else s)
    return out
random.seed(1)
bad = 0; n = 0
alphabet = list(range(0x20, 0x7f)) * 3 + [3] * 20 + [0, 0x7f, 0x80, 0xff, 0x1f, 0xa0]
for it in range(30000):
    L = random.choice([0, 1, 2, 5, 9, 10, 11, 20, 39, 40, 41, 50, 100, 200, 255])
    data = [random.choice(alphabet) for _ in range(L)]
    b = random.choice([0, 0, 1, 2, 3, 5, 255, random.randrange(256)])
    k = random.randrange(4)
    e = run8d(b, data, k)
    g = FormatText8D(b, data, k)
    n += 1
    if e != g:
        bad += 1
        if bad < 5: print('MISMATCH', b, k, data, e, g)
print('tests', n, 'mismatches', bad)
print(run8d(1, list(b'HELLO\x03WORLD 1234567890ABCDEFGHIJKLMNOPQRSTUVWXYZ'), 0))
print(run8d(0, [], 1))
