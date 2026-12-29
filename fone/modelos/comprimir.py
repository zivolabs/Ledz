# SPDX-License-Identifier: GPL-2.0-only
# Encolhe os modelos 3D para dentro do ledz.exe. Antes, com o Blender como módulo do Python:
#   cd fone/modelos && python pecas.py 32 && python comprimir.py
import json,base64,zlib,gzip,os,numpy as np
s=open('pc.js').read();h,b=s.split('window.PC.data=');D=json.loads(h.strip()[len('window.PC='):].rstrip(';\n '));raw=zlib.decompress(base64.b64decode(b.strip().strip(';').strip('"')))
def planes(a,w):  # diferença para o anterior, em zigue-zague, e um plano por byte
    d=np.diff(a.astype(np.int64),prepend=0);lim=1<<(8*w);d=(d+lim//2)%lim-lim//2
    z=((d<<1)^(d>>63))%lim
    return b''.join(((z>>(8*k))&255).astype(np.uint8).tobytes() for k in range(w-1,-1,-1))
o=b''
for p in D['parts']:
    n,t,f=p['n'],p['t'],p['off']
    P=np.frombuffer(raw,'<i2',n*3,f[0]).reshape(-1,3);N=np.frombuffer(raw,'i1',n*3,f[1]).reshape(-1,3)
    A=np.frombuffer(raw,'u1',n,f[2]);M=np.frombuffer(raw,'u1',n,f[3]);T=np.frombuffer(raw,'<u4',t,f[4])
    for k in range(3):o+=planes(P[:,k],2)
    for k in range(3):o+=planes(N[:,k],1)
    o+=planes(A,1)+planes(M,1)+planes(T,3)
OUT=os.path.join('..','pronto');os.makedirs(OUT,exist_ok=True)
for p in D['parts']:del p['off']
def curto(v):return [curto(x) for x in v] if isinstance(v,list) else {k:curto(x) for k,x in v.items()} if isinstance(v,dict) else round(v,5) if isinstance(v,float) else v
def grava(n,b):
    with open(os.path.join(OUT,n+'.gz'),'wb') as f:f.write(gzip.compress(b,9,mtime=0))
grava('pc.js',('window.PC='+json.dumps(curto(D),separators=(',',':'),ensure_ascii=False)+';').encode('utf-8'));grava('pc.bin',o)
