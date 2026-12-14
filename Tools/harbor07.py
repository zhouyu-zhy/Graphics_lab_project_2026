"""Build original Harbor 07 meshes. Run from this folder with Python 3.
Use --obj to export editable OBJ/MTL copies alongside the generator.
"""
import math, struct, sys, random
from pathlib import Path
from math import sin, cos, pi
root = Path(__file__).resolve().parent
palette = '25292b 424747 696d6b 93948e c2bfb2 e0dacb b87339 943c2c 344b55 536668 20292c 786e5e 515348 777763 999884 40372c 191c1d 9fbdbb c69646 353d2d 4e573e 737858 504942 784539 734c3b a2937b 31383b 465660 35454d c3ae90 929c9c 686963'.split()
models = {}
def start(name):
    global faces
    faces=models[name]=[]

def poly(c,*points):
    # Clockwise viewed from outside in Unity.
    for i in range(1,len(points)-1):
        faces.append((c,points[0],points[i],points[i+1]))

def ring(c,levels,n=10,axis=1,origin=(0,0,0),angle=0):
    rows=[]
    for t,w,d,*offset in levels:
        row=[]
        for j in range(n):
            a=2*pi*j/n+angle
            u=w*cos(a)+(offset[0] if offset else 0)
            v=d*sin(a)+(offset[1] if len(offset)>1 else 0)
            pt=[(t,v,u),(u,t,v),(v,u,t)][axis]
            row.append(tuple(x+y for x,y in zip(pt,origin)))
        if rows:
            prev=rows[-1]
            for k in range(n):
                poly(c,prev[k-1],row[k-1],row[k],prev[k])
        rows.append(row)
    poly(c,*rows[0])
    poly(c,*reversed(rows[-1]))

def box(c,x,y,z,w,h,d,bevel=0):
    a,b,e=w/2,h/2,d/2
    r=min(a*.9,e*.9,bevel)
    p=[(-a+r,-e),(a-r,-e),(a,-e+r),(a,e-r),(a-r,e),(-a+r,e),(-a,e-r),(-a,-e+r)] if r else [(-a,-e),(a,-e),(a,e),(-a,e)]
    lo=[(x+i,y-b,z+j) for i,j in p]
    hi=[(x+i,y+b,z+j) for i,j in p]
    poly(c,*lo)
    poly(c,*reversed(hi))
    for k in range(len(p)):
        poly(c,lo[k-1],hi[k-1],hi[k],lo[k])

def rod(c,x,y,z,r,h,axis=1,n=10):
    ring(c,[(-h/2,r,r),(h/2,r,r)],n,axis,(x,y,z))

def ball(c,x,y,z,w,h,d,n=10):
    ring(c,[(h*sin(a),w*cos(a),d*cos(a)) for a in (-1.42,-.85,-.36,.22,.78,1.42)],n,1,(x,y,z))

# Field suit. Local origin at hip, facing +Z.
start('Suit')
ring(12,[(-.09,.16,.13),(.05,.19,.14),(.25,.18,.125),(.49,.233,.14),(.55,.20,.113),(.59,.103,.09)],12)
ring(0,[(.09,.196,.151),(.38,.233,.176),(.48,.21,.16)],12)
box(12,0,.342,.15,.34,.235,.072,.03)
box(0,0,.39,.19,.25,.065,.014)
box(6,0,.39,.2,.16,.027,.008)
box(1,0,.32,-.185,.343,.405,.17,.043)
box(12,0,.34,-.27,.298,.24,.055,.02)
for s in (-1,1):
    box(11,s*.144,.48,0,.064,.14,.315,.02)
    box(1,s*.147,.497,.15,.067,.049,.046)
    box(0,s*.183,.035,0,.09,.13,.182,.026)
    box(11,s*.112,.333,-.29,.031,.34,.025)
for i in range(-1,2):
    box(13,i*.103,.203,.178,.094,.16,.064,.014)
    box(12,i*.103,.24,.21,.095,.061,.014)
    box(11,i*.103,.222,.22,.026,.038,.008)
rod(16,0,.058,0,.195,.07)
box(2,0,.056,.19,.11,.066,.025)
rod(0,0,.595,0,.09,.13)
ball(16,0,.711,.017,.125,.157,.133)
ring(12,[(.736,.148,.159),(.84,.144,.151),(.897,.096,.11),(.919,.044,.045)],14)
box(12,0,.794,.145,.239,.036,.093,.03)
box(1,0,.727,.128,.245,.097,.083,.032)
box(8,0,.731,.166,.222,.067,.041,.02)
box(17,0,.749,.188,.176,.007,.005)
box(0,0,.645,.13,.151,.089,.062,.025)
for s in (-1,1):
    rod(1,s*.135,.728,0,.079,.048,0)
    rod(12,s*.161,.728,0,.056,.012,0)
    box(6,s*.143,.813,0,.015,.031,.12)
for i in range(-2,3):
    box(2,i*.02,.64,.162,.008,.035,.006)

start('Sleeve')
ring(12,[(-.32,.067,.064),(-.26,.083,.081),(-.104,.093,.095),(-.02,.1,.108),(.05,.071,.07),(.073,.03,.034)])
rod(7,0,-.14,0,.099,.07)
rod(6,0,-.14,0,.1,.023)
ball(1,0,-.298,-.024,.076,.084,.073)
start('Glove')
ring(13,[(-.28,.048,.054),(-.22,.07,.064),(-.09,.078,.084),(0,.063,.068)])
rod(0,0,-.23,0,.071,.067)
ball(0,0,-.317,.013,.062,.099,.074)
box(1,0,-.32,.072,.095,.093,.03,.012)
start('Thigh')
ring(12,[(-.425,.079,.077),(-.32,.087,.086),(-.12,.101,.112),(0,.099,.107),(.06,.074,.09)])
rod(0,0,-.193,0,.109,.048)
box(13,0,-.198,.095,.146,.142,.051,.02)
box(11,0,-.154,.115,.151,.053,.024)
start('Boot')
ring(12,[(-.355,.065,.067),(-.25,.084,.085),(-.147,.092,.086),(0,.082,.084)])
ball(1,0,-.009,.064,.085,.107,.056)
box(2,0,-.009,.117,.095,.103,.016,.007)
rod(15,0,-.32,0,.091,.16)
box(15,0,-.368,.048,.17,.113,.298,.054)
box(16,0,-.412,.048,.177,.042,.309,.042)
for j in range(3):
    box(11,0,-.29-.024*j,.087,.118,.014,.031)

# Fictional solid first-person prop with amber inlays and gloved forearms.
start('Kestrel')
box(0,0,0,.43,.101,.109,.62,.023)
box(11,0,.039,.466,.108,.051,.427,.018)
box(12,0,-.035,.46,.116,.058,.331,.019)
box(1,0,.068,.47,.079,.014,.441,.004)
for i in range(18):
    box(2,0,.079,.27+i*.022,.086,.009,.013,.003)
for s in (-1,1):
    box(1,s*.055,.015,.48,.009,.038,.247,.003)
    for j in range(8):
        box(16,s*.061,.018,.394+.026*j,.004,.018,.015)
    box(6,s*.057,.029,.329,.008,.018,.055)
    box(2,s*.05,-.016,.267,.014,.038,.126)
    for z in (.228,.295,.36,.645):
        rod(3,s*.059,.011,z,.006,.01,0,6)
for i in range(9):
    box(1,0,-.026,.61+i*.017,.108,.073,.011,.004)
ring(1,[(.73,.043,.041),(.76,.033,.034),(.936,.029,.029),(.946,.025,.025)],12,2)
for z in (.78,.895,.92):
    rod(0,0,0,z,.034,.018,2,14)
# Rounded window with concentric bevels and a clear centre.
box(0,0,.093,.334,.084,.026,.059,.01)
box(2,0,.089,.303,.048,.003,.004)
def window(j,r,z):
    corner,step=divmod(j%52,13)
    a=(corner+step/12)*pi/2
    x=(1 if corner in (0,3) else -1)*.029
    y=(1 if corner in (0,1) else -1)*.014
    return (x+r*cos(a),.135+y+r*sin(a),z)
profile=[(.012,.321),(.013,.32),(.017,.32),(.019,.322),(.019,.338),(.017,.34),(.013,.34),(.012,.339)]
for j in range(52):
    for k,col in enumerate([1,0,2,0,1,0,1,16]):
        u,v=profile[k],profile[(k+1)%len(profile)]
        poly(col,window(j,*u),window(j+1,*u),window(j+1,*v),window(j,*v))
ball(0,.014,-.105,.242,.074,.089,.074)
box(1,0,-.053,.386,.104,.054,.153,.014)
for s in (-1,1):
    box(2,s*.054,-.05,.386,.008,.019,.122)
    box(6,s*.059,-.05,.426,.004,.012,.028)

start('AmberPack')
box(0,0,-.084,0,.086,.188,.126,.013)
box(1,0,-.178,0,.096,.027,.138,.009)
box(6,0,-.158,0,.089,.009,.128,.009)
for s in (-1,1):
    for j in range(4):
        box(1,s*.044,-.086,-.043+j*.029,.007,.117,.013,.003)
    box(2,0,-.089,s*.064,.043,.113,.005)
    for i in range(3):
        box(0,0,-.062-i*.024,s*.068,.03,.009,.004)

start('FieldHand')
ring(12,[(.07,.095,.091,-.255,-.357),(.235,.078,.072,-.131,-.255),(.49,.061,.058,-.102,-.103),(.546,.059,.051,-.081,-.077)],12,2)
# Axis 2 uses (vertical,horizontal) offsets.
ball(0,-.049,-.069,.562,.067,.062,.091)
for j in range(4):
    ball(1,.009,-.067,.51+j*.032,.073,.023,.017)
ball(1,-.068,-.019,.552,.024,.051,.071)
box(11,-.077,-.07,.49,.044,.064,.038,.012)

start('Tide')
# First-person stylised prop and glove, pivot at the wrist.
ring(12,[(-.32,.091,.095,-.15,.14),(-.15,.073,.078,-.093,.082),
         (-.065,.062,.064,-.046,.042),(0,.05,.052)],12,2)
rod(0,.017,-.022,-.027,.065,.048,2,12)
ball(1,0,0,.038,.062,.066,.079)
box(0,0,.005,.066,.061,.172,.046,.011)
for i in range(4):
    ball(0,-.034,.047-i*.03,.073,.038,.018,.037)
    box(2,-.06,.047-i*.03,.06,.012,.015,.025,.005)
ball(1,-.044,.038,.021,.03,.022,.052)
box(6,0,-.081,.066,.07,.014,.054,.006)
box(1,0,.092,.066,.108,.02,.062,.01)
box(9,0,.105,.066,.078,.009,.042,.005)
for s in (-1,1):
    a=(-.038,.109,.066)
    b=(.038,.109,.066)
    c=(.026,.266,.066)
    d=(-.035,.341,.066)
    e=(-.008,.122,.066+s*.012)
    f=(-.012,.26,.066+s*.008)
    for col,face in [(2,(a,b,e)),(30,(b,c,f,e)),(5,(c,d,f)),(28,(a,e,f,d))]:
        poly(col,*(face if s>0 else reversed(face)))

start('Street')
for s in (-1,1):
    for t in (-1,1):
        for x,z,w,d in [(s*6.5,t*43,.11,72),(s*43,t*6.5,72,.11),(s*.13,t*43,.092,72),(s*43,t*.13,72,.092)]:
            box(18 if min(abs(x),abs(z))<1 else 4,x,.074,z,w,.005,d)
        for j in range(14):
            z=t*(10+j*5)
            box(4,s*3.3,.074,z,.103,.005,2.5)
            box(4,z,.074,s*3.3,2.5,.005,.103)
        for j in range(5):
            box(5,s*(.88+1.14*j),.075,t*7.94,.59,.005,1.3)
            box(5,t*7.94,.075,s*(.88+1.14*j),1.3,.005,.59)
        for j in range(36):
            box(3 if j%4>1 else 18,s*7.19,.086,t*(8+j*2),.36,.172,1.96)
            box(3 if j%4>1 else 18,t*(8+j*2),.086,s*7.19,1.96,.172,.36)
        for j in range(3):
            x,z=s*7.48,t*(10+j*23)
            rod(1,x,3,z,.077,6)
            rod(1,x,.5,z,.153,1)
            rod(18,x,.68,z,.157,.24)
            box(1,x-s*.92,6,z,2,.117,.122)
            box(0,x-s*1.8,5.95,z,.8,.14,.35)
            box(5,x-s*1.8,5.87,z,.68,.036,.26)
            box(1,x,4.43,z,1.56,.059,.06)
            box(8 if s>0 else 23,x+s*.48,3.38,z,.82,2.04,.044)
            box(18,x+s*.48,2.47,z-.03,.82,.151,.033)
            for i in range(3):
                box(4,x+s*.48,3.94-i*.15,z-.03,.45,.075,.042)
# Elevated utility crossing and suspended district number
for s in (-1,1):
    for z in (22,24):
        box(1,s*7.63,3.35,z,.38,6.7,.38)
        box(18,s*7.63,1,z,.4,1.94,.4)
        for y in (.52,1.43):
            box(0,s*7.63,y,z,.42,.29,.42)
        box(1,0,6.6,z,15.8,.34,.35)
        rod(23,0,7.16,z,.29,16,0,14)
        for i in range(-7,8,2):
            rod(2,i,7.16,z,.334,.112,0,14)
    box(1,s*7.63,5.24,23,.38,.35,2.27)
box(1,0,6.34,23,16,.17,2.4)
box(8,0,5.9,21.72,5.6,1.64,.16)
box(18,-2.15,5.9,21.625,1.23,1.64,.05)
for s in (-1,1):
    box(5,s*.39,5.88,21.62,.14,1.02,.04)
    box(5,0,5.88+s*.5,21.62,.91,.14,.04)
box(5,1.34,6.38,21.62,.94,.14,.04)
for i in range(10):
    box(5,1.73-i*.05,6.32-i*.103,21.62,.16,.117,.04)
for i in range(3):
    box(5,-2.14,5.6+i*.3,21.58,.72,.13,.05)
# A one-storey architectural module, repeated on each existing building.
for s in (-1,1):
    for z in (-12,-5,5,12,19,32,42):
        x=s*6.12
        box(0,x,.076,z,.48,.006,.83)
        for i in range(7):
            box(2,x,.081,z+.103*(i-3),.45,.008,.043)
    for z in (-9.6,9.6,12.1,14.6):
        x=s*6.84
        rod(1,x,.45,z,.081,.78)
        rod(18,x,.71,z,.085,.108)
        rod(3,x,.83,z,.087,.026)
start('Floor')
for s in (-1,1):
    for y in (.09,2.91):
        box(2,0,y,s*3.57,7.31,.158,.18)
        box(2,s*3.57,y,0,.18,.158,7.31)
    for i in range(-2,3):
        x=i*1.36
        for a,b,c,d in [(x,s*3.56,1.23,.1),(s*3.56,x,.1,1.23)]:
            box(10,a,1.59,b,c,1.86,d)

        box(27 if i%3 else 8,x,1.62,s*3.62,1.114,1.64,.033)
        box(27 if i%2 else 28,s*3.62,1.62,x,.033,1.64,1.114)
        box(1,x,2,s*3.645,1.21,.074,.044)
        box(1,s*3.645,2,x,.044,.074,1.21)
    box(4,s*3.5,1.5,3.5,.36,3,.36)
    box(4,s*3.5,1.5,-3.5,.36,3,.36)
    box(3,0,.62,s*3.61,7.25,.122,.31)
    box(3,s*3.61,.62,0,.31,.122,7.25)
    box(11,0,.386,s*3.51,7,.45,.04)
    box(11,s*3.51,.386,0,.04,.45,7)
    box(2,0,2.682,s*3.51,7,.338,.04)
    box(2,s*3.51,2.682,0,.04,.338,7)
start('Lobby')
for s in (-1,1):
    box(1,0,1.38,s*3.68,3.02,2.76,.11)
    box(8,0,1.34,s*3.76,2.72,2.61,.065)
    box(1,0,1.34,s*3.801,.1,2.67,.06)
    box(18,0,2.79,s*4,4.38,.18,1.04)
    box(1,s*3.73,1.38,0,.16,2.76,3.94)
    for i in range(10):
        box(2,s*3.83,.22+i*.233,0,.08,.074,3.78)
    box(6,s*3.94,2.79,0,.99,.18,4.33)
start('Roof')
box(2,-1,1,0,3.35,1.73,2.44)
for i in range(8):
    box(0,-1,.43+i*.159,-1.229,2.84,.085,.04)
for x in (1,2.35):
    rod(1,x,.86,1,.57,1.48)
    rod(3,x,1.61,1,.61,.12)
rod(1,-2,3.1,0,.07,6)
rod(7,-2,6.18,0,.099,.22)
for y in (3,4.4,5.3):
    box(2,-2,y,0,1.8,.068,.075)
for name,col in [('Freight',23),('Cargo',8)]:
    start(name)
    box(col,0,1.25,0,2.46,2.5,6.04)
    for s in (-1,1):
        for i in range(23):
            box(col,s*1.245,1.25,i*.246-2.706,.077,2.32,.123)
        for y in (.09,2.43):
            box(1,s*1.25,y,0,.116,.142,6.13)
            box(1,0,y,s*3.043,2.53,.142,.095)
        for x in (-1.16,-.75,-.12,.12,.75,1.16):
            rod(3,x,1.25,s*3.065,.033,2.3)
        box(4,.46,1.81,s*3.032,.41,.42,.021)
        box(18,.46,1.91,s*3.05,.36,.122,.021)
        box(4,s*1.296,1.7,.8,.026,.562,1.85)
        for i in range(3):
            box(col,s*1.313,1.7,.23+i*.36,.02,.477,.169)
start('Cypress')
rng=random.Random(71)
ring(15,[(0,.205,.18),(1.6,.125,.13),(4.7,.065,.054),(6.8,.018,.017)],11)
for i in range(86):
    y=1.22+i*.064
    t=i*2.4
    r=(1.11-.73*(i/86)**2)*rng.uniform(.6,1.15)
    x,z=r*cos(t),r*sin(t)
    ring(15,[(y,.042,.032),(y+.64,.012,.01,x,z)],5)
    for j in range(3):
        f=.3+j*.31
        w=rng.uniform(.35,.6)*(1-i/200)
        a,b=x*f,z*f
        ring(rng.choice([19,19,20,20,21]),[(y+.21*f,w*.4,w*.48,a,b),
            (y+.29+.42*f,w,w*.91,a,b),(y+.61+.51*f,w*.31,w*.39,a+.08,b+.08)],
            6,angle=t+j)
start('DistantCypress')
rod(15,0,1.3,0,.16,2.6,n=6)
for i in range(19):
    a=i*2.4
    w=1-i*.028
    h=1.3+i*.29
    x,z=.55*w*cos(a),.55*w*sin(a)
    ring(19+i%3,[(h,.31*w,.33*w,x,z),(h+.58,.77*w,.67*w,x,z),
         (h+1.27,.16*w,.12*w,x,z)],6,angle=a)
start('Horizon')
rng=random.Random(177)
for layer in range(2):
    rows=[]
    for j in range(7):
        row=[]
        for i in range(240):
            a=2*pi*i/240
            h=32+layer*21+11*sin(5*a+layer)+6*cos(11*a)+3*sin(29*a+layer)+rng.uniform(-2,2)
            radius=114+layer*48+j*7+6*sin(13*a+j*.54)+rng.uniform(-2,2)
            row.append((radius*sin(a),h*j/6-4,radius*cos(a)))
        if rows:
            for k in range(240):
                poly(31 if not layer else 27,rows[-1][k-1],row[k-1],row[k],rows[-1][k])
        rows.append(row)
for i in range(55):
    t=i*2*pi/55
    h=rng.uniform(8,36)
    x,z=109*sin(t),109*cos(t)
    box(31 if i%3 else 2,x,h/2-2,z,10,h+4,10)
    box(1,x,h+.4,z,6,.8,5)
    for j in range(1,int(h/4)):
        box(28,x,j*4,z,10.15,1.7,10.15)
box(19,0,-.24,0,360,.26,360)

def build():
    out=root.parent/'CitySniper/Assets/Resources/Harbor07'
    out.mkdir(parents=True,exist_ok=True)
    data=bytearray(struct.pack('<ii',len(palette),len(models)))
    for hexcolor in palette:
        data.extend(bytes.fromhex(hexcolor))
    for name,tri in models.items():
        data.extend(struct.pack('<B',len(name))+name.encode()+struct.pack('<i',len(tri)))
        for c,a,b,d in tri:
            data.extend(struct.pack('<B9f',c,*a,*b,*d))
        print(name,len(tri))
    (out/'District.bytes').write_bytes(data)
    if '--obj' in sys.argv:
        export=root/'Harbor07_OBJ'
        export.mkdir(exist_ok=True)
        with (export/'District.mtl').open('w') as m:
            for j,p in enumerate(palette):
                print('newmtl c'+str(j),'Kd '+' '.join(str(round(q/255,5)) for q in bytes.fromhex(p)),sep='\n',file=m)
        for name,tri in models.items():
            with (export/(name+'.obj')).open('w') as f:
                print('mtllib District.mtl',file=f)
                for c,a,b,d in tri:
                    for x,y,z in (a,b,d):
                        print('v',-x,y,z,file=f)
                    print('usemtl c'+str(c),'f -3 -1 -2',sep='\n',file=f)
if __name__=='__main__':
    build()

