import pickle,sys
allins=pickle.load(open('ins.pkl','rb'))
s=int(sys.argv[1],16); a0=int(sys.argv[2],16); a1=int(sys.argv[3],16)
for a,m,o,b in allins[s]:
    if a0<=a<a1: print(f'{s:04x}:{a:04x}  {m} {o}')
