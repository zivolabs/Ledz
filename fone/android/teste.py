# SPDX-License-Identifier: GPL-2.0-only
# Experimenta a aplicação num Android emulado, com um ledz de mentira a responder no PC.
# Para o emulador, o PC é 10.0.2.2.
import base64,gzip,struct,hashlib,hmac,http.server,json,os,subprocess,sys,threading,time
AQUI=os.path.dirname(os.path.abspath(__file__));PRONTO=os.path.join(AQUI,'..','pronto')
K='0123456789abcdef0123456789abcdef';larga=False;pedidos=[]
ESTADO={"lights":{"all":"wave;0078FF;19002D;100;3"},"off":False,"has":["pc","kb"],"favs":["wave"],"ok":True,"status":"","rule":None,"night":False,"pc":None,"mine":1,"cfg":{"cycle":0,"fps":30,"lock":0,"night":0,"from":23,"to":8},"lang":"pt","rev":"a-1","build":"b"}
INFO={"version":"teste","hw":{"gpu":"GeForce RTX 4070","placa":"ASUS TUF GAMING B650-PLUS","mem":2,"teclado":"Wooting 80HE"},"effects":[]}
F={'/':('fone.html.gz','text/html; charset=utf-8'),'/three.min.js':('three.min.js.gz','text/javascript'),'/pc.js':('pc.js.gz','text/javascript; charset=utf-8'),'/pc.bin':('pc.bin.gz','application/octet-stream'),'/fotos.js':('fotos.js.gz','text/javascript; charset=utf-8'),'/letra.woff2':('letra.woff2.gz','font/woff2'),'/icone.png':('icone.png.gz','image/png')}
class H(http.server.BaseHTTPRequestHandler):
    def log_message(self,*a):pass
    def manda(self,b,t='application/json',c=200):
        self.send_response(c);self.send_header('Content-Type',t);self.send_header('Content-Length',str(len(b)));self.end_headers();self.wfile.write(b)
    def do_GET(self):
        p,_,q=self.path.partition('?')
        if p=='/ola':pedidos.append('ola');return self.manda(hmac.new(K.encode(),q.encode(),hashlib.sha256).hexdigest().encode(),'text/plain')
        if p=='/' and larga:return self.manda(b"<script>location.href='ledz:esquecer'</script>",'text/html')
        if p=='/pc.bin' and q:o,n=map(int,q.split('-'));return self.manda(gzip.decompress(open(os.path.join(PRONTO,F[p][0]),'rb').read()[o:o+n]),F[p][1])
        if p in F:return self.manda(gzip.open(os.path.join(PRONTO,F[p][0])).read(),F[p][1])
        if self.headers.get('X-Ledz')!=K:return self.manda(b'','text/plain',401)
        pedidos.append(p)
        if p=='/api/wait':time.sleep(4)
        self.manda(json.dumps(INFO if p=='/api/info' else ESTADO).encode())
    def do_POST(self):
        b=self.rfile.read(int(self.headers.get('Content-Length',0))).decode();pedidos.append(self.path)
        if self.path=='/api/pc':ESTADO['pc']=b
        self.manda(json.dumps(ESTADO).encode())
def adb(*a):return subprocess.run(['adb',*a],capture_output=True,timeout=90)
def espera(f,s):
    fim=time.time()+s
    while time.time()<fim:
        if f():return True
        time.sleep(.5)
    return False
falhas=0
def ok(n,v):
    global falhas;falhas+=not v;print('ok   ' if v else 'FALHA',n,flush=True)
def foto(n):
    # Também no registo, em pequeno, para se ver sem baixar nada.
    from PIL import Image
    import io
    b=adb('exec-out','screencap','-p').stdout;open(n+'.png','wb').write(b)
    i=Image.open(io.BytesIO(b)).convert('RGB');i.thumbnail((400,800));o=io.BytesIO();i.save(o,'JPEG',quality=60);print('FOTO',n,base64.b64encode(o.getvalue()).decode(),flush=True)
def com_ligacao(a,texto):
    # O mesmo que WithLink, em src/Phone.cs.
    e=a.rfind(b'PK\5\6');d=struct.unpack_from('<I',a,e+16)[0];n=struct.unpack_from('<Q',a,d-24)[0];x=struct.pack('<QI',4+len(texto),0x7a64656c)+texto;m=struct.pack('<Q',n+len(x))
    return a[:d-n-8]+m+a[d-n:d-24]+x+m+a[d-16:e+16]+struct.pack('<I',d+len(x))+a[e+20:]
abre=lambda ip,k=K:adb('shell','am','start','-W','-a','android.intent.action.VIEW','-d','ledz://%s:47810/%s'%(ip,k),'com.zivolabs.ledz')
def servidor():
    s=http.server.ThreadingHTTPServer(('0.0.0.0',47810),H);threading.Thread(target=s.serve_forever,daemon=True).start();return s
# Num Android acabado de criar, os Serviços do Google Play atualizam-se e o sistema fecha com eles as
# aplicações que usam as letras deles (motivo DEPENDENCY DIED): calha a meio do teste e não é da aplicação.
print(adb('shell','pm disable-user --user 0 com.google.android.gms').stdout.decode().strip());time.sleep(3)
s=servidor()
r=adb('install','-r',os.path.join(PRONTO,'ledz.apk'));ok('instala',b'Success' in r.stdout);print((r.stdout+r.stderr).decode()[-300:])
adb('shell','cmd','locale','set-app-locales','com.zivolabs.ledz','--locales','pt-BR');adb('logcat','-c');adb('shell','am','start','-W','-n','com.zivolabs.ledz/.Principal');time.sleep(3);ok('sem código, só pergunta e não entra',not pedidos);foto('1-sem-codigo')
a=com_ligacao(open(os.path.join(PRONTO,'ledz.apk'),'rb').read(),('10.0.2.2/'+K).encode());open('com.apk','wb').write(a);adb('uninstall','com.zivolabs.ledz');r=adb('install','com.apk');ok('instala a que vem do PC',b'Success' in r.stdout);adb('shell','cmd','locale','set-app-locales','com.zivolabs.ledz','--locales','pt-BR')
inicio=lambda:(adb('shell','am','force-stop','com.zivolabs.ledz'),pedidos.clear(),adb('shell','am','start','-W','-n','com.zivolabs.ledz/.Principal'))
inicio();ok('um código só: instalou e já está ligada',espera(lambda:'/api/state' in pedidos,60))
larga=True;inicio();time.sleep(12);larga=False;inicio();time.sleep(15);ok('desligar o telefone fica desligado',not any(p.startswith('/api') for p in pedidos));pedidos.clear()
abre('10.0.2.2');ok('abre ligada pelo botão da página',espera(lambda:'/api/state' in pedidos,60));time.sleep(25);foto('2-ligada')
naFrente=lambda:b'com.zivolabs.ledz' in b''.join(l for l in adb('shell','dumpsys','activity','activities').stdout.split(b'\n') if b'ResumedActivity' in l)
volta=lambda:(adb('shell','input','keyevent','BACK'),time.sleep(2),naFrente())[-1]
ok('voltar sai dos menus antes de sair da aplicação',[volta(),volta(),volta()]==[True,True,False])
pedidos.clear();adb('shell','am','force-stop','com.zivolabs.ledz');adb('shell','am','start','-W','-n','com.zivolabs.ledz/.Principal');ok('abre outra vez sem ler o código',espera(lambda:'/api/info' in pedidos,60))
# O Android fecha o processo que desenha a página: a aplicação tem de se recompor. E repetir a troca a meio do carregamento.
time.sleep(8);adb('root');adb('wait-for-device');time.sleep(2);pedidos.clear();quem=lambda n:adb('shell','pidof '+n).stdout.split()
desenho=lambda:[x for x in adb('shell','ps -A -o PID,NAME').stdout.split(b'\n') if b'webview:sandboxed' in x]
app,antes=quem('com.zivolabs.ledz'),desenho();[adb('shell','kill -9 '+x.split()[0].decode()) for x in antes]
a=espera(lambda:'/api/info' in pedidos,40);b=quem('com.zivolabs.ledz');ok('o 3D caiu: a aplicação fica aberta e volta a ligar',bool(antes) and a and naFrente() and app==b);print('    ',antes,desenho(),app,b)
bem=0
for i in range(4):
    inicio();espera(lambda:'/api/info' in pedidos,40);pedidos.clear();abre('10.0.2.2');bem+=espera(lambda:'/api/info' in pedidos,40) and naFrente()
ok('código lido a meio do carregamento, 4 vezes',bem==4);time.sleep(3)
pedidos.clear();t=time.time();abre('10.0.2.99');achou=espera(lambda:'/api/info' in pedidos,60);ok('endereço mudou: encontra o PC na rede',achou);print('     %.0f s'%(time.time()-t),pedidos[:6])
if not achou:print(adb('shell','ip','-4','addr').stdout.decode());foto('nao-achou')
time.sleep(12);s.shutdown();s.server_close();time.sleep(35);foto('3-sem-pc');pedidos.clear();s=servidor()
ok('o PC voltou: liga sozinha, sem tocar em nada',espera(lambda:any(p.startswith('/api') for p in pedidos),60))
l=adb('logcat','-d').stdout.decode(errors='replace');mau=[x for x in l.split('\n') if ('AndroidRuntime' in x and ' E ' in x) or ('chromium' in x and 'Uncaught' in x)];ok('sem erros na aplicação',not mau);print('\n'.join(mau[:15]))
if falhas:print(adb('shell','dumpsys activity exit-info com.zivolabs.ledz').stdout.decode()[:3000]);print('\n'.join('REG '+x[:220] for x in l.split('\n') if any(k in x for k in ('ledz','ActivityManager: Process','crash','DEBUG','lowmemory','Renderer','WebViewFactory')))[-14000:])
sys.exit(1 if falhas else 0)
