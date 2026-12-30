# Modela o PC, o teclado e o mouse, e calcula no Cycles a luz que cada grupo de LEDs joga em cada vértice.
# Coordenadas: x direita, y cima, z para quem olha (o Blender recebe x, -z, y).
import bpy,bmesh,math,random,sys,json,base64,zlib,os
import numpy as np
from mathutils import Vector,Matrix
SPP=int(sys.argv[1]) if len(sys.argv)>1 else 16
SO=set(sys.argv[2].split(',')) if len(sys.argv)>2 else None      # só estas peças; comprimir.py junta-as às que já existem
random.seed(4)
bpy.ops.wm.read_factory_settings(use_empty=True)
B=lambda p:Vector((p[0],-p[2],p[1]))
MATS={} ; META=[]
def mat(n,col,rough,metal,tex=None):
    m=bpy.data.materials.new(n);m.use_nodes=True
    b=next((x for x in m.node_tree.nodes if x.type=='BSDF_PRINCIPLED'),None)
    a=[max(.03,c) for c in col]
    b.inputs['Base Color'].default_value=(*a,1);b.inputs['Roughness'].default_value=.8;b.inputs['Metallic'].default_value=0
    MATS[n]=m;META.append(dict(n=n,c=col,r=rough,m=metal))
g=lambda v,t=0:(v,v,v+t)
for a in [('shell',g(.030,.002),.42,.55),('wall',g(.030,.002),.62,.3),('pcb',g(.022,.003),.55,.1),('sink',g(.075,.004),.34,.85),('alu',g(.36,.01),.3,.95),
 ('black',g(.014),.5,.1),('rubber',g(.02),.85,0),('gloss',g(.012,.002),.09,.2),('gpu',g(.055,.004),.38,.7),('plate',g(.13,.006),.32,.9),('cable',g(.05,.004),.7,0),('cable2',g(.30,.01),.7,0),
 ('gold',(.55,.38,.14),.3,1),('silk',g(.55),.7,0),('kbody',g(.06,.004),.4,.75),('cap',g(.028,.002),.58,0),('mouse',g(.022,.002),.42,0),('mat',g(.028,.002),.95,0),('desk',g(.045,.002),.3,0),('room',g(.075,.004),.95,0),('fin',g(.05),.45,.8),('hole',g(.17),.9,0),('hs',g(.034,.002),.36,.6),('brush',g(.30,.005),.30,.95),('hs2',g(.012),.3,.3),('hs3',g(.055,.002),.35,.5),('print',g(.075),.7,0),('silk2',g(.20),.45,.5),('white',g(.85),.5,0),('wood',(.30,.16,.075),.55,0),('titan',g(.10,.003),.34,.9),('cinza',g(.17,.004),.45,.5)]: mat(*a)
objs=[];LAY=[]
def add(bm,m,smooth=True,col=objs):
    me=bpy.data.meshes.new(m);bm.normal_update();bm.to_mesh(me);bm.free();me.materials.append(MATS[m])
    o=bpy.data.objects.new(m,me);bpy.context.collection.objects.link(o);col.append(o)
    for p in me.polygons:p.use_smooth=smooth
    return o
def cuts(bm,lo,hi,step):
    for ax in range(3):
        n=int((hi[ax]-lo[ax])/step)
        for i in range(1,n+1):
            v=[0,0,0];v[ax]=lo[ax]+(hi[ax]-lo[ax])*i/(n+1);no=[0,0,0];no[ax]=1
            bmesh.ops.bisect_plane(bm,geom=bm.verts[:]+bm.edges[:]+bm.faces[:],plane_co=v,plane_no=no,dist=1e-5)
def box(m,x0,x1,y0,y1,z0,z1,bev=.02,step=0,seg=2,rot=None,col=objs):
    bm=bmesh.new();bmesh.ops.create_cube(bm,size=1)
    c=B(((x0+x1)/2,(y0+y1)/2,(z0+z1)/2));s=(x1-x0,z1-z0,y1-y0)
    for v in bm.verts:v.co=Vector((v.co.x*s[0],v.co.y*s[1],v.co.z*s[2]))
    b=min(bev,min(s)*.45)
    if b>0:bmesh.ops.bevel(bm,geom=bm.edges[:],offset=b,segments=seg,profile=.5,affect='EDGES')
    if step:cuts(bm,[-a/2 for a in s],[a/2 for a in s],step)
    if rot is not None:bmesh.ops.transform(bm,matrix=rot,verts=bm.verts)
    bmesh.ops.translate(bm,vec=c,verts=bm.verts);return add(bm,m,col=col)
# eixo: 'x','y','z' no sistema da cena
AX={'y':Matrix(),'z':Matrix.Rotation(math.pi/2,4,'X'),'x':Matrix.Rotation(math.pi/2,4,'Y')}
def cyl(m,x,y,z,r,h,ax='z',n=32,bev=.012,r2=None,col=objs):
    bm=bmesh.new();bmesh.ops.create_cone(bm,cap_ends=True,segments=n,radius1=r,radius2=r2 if r2 is not None else r,depth=h)
    if bev:bmesh.ops.bevel(bm,geom=[e for e in bm.edges if len(e.link_faces)==2 and any(len(f.verts)>4 for f in e.link_faces)],offset=bev,segments=2,profile=.5,affect='EDGES')
    bmesh.ops.transform(bm,matrix=Matrix.Translation(B((x,y,z)))@AX[ax],verts=bm.verts);return add(bm,m,col=col)
def tube(m,pts,r,res=18,n=8):
    cu=bpy.data.curves.new('t','CURVE');cu.dimensions='3D';cu.bevel_depth=r;cu.bevel_resolution=max(0,n//4-1);cu.resolution_u=res//max(1,len(pts)-1)+1
    s=cu.splines.new('NURBS');s.points.add(len(pts)-1);s.use_endpoint_u=True;s.order_u=4
    for p,q in zip(s.points,pts):p.co=(*B(q),1)
    o=bpy.data.objects.new('t',cu);bpy.context.collection.objects.link(o)
    dg=bpy.context.evaluated_depsgraph_get();me=bpy.data.meshes.new_from_object(o.evaluated_get(dg));bpy.data.objects.remove(o)
    bm=bmesh.new();bm.from_mesh(me);bmesh.ops.remove_doubles(bm,verts=bm.verts,dist=1e-5);bmesh.ops.recalc_face_normals(bm,faces=bm.faces);return add(bm,m)
TZ=-.5;S=.11
FR=[];LED=[];EM=[];KEYS=[]
R3={'z':Matrix.Rotation(math.pi/2,4,'X'),'y':Matrix(),'x':Matrix.Rotation(math.pi/2,4,'Y'),'-y':Matrix.Rotation(math.pi,4,'X')}
def fm(x,y,z,ax,roll=0):return Matrix.Translation(B((x,y,z)))@R3[ax]@Matrix.Rotation(roll,4,'Z')
def toS(v):return [round(v.x,4),round(v.z,4),round(-v.y,4)]
def led(slot,part,pts,emit=True,e=None,g=1):      # pts no Blender
    c=sum((Vector(p) for p in pts),Vector())/4;s=toS(c)
    if e is None:e=[(s[0]+2.3)/4.6,1-s[1]/4.9]
    LED.append(dict(s=slot,p=part,q=[toS(Vector(p)) for p in pts],e=[round(v,3) for v in e],g=g))
    if emit:
        bm=bmesh.new();bm.faces.new([bm.verts.new(p) for p in pts]);me=bpy.data.meshes.new('e');bm.to_mesh(me);bm.free();o=bpy.data.objects.new('e',me);bpy.context.collection.objects.link(o);EM.append((slot,o))
def text(m,s,x,y,z,size,ax='z',roll=0,shear=0,sx=1,ex=0):
    cu=bpy.data.curves.new('t','FONT');cu.body=s;cu.size=size;cu.shear=shear;cu.align_x='CENTER';cu.align_y='CENTER';cu.resolution_u=3;cu.extrude=ex
    o=bpy.data.objects.new('t',cu);bpy.context.collection.objects.link(o);me=bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get()));bpy.data.objects.remove(o)
    bm=bmesh.new();bm.from_mesh(me);bmesh.ops.transform(bm,matrix=fm(x,y,z,ax,roll)@Matrix.Diagonal((sx,1,1,1)),verts=bm.verts);return add(bm,m,False)
def poly(m,pts,z0,z1,bev=.008,step=0,M=None):      # prisma: pts (x,y) virados para quem olha, z0..z1
    bm=bmesh.new();a=[bm.verts.new((p[0],p[1],z0)) for p in pts];b=[bm.verts.new((p[0],p[1],z1)) for p in pts];n=len(pts)
    bm.faces.new(a);bm.faces.new(b)
    for i in range(n):bm.faces.new((a[i],a[(i+1)%n],b[(i+1)%n],b[i]))
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces)
    if bev:bmesh.ops.bevel(bm,geom=bm.edges[:],offset=bev,segments=1,profile=.5,affect='EDGES')
    if step:
        lo=[min(v.co[i] for v in bm.verts) for i in range(3)];hi=[max(v.co[i] for v in bm.verts) for i in range(3)];cuts(bm,lo,hi,step)
    bmesh.ops.transform(bm,matrix=M if M is not None else fm(0,0,0,'z'),verts=bm.verts);return add(bm,m)
def line(m,x0,y0,x1,y1,w,z):                       # risco fino impresso
    d=math.hypot(x1-x0,y1-y0);nx,ny=-(y1-y0)/d*w/2,(x1-x0)/d*w/2;bm=bmesh.new()
    bm.faces.new([bm.verts.new(B((a,b,z))) for a,b in((x0-nx,y0-ny),(x1-nx,y1-ny),(x1+nx,y1+ny),(x0+nx,y0+ny))]);add(bm,m,False)
def quad(m,p,z):
    bm=bmesh.new();bm.faces.new([bm.verts.new(B((a,b,z))) for a,b in p]);add(bm,m,False)
def dup(o,mats):                                   # copia barata para furos e grelhas
    pass
def grid(m,cells):                                 # muitos retângulos numa malha só: (centro, u, v)
    bm=bmesh.new()
    for c,u,v in cells:
        c,u,v=B(c),B(u),B(v);bm.faces.new([bm.verts.new(q) for q in(c-u-v,c+u-v,c+u+v,c-u+v)])
    add(bm,m,False)
# ================================================================ biblioteca: cada peça é modelada e guardada sozinha
SRC=open('base.py').read()
def region(a,b):
    i=SRC.index(a);return SRC[i:SRC.index(b,i)]
exec(region('# ---------------------------------------------------------------- ventoinha com','# ---------------------------------------------------------------- caixa MSI'))
exec(region('def plan(m','plan(\'shell\''))
exec(region('def bundle(n,rows','for k in range(3):'))
fan_ang=fan
AX0,AY0,AZ0=-2.16,4.45,-.43          # canto de cima da placa-mãe: referência de placa, vídeo, cooler e memória
SX,SY=-.86,3.68;zf=-.41
OUTP=[];BLOB=[];OFF=0;sc=bpy.context.scene;sc.render.engine='CYCLES';sc.cycles.device='CPU';sc.cycles.samples=SPP;sc.cycles.use_denoising=False
W=bpy.data.worlds.new('w');sc.world=W;W.light_settings.distance=1.1
def part(id,name,kind,make,origin=(0,0,0),boxes=(),**extra):
    global OFF
    if SO and id not in SO:return
    objs.clear();LED.clear();EM.clear();FR.clear();KEYS.clear();random.seed(4)
    make()
    for o in bpy.data.objects:o.select_set(False)
    for _,o in EM:bpy.data.objects.remove(o)
    for o in objs:o.select_set(True)
    bpy.context.view_layer.objects.active=objs[0]
    if len(objs)>1:bpy.ops.object.join()
    O=bpy.context.view_layer.objects.active;bm=bmesh.new();bm.from_mesh(O.data);bmesh.ops.triangulate(bm,faces=[f for f in bm.faces if len(f.verts)>4])
    bmesh.ops.split_edges(bm,edges=[e for e in bm.edges if len(e.link_faces)==2 and e.calc_face_angle(0)>math.radians(50)]);bm.to_mesh(O.data);bm.free()
    me=O.data;N=len(me.vertices);ca=me.color_attributes.new('L','FLOAT_COLOR','POINT');me.color_attributes.active_color=ca
    bpy.ops.object.bake(type='AO',target='VERTEX_COLORS')
    a=np.empty(N*4,np.float32);me.color_attributes['L'].data.foreach_get('color',a);ao=a.reshape(-1,4)[:,0].copy()
    ed=np.empty(len(me.edges)*2,np.int32);me.edges.foreach_get('vertices',ed);ed=ed.reshape(-1,2);deg=np.bincount(ed.ravel(),minlength=N)
    s=np.bincount(ed[:,0],ao[ed[:,1]],N)+np.bincount(ed[:,1],ao[ed[:,0]],N);ao=np.where(deg>0,.5*ao+.5*s/np.maximum(deg,1),ao)
    me.calc_loop_triangles();P=np.empty(N*3,np.float32);me.vertices.foreach_get('co',P);P=P.reshape(-1,3)[:,[0,2,1]]*np.array([1,1,-1],np.float32)-np.array(origin,np.float32)
    Q=np.empty(N*3,np.float32);me.vertices.foreach_get('normal',Q);Q=Q.reshape(-1,3)[:,[0,2,1]]*np.array([1,1,-1],np.float32)
    T=np.empty(len(me.loop_triangles)*3,np.int32);me.loop_triangles.foreach_get('vertices',T);mi=np.empty(len(me.loop_triangles),np.int32);me.loop_triangles.foreach_get('material_index',mi)
    names=[m.name for m in me.materials];ids=[m['n'] for m in META];vm=np.zeros(N,np.uint8);vm[T]=np.repeat(np.array([ids.index(n) for n in names])[mi],3)
    assert abs(P).max()<8
    ln=np.linalg.norm(Q,axis=1);print(id,N,len(T)//3,'normais ruins',int((ln<.5).sum()),flush=True)
    pad=lambda a:a.tobytes()+b'\0'*(-len(a.tobytes())%4)
    bl=[pad(np.round(P/8*32767).astype('<i2')),pad((np.clip(Q,-1,1)*127).astype(np.int8)),pad((np.clip(ao,0,1)*255).astype(np.uint8)),pad(vm),pad(T.astype('<u4'))];off=[]
    for b in bl:off.append(OFF);BLOB.append(b);OFF+=len(b)
    ox,oy,oz=origin;sh=lambda p:[round(p[0]-ox,4),round(p[1]-oy,4),round(p[2]-oz,4)]
    leds=[dict(s=l['s'],q=[sh(p) for p in l['q']],g=l['g'],**({'e':l['e']} if l['p']=='kb' else {})) for l in LED]
    fans=[dict(p=sh(toS(Matrix(f['m']).translation)),k=f['k'],**({'a':f['a']} if 'a' in f else {})) for f in FR if f['k']=='gpu']
    OUTP.append(dict(id=id,name=name,kind=kind,n=N,t=len(T),off=off,leds=leds,fans=fans,keys=[[round(k[0]-ox,4),round(k[1]-oz,4)]+k[2:] for k in KEYS],boxes=[sh(b[:3])+sh(b[3:]) for b in boxes],**extra))
    bpy.data.objects.remove(O)
G=globals()
AN=(AX0,AY0,AZ0)
# ---------------------------------------------------------------- ventoinhas (centro na origem, viradas para +z)
part('angular','Linha em ângulo','fan',lambda:fan_ang(0,0,0,'z',0),glow=.0045)
def frame(M,bore=.555):
    n=96;h=.25;bm=bmesh.new();rings=[]
    def sq(a,s,k):
        t=s/max(abs(math.cos(a)),abs(math.sin(a)));return(math.cos(a)*t,math.sin(a)*t,k)
    ci=lambda a,r,k:(math.cos(a)*r,math.sin(a)*r,k)
    for f in [lambda a:ci(a,bore,-h/2),lambda a:ci(a,bore-.015,0),lambda a:ci(a,bore,h/2-.01),lambda a:ci(a,bore+.01,h/2),lambda a:sq(a,.588,h/2),lambda a:sq(a,.598,h/2-.012),lambda a:sq(a,.598,h/2-.07),lambda a:sq(a,.58,h/2-.08),lambda a:sq(a,.58,-h/2+.08),lambda a:sq(a,.598,-h/2+.07),lambda a:sq(a,.592,-h/2)]:rings.append([bm.verts.new(f(i/n*2*math.pi)) for i in range(n)])
    for a in range(len(rings)):
        q,w=rings[a],rings[(a+1)%len(rings)]
        for i in range(n):bm.faces.new((q[i],q[(i+1)%n],w[(i+1)%n],w[i]))
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces);bmesh.ops.transform(bm,matrix=M,verts=bm.verts);add(bm,'black')
    for i in range(4):
        q=M@Matrix.Rotation(i*math.pi/2,4,'Z')
        bm=bmesh.new();bmesh.ops.create_circle(bm,cap_ends=True,segments=18,radius=.045);bmesh.ops.transform(bm,matrix=q@Matrix.Translation((.52,.52,h/2+.003)),verts=bm.verts);add(bm,'rubber')
        bm=bmesh.new();bmesh.ops.create_circle(bm,cap_ends=True,segments=14,radius=.026);bmesh.ops.transform(bm,matrix=q@Matrix.Translation((.52,.52,h/2+.006)),verts=bm.verts);add(bm,'sink')
        bm=bmesh.new();bmesh.ops.create_cube(bm,size=1);bmesh.ops.transform(bm,matrix=q@Matrix.Rotation(.5,4,'Z')@Matrix.Translation((.35,0,-h/2+.02))@Matrix.Diagonal((.42,.03,.03,1)),verts=bm.verts);add(bm,'black')
def ringled(M,r,w,z,s,n=40,g=1):
    for i in range(n):
        a,b=i/n*6.28318,(i+1)/n*6.28318;led(s,'pc',[M@Vector((math.cos(t)*q,math.sin(t)*q,z)) for q,t in((r-w,a),(r+w,a),(r+w,b),(r-w,b))],g=g)
M0=fm(0,0,0,'z')
part('anel','Anel de luz','fan',lambda:(frame(M0,.52),ringled(M0,.548,.018,.13,0)),glow=.016)
part('centro','Centro iluminado','fan',lambda:(frame(M0),ringled(M0,.185,.03,.092,0,24)),glow=.022,core=1)
def quadled(M,s,a=.572,w=.014,z=.128,n=12):
    for k in range(4):
        q=M@Matrix.Rotation(k*math.pi/2,4,'Z')
        for i in range(n):
            x0,x1=-a+2*a*i/n,-a+2*a*(i+1)/n;led(s,'pc',[q@Vector(p) for p in((x0,a-w,z),(x1,a-w,z),(x1,a+w,z),(x0,a+w,z))])
part('quadro','Moldura de luz','fan',lambda:(frame(M0,.535),quadled(M0,0)),glow=.012)
part('duplo','Dois anéis','fan',lambda:(frame(M0,.52),ringled(M0,.548,.014,.13,0),ringled(M0,.185,.022,.092,0,24)),glow=.018,core=1)
part('fino','Anel interior','fan',lambda:(frame(M0),ringled(M0,.50,.010,.10,0)),glow=.014)
part('simples','Sem luz','fan',lambda:frame(M0),glow=0)
# ---------------------------------------------------------------- caixas. Ventoinhas: [x,y,z,eixo,giro]
def pano():
    exec(region("plan('shell',OUT,YB",'# ventoinhas\n'),dict(G,**{'OUT':[(-2.3,1.45),(1.55,1.45),(2.3,.72),(2.3,-.85),(1.78,-1.45),(-2.3,-1.45)],'YB':.36,'YT':4.84}))
h=round(math.pi/2,5)
part('pano','MSI MAG PANO 100R PZ','case',pano,anchor=AN,marca=1,dual=1,H=4.92,exact=1,size=[-2.32,2.3,.02,4.92,-1.46,1.46],glass=[[-2.3,1.45,1.55,1.45,.36,4.84],[1.55,1.45,2.3,.72,.36,4.84],[2.3,.72,2.3,-.85,.36,4.84]],
 mounts=dict(side=[[1.5,y,-.41,'z',h] for y in(3.72,2.52,1.32)],bottom=[[-1.52+i*1.2,.525,.47,'y',0] for i in range(3)],top=[[-1.3+i*1.2,4.70,.62,'-y',0] for i in range(3)],rear=[[-2.12,3.78,.62,'x',0]]),
 boxes=[(-2.3,.36,-.54,2.0,4.84,-.5),(-2.32,.36,-1.45,-2.26,4.84,1.45),(-2.3,4.84,-1.45,2.3,4.92,1.45),(-2.3,.31,-1.45,2.3,.38,1.45)])
def lattice(x,y0,y1,z0,z1,m='black',p=.075,w=.012,ax='x'):
    n=int((z1-z0)/p);k=int((y1-y0)/p)
    for i in range(n+1):
        z=z0+(z1-z0)*i/n;box(m,x-.006,x+.006,y0,y1,z-w,z+w,0,.35) if ax=='x' else 0
    for i in range(k+1):
        y=y0+(y1-y0)*i/k;box(m,x-.005,x+.005,y-w,y+w,z0,z1,0,.35)
def traseira(rx,yt,ay,az,H):
    sqh=lambda y,z,s=.015:((rx,y,z),(0,0,s),(0,s,0))
    ns=7 if H>4.2 else 4
    grid('hole',[sqh(ay-1.47-k*.203+j*.042,az+.2+i*.042) for k in range(ns) for i in range(26) for j in range(2)]+[sqh(yt-.12-j*.042,az+.3+i*.042) for i in range(30) for j in range(4)])
    for k in range(ns):box('black',rx,rx+.008,ay-1.56-k*.203,ay-1.545-k*.203,az+.15,az+1.35,0)
def gcase(D,H,W,front,shroud,dual,feet=.14):
    x0,x1=-D/2,D/2;z0,z1=-W/2,W/2;yb=feet;yt=feet+H;tz=-.5 if dual else z0+.30
    box('shell',x0,x1,yb,yb+.06,z0,z1,.02,S);box('shell',x0,x1,yt-.06,yt,z0,z1,.02,S)
    box('wall',x0+.02,x1-(.02 if dual else .36),yb+.06,yt-.06,tz-.04,tz,0,S)
    box('shell',x0,x0+.05,yb+.05,yt-.05,z0+.01,z1-.01,.008,S);box('shell',x0,x1,yb+.05,yt-.05,z0,z0+.04,.008,.3)
    for x in(x0+.5,x1-.5):
        for z in(z0+.22,z1-.22):box('rubber',x-.34,x+.34,.0,yb,z-.12,z+.12,.02)
    box('black',x0+.35,x1-.35,yt-.002,yt+.006,z0+.3,z1-.3,.004,.2)
    px=int((D-.8)/.055);pz=int((W-.7)/.055);grid('fin',[((x0+.4+i*.055,yt+.009,z0+.35+j*.055),(.019,0,0),(0,0,-.019)) for i in range(px) for j in range(pz)])
    ay=yt-.62 if H>4.2 else yt-.52;az=tz+.07;ax=x0+.14;rx=x0+.053                                  # traseira
    traseira(rx,yt,ay,az,H)
    cx=ax+2.52
    if cx+.4<x1-.4:
        for i in range(3 if H>4.2 else 2):box('black',cx,cx+.30,ay-.75-i*.9,ay-.1-i*.9,tz+.001,tz+.012,.02,.15)
    if shroud:
        sx=x1-.45;box('shell',x0+.05,sx,yb+.06,yb+shroud,tz,z1-.05,.015,S)
        grid('black',[((x0+.5+i*.06,yb+shroud+.004,tz+.35+j*.06),(.02,0,0),(0,0,-.02)) for i in range(int((sx-x0-1.0)/.06)) for j in range(16)])
        for i in range(14):box('black',x0+.45+i*.05,x0+.47+i*.05,yb+.35,yb+shroud-.3,z1-.052,z1-.047,0)
    else:grid('black',[((x0+.5+i*.06,yb+.064,tz+.35+j*.06),(.02,0,0),(0,0,-.02)) for i in range(int((D-1.0)/.06)) for j in range(22)])
    for y in(yb+.06,yt-.10):box('gloss',x0+.03,x1-.02,y,y+.04,z1-.012,z1-.002,.002,.2)              # borda do vidro lateral
    if front in('mesh','wood'):
        box('shell',x1-.06,x1,yb+.05,yt-.05,z0,z0+.10,.015,.2);box('shell',x1-.06,x1,yb+.05,yt-.05,z1-.10,z1,.015,.2)
        box('shell',x1-.40,x1-.36,yb+.05,yt-.05,z1-.06,z1-.01,.005,.2);lattice(x1-.03,yb+.07,yt-.07,z0+.10,z1-.10)
    if front=='wood':
        n=15
        for i in range(n):
            z=z0+.13+(W-.26)*i/(n-1);box('wood',x1-.03,x1+.07,yb+.10,yt-.10,z-.028,z+.028,.012,.12)
        box('shell',x1-.03,x1+.075,yt-.11,yt-.04,z0+.05,z1-.05,.012,.2);box('shell',x1-.03,x1+.075,yb+.04,yb+.11,z0+.05,z1-.05,.012,.2)
    if front=='solid':
        box('shell',x1-.05,x1+.05,yb+.02,yt-.02,z0+.02,z1-.02,.03,.15);box('black',x1+.047,x1+.052,yb+.25,yt-.25,z1-.30,z1-.27,.002,.2)
        for k in(-1,1):
            z=z0+.02 if k<0 else z1-.02
            for i in range(int((H-.8)/.13)):box('black',x1-.03,x1+.03,yb+.4+i*.13,yb+.46+i*.13,z-.004,z+.004,.002)
    if front=='slats':
        box('black',x1-.05,x1-.03,yb+.05,yt-.05,z0+.05,z1-.05,.004,.2);n=int((H-.3)/.17)
        for i in range(n):y=yb+.15+(H-.3)*i/(n-1);box('shell',x1-.03,x1+.06,y-.045,y+.045,z0+.04,z1-.04,.015,.15)
        for z in(z0+.04,z1-.04):box('shell',x1-.05,x1+.02,yb+.05,yt-.05,z-.03,z+.03,.01,.2)
    if front in('glass','frontfans'):
        for y in(yb+.06,yt-.10):box('gloss',x1-.012,x1-.002,y,y+.04,z0+.03,z1-.02,.002,.2)
        box('shell',x1-.05,x1,yb+.05,yt-.05,z0,z0+(.55 if dual else .12),.01,.2)
        if front=='frontfans':
            box('shell',x1-.05,x1,yb+.05,yt-.05,z1-.10,z1,.01,.2);box('shell',x1-.40,x1-.36,yb+.05,yt-.05,z1-.06,z1-.01,.005,.2)
    if dual:
        for y in(yb+.2,yt-.27):box('shell',x1-1.36,x1-.12,y,y+.06,tz,tz+.06,.01,.15)
    for i in range(4):cyl('gloss' if i else 'sink',x1-.2-i*.17,yt+.006,z1-.17,.05 if not i else .03,.014,'y',20,.003)
def addcase(id,name,D,H,W,front,shroud,dual,nf,mais=None,vz=None):   # mais: detalhes próprios; vz: onde começa o vidro da frente
    x0,x1=-D/2,D/2;z0,z1=-W/2,W/2;yb=.14;yt=yb+H;tz=-.5 if dual else z0+.30;an=(x0+.14,yt-.62 if H>4.2 else yt-.52,tz+.07);zc=tz+.07+.78 if not dual else .55
    m=dict(rear=[[x0+.18,an[1]-.66,an[2]+1.0,'x',0]]);nt=3 if D>4 else 2
    m['top']=[[-(nt-1)*.6+i*1.2-.05,yt-.2,min(zc,z1-.66),'-y',0] for i in range(nt)]
    if dual:m['side']=[[x1-.75 if not mais else x1-.68,yt-.86-i*1.2,tz+(.09 if not mais else .035),'z',h] for i in range(3)];m['bottom']=[[x0+.78+i*1.2,yb+.19,.45,'y',0] for i in range(3)]
    else:m['front']=[[x1-.20,yt-.74-i*1.22,0.02,'x',h] for i in range(nf)]
    gl=[[x0+.02,z1-.004,x1-.01,z1-.004,yb+.06,yt-.06]]
    if front in('glass','frontfans'):gl.append([x1-.004,z1-.01,x1-.004,vz if vz is not None else z0+(.55 if dual else .12),yb+.06,yt-.06])
    bx=[(x0,yb,tz-.04,x1-.36,yt,tz),(x0,yb,z0,x0+.05,yt,z1),(x0,yt-.06,z0,x1,yt,z1),(x0,yb,z0,x1,yb+.06,z1)]
    if shroud:bx.append((x0,yb,tz,x1-.45,yb+shroud,z1-.05))
    part(id,name,'case',lambda:(gcase(D,H,W,front,shroud,dual),mais and mais(x0,x1,yb,yt,z0,z1)),anchor=an,dual=int(dual),H=yt,size=[x0,x1,0,yt,z0,z1],glass=gl,mounts=m,boxes=bx,small=int(H<4.2),**({'marca':1} if mais else {}))
addcase('aquario','Aquário',4.55,4.6,2.85,'glass',0,True,0)
addcase('malha','Frente de malha',4.55,4.75,2.25,'mesh',1.0,False,3)
addcase('vidro','Frente de vidro',4.45,4.75,2.2,'frontfans',1.0,False,3)
addcase('madeira','Frente de madeira',4.45,4.75,2.15,'wood',1.0,False,3)
addcase('compacta','Compacta',3.95,3.95,2.1,'mesh',.92,False,2)
addcase('grande','Aquário grande',5.0,5.2,2.95,'glass',0,True,0)
addcase('frisos','Frente com frisos',4.5,4.75,2.2,'slats',1.0,False,3)
addcase('fechada','Frente fechada',4.45,4.75,2.15,'solid',1.0,False,3)
addcase('cubo','Compacta de vidro',3.95,3.95,2.1,'frontfans',.92,False,2)
# ---------------------------------------------------------------- caixas de marca. Medidas em pesquisa.md
def furada(m,o,u,v,nu,nv,k=.62,tri=True):           # chapa com furos a sério: a luz de dentro passa. o = canto; u, v = lados
    bm=bmesh.new();o,u,v=Vector(o),Vector(u),Vector(v);du,dv=u/nu,v/nv;e=(1-k)/2
    for i in range(nu):
        for j in range(nv):
            c=o+du*i+dv*j;w=lambda a,b:bm.verts.new(B(c+du*a+dv*b));q=[w(0,0),w(1,0),w(1,1),w(0,1)]
            if tri:
                up=(i+j)%2;t=[w(e,e),w(1-e,e),w(.5,1-e)] if up else [w(e,1-e),w(.5,e),w(1-e,1-e)]
                fs=[(q[0],q[1],t[1],t[0]),(q[1],q[2],t[2],t[1]),(q[2],q[3],t[2]),(q[3],q[0],t[0],t[2])] if up else [(q[0],q[1],t[1]),(q[1],q[2],t[2],t[1]),(q[2],q[3],t[0],t[2]),(q[3],q[0],t[1],t[0])]
            else:
                t=[w(e,e),w(1-e,e),w(1-e,1-e),w(e,1-e)];fs=[(q[a],q[(a+1)%4],t[(a+1)%4],t[a]) for a in range(4)]
            for f in fs:bm.faces.new(f)
    bmesh.ops.remove_doubles(bm,verts=bm.verts,dist=1e-5);add(bm,m,False)
def fio(p,q,w,n=24,g=.7):                           # linha de luz: p e q na cena, w = meia largura
    p,q,w=Vector(p),Vector(q),Vector(w);d=(q-p)/n
    for i in range(n):a,b=p+d*i,p+d*(i+1);led(0,'pc',[B(a-w),B(b-w),B(b+w),B(a+w)],g=g)
def o11(x0,x1,yb,yt,z0,z1):
    box('shell',x1-.07,x1+.002,yb+.05,yt-.05,z0,-.53,.012,.2)
    for y,h in((yt-.075,.012),(yb+.075,.012)):
        fio((x0+.10,y,z1+.003),(x1-.02,y,z1+.003),(0,h,0));fio((x1+.003,y,z1-.02),(x1+.003,y,-.50),(0,h,0),14)
    for i in range(3):box('brush',x1+.001,x1+.006,yb+.35+i*1.35,yb+1.5+i*1.35,-.93,-.92,.002)
def c4000(x0,x1,yb,yt,z0,z1):
    X=x1+.03;a,b=z0+.16,z1-.16;c,d=yb+.30,yt-.30
    for q in((yb+.02,c,z0+.01,z1-.01),(d,yt-.02,z0+.01,z1-.01),(c,d,z0+.01,a),(c,d,b,z1-.01)):box('shell',x1-.05,X,q[0],q[1],q[2],q[3],.012,.2)
    furada('shell',(X-.004,c,b),(0,0,a-b),(0,d-c,0),14,28);furada('black',(X-.05,c,a),(0,0,b-a),(0,d-c,0),14,28)
    box('shell',x1-.40,x1-.36,yb+.05,yt-.05,z1-.06,z1-.01,.005,.2)
addcase('o11evo','Lian Li O11 Dynamic EVO RGB',4.78,4.57,2.90,'glass',0,True,0,o11,-.53)
addcase('c4000d','Corsair 4000D Airflow',4.53,4.52,2.30,'',1.0,False,3,c4000)
HD,HW,HY,HK=4.15,2.87,4.35,.98                      # NZXT H6: canto a 45 graus, do lado das ventoinhas
def h6():
    x0,x1,z0,z1,yb,yt=-HD/2,HD/2,-HW/2,HW/2,.14,HY;PL=[(x0,z1),(x1,z1),(x1,z0+HK),(x1-HK,z0),(x0,z0)];tz=-.5
    plan('shell',PL,yb,yb+.07,1,.012,S);plan('shell',PL,yt-.07,yt,1,.012,S)
    box('wall',x0+.02,.80,yb+.06,yt-.06,tz-.04,tz,0,S);box('wall',.78,.82,yb+.06,yt-.06,z0+.02,tz,0,S)
    box('shell',x0,x0+.05,yb+.05,yt-.05,z0+.01,z1-.01,.008,S);box('shell',x0,x1-HK,yb+.05,yt-.05,z0,z0+.04,.008,.3)
    for x,z in((x0+.45,z0+.25),(x0+.45,z1-.25),(x1-.62,z1-.25),(x1-1.45,z0+.25)):box('rubber',x-.30,x+.30,.0,yb,z-.13,z+.13,.02)
    furada('shell',(x1-.01,yb+.07,z0+HK-.01),(-HK+.02,0,-HK+.02),(0,HY-.28,0),15,44,.60,False)
    for x,z in((x1-.03,z0+HK-.02),(x1-HK,z0+.03)):box('shell',x-.03,x+.03,yb+.05,yt-.05,z-.03,z+.03,.008,.2)
    grid('fin',[((x0+.35+i*.055,yt+.009,z0+.95+j*.055),(.019,0,0),(0,0,-.019)) for i in range(62) for j in range(29)])
    grid('black',[((x0+.5+i*.06,yb+.074,tz+.35+j*.06),(.02,0,0),(0,0,-.02)) for i in range(50) for j in range(22)])
    traseira(x0+.053,yt,yt-.62,tz+.07,HY-.14)
    for y in(yb+.07,yt-.11):box('gloss',x0+.03,x1-.02,y,y+.04,z1-.012,z1-.002,.002,.2);box('gloss',x1-.012,x1-.002,y,y+.04,z0+HK+.02,z1-.02,.002,.2)
    for i in range(3):box('black',.86,.90,1.0+i*1.1,1.5+i*1.1,tz-.30,tz-.06,.01)
    for i in range(4):cyl('gloss' if i else 'sink',x1+.001,yb+.035,z1-.25-i*.17,.024 if i else .03,.008,'x',16,.002)
q=(HD/2-HK/2-.17,-HW/2+HK/2+.17)
part('h6flow','NZXT H6 Flow','case',h6,marca=1,anchor=(-HD/2+.14,HY-.62,-.43),dual=1,H=HY,size=[-HD/2,HD/2,0,HY,-HW/2,HW/2],glass=[[-HD/2+.02,HW/2-.004,HD/2-.01,HW/2-.004,.21,HY-.07],[HD/2-.004,HW/2-.01,HD/2-.004,-HW/2+HK+.02,.21,HY-.07]],
 mounts=dict(side=[[q[0],3.46-i*1.2,q[1],'d',0] for i in range(3)],bottom=[[-.75+i*1.25,.35,.45,'y',0] for i in range(2)],top=[[-1.25+i*1.2,HY-.21,.55,'-y',0] for i in range(3)],rear=[[-HD/2+.18,HY-1.28,.57,'x',0]]),
 boxes=[(-HD/2,.14,-.54,.80,HY,-.5),(-HD/2,.14,-HW/2,-HD/2+.05,HY,HW/2),(-HD/2,HY-.07,-HW/2,HD/2,HY,HW/2),(-HD/2,.14,-HW/2,HD/2,.21,HW/2)],small=0)
# ---------------------------------------------------------------- placas-mãe
def aorus():exec(region('X0,X1,Y0,Y1=-2.16','# ---------------------------------------------------------------- cooler neutro'),dict(G))or cab24()
def cab24():exec(region('bundle(12,2','# ---------------------------------------------------------------- mesa'),dict(G))
part('aorus','ATX, capa larga','board',aorus,AN,[(-2.19,3.1,-.41,-1.5,4.3,.0)],exact=1)
def gboard(hh):
    X0,X1,Y1=-2.16,.28,4.45;Y0=Y1-hh;poly('pcb',[(X0,Y0),(X1,Y0),(X1,Y1),(X0,Y1)],-.43,zf,.004,.07)
    for i in range(50):
        x=random.uniform(X0+.06,X1-.3);y=random.uniform(Y0+.2,Y1-.2);line('print',x,y,x+.10,y,.005,zf+.0015);line('print',x+.10,y,x+.16,y-.06,.005,zf+.0015)
    poly('hs',[(-2.19,3.12),(-1.82,3.12),(-1.82,4.45),(-2.19,4.45)],zf,zf+.44,.02,.09);poly('gpu',[(-1.80,3.12),(-1.54,3.12),(-1.54,4.10),(-1.64,4.20),(-1.80,4.20)],zf,zf+.32,.02,.08)
    for i in range(8):box('black',-1.79,-1.545,3.2+i*.115,3.225+i*.115,zf+.3,zf+.325,.002)
    for i in range(5):quad('hs3',[(-2.17,3.5+i*.09),(-1.84,3.72+i*.09),(-1.84,3.75+i*.09),(-2.17,3.53+i*.09)],zf+.4415)
    box('gpu',-1.36,-.40,4.20,4.43,zf,zf+.26,.02,.08)
    for i in range(12):box('black',-1.30+i*.074,-1.28+i*.074,4.205,4.425,zf+.25,zf+.264,.002)
    box('black',SX-.34,SX+.34,SY-.40,SY+.40,zf,zf+.03,.01);box('alu',SX-.25,SX+.25,SY-.30,SY+.30,zf+.03,zf+.07,.02)
    for a in(-1,1):
        for b in(-1,1):cyl('alu',SX+a*.27,SY+b*.40,zf+.04,.034,.05,'z',16,.006)
    for i in range(4):box('black',-.332+i*.1,-.268+i*.1,3.06,4.40,zf,zf+.07,.006,.12)
    for i in range(10):cyl('alu',-1.45,3.2+i*.085,zf+.03,.02,.07,'z',10,.003)
    for x,y in((.18,4.33),(.21,4.22),(.16,4.12)):cyl('alu',x,y,zf+.05,.03,.1,'z',16,.006)
    box('black',.17,.30,3.42,3.95,zf,zf+.13,.01,.1);box('sink',.2,.31,3.20,3.31,zf,zf+.08,.01)
    box('alu',-1.62,-.62,2.905,2.985,zf,zf+.115,.01,.1);box('black',-1.58,-.66,2.94,2.952,zf+.114,zf+.117,0);box('black',-.62,-.50,2.90,2.99,zf,zf+.10,.01)
    top=2.78;bot=Y0+.62
    box('gpu',-1.66,-.46,top-.24,top,zf,zf+.10,.012,.08);box('hs',-.40,.24,max(bot-.1,Y0+.3),top,zf,zf+.12,.03,.08)
    for i in range(6):quad('hs3',[(-.36+i*.05,top-.05),(-.34+i*.05,top-.05),(-.12+i*.05,top-.45),(-.14+i*.05,top-.45)],zf+.1212)
    if hh>2.7:
        for y in(2.36,1.62):box('black',-1.60,-.48,y-.035,y+.035,zf,zf+.11,.008,.1)
        box('gpu',-1.66,-.46,1.76,2.24,zf,zf+.10,.012,.08)
    else:box('black',-1.60,-.48,2.24,2.31,zf,zf+.11,.008,.1)
    for i in range(16):box('black',-1.75+i*.12,-1.68+i*.12,Y0+.03,Y0+.08,zf,zf+.06,.004)
    for x,y in((-2.06,2.93),(-2.08,Y0+.08),(.2,Y0+.2)):cyl('alu',x,y,zf+.01,.035,.03,'z',16,.006)
    for i in range(80):
        x,y=random.uniform(X0+.05,X1-.05),random.uniform(Y0+.04,Y1-.3);w,q=random.choice([(.03,.015),(.015,.03),(.05,.05),(.02,.012)]);box(random.choice(['black','black','sink','alu']),x-w/2,x+w/2,y-q/2,y+q/2,zf,zf+random.uniform(.01,.03),0)
    cab24()
part('atx','ATX','board',lambda:gboard(3.05),AN,[(-2.19,3.12,-.41,-1.54,4.3,.0)])
part('matx','Micro-ATX','board',lambda:gboard(2.44),AN,[(-2.19,3.12,-.41,-1.54,4.3,.0)],small=1)
# ---------------------------------------------------------------- memória e coolers
def ram(lit):
    x=-.30;box('gpu' if lit else 'hs',x-.036,x+.036,3.08,4.38,zf+.08,zf+.40,.012,.09)
    if lit:
        for i in range(12):a=3.12+i*.102;led(0,'pc',[B(p) for p in((x-.026,a,zf+.408),(x+.026,a,zf+.408),(x+.026,a+.102,zf+.408),(x-.026,a+.102,zf+.408))],g=.8)
    else:box('sink',x-.022,x+.022,3.16,4.30,zf+.40,zf+.412,.004,.12)
part('ramrgb','Com luz','ram',lambda:ram(1),AN);part('ram','Sem luz','ram',lambda:ram(0),AN)
def pump(hose,lit,tela=0):
    box('black',SX-.34,SX+.34,SY-.34,SY+.34,zf+.07,zf+.13,.05);cyl('gpu',SX,SY,zf+.25,.34,.26,'z',56,.02);cyl('sink',SX,SY,zf+.375,.342,.02,'z',56,.006);cyl('gloss',SX,SY,zf+.39,.30,.02,'z',56,.006)
    if tela:
        box('gpu',SX-.33,SX+.33,SY-.33,SY+.33,zf+.38,zf+.47,.04);box('gloss',SX-.29,SX+.29,SY-.29,SY+.29,zf+.468,zf+.476,.004)
        for k in range(4):
            q=fm(SX,SY,zf+.478,'z')@Matrix.Rotation(k*math.pi/2,4,'Z')
            for i in range(6):a=.255;x0,x1=-a+2*a*i/6,-a+2*a*(i+1)/6;led(0,'pc',[q@Vector(p) for p in((x0,a-.012,0),(x1,a-.012,0),(x1,a+.012,0),(x0,a+.012,0))])
        ringled(fm(SX,SY,zf+.478,'z'),.15,.012,0,0,24,.7)
    elif lit:ringled(fm(SX,SY,zf+.40,'z'),.315,.014,.004,0,32,1)
    for d in(-.1,.1):
        cyl('black',SX+.36,SY+d,zf+.24,.065,.12,'x',20)
        side=[(-.1+d*.4,3.75+d,zf+.62),(.25+d*.6,3.62+d,zf+.62),(.55+d*.5,3.35+d,zf+.42),(.62+d*.5,3.1+d,zf+.05),(.64+d*.5,3.0+d,-.55)]
        up=[(-.05+d*.5,3.75+d,zf+.62),(.45+d,3.82+d,zf+.72),(.85+d,4.0+d*.4,zf+.8),(1.05+d,4.3,zf+.8+d*.6),(1.05+d,4.62,zf+.8+d*.6)]
        tube('rubber',[(SX+.4,SY+d,zf+.24),(SX+.7,SY+d,zf+.3)]+(side if hose=='side' else up),.056,60,14)
pb=[(SX-.34,SY-.34,zf,SX+.34,SY+.34,zf+.38)]
part('aio','Líquido (água)','cooler',lambda:pump('side',1),AN,pb,rad=1,up='aioup');part('aioup','Líquido, radiador em cima','cooler',lambda:pump('up',1),AN,pb,hidden=1)
part('tela','Líquido, tampa quadrada','cooler',lambda:pump('side',1,1),AN,pb,rad=1,up='telaup');part('telaup','','cooler',lambda:pump('up',1,1),AN,pb,hidden=1)
def rad(n):
    w=n*.6;box('black',-w-.12,w+.12,-.13,.13,-.6,.6,.02,.14);grid('sink',[((-w+.03+i*.03,-.1315,0),(.006,0,0),(0,0,.5)) for i in range(int(2*w/.03))])
part('rad3','','rad',lambda:rad(3),(0,0,0),[(-1.9,-.13,-.6,1.9,.13,.6)]);part('rad2','','rad',lambda:rad(2),(0,0,0),[(-1.3,-.13,-.6,1.3,.13,.6)])
def tower(luz=0):
    z0,z1=zf+.30,zf+1.42
    if luz:
        for a in(-1,1):
            for i in range(14):y=SY-.56+i*.08;x=SX-.03+a*.20;led(0,'pc',[B(p) for p in((x-.018,y,z1+.053),(x+.018,y,z1+.053),(x+.018,y+.08,z1+.053),(x-.018,y+.08,z1+.053))])
    for i in range(34):z=z0+i*(z1-z0)/34;box('sink',SX-.30,SX+.24,SY-.60,SY+.60,z,z+.007,0,.12)
    box('gpu',SX-.31,SX+.25,SY-.61,SY+.61,z1,z1+.05,.02,.09);box('alu',SX-.2,SX+.2,SY-.2,SY+.2,zf+.07,zf+.18,.01)
    for i in range(4):
        for a in(-1,1):cyl('gold',SX-.18+i*.11,SY+a*.45,(z0+zf+.2)/2+.5,.03,1.1,'z',14,.004);tube('gold',[(SX-.18+i*.11,SY+a*.45,z0),(SX-.18+i*.11,SY+a*.42,zf+.18),(SX-.18+i*.11,SY+a*.15,zf+.12)],.03,14,12)
part('torre','Torre de ar','cooler',tower,AN,[(SX-.3,SY-.6,zf+.3,SX+.24,SY+.6,zf+1.45)],air=[SX+.37,SY,zf+.86,'x',0])
part('torreluz','Torre de ar com luz','cooler',lambda:tower(1),AN,[(SX-.3,SY-.6,zf+.3,SX+.24,SY+.6,zf+1.45)],air=[SX+.37,SY,zf+.86,'x',0])
def dupla():
    tower();z0,z1=zf+.52,zf+1.42;a,b=SX-1.02,SX-.60
    for i in range(27):z=z0+i*(z1-z0)/27;box('sink',a,b,SY-.60,SY+.60,z,z+.007,0,.12)
    box('gpu',a-.01,b+.01,SY-.61,SY+.61,z1,z1+.05,.02,.09)
    box('black',b+.03,SX-.33,SY-.60,SY+.60,zf+.5,z1+.02,.03,.12)
    for i in range(3):
        for k in(-1,1):tube('gold',[(a+.1+i*.11,SY+k*.40,z0+.02),(a+.12+i*.11,SY+k*.36,zf+.34),(SX-.2,SY+k*.15,zf+.14)],.03,14,12)
part('dupla','Torre dupla','cooler',dupla,AN,[(SX-1.02,SY-.6,zf+.52,SX+.24,SY+.6,zf+1.45)],air=[SX+.37,SY,zf+.86,'x',0])
def low():
    cyl('sink',SX,SY,zf+.24,.42,.34,'z',56,.01)
    for i in range(48):a=i/48*6.28318;box('black',SX+math.cos(a)*.42-.004,SX+math.cos(a)*.42+.004,SY+math.sin(a)*.42-.004,SY+math.sin(a)*.42+.004,zf+.08,zf+.40,0)
    bm=bmesh.new();q=[[bm.verts.new((math.cos(j/48*6.28318)*r,math.sin(j/48*6.28318)*r,k)) for j in range(48)] for r,k in((.47,.0),(.47,.18),(.44,.18),(.43,.02))]
    for a in range(4):
        for j in range(48):bm.faces.new((q[a][j],q[a][(j+1)%48],q[(a+1)%4][(j+1)%48],q[(a+1)%4][j]))
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces);bmesh.ops.transform(bm,matrix=fm(SX,SY,zf+.42,'z'),verts=bm.verts);add(bm,'black')
    FR.append(dict(m=[list(r) for r in fm(SX,SY,zf+.52,'z')],k='gpu',s=-1))
part('baixo','Simples, de origem','cooler',low,AN,[(SX-.42,SY-.42,zf,SX+.42,SY+.42,zf+.5)],flat=1)
# ---------------------------------------------------------------- placas de vídeo
def gcables(x0,gt,gz1,n=3):
    for k in range(n):
        x=x0+k*.21;box('black',x-.09,x+.09,gt-.20,gt-.09,gz1-.2,gz1-.05,.008)
        bundle(4,2,[((x,gt-.145,gz1-.06),(1,0,0),(0,1,0)),((x+.01,gt-.13,gz1+.05),(1,0,0),(0,1,0)),((x+.06,gt+.06,gz1+.07),(1,0,0),(0,.4,.9)),((x+.16,gt+.16,gz1-.35),(1,0,0),(0,1,0)),((x*.4+.48,gt+.12,.2),(.8,.3,0),(0,1,0)),((.52+k*.09,gt+.05,-.53),(.5,.5,0),(0,1,0))],.04,'cable',.0175)
def merc():exec(region('G0,G1,gt,gb','# ligação de energia'),dict(G));gcables(.18,3.01,zf+1.60)
part('mercury','XFX Mercury RX 9070 XT','gpu',merc,AN,marca=1,boxes=[(-2.18,2.29,zf+.08,1.42,3.01,zf+1.55)],exact=1)
def ggpu(L,nf,metal=False,th=0):
    G0,G1=-2.18,-2.18+L;gt=3.0;th=th or(.52 if nf==3 else .42);gb=gt-th;gz0,gz1=zf+.08,zf+1.36;zc=(gz0+gz1)/2
    a='brush' if metal else 'gpu'
    if nf==1:return umagpu(L,G0,G1,gt,gb,gz0,gz1,zc)
    box(a,G0+.02,G1,gt-.035,gt,gz0,gz1,.012,.09)
    if metal:
        box('sink',G0+.05,G1-.03,gb+.03,gt-.04,gz0+.03,gz1-.05,.01,.12);box('brush',G0+.02,G1,gb,gb+.05,gz0,gz1,.015,.09);box('brush',G0+.02,G1,gb+.02,gt-.02,gz1-.05,gz1,.015,.09)
        box('brush',G1-.04,G1,gb,gt,gz0,gz1,.015,.09);box('black',G0+.9,G1-.75,gt-.001,gt+.004,gz0+.12,gz1-.12,.01,.1)
        for i in range(24):box('fin',G0+1.0+i*(L-1.85)/24,G0+1.015+i*(L-1.85)/24,gt+.003,gt+.012,gz0+.15,gz1-.15,.002)
    else:
        n=int((L-.3)/.021);box('black',G0+.10,G1-.08,gb+.2,gt-.05,gz0+.05,gz1-.09,.004,.13)
        grid('sink',[((G0+.12+(i+.5)*(L-.22)/n,gb+.2+(th-.25)/2,gz1-.078),(.0042,0,0),(0,(th-.27)/2,0)) for i in range(n)])
        box(a,G0+.01,G1,gb,gb+.20,gz0,gz1-.05,.03,.09,3)
        z=gz1-.055;s=.55 if nf==3 else .4                                       # lateral: faixa e moldura do nome
        poly(a,[(G0+.01,gb+.01),(G1,gb+.01),(G1,gb+.30),(G1-s,gb+.40),(G0+s+.9,gb+.40),(G0+s+.55,gb+.22),(G0+.01,gb+.22)],z,z+.055,.012,.08)
        for i in range(5):quad('hs3',[(G0+.5+i*.16,gt+.0012),(G0+.56+i*.16,gt+.0012),(G0+.56+i*.16,gt+.0012),(G0+.5+i*.16,gt+.0012)],0) if 0 else 0
        for i in range(9):box('black',G1-.75+i*.06,G1-.73+i*.06,gt-.001,gt+.003,gz0+.25,gz1-.25,.001)
        for i in range(30):
            q0=G0+s+.95;w=(L-2*s-.95)/30;x=q0+i*w;led(0,'pc',[B(p) for p in((x,gb+.055,z+.0565),(x+w,gb+.055,z+.0565),(x+w,gb+.085,z+.0565),(x,gb+.085,z+.0565))],g=.9)
    r=(L-.35)/nf
    pos=[G0+.25+r*(i+.5) for i in range(nf)] if not metal else [G0+.75,G1-.62]
    for i,x in enumerate(pos):
        cyl('black',x,gb-.003,zc-.02,.50,.01,'y',48,0);FR.append(dict(m=[list(q) for q in fm(x,gb+.03,zc-.02,'-y')],k='gpu',s=-1))
    box('alu',-2.27,-2.25,gb-.1,gt+.05,zf-.05,zf+1.18,.003,.2);gcables(G1-1.55 if nf==3 else G1-.85,gt,gz1,1 if nf==2 else 2)
def umagpu(L,G0,G1,gt,gb,gz0,gz1,zc):
    box('pcb',G0+.02,G1,gt-.035,gt,gz0,gz1-.1,.006,.09);box('sink',G0+.10,G1-.06,gb+.14,gt-.05,gz0+.05,gz1-.14,.01,.12)
    n=int((L-.3)/.03);grid('fin',[((G0+.14+i*.03,gb+.26,gz1-.138),(.006,0,0),(0,.09,0)) for i in range(n)])
    box('gpu',G0+.02,G1,gb,gb+.15,gz0,gz1-.05,.04,.09,3);z=gz1-.05;box('gpu',G0+.02,G1,gb,gb+.27,z-.03,z+.02,.02,.09)
    x=(G0+G1)/2+.05;cyl('black',x,gb-.003,zc-.02,.46,.01,'y',48,0);FR.append(dict(m=[list(q) for q in fm(x,gb+.03,zc-.02,'-y')],k='gpu',s=-1))
    box('alu',-2.27,-2.25,gb-.1,gt+.05,zf-.05,zf+1.18,.003,.2);gcables(G1-.3,gt,gz1,1)
def lab(L,nf,metal):
    G0,G1=-2.18,-2.18+L;gt=3.0;gb=gt-(.52 if nf==3 else .42);z=zf+1.36+.002
    if metal:return dict(c=[(G0+G1)/2-.5-AX0,(gb+gt)/2-AY0,z-AZ0],w=1.5,h=.17)
    s=.55 if nf==3 else .4;return dict(c=[(G0+s+.95+G1-s)/2-AX0,gb+.24-AY0,z-AZ0],w=L-2*s-1.0,h=.17)
for id,nm,L,nf,me_ in(('tri','3 ventoinhas',3.2,3,False),('duo','2 ventoinhas',2.45,2,False),('metal','Metal, 2 ventoinhas',3.0,2,True)):
    part(id,nm,'gpu',lambda L=L,nf=nf,me_=me_:ggpu(L,nf,me_),AN,[(-2.18,3.0-(.52 if nf==3 else .42),zf+.08,-2.18+L,3.0,zf+1.34)],label=lab(L,nf,me_))
part('grossa','3 ventoinhas, extra grossa','gpu',lambda:ggpu(3.35,3,False,.70),AN,[(-2.18,2.3,zf+.08,1.17,3.0,zf+1.34)],label=dict(c=[(-2.18+.55+.95+1.17-.55)/2-AX0,2.54-AY0,zf+1.362-AZ0],w=1.25,h=.17))
part('uma','1 ventoinha','gpu',lambda:ggpu(1.75,1),AN,[(-2.18,2.58,zf+.08,-.43,3.0,zf+1.30)],label=dict(c=[-1.30-AX0,2.72-AY0,zf+1.334-AZ0],w=1.3,h=.13))
# ---------------------------------------------------------------- placas de vídeo de marca
def chapa(m,x,z,a,b,r,y,d):                         # retângulo com furo redondo e parede; d<0: vista de cima, d>0: de baixo
    A=sorted([i/56*2*math.pi for i in range(56)]+[k%(2*math.pi) for t in(math.atan2(b,a),) for k in(t,math.pi-t,math.pi+t,-t)]);n=len(A);bm=bmesh.new();c=[(math.cos(t),math.sin(t)) for t in A]
    e=[min(a/max(1e-6,abs(p)),b/max(1e-6,abs(q))) for p,q in c]
    V=[[bm.verts.new(B((x+p*w(i),h,z+q*w(i)))) for i,(p,q) in enumerate(c)] for w,h in((lambda i:e[i],y),(lambda i:r,y),(lambda i:r,y+d))]
    for k in(0,1):
        for i in range(n):f=(V[k][i],V[k][(i+1)%n],V[k+1][(i+1)%n],V[k+1][i]);bm.faces.new(f if d>0 else f[::-1])
    add(bm,m)
def vent(x,y,z,a='-y'):
    FR.append(dict(m=[list(q) for q in fm(x,y,z,'-y')],k='gpu',s=-1,**({'a':a} if a!='-y' else {})))
def suporte(gb,gt,z1):box('alu',-2.27,-2.25,gb-.06,gt+.05,zf-.05,z1,.003,.2)
def etiqueta(x,y,z,w,h=.15):return dict(c=[x-AX0,y-AY0,z-AZ0],w=w,h=h)
def fe5090():
    G0,G1,gt,gb,a,b=-2.18,.86,3.0,2.60,zf+.08,zf+1.45;cx,zc,my=(G0+G1)/2,(a+b)/2,(gt+gb)/2
    arco=lambda t:.40+.62*abs(t)**1.7
    P=[-1+i/8 for i in range(17)];X=[(cx-arco(t),zc+t*(b-a-.06)/2) for t in P]+[(cx+arco(t),zc+t*(b-a-.06)/2) for t in P[::-1]]
    box('black',cx-.42,cx+.42,gb+.04,gt-.04,a+.05,b-.06,.01,.12)
    for i in range(62):
        x=G0+.09+i*(G1-G0-.18)/61
        if abs(x-cx)>.42:box('gpu',x-.007,x+.007,gb+.20,gt-.03,a+.05,b-.05,0,.2)
    for z in(a,b-.05):box('titan',G0,G1,gb,gt,z,z+.05,.02,.09)
    for x in(G0,G1-.05):box('titan',x,x+.05,gb,gt,a,b,.02,.09)
    plan('titan',X,gt-.05,gt+.002,1,.008,.12);plan('titan',X,gb-.002,gb+.05,1,.008,.12)
    I=[(cx+(p[0]-cx)*.86,zc+(p[1]-zc)*.90) for p in X];plan('gpu',I,gt-.01,gt+.008,1,.003,.12)
    for k in(-1,1):
        E=[Vector((cx+k*(arco(t)+.004),gt+.004,zc+t*(b-a-.10)/2)) for t in P]
        for p,q in zip(E,E[1:]):fio(p,q,(.008,0,0),1,.6)
        e=lambda y:cx+k*(.62+1.1*abs(y-my))
        poly('black',[(e(gb+.06),gb+.06),(e(my),my),(e(gt-.06),gt-.06),(cx+k*1.44,gt-.06),(cx+k*1.44,gb+.06)][::k],b-.004,b+.004,.002,.12)
        for i in range(17):x=cx+k*(.93+i*.03);box('titan',x-.005,x+.005,gb+.07,gt-.07,b+.003,b+.008,0)
        for y0,y1 in((gb+.06,my),(my,gt-.06)):fio((e(y0),y0,b+.007),(e(y1),y1,b+.007),(.010,0,0),4,.7)
        x=cx+k*.93;chapa('titan',x,zc,.57,.62,.53,gb+.001,.16);vent(x,gb+.10,zc)
    text('silk','RTX 5090',cx-.08,gt+.010,zc+.16,.14,'y');suporte(gb,gt,zf+1.18);gcables(cx+.44,gt,b,1)
part('fe5090','NVIDIA RTX 5090 Founders Edition','gpu',fe5090,AN,marca=1,boxes=[(-2.18,2.60,zf+.08,.86,3.0,zf+1.45)],label=etiqueta(-.72,2.80,zf+1.452,.95,.12))
def corpo(m,G0,G1,gb,gt,a,b,furos,back,ha=.24):      # carenagem com três aberturas, dissipador e chapa de trás
    n=len(furos);w=(G1-G0)/n;zc=(a+b-.05)/2;box('black',G0+.08,G1-.06,gb+ha,gt-.05,a+.05,b-.13,.004,.13)
    k=int((G1-G0-.3)/.023);grid('sink',[((G0+.12+(i+.5)*(G1-G0-.24)/k,(gb+ha+gt-.05)/2,b-.126),(.0045,0,0),(0,(gt-gb-ha-.07)/2,0)) for i in range(k)])
    for i,x in enumerate(furos):
        chapa(m,G0+w*(i+.5),zc,w/2,(b-a-.05)/2,.53,gb,.17);vent(G0+w*(i+.5),gb+.09,zc);cyl('black',G0+w*(i+.5),gb+.172,zc,.54,.004,'y',40,0)
    for z,h in((a,.03),(b-.08,.03)):box(m,G0,G1,gb,gb+ha,z,z+h,.012,.09)
    for x in(G0,G1-.03):box(m,x,x+.03,gb,gb+ha,a,b-.05,.012,.09)
    if back:box(back,G0+.02,G1,gt-.035,gt,a,b-.04,.012,.09)
def astral():
    G0,G1,gt,gb,a,b=-2.18,1.396,3.0,2.24,zf+.08,zf+1.573;zc=(a+b-.05)/2;fx=G1-.70
    corpo('gpu',G0,G1,gb,gt,a,b,(0,1,2),None)
    box('titan',G0+.02,fx-.66,gt-.035,gt,a,b-.04,.012,.09);chapa('titan',fx,zc,.66,(b-a-.04)/2,.53,gt,-.12);box('titan',fx+.655,G1,gt-.035,gt,a,b-.04,.008,.09)
    cyl('black',fx,gt-.13,zc,.54,.004,'y',40,0);vent(fx,gt-.06,zc,'y')
    z=b-.05
    poly('gpu',[(G0,gb),(G1,gb),(G1,gb+.34),(.62,gb+.34),(.44,gb+.24),(-1.30,gb+.24),(-1.48,gb+.34),(G0,gb+.34)],z-.01,z+.05,.012,.09)
    poly('cinza',[(G0,gt-.20),(-.30,gt-.20),(-.16,gt-.02),(G0,gt-.02)],z-.02,z+.045,.010,.09)
    poly('cinza',[(-.16,gt-.20),(G1,gt-.20),(G1,gt-.02),(-.02,gt-.02)],z-.02,z+.045,.010,.09)
    fio((G0+.06,gt-.215,z+.047),(-.32,gt-.215,z+.047),(0,.013,0),24,.9);fio((-.14,gt-.215,z+.047),(G1-.06,gt-.215,z+.047),(0,.013,0),20,.9)
    for i in range(3):
        x=G0+(i+.5)*(G1-G0)/3;bm=bmesh.new();q=[[bm.verts.new((math.cos(j/56*6.28318)*r,math.sin(j/56*6.28318)*r,h)) for j in range(56)] for r,h in((.572,0),(.558,.014),(.535,0))]
        for u in range(2):
            for j in range(56):bm.faces.new((q[u][j],q[u][(j+1)%56],q[u+1][(j+1)%56],q[u+1][j]))
        bmesh.ops.transform(bm,matrix=fm(x,gb-.002,zc,'-y'),verts=bm.verts);add(bm,'alu')
    for i in range(11):x=G0+.35+i*.11;poly('black',[(x,-(b-.25)),(x+.035,-(b-.25)),(x+.035-.22,-(a+.95)),(x-.22,-(a+.95))],gt-.001,gt+.003,0,0,Matrix())
    text('silk','ASTRAL',-.90,gt+.003,a+.42,.24,'y',0,.2,1.2);text('silk','RTX 5090',-.90,gt+.003,a+.20,.11,'y')
    suporte(gb,gt,zf+1.25);gcables(-.12,gt,b,1)
part('astral','ASUS ROG Astral RTX 5090','gpu',astral,AN,marca=1,boxes=[(-2.18,2.24,zf+.08,1.396,3.0,zf+1.53)],label=etiqueta(-.45,2.24+.12,zf+1.575,1.6))
def nitro():
    G0,G1,gt,gb,a,b=-2.18,1.13,3.0,2.34,zf+.08,zf+1.37;zc=(a+b-.05)/2;z=b-.05
    corpo('cinza',G0,G1,gb,gt,a,b,(0,1,2),None);xv=G1-1.02
    box('cinza',G0+.02,xv,gt-.035,gt,a,b-.04,.012,.09)                                # chapa de trás, aberta na ponta
    for q in((xv-.01,G1,a,a+.12),(xv-.01,G1,b-.16,b-.04),(G1-.10,G1,a,b-.04)):box('cinza',q[0],q[1],gt-.035,gt,q[2],q[3],.008,.12)
    furada('cinza',(xv-.01,gt-.012,b-.16),(.93,0,0),(0,0,-(b-a-.28)),8,8,.66)
    for i in range(30):x=xv+.02+i*.03;box('sink',x-.004,x+.004,gb+.25,gt-.05,a+.12,b-.16,0)
    poly('cinza',[(G0,gb),(G1,gb),(G1,gb+.30),(G0,gb+.30)],z-.01,z+.045,.014,.09);poly('gpu',[(G0,gb+.31),(G1,gb+.31),(G1,gb+.43),(G0,gb+.43)],z-.01,z+.040,.010,.09)
    fio((G0+.03,gb+.37,z+.043),(G1-.03,gb+.37,z+.043),(0,.030,0),60,.62)
    for k in range(9):x=G1-1.05+k*.11;poly('black',[(x,gb+.07),(x+.08,gb+.07),(x+.04,gb+.20)] if k%2 else [(x,gb+.20),(x+.04,gb+.07),(x+.08,gb+.20)],z+.043,z+.047,0)
    text('hs3','NITRO+',-.85,gt+.0015,zc,.34,'y',0,.15,1.2)
    suporte(gb,gt,zf+1.18)
part('nitro','Sapphire Nitro+ RX 9070 XT','gpu',nitro,AN,marca=1,boxes=[(-2.18,2.34,zf+.08,1.13,3.0,zf+1.33)],label=etiqueta(-1.05,2.34+.145,zf+1.367,1.9,.15))
# ---------------------------------------------------------------- teclados e mouse (centro do teclado na origem em x; z = borda de trás)
KG=dict(G);
def woot():
    s=region("U=.1905;KX,KZ",'MX,MZ=2.05');exec(s,KG)
part('wooting80','Compacto, com barra de luz','kb',woot,(-.55,0,2.255),w=3.48,d=1.42,exact=1)
U=.1905
exec(region('def cap(x,z','for j,row in enumerate(rows)').replace('KT+','.2385+'))
def gkb(rows,GL,kw,gap):
    nr=len(rows);kd=(nr+(.25 if gap else 0))*U;xa,xb=-kw*U/2-.07,kw*U/2+.07;za,zb=-.07,kd+.07
    plan('kbody',[(xa,zb),(xb,zb),(xb,za),(xa,za)],.05,.235,.985,.025,.09);box('black',xa+.04,xb-.04,.2352,.2385,za+.04,zb-.04,0,.09);box('alu',xa-.002,xb+.002,.14,.15,za-.002,zb+.002,.002,.3)
    for j,row in enumerate(rows):
        u=0;gl=GL[j].split(' ');k=0;jr=j if gap else j+1
        for w in row:
            if w<0:u-=w;continue
            x=(u+w/2-kw/2)*U;z=(j+.5+(.25 if j and gap else 0))*U;top=cap(x,z,w*U-.014,U-.014,jr);e=[u/kw+w/2/kw,.06+.88*(j+.5)/nr];KEYS.append([round(x,4),round(z,4),round(top,4),gl[k],[round(v,3) for v in e],0]);k+=1
            led(0,'kb',[B(p) for p in((x-w*U/2,.2425,z+U/2),(x+w*U/2,.2425,z+U/2),(x+w*U/2,.2425,z-U/2),(x-w*U/2,.2425,z-U/2))],e=e,g=.5);u+=w
    tube('cable',[(-.3,.1,za+.02),(-.3,.08,za-.2),(-.5,.05,-.55),(-1.6,.05,-.7),(-2.4,.04,-1.4),(-2.8,.04,-3.5)],.028,40,12)
o1=[1]
R=[[1]*13+[2],[1.5]+[1]*12+[1.5],[1.75]+[1]*11+[2.25],[2.25]+[1]*10+[2.75],[1.25,1.25,1.25,6.25,1.25,1.25,1.25,1.25]]
GG=['`~ 1! 2@ 3# 4$ 5% 6^ 7& 8* 9( 0) -_ =+ ←','⇥ Q W E R T Y U I O P [{ ]} \\|','⇪ A S D F G H J K L ;: \'" ↵','⇧ Z X C V B N M ,< .> /? ⇧','Ctrl Win Alt _ Alt Win Fn Ctrl']
F1=[1,-1,1,1,1,1,-.5,1,1,1,1,-.5,1,1,1,1];g=-.25
nav=[[g,1,1,1],[g,1,1,1],[g,1,1,1],[],[-1.25,1],[g,1,1,1]];ng=['PrtSc ScrLk Pause','Ins Home PgUp','Del End PgDn','','▲','◀ ▼ ▶']
num=[[],[g,1,1,1,1],[g,1,1,1,1],[-3.5,1,1,1],[-1.25,1,1,1,1],[g,2,1,1]];mg=['','Num / * -','7 8 9 +','4 5 6','1 2 3 ↵','0 . ↵']
fr='Esc F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12'
J=lambda *a:' '.join(q for q in a if q)
part('tkl','Sem teclado numérico','kb',lambda:gkb([a+b for a,b in zip([F1]+R,nav)],[J(a,b) for a,b in zip([fr]+GG,ng)],18.25,1),w=3.62,d=1.33)
part('cheio','Completo','kb',lambda:gkb([a+b+c for a,b,c in zip([F1]+R,nav,num)],[J(a,b,c) for a,b,c in zip([fr]+GG,ng,mg)],22.5,1),w=4.43,d=1.33)
part('k75','75%','kb',lambda:gkb([[1]*16]+[a+[1] for a in R[:3]]+[[2.25]+[1]*10+[1.75,1,1],[1.25,1.25,1.25,6.25]+[1]*6],[J(fr,'PrtSc Del Ins')]+[a+' '+b for a,b in zip(GG[:3],['Home','PgUp','PgDn'])]+[GG[3][:-2]+' ⇧ ▲ End','Ctrl Win Alt _ Alt Fn Ctrl ◀ ▼ ▶'],16,1),w=3.19,d=1.33)
part('k65','65%, com setas','kb',lambda:gkb([a+[1] for a in R[:3]]+[[2.25]+[1]*10+[1.75,1,1],[1.25,1.25,1.25,6.25]+[1]*6],[a+' '+b for a,b in zip(GG[:3],['Del','PgUp','PgDn'])]+[GG[3][:-2]+' ⇧ ▲ End','Ctrl Win Alt _ Alt Fn Ctrl ◀ ▼ ▶'],16,0),w=3.19,d=1.1)
part('k60','60%','kb',lambda:gkb(R,GG,15,0),w=3.0,d=1.1)
def mouse():
    exec(region('MX,MZ=2.05',"box('desk'"),dict(G))
part('mouse','Mouse','ms',mouse,(2.05,0,3.0))
raw=b''.join(BLOB);z=zlib.compress(raw,9)
open('pc.js','w').write('window.PC='+json.dumps(dict(mats=META,parts=OUTP),separators=(',',':'),ensure_ascii=False)+';\nwindow.PC.data="'+base64.b64encode(z).decode()+'";\n')
print('MB',len(raw)/1e6,len(z)/1e6)
