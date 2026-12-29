# Tiling surfaces drawn from numbers: colour (grey round 1, tinted by the house) and height, for the game and for the proof alike.
import numpy as np,sys,os,scipy.fft as S
from PIL import Image
O=sys.argv[1]; os.makedirs(O,exist_ok=True); rng=np.random.default_rng(7)
def noise(n,s,seed=0): 
    
    w=S.fft2(np.random.default_rng(seed).standard_normal((n,n),dtype='f4'),workers=-1); f=np.exp(-2*(np.pi*s*np.fft.fftfreq(n))**2); g=S.ifft2(w*f[:,None]*f[None,:],workers=-1).real.astype('f4'); return g/g.std()
def fractal(n,seed,top=200): return sum(noise(n,top/2**k,seed+k)*.55**k for k in range(6))/2
def save(name,col,h):
    # col: n,n,3 multiplier (1 = the tint itself), stored at half so it can brighten
    Image.fromarray((np.clip(col*.5,0,1)*255).astype('u1')).save(f'{O}/{name}.png'); h=(h-h.min())/(np.ptp(h)+1e-9); Image.fromarray((h*255).astype('u1')).save(f'{O}/{name}_h.png')
def bond(n,cols,rows,joint_x,joint_y,tone,hue,edge,seed,smear):
    # running bond; joint in fractions of a brick
    r=np.random.default_rng(seed); y,x=np.mgrid[0:n,0:n]/n
    wob=noise(n,18,seed+9)*.012; wob2=noise(n,18,seed+11)*.03
    v=(y*rows+wob2)%rows; row=v.astype(int); fv=v-row; u=(x*cols+(row%2)*.5+wob)%cols; c=u.astype(int); fu=u-c
    t=r.normal(0,tone,(rows,cols))[row,c]; hu=r.normal(0,hue,(rows,cols))[row,c]; lift=r.normal(0,.12,(rows,cols))[row,c]
    d=np.minimum(np.minimum(fu,1-fu)/joint_x,np.minimum(fv,1-fv)/joint_y)+noise(n,2.5,seed+3)*edge
    b=np.clip((d-.75)*2.2,0,1); f=fractal(n,seed+20)
    face=1+t+.05*f+.05*noise(n,1.2,seed+5)
    mort=.86+.06*f+.05*noise(n,1.5,seed+6); sm=np.clip(noise(n,30,seed+8)*.8-1+smear,0,1)*np.clip(1.5-d*.4,0,1)
    b2=b*(1-sm*.8)
    col=np.stack([face*(1+hu),face,face*(1-1.3*hu)],-1)*b2[...,None]+np.stack([mort*1.0,mort*.99,mort*.97],-1)*(1-b2[...,None])
    pits=np.clip(noise(n,2,seed+7)-2.1,0,1); return col-pits[...,None]*.2,b*(1+lift)+.12*noise(n,1.5,seed+13)*b+.1*f-pits*.6
N=2048
save('Brick',*bond(N,8,24,.045,.13,.13,.014,.18,1,.55))      # 2.0 x 2.04 m
save('Block',*bond(N,8,16,.03,.06,.095,.008,.25,40,1.05))      # 3.2 x 3.2 m
save('Stone',*bond(N,6,12,.006,.012,.045,.008,.0,80,.0))      # 3.6 x 3.6 m
f=fractal(N,100,300); fine=noise(N,1.3,120); crack=np.abs(noise(N,60,130)+.3*noise(N,8,131)); line=np.clip(1-crack/.018,0,1)*np.clip(noise(N,120,133)*2-1,0,1)
patch=np.clip((noise(N,70,140)+.35*noise(N,9,141)-2.55)*9,0,1)  # render that has come off
bc,bh=bond(N,16,40,.045,.13,.07,.014,.18,150,.6)
p=1+.075*f+.025*fine-line*.25; pc=np.stack([p,p*(1-.012*f),p*(1-.03*f)],-1)
save('Plaster',pc*(1-patch[...,None])+bc*np.array([.86,.8,.72])*patch[...,None],(1-patch)*(3+.12*f+.12*fine-line*.8)+patch*bh)   # 4 m
form=(np.mgrid[0:N,0:N][0]/N*13%1); board=np.random.default_rng(3).normal(0,.03,13)[(np.mgrid[0:N,0:N][0]*13//N)]
p=1+.09*fractal(N,200)+.04*noise(N,1.3,210)+board-.15*np.clip(1-form/.02,0,1); holes=np.clip(noise(N,2.2,211)-2.4,0,1); save('Concrete',np.repeat((p-holes*.3)[...,None],3,2),fractal(N,200)*.2+.15*noise(N,1.3,210)-holes+board*4)  # 2 m
# Roof: square concrete slabs with tar joints, or bare screed under dust
y,x=np.mgrid[0:N,0:N]/N; k=5; ix,iy=(x*k).astype(int),(y*k).astype(int); fx,fy=x*k%1,y*k%1; d=np.minimum(np.minimum(fx,1-fx),np.minimum(fy,1-fy))+noise(N,6,300)*.006
j=np.clip((d-.012)/.012,0,1); t=np.random.default_rng(5).normal(0,.05,(k,k))[iy,ix]; f=fractal(N,310,350); dust=np.clip(f*.9+.35,0,1); p=(1+t+.06*f+.04*noise(N,1.5,311))*j+.5*(1-j); p=p*(1-dust*.75)+(1.07+.03*noise(N,3,312))*dust*.75
save('Roof',np.stack([p*1.0,p*.985,p*(.95-.03*dust)],-1),j*.6*(1-dust)+dust*.7+.1*noise(N,2,313))  # 4 m
# Corrugated shutter: slats of 8 cm, tile 2 m
s=np.sin(y*25*2*np.pi); dent=noise(N,90,400); rust=np.clip((fractal(N,410,120)-.75)*2.5,0,1); base=1+.05*s+.05*fractal(N,420)
def rusty(b,rust,k=.85): r=np.stack([b*.0+.72,b*0+.45,b*0+.31],-1)*(1+.25*noise(N,3,430)[...,None]); return np.repeat(b[...,None],3,2)*(1-k*rust[...,None])+r*k*rust[...,None]
save('Shutter',rusty(base-.12*(s<-.8),rust*.5),s*.5+dent*.15)
# Painted sheet steel, pressed panels of 1 x .7 m, tile 2 x 2.1
fx,fy=(x*2)%1,(y*3)%1; d=np.minimum(np.minimum(fx,1-fx),np.minimum(fy,1-fy)); rim=np.clip((d-.05)/.03,0,1)-np.clip((d-.13)/.03,0,1); rust=np.clip((fractal(N,440,160)-.45)*2.2,0,1); rust=np.maximum(rust,np.clip((.05-d)*20,0,1)*np.clip(noise(N,40,441),0,1)*.7)
save('Sheet',rusty(1+.07*fractal(N,450)-.05*rim,rust),rim+noise(N,60,451)*.1-rust*.1)
rust=np.clip((fractal(N,460,140)-.9)*2,0,1); sp=np.round(noise(N,12,470)*1.2)/25; save('Zinc',rusty(1+sp*.5+.06*fractal(N,480),rust*.8),noise(N,60,481))
p=1+.05*fractal(N,500)+.02*noise(N,1,501); save('Plastic',np.repeat(p[...,None],3,2),p)
w=np.sin(x*400*np.pi)*np.sin(y*400*np.pi); p=1+.08*fractal(N,510)+.03*w; save('Cloth',np.repeat(p[...,None],3,2),w)
p=1+.08*fractal(N,520)+.015*noise(N,1.5,521); save('Inside',np.repeat(p[...,None],3,2),p)
# Masks: window bars (1.1 m), pierced blocks (.9 m), alpha in the image itself
m=512; y,x=np.mgrid[0:m,0:m]/m; bars=(np.abs((x*10)%1-.5)<.065)|(np.abs((y*2.5)%1-.5)<.03); Image.fromarray((bars*255).astype('u1')).save(f'{O}/Bars_a.png')
u,v=(x*3)%1-.5,(y*3)%1-.5; r=np.hypot(u,v); hole=(np.maximum(abs(u),abs(v))<.40)&~(np.abs(np.abs(u)-np.abs(v))<.07)&(r>.12); Image.fromarray((~hole*255).astype('u1')).save(f'{O}/Lattice_a.png')
# Ground: packed dust with stones and litter-coloured specks, 8 m; worn asphalt under blown sand, 8 m
f=fractal(N,600,300); st=np.clip(noise(N,2.2,610)-1.7,0,1); st2=np.clip(noise(N,5,611)-2.2,0,1); tr=noise(N,25,612); p=1+.07*f+.05*noise(N,1.2,613)+.03*tr
save('Ground',np.stack([p+.18*st,p*(1-.01*f)+.17*st,p*(1-.03*f)+.17*st],-1)-.15*st2[...,None],.3*f+st*1.2+st2*2+.1*noise(N,1.2,613)+.15*tr)
f=fractal(N,700,350); g=noise(N,1.1,710); cr=np.abs(noise(N,45,720)+.35*noise(N,7,721)); cr=np.clip(1-cr/.02,0,1); pt=np.clip((noise(N,60,730)-1.6)*8,0,1); a=1+.10*f+.10*g-.35*cr-.18*pt
save('Asphalt',np.repeat(a[...,None],3,2),g*.3-cr-pt*.5)
