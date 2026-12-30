# SPDX-License-Identifier: GPL-2.0-only
# Monta a página do telefone. Só é preciso correr depois de mudar src/Effects.cs ou algo em fone/:
#   python3 fone/gerar.py
# Lê os efeitos de src/Effects.cs, passa-os para JavaScript e grava em fone/pronto os arquivos
# comprimidos que o build.ps1 põe dentro do ledz.exe.
import re,json,gzip,os
AQUI=os.path.dirname(os.path.abspath(__file__));PRONTO=os.path.join(AQUI,'pronto');os.makedirs(PRONTO,exist_ok=True)
le=lambda n:open(os.path.join(AQUI,n),encoding='utf-8').read()
s=open(os.path.join(AQUI,'..','src','Effects.cs'),encoding='utf-8').read()
consts={'Basic':'Básicos','Motion':'Movimento','Ambient':'Ambiente','LiveCat':'Ao vivo','bg':'Cor de fundo','second':'Segunda cor'}
S=r'"([^"]*)"'
fx={}
for l in s[s.index('All = new[]'):s.index('foreach (EffectInfo e in All)')].split('\n'):
    m=re.search(r'E\("(\w+)", "([^"]+)", (\w+), "([^"]+)", (\w+)\)',l)
    if m: fx[m[1]]=dict(id=m[1],name=m[2],cat=consts[m[3]],desc=m[4],fn=m[5],speed=1,anim=1); continue
    if 'Id = "' in l:
        g=lambda k:(re.search(k+' = "([^"]*)"',l) or [0,None])[1]
        d=dict(id=g('Id'),name=g('Name'),desc=g('Description'),cat=consts[re.search(r'Category = (\w+)',l)[1]],fn=re.search(r'Fn = (\w+)',l)[1])
        if 'UsesColor' in l:d['color']=1
        if 'UsesSpeed' in l:d['speed']=1
        if 'Animated' in l:d['anim']=1
        c=re.search(r'Color2Label = ("[^"]*"|\w+)',l)
        if c:d['c2']=c[1].strip('"') if '"' in c[1] else consts[c[1]]
        p=re.search(r'Prepare = (\w+)',l)
        if p:d['prep']=p[1]
        fx[d['id']]=d
for i,col,c2,fl in re.findall(r'Set\("(\w+)", (\w+), ("[^"]*"|\w+), Flip\.(\w+)\)',s):
    if c2!='null': fx[i]['c2']=c2.strip('"') if '"' in c2 else consts[c2]
    if col=='true':fx[i]['color']=1
    if fl!='None':fx[i]['flip']=fl
for i,fl in re.findall(r'byId\["(\w+)"\]\.Flip = Flip\.(\w+)',s):fx[i]['flip']=fl
for i,p in re.findall(r'byId\["(\w+)"\]\.Prepare = (\w+)',s):fx[i]['prep']=p
def conv(b):
    b=re.sub(r'Hsv\(f\.T \* f\.Sp / 10\.0, out f.*?\)',r'Hsv(f.T*f.Sp/10); f.P[0]=r; f.P[1]=g; f.P[2]=b',b)
    b=re.sub(r'Hsv\(f\.T \* f\.Sp \* 0\.03, out.*?\)','Hsv(f.T*f.Sp*0.03); f.P[2]=r; f.P[3]=g; f.P[4]=b',b)
    b=b.replace('double cr, cg, cb;','').replace('Hsv(f.P[4 * j + 3], out cr, out cg, out cb);','const R=r,G=g,B=b; Hsv(f.P[4*j+3]); const cr=r,cg=g,cb=b; r=R; g=G; b=B;')
    b=b.replace(', out r, out g, out b','').replace('ref f','f')
    b=b.replace('(j / 3 + 0.5)','((j/3|0) + 0.5)')
    b=b.replace('(int)Math.Floor(','Math.Floor(').replace('(int)(','INT(')
    b=re.sub(r'\(int\)(f\.P\[[^\]]+\]|\w+)',r'INT(\1)',b)
    b=b.replace('(double)','').replace('(float)','')
    b=re.sub(r'const (int|double) ','const ',b); b=re.sub(r'\b(int|double|bool) (?=\w)','let ',b)
    b=re.sub(r'Math\.([A-Z])(?=[a-z])',lambda m:'Math.'+m[1].lower(),b)
    return b.replace('Live.AudioOn','false').replace('Live.ScreenOn','false')
out=[];
for m in re.finditer(r'static (void|double) (\w+)\(ref Frame f(, double x, double y, int i, out[^)]*|, double x)?\)',s):
    i=s.index('{',m.end()-1);d=0;j=i
    while 1:
        d+=(s[j]=='{')-(s[j]=='}'); j+=1
        if d==0:break
    a='f' if not m[3] else 'f,x' if m[3]==', double x' else 'f,x,y,i'
    body='\n'.join(re.sub(r'^        ','',l) for l in conv(s[i:j]).split('\n'))
    out.append('function %s(%s) %s'%(m[2],a,body))
assert len(fx)==66,len(fx)
js='\n'.join(out)+'\nconst EFFECTS=['+',\n'.join('{'+','.join(('%s:%s'%(k,v if k in('fn','prep') else json.dumps(v,ensure_ascii=False))) for k,v in e.items())+'}' for e in fx.values())+'];\n'
t=le('pagina.html').replace('/*FX*/',js).replace('/*EN*/',json.dumps(json.loads(le('ingles.json')),ensure_ascii=False,separators=(',',':')))
# Nada de fora da rede de casa: a letra vai junto, e as três partes também.
t=re.sub(r'<link rel="stylesheet"[^>]*>','<link rel="icon" href="icone.png"><link rel="apple-touch-icon" href="icone.png"><meta name="mobile-web-app-capable" content="yes"><meta name="apple-mobile-web-app-capable" content="yes"><meta name="apple-mobile-web-app-status-bar-style" content="black"><meta name="apple-mobile-web-app-title" content="ledz"><meta name="theme-color" content="#0f0f10">',t)
t=re.sub(r'<meta name="claude:search"[^>]*>\n','',t).replace('<title>ledz no telefone</title>','<title>ledz</title>')
t=t.replace('<style>','<style>\n@font-face{font-family:Barlow;src:url(letra.woff2);font-weight:500}',1)
t=t.replace('<script src="fotos.js"></script>','<script>window.LEDZ_FONE=1</script>')
def grava(n,b):
    with open(os.path.join(PRONTO,n+'.gz'),'wb') as f:f.write(gzip.compress(b,9,mtime=0))
grava('fone.html',t.encode('utf-8'))
grava('fotos.js',le('fotos.js').encode('utf-8'))   # só vem quando se abre Meu PC
grava('three.min.js',le('three.min.js').encode('utf-8'))
for n in ('letra.woff2','icone.png'):grava(n,open(os.path.join(AQUI,n),'rb').read())
print({n:os.path.getsize(os.path.join(PRONTO,n)) for n in sorted(os.listdir(PRONTO))})
