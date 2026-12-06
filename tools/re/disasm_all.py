import os
import struct,capstone,sys
d=open(os.environ.get("VDC_EXE", "VDC_E.EXE"),'rb').read()
hdr=struct.unpack_from('<14H',d); img=d[0x4fa0:]
segs=set()
for i in range(hdr[3]):
    o,s=struct.unpack_from('<HH',d,hdr[12]+4*i)
    segs.add(struct.unpack_from('<H',img,s*16+o)[0])
segs=sorted(s for s in segs if s*16<len(img))
print(len(segs),[hex(s) for s in segs])
md=capstone.Cs(capstone.CS_ARCH_X86,capstone.CS_MODE_16); md.skipdata=True
import pickle
allins={}
for k,s in enumerate(segs):
    end=segs[k+1]*16 if k+1<len(segs) else len(img)
    if s>=0x4935: break
    ins=[(i.address,i.mnemonic,i.op_str,i.bytes.hex()) for i in md.disasm(img[s*16:end],0)]
    allins[s]=ins
pickle.dump(allins,open('ins.pkl','wb'))
for s,ins in allins.items():
    for j,(a,m,o,b) in enumerate(ins):
        if m in('in','out','insb','outsb') or (m=='int' and o in('0x14','0x1a','0x15')):
            print(f'{s:04x}:{a:04x} {m} {o}')
