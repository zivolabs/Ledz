# Modela o PC, o teclado e o mouse, e calcula no Cycles a luz que cada grupo de LEDs joga em cada vértice.
# Coordenadas: x direita, y cima, z para quem olha (o Blender recebe x, -z, y).
import bpy,bmesh,math,random,sys,json,base64,zlib
import numpy as np
from mathutils import Vector,Matrix
SPP=int(sys.argv[1]) if len(sys.argv)>1 else 16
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
 ('gold',(.55,.38,.14),.3,1),('silk',g(.55),.7,0),('kbody',g(.06,.004),.4,.75),('cap',g(.028,.002),.58,0),('mouse',g(.022,.002),.42,0),('mat',g(.028,.002),.95,0),('desk',g(.045,.002),.3,0),('room',g(.075,.004),.95,0),('fin',g(.05),.45,.8),('hole',g(.17),.9,0),('hs',g(.034,.002),.36,.6),('brush',g(.30,.005),.30,.95),('hs2',g(.012),.3,.3),('hs3',g(.055,.002),.35,.5),('print',g(.075),.7,0),('silk2',g(.20),.45,.5),('white',g(.85),.5,0)]: mat(*a)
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
# ---------------------------------------------------------------- ventoinha com linha de luz em ângulo
def fan(x,y,z,ax,slot,roll=0,lit=True):
    M=fm(x,y,z,ax,roll);n=64;h=.25;ri=.525;bm=bmesh.new();rings=[]
    def ngon(a,ap,k):                                # octógono arredondado
        s=max(abs(math.cos(a-q*math.pi/4)) for q in range(8));t=ap/s;return(math.cos(a)*t,math.sin(a)*t,k)
    def sq(a,s,k):
        t=s/max(abs(math.cos(a)),abs(math.sin(a)));return(math.cos(a)*t,math.sin(a)*t,k)
    ci=lambda a,r,k:(math.cos(a)*r,math.sin(a)*r,k)
    pr=[lambda a:ci(a,ri,-h/2),lambda a:ci(a,ri,h/2-.09),lambda a:ngon(a,ri-.004,h/2-.03),lambda a:ngon(a,ri+.004,h/2),lambda a:sq(a,.592,h/2),lambda a:sq(a,.599,h/2-.01),lambda a:sq(a,.599,-h/2+.01),lambda a:sq(a,.592,-h/2)]
    N=128
    for f in pr:rings.append([bm.verts.new(f(i/N*2*math.pi)) for i in range(N)])
    for a in range(len(rings)):
        q,w=rings[a],rings[(a+1)%len(rings)]
        for i in range(N):bm.faces.new((q[i],q[(i+1)%N],w[(i+1)%N],w[i]))
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces);bmesh.ops.transform(bm,matrix=M,verts=bm.verts);add(bm,'black')
    for i in range(4):
        q=M@Matrix.Rotation(i*math.pi/2,4,'Z')
        poly('rubber',[(.588,.588),(.36,.588),(.588,.36)],h/2,h/2+.012,.003,0,q)
        for r,m,k in((.036,'sink',.016),(.02,'black',.02)):
            bm=bmesh.new();bmesh.ops.create_circle(bm,cap_ends=True,segments=16,radius=r);bmesh.ops.transform(bm,matrix=q@Matrix.Translation((.525,.525,h/2+k)),verts=bm.verts);add(bm,m)
        bm=bmesh.new();bmesh.ops.create_cube(bm,size=1);bmesh.ops.transform(bm,matrix=q@Matrix.Rotation(.5,4,'Z')@Matrix.Translation((.34,0,-h/2+.02))@Matrix.Diagonal((.40,.03,.03,1)),verts=bm.verts);add(bm,'black')
    FR.append(dict(m=[[round(v,5) for v in r] for r in M],s=slot,k='case'))
    if lit:
        w=.034
        for sg in(1,-1):
            P=[(-.6,.235),(-.262,.565),(.262,.565),(.6,.235)]
            for (ax0,ay0),(ax1,ay1) in zip(P,P[1:]):
                L=math.hypot(ax1-ax0,ay1-ay0);k=max(1,round(L/.075));nx,ny=(ay1-ay0)/L*w/2,-(ax1-ax0)/L*w/2
                for i in range(k):
                    f=lambda t:(ax0+(ax1-ax0)*t,ay0+(ay1-ay0)*t);a,b=f(i/k),f((i+1)/k)
                    led(slot,'pc',[M@Vector((u,v*sg,h/2+.018)) for u,v in((a[0]-nx,a[1]-ny),(b[0]-nx,b[1]-ny),(b[0]+nx,b[1]+ny),(a[0]+nx,a[1]+ny))])
# ---------------------------------------------------------------- caixa MSI MAG PANO 100R PZ
OUT=[(-2.3,1.45),(1.55,1.45),(2.3,.72),(2.3,-.85),(1.78,-1.45),(-2.3,-1.45)]   # (x,z) visto de cima
YB,YT=.36,4.84
def plan(m,pts,y0,y1,k=1,bev=.012,step=0):         # prisma na horizontal; k afunila em baixo
    bm=bmesh.new();cx=sum(p[0] for p in pts)/len(pts);cz=sum(p[1] for p in pts)/len(pts)
    a=[bm.verts.new(B((cx+(p[0]-cx)*k,y0,cz+(p[1]-cz)*k))) for p in pts];b=[bm.verts.new(B((p[0],y1,p[1]))) for p in pts];n=len(pts)
    bm.faces.new(a);bm.faces.new(b)
    for i in range(n):bm.faces.new((a[i],a[(i+1)%n],b[(i+1)%n],b[i]))
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces)
    if bev:bmesh.ops.bevel(bm,geom=bm.edges[:],offset=bev,segments=2,profile=.5,affect='EDGES')
    if step:
        lo=[min(v.co[i] for v in bm.verts) for i in range(3)];hi=[max(v.co[i] for v in bm.verts) for i in range(3)];cuts(bm,lo,hi,step)
    return add(bm,m)
plan('shell',OUT,YB-.05,YB+.02,1,.008,S);plan('shell',OUT,YT,YT+.075,1,.012,S)
# filtro do teto: moldura e furos
box('black',-2.05,1.5,YT+.074,YT+.082,-1.15,1.15,.006,.2)
grid('fin',[((-1.99+i*.052,YT+.089,-1.09+j*.052),(.019,0,0),(0,0,-.019)) for i in range(67) for j in range(43)])
box('wall',-2.3,2.0,YB,YT,TZ-.04,TZ,0,S)                                  # bandeja da placa-mãe
box('shell',-2.32,-2.26,YB,YT,-1.45,1.45,.008,S);box('shell',-2.3,1.78,YB,YT,-1.47,-1.43,.008,.3)
for (x0,z0),(x1,z1) in((OUT[3],OUT[4]),):
    a=(x1-x0,z1-z0);bm=bmesh.new();bm.faces.new([bm.verts.new(B(p)) for p in((x0,YB,z0),(x1,YB,z1),(x1,YT,z1),(x0,YT,z0))]);add(bm,'shell',False)
box('shell',2.0,2.29,YB,YT,-.9,-.86,0,.2);box('wall',1.98,2.02,YB,YT,-.86,TZ,0,.2)
# traseira: grelhas de furos quadrados e 8 slots
rx=-2.255;sqh=lambda y,z,s=.0145:((rx,y,z),(0,0,s),(0,s,0))
gr=[sqh(4.62-j*.042,.0+i*.042) for i in range(30) for j in range(4)]+[sqh(1.0+j*.042,1.13+i*.042) for i in range(5) for j in range(45)]
gr+=[sqh(2.98-k*.203+j*.042,-.22+i*.042) for k in range(8) for i in range(27) for j in range(2)]
grid('hole',gr)
for k in range(8):box('black',-2.257,-2.247,2.9-k*.203,2.915-k*.203,-.27,.92,0)
box('black',-2.26,-2.235,1.35,3.12,.94,1.0,.006,.2)
# lateral ao lado das ventoinhas: coluna com rasgos e passa-fios
for x0,x1 in((.36,.42),(.80,.86)):box('shell',x0,x1,.5,4.7,TZ,TZ+.03,.008,.15)
for y in(.75,1.55,2.35,3.15,3.95):box('black',.45,.77,y,y+.6,TZ+.001,TZ+.012,.02,.15)
for y in(.9,1.9,2.9,3.9):box('sink',.375,.405,y,y+.22,TZ+.03,TZ+.034,.004)
box('shell',.86,2.14,.62,.69,TZ,TZ+.06,.01,.15);box('shell',.86,2.14,4.31,4.38,TZ,TZ+.06,.01,.15)
# piso com filtro e a chapa brilhante da frente
grid('black',[((-1.75+i*.06,YB+.027,-.2+j*.06),(.021,0,0),(0,0,-.021)) for i in range(44) for j in range(24)])
bm=bmesh.new();bm.faces.new([bm.verts.new(B(p)) for p in((1.50,YB+.03,1.38),(1.55,YB+.03,1.38),(2.22,YB+.03,.68),(2.22,YB+.24,-.4),(1.50,YB+.24,-.4))]);add(bm,'gloss',False)
# faixas pretas nas bordas do vidro e junções
for (x0,z0),(x1,z1) in zip(OUT[:3],OUT[1:4]):
    d=math.hypot(x1-x0,z1-z0);ux,uz=(x1-x0)/d,(z1-z0)/d
    for y0,y1 in((YB,YB+.13),(YT-.07,YT)):
        bm=bmesh.new();k=max(1,int(d/.15))
        for i in range(k):bm.faces.new([bm.verts.new(B((x0+ux*d*a,y,z0+uz*d*a))) for a,y in((i/k,y0),((i+1)/k,y0),((i+1)/k,y1),(i/k,y1))])
        bmesh.ops.remove_doubles(bm,verts=bm.verts,dist=1e-5);add(bm,'gloss')
for x,z in OUT[1:4]:box('black',x-.006,x+.006,YB,YT,z-.006,z+.006,.002,.2)
box('black',-2.3,-2.24,YB,YT,1.42,1.45,.006,.2)
# base: pé de trás em trapézio, bloco da frente com as entradas
for z0,z1 in((1.0,1.44),(-1.44,-1.0)):poly('shell',[(-2.27,YB-.05),(-1.62,YB-.05),(-1.80,.03),(-2.18,.03)],-z0 if 0 else z0,z1,.012,.15)
plan('shell',[(-.25,1.45),(1.55,1.45),(2.3,.72),(2.3,-.85),(1.78,-1.45),(-.25,-1.45)],.03,YB-.05,.93,.014,.13)
io=1.418;yc=.19
def iob(m,x,w,h,d=.0,b=.006):box(m,x-w/2,x+w/2,yc-h/2,yc+h/2,io-.02+d,io+.004+d,b)
plan('shell',[(-.15,1.452),(1.5,1.452),(1.5,1.3),(-.15,1.3)],.07,YB-.05,1,.012,.2);io=1.452
iob('sink',.05,.095,.035,0,.014);iob('black',.05,.07,.016,.003,.006)
for x in(.26,.5):iob('sink',x,.14,.062);iob('black',x,.118,.042,.003);iob('gpu',x,.1,.014,.005)
cyl('sink',.72,yc,io,.036,.012,'z',24,.003);cyl('black',.72,yc,io+.004,.021,.012,'z',18,.002)
iob('black',.92,.055,.08,.004);iob('gloss',1.18,.15,.12,.006,.012)
text('silk','LED',.92,yc-.068,io+.006,.035);text('silk','POWER',1.18,yc-.085,io+.006,.03)
# ventoinhas
for i,y in enumerate((3.72,2.52,1.32)):fan(1.5,y,TZ+.09,'z',i,math.pi/2)
fan(-2.12,3.78,.62,'x',3)
for i in range(3):fan(-1.52+i*1.2,YB+.165,.47,'y',11+i)
# ---------------------------------------------------------------- placa-mãe Gigabyte B850 AORUS ELITE WIFI7
X0,X1,Y0,Y1=-2.16,.28,1.40,4.45;zb=TZ+.07;zf=zb+.02
poly('pcb',[(X0,Y0),(X1,Y0),(X1,Y1-.10),(X1-.06,Y1),(X0,Y1)],zb,zf,.003,.07)
for i in range(70):                                   # riscos da serigrafia
    x=random.uniform(X0+.06,X1-.3);y=random.choice([random.uniform(Y0+.1,2.8),random.uniform(3.1,4.2)]);l=random.uniform(.05,.16);line('print',x,y,x+l*.6,y-l,.006,zf+.0015)
# cobertura das entradas + dissipador esquerdo
poly('hs',[(-2.19,3.10),(-1.86,3.10),(-1.86,4.33),(-1.97,4.45),(-2.19,4.45)],zf,zf+.44,.012,.09)
poly('gloss',[(-1.86,3.10),(-1.80,3.10),(-1.80,4.27),(-1.86,4.33)],zf,zf+.435,.004,.12)
poly('brush',[(-1.80,3.06),(-1.50,3.06),(-1.50,3.98),(-1.80,4.27)],zf,zf+.36,.03,.08)
text('silk','AORUS',-1.83,3.82,zf+.4365,.085,'z',-math.pi/2,.3,1.1)
text('hs2','AORUS',-2.03,3.86,zf+.4415,.25,'z',-math.pi/2,.25,1.25);text('hs2','AORUS',-1.65,3.62,zf+.3615,.20,'z',-math.pi/2,.25,1.1)
for i,w in enumerate((.022,.03,.012)):
    d=i*.065;quad('hs2',[(-2.18,3.62-d),(-1.87,3.30-d),(-1.87,3.30-d-w*1.6),(-2.18,3.62-d-w*1.6)],zf+.4418);quad('black',[(-1.78,3.36-d),(-1.52,3.16-d*.8),(-1.52,3.16-d*.8-w*1.4),(-1.78,3.36-d-w*1.4)],zf+.3618)
for i in range(7):box('black',-1.5,-1.485,3.12+i*.12,3.16+i*.12,zf,zf+.3,.002)
# dissipador de cima
box('hs',-1.36,-.40,4.20,4.44,zf,zf+.27,.02,.08);box('brush',-1.34,-.42,4.345,4.41,zf+.27,zf+.285,.008,.1)
for i in range(3):quad('black',[(-.66+i*.05,4.345),(-.645+i*.05,4.345),(-.605+i*.05,4.41),(-.62+i*.05,4.41)],zf+.2865)
for i in range(3):cyl('alu',-1.36+i*.07,4.12,zf+.05,.03,.1,'z',16,.006)
for i in range(11):cyl('alu',-1.42,3.18+i*.08,zf+.03,.017,.06,'z',10,.003)
# soquete AM5
SX,SY=-.86,3.68
box('black',SX-.34,SX+.34,SY-.40,SY+.40,zf,zf+.03,.01);box('alu',SX-.25,SX+.25,SY-.30,SY+.30,zf+.03,zf+.07,.02)
for a in(-1,1):
    for b in(-1,1):cyl('alu',SX+a*.27,SY+b*.40,zf+.04,.034,.05,'z',16,.006)
# memória: 4 encaixes, 2 módulos pretos neutros
for i in range(4):
    x=-.30+i*.10;box('black',x-.032,x+.032,3.06,4.40,zf,zf+.07,.006,.12)
    if i%2:box('gpu',x-.036,x+.036,3.08,4.38,zf+.08,zf+.42,.012,.09);box('sink',x-.022,x+.022,3.16,4.30,zf+.42,zf+.432,.004,.12)
for x,y in((.18,4.33),(.21,4.25),(.15,4.17),(.17,4.08),(.21,4.38)):cyl('alu',x,y,zf+.05,.03,.1,'z',16,.006)
box('black',.17,.30,3.42,3.95,zf,zf+.13,.01,.1);box('sink',.2,.31,3.20,3.31,zf,zf+.08,.01);box('black',.2,.3,3.06,3.14,zf,zf+.07,.006)
text('print','B850 AORUS ELITE WIFI7',-.415,3.62,zf+.002,.062,'z',math.pi/2);text('print','GIGABYTE',SX+.02,3.13,zf+.002,.07)
# PCIe reforçado, filete claro, capa dos M.2 com o desenho
box('alu',-1.62,-.62,2.905,2.985,zf,zf+.115,.01,.1);box('black',-1.58,-.66,2.94,2.952,zf+.114,zf+.117,0);box('black',-.62,-.50,2.90,2.99,zf,zf+.10,.01)
poly('brush',[(-.48,2.905),(-.34,2.905),(-.30,2.95),(.27,2.95),(.27,2.86),(-.48,2.86)],zf,zf+.10,.006,.1)
HZ=zf+.13
poly('hs',[(-1.70,1.99),(.27,2.10),(.27,2.84),(-1.70,2.84)],zf,HZ,.010,.075);poly('hs',[(-.42,1.93),(.27,1.93),(.27,2.10),(-.42,2.075)],zf,HZ-.03,.008,.08)
line('black',-.42,2.07,-.42,2.84,.007,HZ+.001);text('silk','AORUS DESIGNLAB',.12,1.955,HZ-.0285,.024)
for i in range(16):line('hs3',-1.68+i*.075,2.84-.005,-1.68+i*.075+.5 if i<12 else -1.68+i*.075+.4,2.34 if i<12 else 2.44,.004,HZ+.0008)
for i in range(6):                                    # tracejado diagonal
    x=-1.12+i*.13;y=2.70-i*.115
    for k in range(3):
        a=x+k*.075;quad('silk2',[(a,y),(a+.045,y),(a+.085,y-.055),(a+.04,y-.055)],HZ+.0012)
    quad('silk2',[(x+.19,y),(x+.205,y),(x+.36,y-.135),(x+.345,y-.135)],HZ+.0012)
random.seed(9);cxx,cyy=-.10,2.47                      # leque de riscos
for a0,a1,r0,r1 in((.15,.75,.10,.34),(1.0,1.5,.08,.30),(2.5,3.3,.10,.42),(3.9,4.75,.08,.36),(5.2,6.0,.10,.34)):
    n=20
    for i in range(n):
        a=a0+(a1-a0)*i/(n-1);r=r1*(.72+.28*abs(math.sin(i*1.1)));p=[cxx+math.cos(a)*r0,cyy+math.sin(a)*r0,cxx+math.cos(a)*r,cyy+math.sin(a)*r]
        p[2]=min(.255,p[2]);p[3]=min(2.825,max(2.115,p[3]));line('silk2',*p,.0045,HZ+.0012)
poly('silk2',[(cxx-.03,cyy+.06),(cxx+.05,cyy+.03),(cxx+.045,cyy-.03),(cxx+.02,cyy-.07),(cxx+.02,cyy-.01)],HZ,HZ+.002,0)
for y in(1.82,1.60):box('black',-1.60,-.48,y-.035,y+.035,zf,zf+.11,.008,.1);box('fin',-1.57,-.58,y-.006,y+.006,zf+.11,zf+.112,0)
for a in(0,1):
    for b in(0,1):cyl('gold',-2.02+a*.08,1.66+b*.08,zf+.045,.028,.09,'z',16,.006)
cyl('alu',.16,1.80,zf+.02,.10,.03,'z',28,.008)
for x,y in((-2.06,2.93),(-.39,2.905),(-2.08,1.48),(-.36,1.60),(.2,1.62)):cyl('alu',x,y,zf+.01,.035,.03,'z',16,.006)
for i in range(16):box('black',-1.75+i*.12,-1.68+i*.12,1.43,1.48,zf,zf+.06,.004)
for i in range(4):box('black',.2,.30,2.2+i*.12,2.3+i*.12,zf,zf+.08,.006)
for i in range(90):
    x,y=random.uniform(X0+.05,X1-.05),random.uniform(Y0+.04,Y1-.3);w,h=random.choice([(.03,.015),(.015,.03),(.05,.05),(.02,.012)])
    box(random.choice(['black','black','sink','alu']),x-w/2,x+w/2,y-h/2,y+h/2,zf,zf+random.uniform(.01,.03),0)
for i in range(8):                                    # luz da placa, por baixo da capa
    x=-.40+i*.082;led(6,'pc',[B(p) for p in((x,1.84,zf+.012),(x+.082,1.84,zf+.012),(x+.082,1.925,zf+.012),(x,1.925,zf+.012))],g=.55)
# ---------------------------------------------------------------- cooler neutro (não informado)
box('black',SX-.34,SX+.34,SY-.34,SY+.34,zf+.07,zf+.13,.05);cyl('gpu',SX,SY,zf+.25,.34,.26,'z',56,.02);cyl('sink',SX,SY,zf+.375,.342,.02,'z',56,.006);cyl('gloss',SX,SY,zf+.39,.30,.02,'z',56,.006)
for d in(-.1,.1):
    cyl('black',SX+.36,SY+d,zf+.24,.065,.12,'x',20)
    tube('rubber',[(SX+.4,SY+d,zf+.24),(SX+.7,SY+d,zf+.3),(-.1+d*.4,3.75+d,zf+.62),(.25+d*.6,3.62+d,zf+.62),(.55+d*.5,3.35+d,zf+.42),(.62+d*.5,3.1+d,zf+.05),(.64+d*.5,3.0+d,TZ-.05)],.056,60,14)
# ---------------------------------------------------------------- XFX Mercury RX 9070 XT (360 x 155 x 72 mm)
G0,G1,gt,gb,gz0,gz1=-2.18,1.42,3.01,2.29,zf+.08,zf+1.60
box('gpu',G0+.02,G1-.02,gt-.035,gt,gz0,gz1-.05,.012,.09)                            # chapa de trás
box('black',G0+.05,G1-.05,gt-.06,gt-.035,gz0+.03,gz1-.09,0,.2)
for a,b in((G0+.10,-1.05),(-.92,.18),(.32,G1-.09)):                                    # aletas em 3 blocos
    box('black',a,b,gb+.24,gt-.06,gz0+.06,gz1-.14,.004,.13)
    n=int((b-a)/.021)
    grid('sink',[(((a+(i+.5)*(b-a)/n),(gb+.24+gt-.06)/2,gz1-.128),(.0042,0,0),(0,(gt-gb-.30)/2,0)) for i in range(n)])
SH=[(G0,gb+.02),(G0+.16,gb),(G1-.16,gb),(G1,gb+.02),(G1,gb+.24),(G0,gb+.24)]
box('gpu',G0+.01,G1,gb+.03,gb+.25,gz0,gz1-.10,.02,.09)                               # carenagem
poly('gpu',[(G0+.01,gb+.03),(G1,gb+.03),(G1,gb+.46),(1.02,gb+.30),(-1.72,gb+.30),(G0+.01,gb+.46)],gz1-.11,gz1-.02,.012,.08)
text('silk','RADEON RX 9070 XT',.75,gt+.0015,.55,.11,'y',0,0,1.1);text('hs3','XFX',-.55,gt+.0015,.35,.62,'y',0,.2,1.25)
for i in range(9):quad  # sem recortes inventados
for i in range(3):FR.append(dict(m=[[round(v,5) for v in r] for r in fm(-1.52+i*1.14,gb+.09,(gz0+gz1)/2-.04,'-y')],s=-1,k='gpu'))
for i in range(3):
    bm=bmesh.new();q=[[bm.verts.new((math.cos(j/48*6.28318)*r,math.sin(j/48*6.28318)*r,k)) for j in range(48)] for r,k in((.56,.0),(.545,.012),(.53,.0))]
    for a in range(2):
        for j in range(48):bm.faces.new((q[a][j],q[a][(j+1)%48],q[a+1][(j+1)%48],q[a+1][j]))
    bmesh.ops.transform(bm,matrix=fm(-1.52+i*1.14,gb+.028,(gz0+gz1)/2-.04,'-y'),verts=bm.verts);add(bm,'black')
    cyl('black',-1.52+i*1.14,gb+.031,(gz0+gz1)/2-.04,.525,.004,'y',48,0)
# painel de luz: largo nas pontas, fio no meio
def half(x):
    a=min(x-(G0+.05),(G1-.05)-x);return .165 if a<=.0 else max(.022,.165-(.143)*a/.72)
pz=gz1-.017;yc0=gb+.235;n=140
for i in range(n):
    a=G0+.05+(G1-G0-.1)*i/n;b=G0+.05+(G1-G0-.1)*(i+1)/n
    led(4 if i<n/2 else 5,'pc',[B(p) for p in((a,yc0-half(a),pz),(b,yc0-half(b),pz),(b,yc0+half(b),pz),(a,yc0+half(a),pz))],g=.62)
text('white','RADEON',G0+.36,yc0-.004,pz+.012,.135,'z',0,0,.95);text('white','XFX',G1-.27,yc0-.004,pz+.012,.17,'z',0,.12,1.15)
box('alu',-2.27,-2.25,2.2,3.06,zf-.05,zf+1.18,.003,.2)
# ligação de energia e cabos pretos
def bundle(n,rows,path,sp,m,r):
    for i in range(n):
        for j in range(rows):
            u=(i-(n-1)/2)*sp;v=(j-(rows-1)/2)*sp;tube(m,[(p[0]+q[0]*u+w[0]*v,p[1]+q[1]*u+w[1]*v,p[2]+q[2]*u+w[2]*v) for p,q,w in path],r,26,8)
for k in range(3):
    x=.18+k*.21;box('black',x-.09,x+.09,gt-.20,gt-.09,gz1-.2,gz1-.05,.008)
    bundle(4,2,[((x,gt-.145,gz1-.06),(1,0,0),(0,1,0)),((x+.01,gt-.13,gz1+.05),(1,0,0),(0,1,0)),((x+.06,gt+.06,gz1+.07),(1,0,0),(0,.4,.9)),((x+.16,gt+.16,gz1-.35),(1,0,0),(0,1,0)),((x*.4+.48,gt+.12,.2),(.8,.3,0),(0,1,0)),((.52+k*.09,gt+.05,TZ-.03),(.5,.5,0),(0,1,0))],.04,'cable',.0175)
bundle(12,2,[((.24,3.685,zf+.12),(0,1,0),(1,0,0)),((.25,3.685,zf+.24),(0,1,0),(1,0,0)),((.36,3.685,zf+.33),(0,1,0),(.6,0,.6)),((.5,3.685,zf+.28),(0,1,0),(0,0,1)),((.60,3.685,zf+.05),(0,1,0),(-1,0,0)),((.61,3.685,TZ-.04),(0,1,0),(-1,0,0))],.043,'cable',.0185)
# ---------------------------------------------------------------- mesa e Wooting 80HE (346 x 142 mm)
box('mat',-3.0,3.0,.0,.022,1.85,4.05,.008,.08)
U=.1905;KX,KZ=-.55,2.36;kw=17.25*U;kd=6.25*U;xa,xb=KX-1.73,KX+1.73;za,zb2=KZ-.105,KZ+kd+.125
plan('kbody',[(xa+.05,zb2),(xb-.05,zb2),(xb,zb2-.05),(xb-.03,za+.03),(xb-.07,za),(xa+.07,za),(xa+.03,za+.03),(xa,zb2-.05)],.13,.235,1,.014,.08)
plan('kbody',[(xa,zb2+.03),(xb,zb2+.03),(xb+.01,zb2-.05),(xb-.03,za+.02),(xa+.03,za+.02),(xa-.01,zb2-.05)],.045,.122,.985,.014,.1)
box('black',xa+.03,xb-.03,.115,.135,za+.03,zb2-.0,0,.2)
def well(x0,x1,z0,z1):box('black',x0-.012,x1+.012,.2352,.2385,z0-.012,z1+.012,0,.09)
rows=[[1,-.25,1,1,1,1,-.25,1,1,1,1,-.25,1,1,1,1,-.25,1,-.25,1,1],[1]*13+[2,-.25,1,1],[1.5]+[1]*12+[1.5,-.25,1,1],[1.75]+[1]*11+[2.25],[2.25]+[1]*10+[2.75,-.25,-1+.0,1] if 0 else [2.25]+[1]*10+[2.75,-.25,1],[1.25,1.25,1.25,6.25,1.25,1.25,1.25,-.5,1,1,1]]
GL=['Esc F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 Mode PrtSc Pause','`~ 1! 2@ 3# 4$ 5% 6^ 7& 8* 9( 0) -_ =+ ← Ins PgUp','⇥ Q W E R T Y U I O P [{ ]} \\| Del PgDn','⇪ A S D F G H J K L ;: \'" ↵','⇧ Z X C V B N M ,< .> /? ⇧ ▲','Ctrl W Alt _ Alt Ctrl Fn ◀ ▼ ▶']
well(KX-kw/2,KX-kw/2+15*U,KZ,KZ+kd);well(KX-kw/2+15.25*U,KX+kw/2,KZ,KZ+3.25*U);well(KX-kw/2+14.25*U,KX+kw/2,KZ+5.25*U,KZ+kd);well(KX-kw/2+15.25*U,KX-kw/2+16.25*U,KZ+4.25*U,KZ+5.3*U)
KT=.2385
def cap(x,z,w,d,row):
    h=[.105,.10,.088,.082,.082,.088][row];bm=bmesh.new();bmesh.ops.create_cube(bm,size=1)
    for v in bm.verts:
        t=v.co.z>0;v.co=Vector((v.co.x*(w-(.052 if t else 0)),v.co.y*(d-(.045 if t else 0))+(.012 if t else 0),(h if t else 0)+(.012*(1 if v.co.y<0 else -1)*(1 if row<2 else -.4) if t else 0)*-1))
    bmesh.ops.bevel(bm,geom=bm.edges[:],offset=.013,segments=2,profile=.5,affect='EDGES');bmesh.ops.translate(bm,vec=B((x,KT+.028,z)),verts=bm.verts);add(bm,'cap');return KT+.028+h
for j,row in enumerate(rows):
    u=0;gl=GL[j].split(' ');k=0
    for w in row:
        if w<0:u-=w;continue
        x=KX-kw/2+(u+w/2)*U;z=KZ+(j+.5+(.25 if j else 0))*U;top=cap(x,z,w*U-.014,U-.014,j);e=[u/17.25+w/34.5,.06+.88*(j+.5)/6]
        KEYS.append([round(x,4),round(z,4),round(top,4),gl[k],[round(v,3) for v in e],1 if j<2 else 0]);k+=1
        led(7 if u<6 else 8 if u<12 else 9,'kb',[B(p) for p in((x-w*U/2,KT+.004,z+U/2),(x+w*U/2,KT+.004,z+U/2),(x+w*U/2,KT+.004,z-U/2),(x-w*U/2,KT+.004,z-U/2))],e=e,g=.5);u+=w
lx=KX-kw/2+15.35*U;lz=KZ+3.72*U
box('black',lx-.012,lx+1.82*U+.012,.235,.2375,lz-.024,lz+.024,.0)
for i in range(12):
    a=lx+i*1.82*U/12;b=lx+(i+1)*1.82*U/12;led(9,'kb',[B(p) for p in((a,.239,lz+.014),(b,.239,lz+.014),(b,.239,lz-.014),(a,.239,lz-.014))],e=[.9+i*.008,.6],g=1.1)
tube('cable',[(KX-.6,.1,za+.02),(KX-.6,.08,za-.2),(KX-.8,.05,1.75),(-2.0,.05,1.62),(-2.8,.04,.9),(-3.2,.04,-1.2)],.028,40,12)
MX,MZ=2.05,3.0
bm=bmesh.new();NU,NV=56,30;gd=[]
for i in range(NV+1):
    t=i/NV;z=-.62+1.24*t;e=max(0,1-abs(2*t-1)**2.8)**.42
    hw=(.29+.03*math.cos(t*math.pi*2)+.02*math.cos((t-.1)*math.pi))*e;hh=(.20+.17*math.exp(-((t-.6)/.27)**2))*e**.8;r=[]
    for k in range(NU):
        a=k/NU*2*math.pi;c,s=math.cos(a),math.sin(a);x=hw*math.copysign(abs(c)**.75,c);y=hh*(abs(s)**.8 if s>0 else -abs(s)**.5*.14)
        if t<.52 and s>.3 and abs(x)<.024:y-=.018
        r.append(bm.verts.new(B((MX+x,.062+y,MZ+z))))
    gd.append(r)
for i in range(NV):
    for k in range(NU):bm.faces.new((gd[i][k],gd[i][(k+1)%NU],gd[i+1][(k+1)%NU],gd[i+1][k]))
bmesh.ops.recalc_face_normals(bm,faces=bm.faces);add(bm,'mouse');cyl('rubber',MX,.255,MZ-.33,.085,.045,'x',28,.012)
P=lambda a,q:B((MX+math.cos(a)*(.325+q),.036,MZ+math.sin(a)*(.63+q)))
for i in range(56):
    a,b=i/56*6.28318,(i+1)/56*6.28318;led(10,'ms',[P(b,-.012),P(b,.011),P(a,.011),P(a,-.012)],e=[.5+math.cos(a)*.4,.5+math.sin(a)*.4])
box('desk',-6.5,6.5,-.12,-.0,-2.6,6.2,.01,.16);box('room',-11,11,-2,9,-2.75,-2.6,0,.3)
print('objetos',len(objs))
# ---------------------------------------------------------------- junta e separa arestas vivas
for o in bpy.data.objects:o.select_set(False)
for o in objs:o.select_set(True)
bpy.context.view_layer.objects.active=objs[0];bpy.ops.object.join();O=bpy.context.view_layer.objects.active
bm=bmesh.new();bm.from_mesh(O.data);bmesh.ops.triangulate(bm,faces=[f for f in bm.faces if len(f.verts)>4])
bmesh.ops.split_edges(bm,edges=[e for e in bm.edges if len(e.link_faces)==2 and e.calc_face_angle(0)>math.radians(50)]);bm.to_mesh(O.data);bm.free()
N=len(O.data.vertices);print('vertices',N,'tris',sum(len(p.vertices)-2 for p in O.data.polygons),flush=True)
# ---------------------------------------------------------------- luz
sc=bpy.context.scene;sc.render.engine='CYCLES';sc.cycles.device='CPU';sc.cycles.samples=SPP;sc.cycles.max_bounces=5;sc.cycles.diffuse_bounces=4;sc.cycles.sample_clamp_indirect=4;sc.cycles.use_denoising=False
W=bpy.data.worlds.new('w');sc.world=W;W.use_nodes=True;bgn=next((x for x in W.node_tree.nodes if x.type=='BACKGROUND'),None)
ca=O.data.color_attributes.new('L','FLOAT_COLOR','POINT');O.data.color_attributes.active_color=ca;O.data.color_attributes.render_color_index=0
def em(c):
    m=bpy.data.materials.new('em');m.use_nodes=True;t=m.node_tree;t.nodes.clear();e=t.nodes.new('ShaderNodeEmission');e.inputs[0].default_value=(*c,1);e.inputs[1].default_value=8;u=t.nodes.new('ShaderNodeOutputMaterial');t.links.new(e.outputs[0],u.inputs[0]);return m
RGB=[em((1,0,0)),em((0,1,0)),em((0,0,1))]
def bake():
    for o in bpy.data.objects:o.select_set(o==O)
    bpy.context.view_layer.objects.active=O
    bpy.ops.object.bake(type='DIFFUSE',pass_filter={'DIRECT','INDIRECT'},target='VERTEX_COLORS')
    a=np.empty(N*4,np.float32);O.data.color_attributes['L'].data.foreach_get('color',a);return a.reshape(-1,4)[:,:3].copy()
out=[]
SLOT={i:i for i in range(15)}
bgn.inputs[1].default_value=0
for p in range(5):
    for grp,o in EM:
        s=SLOT[grp];o.hide_render=s//3!=p;o.data.materials.clear();o.data.materials.append(RGB[s%3])
    out.append(bake());print('luz',p,out[-1].max(0),np.percentile(out[-1],95,axis=0),flush=True)
for _,o in EM:o.hide_render=True
bgn.inputs[0].default_value=(1,1,1,1);bgn.inputs[1].default_value=.22
def area(p,to,s,e):
    l=bpy.data.lights.new('a','AREA');l.energy=e;l.size=s;o=bpy.data.objects.new('a',l);bpy.context.collection.objects.link(o);o.location=B(p);o.rotation_euler=(B(to)-B(p)).to_track_quat('-Z','Y').to_euler()
area((-5,8.5,6),(0,1.5,.5),4,1500);area((6.5,5,4.5),(0,2,0),2.5,350)
out.append(bake().mean(1,keepdims=True));print('ambiente',np.percentile(out[-1],[50,95]))
Lm=np.hstack(out)
# suaviza o ruído com os vizinhos
ed=np.empty(len(O.data.edges)*2,np.int32);O.data.edges.foreach_get('vertices',ed);ed=ed.reshape(-1,2)
deg=np.bincount(ed.ravel(),minlength=N)[:,None]
for _ in range(2):
    s=np.zeros_like(Lm);np.add.at(s,ed[:,0],Lm[ed[:,1]]);np.add.at(s,ed[:,1],Lm[ed[:,0]]);Lm=np.where(deg>0,.5*Lm+.5*s/np.maximum(deg,1),Lm)
np.savez('bake.npz',L=Lm)
# ---------------------------------------------------------------- exporta: malha compacta em base64
me=O.data;me.calc_loop_triangles()
P=np.empty(N*3,np.float32);me.vertices.foreach_get('co',P);P=P.reshape(-1,3)[:,[0,2,1]]*np.array([1,1,-1],np.float32)
Q=np.empty(N*3,np.float32);me.vertices.foreach_get('normal',Q);Q=Q.reshape(-1,3)[:,[0,2,1]]*np.array([1,1,-1],np.float32)
T=np.empty(len(me.loop_triangles)*3,np.int32);me.loop_triangles.foreach_get('vertices',T);mi=np.empty(len(me.loop_triangles),np.int32);me.loop_triangles.foreach_get('material_index',mi)
names=[m.name for m in me.materials];T=T.reshape(-1,3);order=np.argsort(mi,kind='stable');T=T[order];mi=mi[order]
groups=[];
for k in range(len(names)):
    w=np.nonzero(mi==k)[0]
    if len(w):groups.append([names[k],int(w[0])*3,len(w)*3])
top=np.maximum(np.percentile(Lm,99.7,axis=0),1e-4);E=(np.sqrt(np.clip(Lm/top,0,1))*255+.5).astype(np.uint8)
pad=lambda a:a.tobytes()+b'\0'*(-len(a.tobytes())%4)
bl=[pad(P.astype('<f4')),pad((np.clip(Q,-1,1)*127).astype(np.int8)),pad(E),pad(T.astype('<u4'))];off=[0]
for b in bl:off.append(off[-1]+len(b))
raw=b''.join(bl);z=zlib.compress(raw,9);head=dict(n=N,off=off,lights=E.shape[1],top=[float(v) for v in top],groups=groups,mats=META,fans=FR,keys=KEYS,leds=LED)
open('pc.js','w').write('window.PC='+json.dumps(head,separators=(',',':'))+';\nwindow.PC.data="'+base64.b64encode(z).decode()+'";\n')
print('MB',len(raw)/1e6,len(z)/1e6)
