# SPDX-License-Identifier: GPL-2.0-only
# Encolhe os modelos 3D para dentro do ledz.exe. Antes, com o Blender como módulo do Python:
#   cd fone/modelos && python pecas.py 32 && python comprimir.py
import json,base64,zlib,gzip,os,numpy as np
s=open('pc.js').read();h,b=s.split('window.PC.data=');D=json.loads(h.strip()[len('window.PC='):].rstrip(';\n '));raw=zlib.decompress(base64.b64decode(b.strip().strip(';').strip('"')))
# Se só algumas peças foram refeitas (pecas.py 32 id,id), as outras vêm do que já está em fone/pronto.
velho=os.path.join('..','pronto','pc.js.gz')
if os.path.exists(velho):
    V=json.loads(gzip.open(velho).read().decode('utf-8')[len('window.PC='):-1]);R=gzip.open(velho.replace('.js','.bin')).read();pos=0;novas={p['id']:p for p in D['parts']};junto=[]
    def coluna(n,w):
        global pos
        z=np.zeros(n,np.int64)
        for k in range(w):z=(z<<8)|np.frombuffer(R,np.uint8,n,pos);pos+=n
        return np.cumsum((z>>1)^-(z&1))
    assert [m['n'] for m in V['mats']]==[m['n'] for m in D['mats']][:len(V['mats'])],'os materiais novos entram no fim'
    for p in sorted(V['parts'],key=lambda p:p.get('b',0)):      # pela ordem em que estão no arquivo
        n,t=p['n'],p['t'];c=[coluna(n,2) for _ in range(3)],[coluna(n,1) for _ in range(3)],coluna(n,1),coluna(n,1),coluna(t,3)
        if p['id'] in novas:junto.append(novas.pop(p['id']));continue
        p['off']=[]
        for a,tipo in((np.stack(c[0],1),'<i2'),(np.stack(c[1],1),'i1'),(c[2],'u1'),(c[3],'u1'),(c[4],'<u4')):
            b=a.astype(tipo).tobytes();raw+=b'\0'*(-len(raw)%4);p['off'].append(len(raw));raw+=b
        junto.append(p)
    ordem=[p['id'] for p in V['parts']];junto.sort(key=lambda p:ordem.index(p['id']));D['parts']=junto+list(novas.values())
def planes(a,w):  # diferença para o anterior, em zigue-zague, e um plano por byte
    d=np.diff(a.astype(np.int64),prepend=0);lim=1<<(8*w);d=(d+lim//2)%lim-lim//2
    z=((d<<1)^(d>>63))%lim
    return b''.join(((z>>(8*k))&255).astype(np.uint8).tobytes() for k in range(w-1,-1,-1))
# As peças pequenas vão juntas; cada caixa, placa e teclado tem o seu bocado, que o telefone só pede se o usar.
bocados=[b''];SEPARA=('case','gpu','board','kb')
for p in D['parts']:
    p['b']=0
    if p['kind'] in SEPARA:p['b']=len(bocados);bocados.append(b'')
for p in D['parts']:
    o=b''
    n,t,f=p['n'],p['t'],p['off']
    P=np.frombuffer(raw,'<i2',n*3,f[0]).reshape(-1,3);N=np.frombuffer(raw,'i1',n*3,f[1]).reshape(-1,3)
    A=np.frombuffer(raw,'u1',n,f[2]);M=np.frombuffer(raw,'u1',n,f[3]);T=np.frombuffer(raw,'<u4',t,f[4])
    for k in range(3):o+=planes(P[:,k],2)
    for k in range(3):o+=planes(N[:,k],1)
    p['at']=len(bocados[p['b']]);bocados[p['b']]+=o+planes(A,1)+planes(M,1)+planes(T,3)
OUT=os.path.join('..','pronto');os.makedirs(OUT,exist_ok=True)
for p in D['parts']:del p['off']
def curto(v):return [curto(x) for x in v] if isinstance(v,list) else {k:curto(x) for k,x in v.items()} if isinstance(v,dict) else round(v,5) if isinstance(v,float) else v
def grava(n,b):
    with open(os.path.join(OUT,n+'.gz'),'wb') as f:f.write(gzip.compress(b,9,mtime=0))
z=[gzip.compress(b,9,mtime=0) for b in bocados];D['b']=[];pos=0
for b in z:D['b'].append([pos,len(b)]);pos+=len(b)
with open(os.path.join(OUT,'pc.bin.gz'),'wb') as f:f.write(b''.join(z))
grava('pc.js',('window.PC='+json.dumps(curto(D),separators=(',',':'),ensure_ascii=False)+';').encode('utf-8'))
