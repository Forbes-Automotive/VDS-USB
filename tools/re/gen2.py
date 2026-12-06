import os
import time, pickle, re, multiprocessing as mp
def work(off):
    import emu
    emu.newmu()
    res=[]; err=0
    for a in range(256):
        for b in range(256):
            try: res.append(emu.run(off,a,b))
            except Exception as e:
                res.append('EXC:'+str(e)); err+=1
    return off,res,err
if __name__=='__main__':
    tab={}
    for line in open(os.path.join(os.path.dirname(os.path.abspath(__file__)),'formula_table.txt')):
        m=re.match(r'type 0x(\w+) -> 134a:(\w+)',line); tab[int(m[1],16)]=int(m[2],16)
    offs=sorted(set(tab.values()))
    gt={}
    with mp.Pool(6,maxtasksperchild=1) as p:
        for off,res,err in p.imap_unordered(work,offs):
            gt[off]=res; print(hex(off),err,repr(res[100*256+70]),flush=True)
    pickle.dump((tab,gt),open('gt.pkl','wb'))
