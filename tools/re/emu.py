import os
import struct, unicorn as U
from unicorn.x86_const import *
d=open(os.environ.get("VDC_EXE", "VDC_E.EXE"),'rb').read()
h=struct.unpack_from('<14H',d)
img=bytearray(d[h[4]*16:])
L=0x1000
for i in range(h[3]):
    o,s=struct.unpack_from('<HH',d,h[12]+4*i)
    p=s*16+o
    v=struct.unpack_from('<H',img,p)[0]
    struct.pack_into('<H',img,p,(v+L)&0xffff)
DSEG=L+0x5341; CS=L+0x134a
mu=None; STUBS=set()
def newmu():
    global mu
    mu=U.Uc(U.UC_ARCH_X86,U.UC_MODE_16)
    mu.mem_map(0,0x110000)
    mu.mem_write(L*16,bytes(img))
    mu.hook_add(U.UC_HOOK_INTR,hook_intr)
    STUBS.clear()
STK=0x9000; STUB=0x8000
# stub: call far cs:off ; hlt
class Stop(Exception): pass
def hook_intr(uc,intno,ud):
    raise Stop('int %x at %x:%x'%(intno,uc.reg_read(UC_X86_REG_CS),uc.reg_read(UC_X86_REG_IP)))
dsbase=DSEG*16
def w16(off,v): mu.mem_write(dsbase+off,struct.pack('<H',v&0xffff))
def run(off,a,b,typ=0,extra=None):
    w16(0xb57e,b); w16(0xb580,0); w16(0xb582,a); w16(0xb584,0)
    w16(0xb588,0xb58c); w16(0xb58a,DSEG)
    mu.mem_write(dsbase+0xb58c, bytes([0,0,typ,a,b,1]+[0]*0x110))
    if extra: extra(mu,dsbase)
    if off not in STUBS:
        mu.mem_write(STUB*16+off,b'\x9a'+struct.pack('<HH',off,CS)+b'\xf4'); STUBS.add(off)
    mu.reg_write(UC_X86_REG_SS,STK); mu.reg_write(UC_X86_REG_SP,0xfff0)
    mu.reg_write(UC_X86_REG_DS,DSEG); mu.reg_write(UC_X86_REG_ES,DSEG)
    mu.reg_write(UC_X86_REG_CS,STUB); mu.reg_write(UC_X86_REG_IP,off)
    mu.emu_start(STUB*16+off,STUB*16+off+5,count=200000)
    s=bytes(mu.mem_read(dsbase+0xb58c+0x106,64))
    return s[:s.index(0)].decode('cp437')
newmu()
if __name__=='__main__':
    import sys
    for t in [(0x28d,100,70),(0x304,100,250),(0x378,10,0),(0x378,10,255),(0x34c7,0x12,0xab)]:
        print(repr(run(*t)))
