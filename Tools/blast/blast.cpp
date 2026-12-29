// Holdfast's explosion simulator.
//
// Air, dust and hot gas on a staggered grid: an exact pressure solve in the
// sine/cosine basis, MacCormack transport, and ballistic parcels of earth that
// drag the air with them and shed dust along the way. Each saved moment is
// rendered from the field camera's fixed pitch and lit separately from six
// sides, so the game can relight it under any sun.
//
//   blast <scene> <out folder> [key=value ...]
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <map>
#include <random>
#include <string>
#include <vector>
#include <sys/stat.h>
#include <fftw3.h>
#include <omp.h>

using std::max; using std::min; using std::vector; using std::string;
typedef std::mt19937 Rng;
static const float PI=3.14159265f;

static std::map<string,double> options;
static double opt(const char* key,double value) { auto it=options.find(key); return it==options.end() ? value : it->second; }
static float clampf(float v,float a,float b) { return v<a ? a : v>b ? b : v; }
static float smooth(float a,float b,float v) { float t=clampf((v-a)/(b-a),0,1); return t*t*(3-2*t); }
static double now() { return omp_get_wtime(); }
// The smoke of something that flies past has no ends. Its world closes on itself along x.
static bool ring=false;

struct V3 { float x=0,y=0,z=0; };
static V3 operator+(V3 a,V3 b) { return {a.x+b.x,a.y+b.y,a.z+b.z}; }
static V3 operator-(V3 a,V3 b) { return {a.x-b.x,a.y-b.y,a.z-b.z}; }
static V3 operator*(V3 a,float s) { return {a.x*s,a.y*s,a.z*s}; }
static float dot(V3 a,V3 b) { return a.x*b.x+a.y*b.y+a.z*b.z; }
static float len(V3 a) { return sqrtf(dot(a,a)); }
static V3 unit(V3 a) { float l=len(a); return l>1e-12f ? a*(1/l) : V3{0,1,0}; }

static int clampi(int v,int a,int b) { return v<a ? a : v>b ? b : v; }
struct Block { float* a=nullptr; size_t n=0;
    void size(size_t count) { n=count; a=(float*)fftwf_malloc(count*sizeof(float)); zero(); }
    void zero() {
#pragma omp parallel for schedule(static)
        for (size_t i=0;i<n;i++) a[i]=0; }
    float& operator[](size_t i) { return a[i]; }
    float operator[](size_t i) const { return a[i]; } };

typedef float v4 __attribute__((vector_size(16)));
enum { SOIL, PALE, HEAT, FUEL };
static inline v4 all(float f) { return v4{f,f,f,f}; }
static inline v4 pick(v4 a,v4 b,bool low) { auto m=low ? a<b : a>b; return (v4)(((__v4si)a & m)|((__v4si)b & ~m)); }

struct Parcel { V3 p,v; float mass;   // kg of earth it carries
    float stop;                       // metres of air that slow it, roughly
    float shed;                       // dust lost to the air, per second at speed
    float kappa;                      // square metres of cover per kilogram
    float pale; float hot; float fuel=0; };

static double clockAt[8]; static const char* clockName[8]={"fly","forces","fft","scalars","velocity","refresh","stir","shots"};
struct Tick { int n; double a; Tick(int k):n(k),a(now()){} ~Tick(){ clockAt[n]+=now()-a; } };

struct Cube { v4* a=nullptr; size_t n=0;
    void size(size_t count) { n=count; a=(v4*)fftwf_malloc(count*sizeof(v4)); clear(); }
    void clear()
    {
#pragma omp parallel for schedule(static)
        for (size_t i=0;i<n;i++) a[i]=all(0);
    }
    v4& operator[](size_t i) { return a[i]; } const v4& operator[](size_t i) const { return a[i]; } };

// Air speed and dust sit at cell centres, four numbers together, so one look-up
// fetches them all. The pressure works on the faces between cells.
struct Sim {
    int X,Y,Z; float h; V3 org; size_t N;
    Cube air,once,next, dust,dust1,dust2, push; Block p,swell; vector<V3> from;
    vector<uint8_t> live,held,was; vector<int> list; int BX,BY,BZ;
    fftwf_plan fwd,inv; vector<float> lx,ly,lz;
    vector<Parcel> parcels,sorted; vector<float> litter; // dry dust left on the ground, kg/m2
    float time=0; Rng rng; V3 gale{0,0,0};
    float climb,climbTime,climbWide,climbTop,buoyancy,cooling,radiate,weight,settle,confine,draw,groundDrag,burn,soot,swelling,slump,slumpTop,rich,flame,kindle,uneven,choke,cloak;

    size_t at(int i,int j,int k) const { return i+(size_t)X*(j+(size_t)Y*k); }

    void init(int x,int y,int z,float cell,int seed)
    {
        X=x; Y=y; Z=z; h=cell; org={-X*h/2,0,-Z*h/2}; N=(size_t)X*Y*Z; rng.seed(seed);
        for (Cube* c:{&air,&once,&next,&dust,&dust1,&dust2,&push}) c->size(N);
        p.size(N); swell.size(N); from.resize(N);
        BX=(X+7)/8; BY=(Y+7)/8; BZ=(Z+7)/8; live.assign((size_t)BX*BY*BZ,0); was=held=live;
        fftwf_init_threads(); fftwf_plan_with_nthreads(omp_get_max_threads());
        // Trying every plan for a new grid takes longer than the run it speeds up.
        fftwf_set_timelimit(opt("plan",30));
        fftwf_import_wisdom_from_filename("/data/blast.wisdom");
        fwd=fftwf_plan_r2r_3d(Z,Y,X,p.a,p.a,FFTW_RODFT10,FFTW_REDFT11,ring ? FFTW_R2HC : FFTW_RODFT10,FFTW_MEASURE);
        inv=fftwf_plan_r2r_3d(Z,Y,X,p.a,p.a,FFTW_RODFT01,FFTW_REDFT11,ring ? FFTW_HC2R : FFTW_RODFT01,FFTW_MEASURE);
        fftwf_export_wisdom_to_filename("/data/blast.wisdom");
        lx.resize(X); ly.resize(Y); lz.resize(Z);
        for (int i=0;i<X;i++) lx[i]=2-2*cosf(ring ? 2*PI*i/X : (i+1)*PI/X);
        for (int j=0;j<Y;j++) ly[j]=2-2*cosf((j+.5f)*PI/Y);
        for (int k=0;k<Z;k++) lz[k]=2-2*cosf((k+1)*PI/Z);
        litter.assign((size_t)X*Z,(float)opt("litter",.05));
        buoyancy=opt("buoyancy",90); cooling=opt("cooling",.8); radiate=opt("radiate",1.4); weight=opt("weight",.6);
        climb=opt("climb",30); climbTime=opt("climbtime",.6); climbWide=opt("climbwide",3); climbTop=opt("climbtop",11);
        settle=opt("settle",.3); confine=opt("confine",.3); draw=opt("lift",4);
        groundDrag=opt("grounddrag",.02); burn=opt("burn",0); soot=opt("soot",.12); swelling=opt("swelling",0);
        rich=opt("rich",2); flame=opt("flame",1.05); kindle=opt("kindle",5); uneven=opt("uneven",.4); choke=opt("choke",1); cloak=opt("cloak",2); slump=opt("slump",0); slumpTop=opt("slumptop",3);
    }

    // Empties the box for the next take.
    void again(int seed)
    {
        for (Cube* c:{&air,&once,&next,&dust,&dust1,&dust2,&push}) c->clear();
        p.zero(); swell.zero(); live.assign(live.size(),0); was=held=live; list.clear(); parcels.clear(); sorted.clear();
        litter.assign(litter.size(),(float)opt("litter",.05)); time=0; rng.seed(seed);
    }

    // A cloud that has outgrown its box goes on in one twice as large, with cells twice as wide.
    // The first moments keep the fine detail and the later ones have room.
    bool full() const
    {
        int edge=max(1,(int)(opt("margin",.12)*BX));
        for (int k=0;k<BZ;k++) for (int j=0;j<BY;j++) for (int i=0;i<BX;i++)
            if (held[i+(size_t)BX*(j+(size_t)BY*k)] && min(min(i,BX-1-i),min(k,BZ-1-k))<edge) return true;
        return false;
    }
    void widen()
    {
        for (Cube* c:{&dust,&air})
        {
            v4* a=c->a; v4* b=once.a;
#pragma omp parallel for schedule(static)
            for (int k=0;k<Z;k++) for (int j=0;j<Y;j++) for (int i=0;i<X;i++)
            {
                int x=2*i-X/2,y=2*j,z=2*k-Z/2; v4 sum=all(0);
                if (x>=0 && x<X-1 && y<Y-1 && z>=0 && z<Z-1) for (int n=0;n<8;n++) sum+=a[at(x+(n&1),y+(n>>1&1),z+(n>>2))];
                b[at(i,j,k)]=sum*all(.125f);
            }
            std::swap(c->a,once.a);
        }
        for (Cube* c:{&once,&next,&dust1,&dust2,&push}) c->clear();
        swell.zero(); vector<float> loose((size_t)X*Z,(float)opt("litter",.05));
        for (int k=0;k<Z;k++) for (int i=0;i<X;i++)
        {
            int x=2*i-X/2,z=2*k-Z/2; if (x<0 || x>=X-1 || z<0 || z>=Z-1) continue;
            float sum=0; for (int n=0;n<4;n++) sum+=litter[x+(n&1)+(size_t)X*(z+(n>>1))]; loose[i+(size_t)X*k]=.25f*sum;
        }
        litter.swap(loose); h*=2; org=org*2; std::fill(live.begin(),live.end(),1); refresh();
    }

    // The cell this point lies in along x, and the step to the one beside it.
    static inline int column(float& x,int DX,ptrdiff_t& e)
    {
        e=1; if (!ring) { x=clampf(x,0,DX-1.001f); return (int)x; }
        x-=DX*floorf(x/DX); int i=(int)x; if (i>=DX) { x=0; i=0; }
        if (i==DX-1) e=1-DX;
        return i;
    }
    static inline v4 tri(const v4* a,int DX,int DY,int DZ,float x,float y,float z)
    {
        ptrdiff_t e; int i=column(x,DX,e); y=clampf(y,0,DY-1.001f); z=clampf(z,0,DZ-1.001f);
        int j=(int)y,k=(int)z; v4 fx=all(x-i),fy=all(y-j),fz=all(z-k);
        size_t dy=DX,dz=(size_t)DX*DY; const v4* c=a+i+dy*j+dz*k; const v4* d=c+e;
        v4 a0=c[0]+fx*(d[0]-c[0]), a1=c[dy]+fx*(d[dy]-c[dy]);
        v4 b0=c[dz]+fx*(d[dz]-c[dz]), b1=c[dz+dy]+fx*(d[dz+dy]-c[dz+dy]);
        v4 f0=a0+fy*(a1-a0), f1=b0+fy*(b1-b0);
        return f0+fz*(f1-f0);
    }
    inline void bounds(const v4* a,float x,float y,float z,v4& lo,v4& hi) const
    {
        ptrdiff_t step; int i=column(x,X,step); y=clampf(y,0,Y-1.001f); z=clampf(z,0,Z-1.001f);
        size_t dy=X,dz=(size_t)X*Y; const v4* c=a+i+dy*(int)y+dz*(int)z; const v4* d=c+step;
        const v4* e[8]={c,d,c+dy,d+dy,c+dz,d+dz,c+dz+dy,d+dz+dy};
        lo=hi=*e[0]; for (int n=1;n<8;n++) { lo=pick(lo,*e[n],true); hi=pick(hi,*e[n],false); }
    }
    // Points are in cell units with centres at whole numbers.
    inline V3 wind(float x,float y,float z) const { v4 a=tri(air.a,X,Y,Z,x,y,z); if (y<0) a[1]*=max(0.f,1+2*y); return {a[0],a[1],a[2]}; }

    template<class F> void each(bool everywhere,F f)
    {
        size_t blocks=live.size();
#pragma omp parallel for schedule(dynamic,4)
        for (size_t b=0;b<blocks;b++)
        {
            if (!everywhere && !live[b]) continue;
            int bi=b%BX,bj=b/BX%BY,bk=b/((size_t)BX*BY);
            for (int k=bk*8;k<min(Z,bk*8+8);k++) for (int j=bj*8;j<min(Y,bj*8+8);j++)
                f(bi*8,min(X,bi*8+8),j,k,live[b]!=0);
        }
    }
    void refresh()
    {
        // Blocks that hold dust or heat, and their neighbours.
        Tick tick(5);
#pragma omp parallel for schedule(dynamic,16)
        for (size_t b=0;b<live.size();b++)
        {
            int bi=b%BX,bj=b/BX%BY,bk=b/((size_t)BX*BY); bool any=false;
            for (int k=bk*8;k<min(Z,bk*8+8) && !any;k++) for (int j=bj*8;j<min(Y,bj*8+8) && !any;j++)
            {
                const v4* a=&dust[at(bi*8,j,k)]; v4 top=all(0);
                for (int i=0;i<min(8,X-bi*8);i++) top=pick(top,a[i],false);
                any=top[0]>2e-4f || top[1]>2e-4f || top[2]>2e-3f || top[3]>2e-4f;
            }
            held[b]=any;
        }
        was=live;
#pragma omp parallel for schedule(static)
        for (int bk=0;bk<BZ;bk++) for (int bj=0;bj<BY;bj++) for (int bi=0;bi<BX;bi++)
        {
            uint8_t any=0;
            for (int c=max(0,bk-1);c<=min(BZ-1,bk+1);c++) for (int b=max(0,bj-1);b<=min(BY-1,bj+1);b++)
                for (int a=ring ? bi-1 : max(0,bi-1);a<=(ring ? bi+1 : min(BX-1,bi+1));a++) any|=held[(a+BX)%BX+(size_t)BX*(b+(size_t)BY*c)];
            live[bi+(size_t)BX*(bj+(size_t)BY*bk)]=any;
        }
#pragma omp parallel for schedule(dynamic,16)
        for (size_t b=0;b<live.size();b++) if (was[b] && !live[b])
        {
            int bi=b%BX,bj=b/BX%BY,bk=b/((size_t)BX*BY);
            for (int k=bk*8;k<min(Z,bk*8+8);k++) for (int j=bj*8;j<min(Y,bj*8+8);j++) for (int i=bi*8;i<min(X,bi*8+8);i++)
            { size_t n=at(i,j,k); dust[n]=dust1[n]=dust2[n]=all(0); }
        }
    }
    // Once nothing drives a cloud any more its small eddies die out and the dust between them mixes.
    float lively() const { float calm=opt("calm",1e6); return time>calm ? expf(-(time-calm)*(float)opt("rest",.9)) : 1; }
    bool alive(int i,int j,int k) const
    { return live[min(i,X-1)/8+(size_t)BX*(min(j,Y-1)/8+(size_t)BY*(min(k,Z-1)/8))]; }

    // Follow the air back, forward again, and remove half the error. A value
    // outside its surroundings falls back to the plain step.
    void advect(float dt)
    {
        float c=dt/h,sharp=.5f*lively(); double a0=now();
        each(false,[&](int a,int b,int j,int k,bool) { for (int i=a;i<b;i++)
        {
            size_t n=at(i,j,k); V3 v=wind(i,j,k); v.y-=settle; V3 m=wind(i-.5f*c*v.x,j-.5f*c*v.y,k-.5f*c*v.z); m.y-=settle;
            V3 q={i-c*m.x,max(-.5f,j-c*m.y),k-c*m.z}; from[n]=q; dust1[n]=tri(dust.a,X,Y,Z,q.x,q.y,q.z);
        }});
        each(false,[&](int a,int b,int j,int k,bool) { for (int i=a;i<b;i++)
        {
            size_t n=at(i,j,k); V3 v=wind(i,j,k); v.y-=settle; V3 m=wind(i+.5f*c*v.x,j+.5f*c*v.y,k+.5f*c*v.z); m.y-=settle;
            v4 back=tri(dust1.a,X,Y,Z,i+c*m.x,max(-.5f,j+c*m.y),k+c*m.z);
            v4 value=dust1[n]+sharp*(dust[n]-back),lo,hi; bounds(dust.a,from[n].x,from[n].y,from[n].z,lo,hi);
            auto good=(value>=lo)&(value<=hi); dust2[n]=(v4)(((__v4si)value & good)|((__v4si)dust1[n] & ~good));
        }});
        std::swap(dust.a,dust2.a); clockAt[3]+=now()-a0; a0=now();
        each(true,[&](int a,int b,int j,int k,bool on) { for (int i=a;i<b;i++)
        {
            size_t n=at(i,j,k); v4 v=air[n];
            if (!on && (fabsf(v[0])+fabsf(v[1])+fabsf(v[2]))*c<.05f) { once[n]=v; continue; }
            V3 m={v[0],v[1],v[2]}; if (on) m=wind(i-.5f*c*m.x,j-.5f*c*m.y,k-.5f*c*m.z);
            V3 q={i-c*m.x,max(-.5f,j-c*m.y),k-c*m.z}; from[n]=q; once[n]=tri(air.a,X,Y,Z,q.x,q.y,q.z);
        }});
        each(true,[&](int a,int b,int j,int k,bool on) { for (int i=a;i<b;i++)
        {
            size_t n=at(i,j,k); if (!on) { next[n]=once[n]; continue; }
            v4 v=air[n]; V3 m=wind(i+.5f*c*v[0],j+.5f*c*v[1],k+.5f*c*v[2]);
            v4 back=tri(once.a,X,Y,Z,i+c*m.x,max(-.5f,j+c*m.y),k+c*m.z);
            v4 value=once[n]+.5f*(v-back),lo,hi; bounds(air.a,from[n].x,from[n].y,from[n].z,lo,hi);
            auto good=(value>=lo)&(value<=hi); next[n]=(v4)(((__v4si)value & good)|((__v4si)once[n] & ~good));
        }});
        std::swap(air.a,next.a); clockAt[4]+=now()-a0;
    }

    // Heavy soil sinks through the air that carries it. It comes down in streaks, because some of it is coarser, and
    // raises some pale dust where it lands. Fine dust stays up.
    void rain(float dt)
    {
        const float sink=(float)opt("sink",0)*smooth(opt("sinkfrom",.7),opt("sinkfull",2),time); if (sink<=0) return;
        const float raised=opt("raised",.25),spread=opt("coarse",.5),fine=C/(float)opt("streaks",2.4)*h; const size_t dy=X;
#pragma omp parallel for schedule(dynamic,4)
        for (int k=0;k<Z;k++)
        {
            vector<float> way(X);
            for (int i=0;i<X;i++) { v4 e=eddy(i*fine+3,41,k*fine+7); way[i]=sink*expf(spread*e[0])*dt/h; }
            for (int i=0;i<X;i++)
            {
                float left=way[i],landed=0;
                for (int j=0;j<Y && left>0;j++,left-=1) landed+=dust[at(i,j,k)][SOIL]*min(1.f,left);
                if (landed>0) for (int j=0;j<3;j++) dust[at(i,j,k)][PALE]+=landed*raised/3;
            }
            for (int j=0;j<Y;j++) for (int i=0;i<X;i++)
            {
                size_t n=at(i,j,k); int m=(int)way[i]; float f=way[i]-m;
                float a=j+m<Y ? dust[n+m*dy][SOIL] : 0,b=j+m+1<Y ? dust[n+(m+1)*dy][SOIL] : 0; dust[n][SOIL]=a+f*(b-a);
            }
        }
    }

    // Make the flow divergence-free apart from gas released by the blast.
    // Open sides and top, solid ground.
    void project(const V3 at0,float radius,float release)
    {
        Tick tick(2);
        float total=0,over=1/h;
        float rough=opt("rough",.8);
        auto share=[&](int i,int j,int k)
        {
            V3 c={org.x+(i+.5f)*h-at0.x,(j+.5f)*h-at0.y,org.z+(k+.5f)*h-at0.z};
            float r=dot(c,c)/(radius*radius); if (r>=1) return 0.f;
            V3 d=unit(c)*13; v4 e=eddy(d.x+31,d.y+17,d.z+5); // tongues keep their direction
            return (1-r)*(1-r)*max(.05f,1+rough*e[0]+.5f*rough*e[1]);
        };
        if (release>0)
#pragma omp parallel for reduction(+:total)
            for (int k=0;k<Z;k++) for (int j=0;j<Y;j++) for (int i=0;i<X;i++) total+=share(i,j,k);
        float rate=total>0 ? release/(total*h*h*h) : 0; size_t dy=X,dz=(size_t)X*Y;
#pragma omp parallel for schedule(static)
        for (int k=0;k<Z;k++) for (int j=0;j<Y;j++) for (int i=0;i<X;i++)
        {
            size_t n=at(i,j,k); v4 m=air[n];
            float r=i<X-1 ? .5f*(m[0]+air[n+1][0]) : ring ? .5f*(m[0]+air[n+1-X][0]) : m[0], l=i>0 ? .5f*(m[0]+air[n-1][0]) : ring ? .5f*(m[0]+air[n+X-1][0]) : m[0];
            float t=j<Y-1 ? .5f*(m[1]+air[n+dy][1]) : m[1], b=j>0 ? .5f*(m[1]+air[n-dy][1]) : 0;
            float f=k<Z-1 ? .5f*(m[2]+air[n+dz][2]) : m[2], e=k>0 ? .5f*(m[2]+air[n-dz][2]) : m[2];
            float d=(r-l+t-b+f-e)*over; p[n]=rate>0 ? d-rate*share(i,j,k) : d;
            if (swelling>0) p[n]-=swell[n];
        }
        fftwf_execute(fwd);
        float norm=-h*h/((ring ? 4.f : 8.f)*X*Y*Z);
#pragma omp parallel for schedule(static)
        for (int k=0;k<Z;k++) for (int j=0;j<Y;j++) for (int i=0;i<X;i++) p[at(i,j,k)]*=norm/(lx[i]+ly[j]+lz[k]);
        fftwf_execute(inv);
        float half=.5f*over;
#pragma omp parallel for schedule(static)
        for (int k=0;k<Z;k++) for (int j=0;j<Y;j++) for (int i=0;i<X;i++)
        {
            size_t n=at(i,j,k); float m=p[n];
            float r=i<X-1 ? p[n+1] : ring ? p[n+1-X] : -m, l=i>0 ? p[n-1] : ring ? p[n+X-1] : -m, t=j<Y-1 ? p[n+dy] : -m, b=j>0 ? p[n-dy] : m;
            float f=k<Z-1 ? p[n+dz] : -m, e=k>0 ? p[n-dz] : -m;
            air[n]-=v4{(r-l)*half,(t-b)*half,(f-e)*half,0};
        }
    }

    // A repeating cube of swirl, free of divergence, with eddies from a
    // quarter of a metre up to a few metres.
    static const int C=64; vector<v4> cube;
    void swirl(int seed)
    {
        cube.assign((size_t)C*C*C,all(0)); Rng r(seed); std::normal_distribution<float> bell; std::uniform_real_distribution<float> flat(0,1);
        for (int n=0;n<220;n++)
        {
            float k0=1+8*powf(flat(r),1.6f); V3 d=unit({bell(r),bell(r),bell(r)});
            int a=(int)roundf(d.x*k0),b=(int)roundf(d.y*k0),c=(int)roundf(d.z*k0); if (!a && !b && !c) continue;
            V3 k={(float)a,(float)b,(float)c}; float l=len(k);
            V3 e=V3{bell(r),bell(r),bell(r)}; e=unit(e-k*(dot(e,k)/(l*l))); float size=powf(l,-.83f),phase=2*PI*flat(r); v4 way={e.x,e.y,e.z,0};
#pragma omp parallel for schedule(static)
            for (int z=0;z<C;z++) for (int y=0;y<C;y++) for (int x=0;x<C;x++)
                cube[x+(size_t)C*(y+(size_t)C*z)]+=way*all(size*cosf(2*PI*(a*x+b*y+c*z)/C+phase));
        }
        double t=0; for (v4 f:cube) t+=f[0]*f[0]+f[1]*f[1]+f[2]*f[2]; v4 g=all(1/sqrtf(t/cube.size())); for (v4& f:cube) f*=g;
    }
    v4 eddy(float x,float y,float z) const
    {
        x-=C*floorf(x/C); y-=C*floorf(y/C); z-=C*floorf(z/C);
        int i=(int)x%C,j=(int)y%C,k=(int)z%C; x-=(int)x; y-=(int)y; z-=(int)z; v4 r=all(0);
        for (int c=0;c<8;c++)
        {
            float f=((c&1) ? x : 1-x)*((c&2) ? y : 1-y)*((c&4) ? z : 1-z);
            r+=cube[((i+(c&1))%C)+(size_t)C*(((j+(c>>1&1))%C)+(size_t)C*((k+(c>>2))%C))]*all(f);
        }
        return r;
    }

    void forces(float dt)
    {
        // Coarse earth rains back out of the column and drags the air down with it, so the foot spreads.
        float awake=lively(),confine=this->confine*awake,amount=opt("stir",13)*awake,fall=slump*smooth(.25f,.8f,time)*(1-smooth(2.2f,4,time)),period=opt("eddy",6),g=C/period*h,slows=opt("slows",0),low=1/(float)opt("slowtop",3); if (cube.empty()) swirl(97);
        // Dust that is driven out along the ground turns over in rolls as deep as it is, with coarse billows above them.
        // So its first eddies are this many metres across, until it has run out and the usual ones take over.
        const float rolls=opt("rolls",0),young=rolls>0 ? 1-smooth(.6f,1,time/(float)opt("rolled",2)) : 0,deep=1/(float)opt("rolltop",3),wide=rolls>0 ? C/rolls*h : 0,rolling=(float)opt("rollstir",60)*awake,
            plume=C/(float)opt("billows",7)*h,billowing=(float)opt("billowstir",30)*awake;
        Tick tick(1); size_t dy=X,dz=(size_t)X*Y;
        if (confine>0) each(false,[&](int a,int b,int j,int k,bool)
        {
            int j0=max(0,j-1),j1=min(Y-1,j+1),k0=max(0,k-1),k1=min(Z-1,k+1); float o=.5f/h;
            for (int i=a;i<b;i++)
            {
                size_t n=at(i,j,k); v4 r=air[at(ring ? (i+1)%X : min(X-1,i+1),j,k)]-air[at(ring ? (i+X-1)%X : max(0,i-1),j,k)],t=air[at(i,j1,k)]-air[at(i,j0,k)],f=air[at(i,j,k1)]-air[at(i,j,k0)];
                V3 w={(t[2]-f[1])*o,(f[0]-r[2])*o,(r[1]-t[0])*o}; from[n]=w; p[n]=len(w);
            }
        });
        each(false,[&](int a,int b,int j,int k,bool) { for (int i=a;i<b;i++)
        {
            size_t n=at(i,j,k); v4 d=dust[n]; float t=d[HEAT],load=d[SOIL]+d[PALE]; v4 v=air[n];
            float have=load+t; if (have<1e-4f) continue;
            float px0=org.x+(i+.5f)*h,pz0=org.z+(k+.5f)*h,near=expf(-(px0*px0+pz0*pz0)/(climbWide*climbWide))*max(0.f,1-(j+.5f)*h/climbTop);
            v[1]+=dt*(buoyancy*t-weight*load+(climb*expf(-time/climbTime)*near-fall*expf(-(j+.5f)*h/slumpTop))*load/(load+.15f));
            if (amount>0 && have>.01f)
            {
                float pace=min(1.4f,sqrtf(v[0]*v[0]+v[1]*v[1]+v[2]*v[2])/9);
                float kick=pace*dt*min(1.f,have*6),ground=young*expf(-(j+.5f)*h*deep);
                if (young<1) v+=eddy(i*g+3*time,j*g-5*time,k*g+2*time)*all((1-young)*amount*kick);
                if (young>0) v+=eddy(i*wide+9+time,j*wide-2*time,k*wide+21)*all(ground*rolling*kick)+eddy(i*plume+3*time,j*plume-5*time,k*plume+2*time)*all((young-ground)*billowing*kick);
            }
            if (confine>0 && p[n]>.5f && i>0 && j>0 && k>0 && i<X-1 && j<Y-1 && k<Z-1 && alive(i-1,j,k) && alive(i+1,j,k) && alive(i,j-1,k) && alive(i,j+1,k) && alive(i,j,k-1) && alive(i,j,k+1))
            {
                V3 e={p[n+1]-p[n-1],p[n+dy]-p[n-dy],p[n+dz]-p[n-dz]}; float l=len(e);
                if (l>1e-4f)
                {
                    e=e*(1/l); V3 w=from[n]; float s=confine*h*dt*(1-young*(.5f+.42f*expf(-(j+.5f)*h*deep))),cap=150*dt;
                    v+=v4{clampf((e.y*w.z-e.z*w.y)*s,-cap,cap),clampf((e.z*w.x-e.x*w.z)*s,-cap,cap),clampf((e.x*w.y-e.y*w.x)*s,-cap,cap),0};
                }
            }
            // Walls, kerbs and stones too small for the grid hold back what runs along the ground.
            if (slows>0) { float k=1/(1+dt*slows*expf(-(j+.5f)*h*low)); v[0]*=k; v[2]*=k; }
            air[n]=v;
            // Heat leaves by mixing and by glowing, and the glow goes as the fourth power. Only the skin of a
            // dense cloud can glow into the open. What is deep in its own soot stays hot.
            // Fuel burns where it has found air, so a dense tongue lasts longer than a thin one, and the middle
            // of the cloud, full of what has already burnt, lasts longest.
            // Burning brings the gas to the heat of a flame, never past it, and the gas swells as it warms.
            swell[n]=0; float before=t;
            if (d[FUEL]>0)
            {
                float spent=d[FUEL]*(1-expf(-dt*burn/(1+rich*d[FUEL]+choke*d[SOIL]))),warm=max(0.f,flame*(1-uneven*min(1.f,.5f*d[FUEL]))-t)*(1-expf(-kindle*spent));
                d[FUEL]-=spent; t+=warm; d[SOIL]+=spent*soot;
            }
            t/=1+dt*(cooling+radiate*t*t*t/(1+cloak*d[SOIL])); d[HEAT]=t; dust[n]=d; if (swelling>0) swell[n]=clampf(swelling*(t-before)/dt,-12,60);
        }});
        // Quiet the air near the open sides. Momentum drawn in through them would otherwise feed itself.
        const int rim=max(6,(ring ? Z : X)/16); float still=opt("rim",14);
#pragma omp parallel for schedule(static)
        for (int k=0;k<Z;k++) for (int j=0;j<Y;j++) for (int i=0;i<X;i++)
        {
            int e=min(ring ? rim : min(i,X-1-i),min(min(k,Z-1-k),Y-1-j)); if (e>=rim && ring) break; if (e>=rim) { i=max(i,X-1-rim); if (min(min(k,Z-1-k),Y-1-j)>=rim && i<X-rim) continue; e=min(e,X-1-i); if (e>=rim) continue; }
            float f=1-(float)e/rim; air[at(i,j,k)]*=all(1/(1+dt*still*f*f));
        }
        // The box has a lid the cloud does not. Thin what rises that far, so it never ends in a straight line.
#pragma omp parallel for schedule(static)
        for (int k=0;k<Z;k++) for (int j=(int)(.74f*Y);j<Y;j++)
        {
            v4 keep=all(expf(-dt*7*smooth(.74f,.97f,(j+.5f)/Y))); for (int i=0;i<X;i++) dust[at(i,j,k)]*=keep;
        }
        // Air brakes against the ground, which rolls the skirt over, and strips dry dust from it.
#pragma omp parallel for schedule(static)
        for (int k=0;k<Z;k++) for (int i=0;i<X;i++)
        {
            size_t n=at(i,0,k); v4& v=air[n]; float speed=sqrtf(v[0]*v[0]+v[2]*v[2]);
            float hold=1/(1+groundDrag*speed*dt/h); v[0]*=hold; v[2]*=hold;
            float& left=litter[i+(size_t)X*k]; if (left<=0 || speed<draw) continue;
            float taken=left*(1-expf(-dt*min(14.f,(speed-draw)*.9f))); left-=taken;
            dust[n][PALE]+=taken*.6f/h; dust[n+dy][PALE]+=taken*.4f/h;
        }
    }

    // Earth flies on its own momentum, pushes the air it passes through and
    // leaves dust behind. Mass and momentum are shared, so a dense jet
    // carries its own wind and a thin one stops.
    void fly(float dt)
    {
        if (parcels.empty()) return;
        Tick tick(0);
        // Sort into slabs four cells deep. Even slabs run together, then odd ones, so no two threads share a cell.
        int slabs=(Z+3)/4; vector<size_t> start(slabs+1,0); auto slab=[&](const Parcel& a) { return (int)clampf((a.p.z-org.z)/h-.5f,0,Z-1.001f)/4; };
        for (auto& a:parcels) start[slab(a)+1]++; for (int n=0;n<slabs;n++) start[n+1]+=start[n];
        sorted.resize(parcels.size()); { auto to=start; for (auto& a:parcels) sorted[to[slab(a)]++]=a; } parcels.swap(sorted);
        size_t dy=X,dz=(size_t)X*Y; float cell=1/(h*h*h); vector<uint8_t> touched((size_t)BX*BY*BZ,0);
        auto taps=[&](V3 q,size_t& n,float* f)
        {
            float x=clampf((q.x-org.x)/h-.5f,0,X-1.001f),y=clampf(q.y/h-.5f,0,Y-1.001f),z=clampf((q.z-org.z)/h-.5f,0,Z-1.001f);
            int i=(int)x,j=(int)y,k=(int)z; x-=i; y-=j; z-=k; n=at(i,j,k);
            for (int c=0;c<8;c++) f[c]=((c&1) ? x : 1-x)*((c&2) ? y : 1-y)*((c&4) ? z : 1-z);
            for (int c=0;c<8;c++) touched[(i+(c&1))/8+(size_t)BX*((j+(c>>1&1))/8+(size_t)BY*((k+(c>>2))/8))]=1;
        };
        for (int pass=0;pass<2;pass++)
#pragma omp parallel for schedule(dynamic,1)
            for (int s=pass;s<slabs;s+=2) for (size_t m=start[s];m<start[s+1];m++)
            {
                Parcel& a=parcels[m]; size_t n; float f[8]; taps(a.p,n,f); size_t o[8]={n,n+1,n+dy,n+dy+1,n+dz,n+dz+1,n+dz+dy,n+dz+dy+1};
                v4 g=all(0); for (int c=0;c<8;c++) g+=air[o[c]]*all(f[c]);
                V3 r=a.v-V3{g[0],g[1],g[2]}; float speed=len(r),share=1-expf(-dt*(speed/a.stop+.25f)),kg=a.mass*share;
                v4 give={kg*a.v.x,kg*a.v.y,kg*a.v.z,kg}; for (int c=0;c<8;c++) push[o[c]]+=give*all(f[c]);
                a.v=a.v-r*share; a.v.y-=9.8f*dt;
                float lost=a.mass*(1-expf(-dt*a.shed*(.35f+speed*.045f))); a.mass-=lost;
                float d=lost*a.kappa/20*cell; v4 leave={d*(1-a.pale),d*a.pale,lost*a.hot*cell,lost*a.fuel*cell}; for (int c=0;c<8;c++) dust[o[c]]+=leave*all(f[c]);
                a.p=a.p+a.v*dt;
            }
        float weigh=1/(1.2f*h*h*h);
#pragma omp parallel for schedule(dynamic,16)
        for (size_t b=0;b<touched.size();b++) if (touched[b])
        {
            int bi=b%BX,bj=b/BX%BY,bk=b/((size_t)BX*BY);
            for (int k=bk*8;k<min(Z,bk*8+8);k++) for (int j=bj*8;j<min(Y,bj*8+8);j++) for (int i=bi*8;i<min(X,bi*8+8);i++)
            {
                size_t n=at(i,j,k); v4 g=push[n]; if (g[3]<=0) continue; push[n]=all(0);
                g*=all(weigh); v4 v=(air[n]+g)*all(1/(1+g[3])); v[3]=0; air[n]=v;
            }
        }
        // Spent parcels and those back on the ground are gone.
        // Loose earth raises dust of its own where it lands.
        size_t kept=0; float wx=X*h/2-2*h,wz=Z*h/2-2*h,splash=opt("splash",0),bounce=opt("bounce",2.5);
        if (splash>0) for (auto& a:parcels) if (a.p.y<=.02f && a.kappa>1 && a.mass>1e-7f && fabsf(a.p.x)<wx && fabsf(a.p.z)<wz)
        {
            size_t n; float f[8]; a.p.y=h; taps(a.p,n,f); a.p.y=0; size_t o[8]={n,n+1,n+dy,n+dy+1,n+dz,n+dz+1,n+dz+dy,n+dz+dy+1};
            float d=a.mass*splash*9/20*cell; v4 leave={d*.45f,d*.55f,0,0}; float kick=min(1.f,a.mass*weigh*.5f);
            for (int c=0;c<8;c++) { dust[o[c]]+=leave*all(f[c]); air[o[c]]+=(v4{a.v.x*.35f,bounce,a.v.z*.35f,0}-air[o[c]])*all(f[c]*kick); }
        }
        for (auto& a:parcels) if (a.p.y>.02f && a.mass>1e-7f && fabsf(a.p.x)<wx && fabsf(a.p.z)<wz && a.p.y<(Y-2)*h) parcels[kept++]=a;
        parcels.resize(kept);
    }

    float fastest()
    {
        float top=0;
#pragma omp parallel for reduction(max:top)
        for (size_t n=0;n<N;n++) { v4 v=air[n]; top=max(top,v[0]*v[0]+v[1]*v[1]+v[2]*v[2]); }
        return sqrtf(top);
    }
};

static inline float lerp3(const float* a,int DX,int DY,int DZ,float x,float y,float z)
{
    x=clampf(x,0,DX-1.001f); y=clampf(y,0,DY-1.001f); z=clampf(z,0,DZ-1.001f);
    int i=(int)x,j=(int)y,k=(int)z; x-=i; y-=j; z-=k; size_t dy=DX,dz=(size_t)DX*DY; const float* c=a+i+dy*j+dz*k;
    float a0=c[0]+x*(c[1]-c[0]),a1=c[dy]+x*(c[dy+1]-c[dy]),b0=c[dz]+x*(c[dz+1]-c[dz]),b1=c[dz+dy]+x*(c[dz+dy+1]-c[dz+dy]);
    float f0=a0+y*(a1-a0),f1=b0+y*(b1-b0); return f0+z*(f1-f0);
}

// What the camera sees of one moment, lit from six sides.
struct Camera {
    int R,D; float pitch,W,low,step,near; float sy,cy; // view width in metres, height below the hit
    Block sig,pale,emit,up,down,wide;
    vector<float> out; // 10 channels per pixel
    float anchor=0,lift=0; // where the hit sits, as a share of the picture's height, and how high above the floor
    // How much of the dust in one place a picture shows. Fresh earth has hard edges. The pale dust around it hangs as
    // a veil. The outline is that of the whole cloud, however thin it has worn, so it fades evenly instead of breaking up.
    struct Eye
    {
        float thin,linger,cut,kappa=opt("kappa",34),firm,soft=opt("soft",.25),thick=opt("thick",0),endlow=opt("endlow",0),endhigh=opt("endhigh",1),wear=opt("wear",.5);
        Eye(float thin,float linger,float cut):thin(thin),linger(linger),cut(cut),firm(opt("firm",2.2)*(.12f+.88f*sqrtf(thin))) {}
        // Dark dust, pale dust, by the metre. y is the height above the floor.
        void sees(v4 d,float y,float& dark,float& light) const
        {
            dark=d[SOIL]*kappa; light=d[PALE]*kappa; float e=d[HEAT];
            float end=endlow>0 ? smooth(endlow,endhigh,y) : 0; dark*=(1-end)*(1-end); light*=(1-end)*(1-end); float all=dark+light;
            float veil=all>0 ? light/all : 0,seen=max(0.f,all-(cut+wear*end)*(1-.8f*veil)); seen*=seen/(seen+firm*(1-veil)+soft*veil+1e-6f);
            if (all>0) { float k=seen/all; dark*=k*thin; light*=k*linger; }
            if (thick>0 && e>.1f) dark+=thick*smooth(.1f,.4f,e);
        }
    };
    // The window that just holds the cloud. Early moments are small, so their needles get every pixel.
    void frame(Sim& s,const Eye& eye)
    {
        // The whole depth of the cloud decides, because a sheet too thin to see at any one place hides what is behind
        // it when it is looked at along its length.
        const int side0=512; const float bin=full/side0,area=s.h*s.h*s.h/(bin*bin); static vector<float> column; column.assign((size_t)side0*side0,0);
        float side=.5f,top=.5f,low0=.25f; int blocks=(int)s.held.size();
#pragma omp parallel for reduction(max:side,top,low0) schedule(dynamic,64)
        for (int b=0;b<blocks;b++) if (s.held[b])
        {
            int bi=b%s.BX,bj=b/s.BX%s.BY,bk=b/(s.BX*s.BY);
            for (int k=bk*8;k<min(s.Z,bk*8+8);k++) for (int j=bj*8;j<min(s.Y,bj*8+8);j++) for (int i=bi*8;i<min(s.X,bi*8+8);i++)
            {
                v4 d=s.dust[s.at(i,j,k)]; if (d[SOIL]+d[PALE]<1e-4f && d[HEAT]<.02f) continue;
                float x=s.org.x+(i+.5f)*s.h,y=(j+.5f)*s.h,q=(y-lift)*cy+(s.org.z+(k+.5f)*s.h)*sy,dark,light;
                if (d[HEAT]>=.15f) { side=max(side,fabsf(x)); top=max(top,q); low0=max(low0,-q); }
                eye.sees(d,y,dark,light); if (dark+light<=0) continue;
                int u=(int)((x/full+.5f)*side0),v=(int)((q/full+anchor)*side0); if (u<0 || v<0 || u>=side0 || v>=side0) continue;
#pragma omp atomic
                column[u+(size_t)side0*v]+=(dark+light)*area;
            }
        }
        const float faint=opt("edge",.015);
        for (int v=0;v<side0;v++) for (int u=0;u<side0;u++) if (column[u+(size_t)side0*v]>faint)
        {
            float x=((u+.5f)/side0-.5f)*full,q=((v+.5f)/side0-anchor)*full; side=max(side,fabsf(x)); top=max(top,q); low0=max(low0,-q);
        }
        // Loose earth is thin one grain at a time and solid together. Leave out only the last few grains of the whole.
        const int bins=2048; vector<double> share(bins,0); double total=0;
        for (const Parcel& a:s.parcels)
        {
            if (a.stop>60) continue;
            float q=(a.p.y-lift)*cy+a.p.z*sy,w=window(fabsf(a.p.x),q,-q); double cover=a.mass*a.kappa;
            share[(int)clampf(w/full*bins,0,bins-1)]+=cover; total+=cover;
        }
        double left=total*opt("strays",.002); int last=bins-1; while (last>0 && (left-=share[last])>=0) last--;
        float need=max(window(side,top,low0),total>0 ? full*(last+1)/bins : 0)+3*s.h; W=min(full,max(W,need)); low=W*anchor; resize();
    }
    // The shader lets the last twentieth of a picture fade, so nothing may reach it.
    float window(float side,float top,float below) const { const float rim=opt("clear",.052); return max(side/(.5f-rim),max(top/(1-anchor-rim),below/(anchor-rim))); }
    float full=0;
    void resize()
    {
        // Rays only cross the part of the world this window can see.
        step=W/R*(float)opt("depthstep",1.5); float top=cy>.01f ? min(topY,lift+(W-low)/cy+sideZ*sy/cy) : topY,crown=-(top-lift)*sy,root=lift*sy,side=sideZ*fabsf(cy);
        near=min(crown,root)-side; float far=max(crown,root)+side;
        near=max(near,-(W*.75f+4)); far=min(far,W*.75f+4); D=min(depth,(int)ceilf((far-near)/step)); if (D==depth) step=(far-near)/D;
    }
    float topY,sideZ; int depth;
    void room(const Sim& s) { full=opt("view",s.X*s.h); topY=s.Y*s.h; sideZ=s.Z*s.h/2; }
    void init(Sim& s)
    {
        R=opt("pixels",384); pitch=opt("pitch",38)*PI/180; cy=cosf(pitch); sy=sinf(pitch);
        anchor=opt("anchor",.27); lift=opt("above",0); depth=(int)(R*opt("deepness",.9)); room(s); W=full; low=W*anchor; resize(); D=depth;
        out.resize((size_t)R*R*10); if (ring) return;
        size_t n=(size_t)R*R*D; sig.size(n); pale.size(n); emit.size(n); up.size(n); down.size(n); wide.size(n);
        printf("camera %d x %d x %d\n",R,R,D); if (opt("fit",1)>0) W=.1f;
    }
    static void weights(float f,float* b)
    {
        // Cubic B-spline: smooth enlargements without ringing dark rims.
        float g=1-f; b[0]=g*g*g/6; b[1]=(3*f*f*f-6*f*f+4)/6; b[2]=(3*g*g*g-6*g*g+4)/6; b[3]=f*f*f/6;
    }

    void shoot(Sim& s,const Eye& eye)
    {
        float px=W/R,thin=eye.thin; Tick tick(7);
        size_t slice=(size_t)R*R; float third=step/(3*s.h);
        auto look=[&](float x,float y,float z)
        {
            int I=(int)floorf(x),J=(int)floorf(y),K=(int)floorf(z); float bx[4],by[4],bz[4]; weights(x-I,bx); weights(y-J,by); weights(z-K,bz); v4 sum=all(0);
            for (int k=0;k<4;k++) for (int j=0;j<4;j++)
            {
                size_t base=s.at(0,min(s.Y-1,max(0,J-1+j)),min(s.Z-1,max(0,K-1+k))); float f=bz[k]*by[j];
                for (int i=0;i<4;i++) sum+=all(f*bx[i])*s.dust[base+min(s.X-1,max(0,I-1+i))];
            }
            return sum*all(clampf(y+1,0,1));
        };
#pragma omp parallel for schedule(dynamic,1)
        for (int d=0;d<D;d++)
        {
            float dd=near+(d+.5f)*step;
            for (int j=0;j<R;j++)
            {
                float q=(j+.5f)*px-low,y=(q*cy-dd*sy+lift)/s.h-.5f,z=(q*sy+dd*cy-s.org.z)/s.h-.5f;
                size_t row=slice*d+(size_t)R*j;
                bool inside=y>-1 && y<s.Y && z>-1 && z<s.Z;
                for (int i=0;i<R;i++)
                {
                    size_t n=row+i; sig[n]=pale[n]=emit[n]=0; if (!inside) continue;
                    float x=((i+.5f)*px-W/2-s.org.x)/s.h-.5f; if (x<0 || x>s.X-1) continue;
                    if (!s.alive(max(0,(int)floorf(x)),max(0,(int)floorf(y)),max(0,(int)floorf(z)))) continue;
                    // A sheet on the ground can be thinner than one step. Looking three times keeps it from showing as stripes.
                    v4 sum=look(x,y,z); if (y<3) sum=(sum+look(x,y-third*sy,z+third*cy)+look(x,y+third*sy,z-third*cy))*::all(1/3.f);
                    float e=sum[HEAT],dark,light; eye.sees(sum,(y+.5f)*s.h,dark,light);
                    sig[n]=dark+light; pale[n]=light; emit[n]=e;
                }
            }
        }
        // Earth still in flight, drawn as solid streaks a sixtieth of a second long at most.
        float vox=px*px*step, blur=opt("shutter",.004); thin*=1-.9f*smooth(.1,(float)opt("speckend",.55),s.time);
#pragma omp parallel for schedule(dynamic,512)
        for (size_t n=0;n<s.parcels.size();n++)
        {
            const Parcel& a=s.parcels[n]; float cover=a.mass*a.kappa*thin/vox; if (cover<=0) continue;
            float vq=a.v.y*cy+a.v.z*sy,vd=-a.v.y*sy+a.v.z*cy;
            float reach=max(fabsf(a.v.x),fabsf(vq))*blur/px; int taps=clampf(ceilf(reach),1,12);
            for (int t=0;t<taps;t++)
            {
                float back=taps>1 ? blur*t/taps : 0; V3 at={a.p.x-a.v.x*back,a.p.y-a.v.y*back,a.p.z-a.v.z*back};
                at.y-=lift; float x=(at.x+W/2)/px-.5f,y=(at.y*cy+at.z*sy+low)/px-.5f,z=(-at.y*sy+at.z*cy-near)/step-.5f;
                if (x<1 || y<1 || z<1 || x>R-3 || y>R-3 || z>D-3) continue;
                int i=(int)x,j=(int)y,k=(int)z; float fx=x-i,fy=y-j,fz=z-k;
                for (int c=0;c<8;c++)
                {
                    float f=((c&1) ? fx : 1-fx)*((c&2) ? fy : 1-fy)*((c&4) ? fz : 1-fz)*cover/taps;
                    size_t m=i+(c&1)+(size_t)R*(j+(c>>1&1)+(size_t)R*(k+(c>>2)));
#pragma omp atomic
                    sig[m]+=f;
#pragma omp atomic
                    pale[m]+=f*a.pale;
                    if (a.hot>0)
#pragma omp atomic
                        emit[m]+=f*a.hot*.02f;
                }
            }
        }
        glow(px);
        // Daylight from above and below runs inside a slice. It softens a little as it goes.
#pragma omp parallel for schedule(dynamic,1)
        for (int d=0;d<D;d++)
        {
            float* a=sig.a+slice*d; float* t=up.a+slice*d; float* b=down.a+slice*d;
            for (int i=0;i<R;i++) { t[(size_t)R*(R-1)+i]=0; b[i]=0; }
            auto soften=[&](float* to,const float* from,const float* fog)
            {
                for (int i=0;i<R;i++)
                {
                    float l=from[max(0,i-1)]+fog[max(0,i-1)]*px,r=from[min(R-1,i+1)]+fog[min(R-1,i+1)]*px,m=from[i]+fog[i]*px;
                    to[i]=.12f*(l+r)+.76f*m;
                }
            };
            for (int j=R-2;j>=0;j--) soften(t+(size_t)R*j,t+(size_t)R*(j+1),a+(size_t)R*(j+1));
            for (int j=1;j<R;j++) soften(b+(size_t)R*j,b+(size_t)R*(j-1),a+(size_t)R*(j-1));
        }
        float bright=opt("scatter",.06),deep=opt("deep",.25);
        auto lit=[&](float depth) { return expf(-depth)*(1-bright)+bright*(.62f*expf(-depth*deep)+.38f*expf(-depth*deep*deep)); };
        flood(px,lit);
#pragma omp parallel
        {
            vector<float> total(R),seen(R),L(R),r1(R),r2(R),acc((size_t)R*10);
#pragma omp for schedule(dynamic,2)
            for (int j=0;j<R;j++)
            {
                std::fill(total.begin(),total.end(),0); std::fill(seen.begin(),seen.end(),0); std::fill(acc.begin(),acc.end(),0);
                for (int d=0;d<D;d++) { const float* a=sig.a+slice*d+(size_t)R*j; for (int i=0;i<R;i++) total[i]+=a[i]*step; }
                for (int d=0;d<D;d++)
                {
                    size_t row=slice*d+(size_t)R*j; const float* a=sig.a+row; const float* e=emit.a+row;
                    bool any=false; for (int i=0;i<R;i++) if (a[i]>0 || e[i]>.004f) { any=true; break; }
                    if (!any) continue;
                    float run=0; for (int i=R-1;i>=0;i--) { r1[i]=run; run+=a[i]*px; }
                    run=0; for (int i=0;i<R;i++) { r2[i]=run; run+=a[i]*px; }
                    for (int i=0;i<R;i++)
                    {
                        float o=a[i]*step; float through=expf(-seen[i]);
                        float fire=e[i]; float* c=&acc[(size_t)i*10];
                        if (fire>0) c[7]+=through*fire*step;
                        if (o<=0) continue;
                        float k=through*(1-expf(-o)),half=.5f*o;
                        c[0]+=k*lit(r1[i]); c[1]+=k*lit(r2[i]); c[2]+=k*lit(up[row+i]); c[3]+=k*lit(down[row+i]);
                        c[4]+=k*wide[row+i]; c[5]+=k*lit(max(0.f,total[i]-seen[i]-half));
                        c[6]+=k; c[8]+=k*pale[row+i]/a[i]; c[9]+=k*(near+(d+.5f)*step);
                        seen[i]+=o;
                    }
                }
                for (int i=0;i<R;i++)
                {
                    float* c=&acc[(size_t)i*10]; float a=c[6]; float* o=&out[((size_t)R*j+i)*10];
                    float g=a>1e-5f ? 1/a : 0;
                    for (int n=0;n<6;n++) o[n]=c[n]*g;
                    o[6]=a; o[7]=c[7]; o[8]=c[8]*g; o[9]=c[9]*g;
                }
            }
        }
    }

    // What sky and sunlit ground send from all round the eye. A single ray from there would light everything it
    // sees alike. A wide light leaves the creases between two billows dark, also where the sun never comes.
    template<class F> void flood(float px,const F& lit)
    {
        const int rays=7; const float lean=opt("widelight",52)*PI/180; const size_t slice=(size_t)R*R;
        static vector<float> depth,next; depth.assign(slice*rays,0); next.assign(slice*rays,0);
        float dx[rays],dy[rays],way[rays],weight[rays],sum=0;
        for (int n=0;n<rays;n++)
        {
            float t=n ? lean : 0,turn=PI/3*n; dx[n]=tanf(t)*cosf(turn)*step/px; dy[n]=tanf(t)*sinf(turn)*step/px;
            way[n]=step/cosf(t); sum+=weight[n]=cosf(t);
        }
        for (int d=0;d<D;d++)
        {
            const float* a=sig.a+slice*d; const float* before=d ? a-slice : nullptr; float* to=wide.a+slice*d;
#pragma omp parallel for schedule(static)
            for (int j=0;j<R;j++)
            {
                float* w=to+(size_t)R*j; const float* own=a+(size_t)R*j; std::fill(w,w+R,0.f);
                for (int n=0;n<rays;n++)
                {
                    // Where this ray crossed the slice before, and all it had met until then.
                    float* t=&next[slice*n+(size_t)R*j]; const float* from=&depth[slice*n]; const float half=.5f*way[n],share=weight[n]/sum;
                    float y=clampf(j-dy[n],0,R-1.001f); int J=(int)y; y-=J; const int shift=(int)floorf(-dx[n]); const float x=-dx[n]-shift;
                    const size_t l0=(size_t)R*J,l1=l0+R;
                    for (int i=0;i<R;i++)
                    {
                        int I=min(R-2,max(0,i+shift)); if (!before) { t[i]=0; continue; }
                        auto met=[&](size_t m) { return from[m]+before[m]*way[n]; };
                        t[i]=(1-y)*((1-x)*met(l0+I)+x*met(l0+I+1))+y*((1-x)*met(l1+I)+x*met(l1+I+1));
                    }
                    for (int i=0;i<R;i++) if (own[i]>0) w[i]+=share*lit(t[i]+own[i]*half);
                }
            }
            depth.swap(next);
        }
    }

    // Something without ends is seen from its side, all of it, and cut into lengths that lie one above the other in
    // the picture. Each goes on for a little past both of its ends, into the ones before and after it.
    void unroll(const Sim& s,const Eye& eye)
    {
        Tick tick(7); const int bands=opt("bands",4),H=R/bands,pad=opt("overlap",32),L=bands*(R-2*pad); const float px=s.X*s.h/L; W=R*px;
        const int deep=(int)ceilf(s.Z*s.h/(1.5f*px)); const float step=s.Z*s.h/deep,axis=.5f*s.Y*s.h,front=-.5f*s.Z*s.h; const size_t slice=(size_t)L*H;
        static vector<float> dense,light,right,above,below; for (auto* v:{&dense,&light,&right,&above,&below}) v->assign(slice*deep,0);
        #pragma omp parallel for schedule(dynamic,1)
        for (int d=0;d<deep;d++) for (int j=0;j<H;j++)
        {
            // The lengths must not end in a line above and below. What strays that far thins out.
            float y=(axis+(j+.5f-.5f*H)*px)/s.h-.5f,z=(d+.5f)*step/s.h-.5f,by[4],bz[4],bx[4],rim=smooth(0,.16f,min(j+.5f,H-j-.5f)/H); int J=(int)floorf(y),K=(int)floorf(z); weights(y-J,by); weights(z-K,bz);
            for (int i=0;i<L;i++)
            {
                float x=(i+.5f)*px/s.h-.5f,dark,pale; int I=(int)floorf(x); weights(x-I,bx); v4 f=all(0);
                for (int k=0;k<4;k++) for (int m=0;m<4;m++)
                {
                    const v4* line=&s.dust[s.at(0,min(s.Y-1,max(0,J-1+m)),min(s.Z-1,max(0,K-1+k)))]; float w=bz[k]*by[m];
                    for (int c=0;c<4;c++) f+=all(w*bx[c])*line[(I-1+c+s.X)%s.X];
                }
                eye.sees(f,1,dark,pale); size_t n=slice*d+(size_t)L*j+i; dense[n]=(dark+pale)*rim; light[n]=pale*rim;
            }
        }
        // Along its length it would keep every ray off itself. The sun never stands quite in line with it, so only the next bit counts.
        const float keep=expf(-px/(float)opt("shades",.5));
        #pragma omp parallel for schedule(dynamic,1)
        for (int d=0;d<deep;d++)
        {
            const float* a=&dense[slice*d]; float* u=&above[slice*d]; float* b=&below[slice*d];
            auto soften=[&](float* to,const float* from,const float* fog) { for (int i=0;i<L;i++) { int l=(i+L-1)%L,r=(i+1)%L; to[i]=.12f*(from[l]+from[r]+(fog[l]+fog[r])*px)+.76f*(from[i]+fog[i]*px); } };
            for (int j=H-2;j>=0;j--) soften(u+(size_t)L*j,u+(size_t)L*(j+1),a+(size_t)L*(j+1));
            for (int j=1;j<H;j++) soften(b+(size_t)L*j,b+(size_t)L*(j-1),a+(size_t)L*(j-1));
        }
        const float bright=opt("scatter",.06),far=opt("deep",.25); auto lit=[&](float depth) { return expf(-depth)*(1-bright)+bright*(.62f*expf(-depth*far)+.38f*expf(-depth*far*far)); };
        vector<float> strip((size_t)L*H*10,0);
        #pragma omp parallel
        {
            vector<float> ahead(L),behind(L),seen(L),total(L);
            #pragma omp for schedule(dynamic,2)
            for (int j=0;j<H;j++)
            {
                std::fill(seen.begin(),seen.end(),0); std::fill(total.begin(),total.end(),0);
                for (int d=0;d<deep;d++) for (int i=0;i<L;i++) total[i]+=dense[slice*d+(size_t)L*j+i]*step;
                for (int d=0;d<deep;d++)
                {
                    const size_t row=slice*d+(size_t)L*j; const float* a=&dense[row]; float run=0;
                    for (int n=2*L-1;n>=0;n--) { int i=n%L; ahead[i]=run; run=(run+a[i]*px)*keep; }
                    run=0; for (int n=0;n<2*L;n++) { int i=n%L; behind[i]=run; run=(run+a[i]*px)*keep; }
                    for (int i=0;i<L;i++) if (a[i]>0)
                    {
                        float o=a[i]*step,k=expf(-seen[i])*(1-expf(-o)),half=.5f*o; float* c=&strip[((size_t)L*j+i)*10];
                        c[0]+=k*lit(ahead[i]); c[1]+=k*lit(behind[i]); c[2]+=k*lit(above[row+i]); c[3]+=k*lit(below[row+i]); c[4]+=k*lit(seen[i]+half); c[5]+=k*lit(max(0.f,total[i]-seen[i]-half));
                        c[6]+=k; c[8]+=k*light[row+i]/a[i]; c[9]+=k*(front+(d+.5f)*step); seen[i]+=o;
                    }
                }
                for (int i=0;i<L;i++) { float* c=&strip[((size_t)L*j+i)*10]; float g=c[6]>1e-5f ? 1/c[6] : 0; for (int n:{0,1,2,3,4,5,8,9}) c[n]*=g; }
            }
        }
        std::fill(out.begin(),out.end(),0);
        for (int b=0;b<bands;b++) for (int j=0;j<H;j++) for (int i=0;i<R;i++)
            memcpy(&out[((size_t)R*(b*H+j)+i)*10],&strip[((size_t)L*j+(b*(R-2*pad)+i-pad+L)%L)*10],10*sizeof(float));
    }

    // Burning gas lights the dust around it. Three blurs of the hot region
    // stand in for light that bounced before it reached the eye.
    void glow(float px)
    {
        const int S=6; int r=(R+S-1)/S,dd=(D+S-1)/S; size_t n=(size_t)r*r*dd;
        static vector<float> a,b,sum,temp; a.assign(n,0); sum.assign(n,0); temp.assign(n,0);
        size_t slice=(size_t)R*R;
        float white=opt("white",5),thick=opt("thick",0);
#pragma omp parallel for schedule(dynamic,1)
        for (int d=0;d<dd;d++) for (int k=d*S;k<min(D,d*S+S);k++) for (int j=0;j<R;j++) for (int i=0;i<R;i++)
        {
            float& e=emit[slice*k+(size_t)R*j+i]; if (e<=0) continue;
            // Radiance grows steeply with heat: dull red under .3, white at 1.
            float h=min(1.4f,e); e=h<.12f ? 0 : white*h*h*h*(thick>0 ? thick*smooth(.1f,.4f,h) : smooth(.12f,.34f,h));
            a[(size_t)r*r*d+(size_t)r*(j/S)+i/S]+=e/(S*S*S);
        }
        float cell=px*S,cd=step*S;
        auto blur=[&](vector<float>& f,float metres)
        {
            for (int pass=0;pass<3;pass++)
            {
                float width=pass<2 ? cell : cd; int rad=min(24,(int)ceilf(2.5f*metres/width)); vector<float> g(rad+1); float t=0;
                for (int q=0;q<=rad;q++) { g[q]=expf(-.5f*(q*width/metres)*(q*width/metres)); t+=q ? 2*g[q] : g[q]; }
                for (auto& q:g) q/=t;
                size_t stride=pass==0 ? 1 : pass==1 ? r : (size_t)r*r; int count=pass<2 ? r : dd;
#pragma omp parallel for schedule(static)
                for (size_t c=0;c<n;c++)
                {
                    int at=(int)(c/stride%count); float v=f[c]*g[0];
                    for (int q=1;q<=rad;q++) { if (at-q>=0) v+=f[c-q*stride]*g[q]; if (at+q<count) v+=f[c+q*stride]*g[q]; }
                    temp[c]=v;
                }
                f.swap(temp);
            }
        };
        b=a; blur(b,.45f); for (size_t c=0;c<n;c++) sum[c]+=1.0f*b[c];
        b=a; blur(b,1.1f); for (size_t c=0;c<n;c++) sum[c]+=1.6f*b[c];
        b=a; blur(b,2.4f); for (size_t c=0;c<n;c++) sum[c]+=2.6f*b[c];
        float strength=opt("glow",.5);
#pragma omp parallel for schedule(dynamic,1)
        for (int k=0;k<D;k++) for (int j=0;j<R;j++) for (int i=0;i<R;i++)
        {
            size_t m=slice*k+(size_t)R*j+i; float o=sig[m]; if (o<=0) continue;
            float g=lerp3(sum.data(),r,r,dd,(i+.5f)/S-.5f,(j+.5f)/S-.5f,(k+.5f)/S-.5f);
            // Emission per metre: scattering dust returns a part of what reaches it.
            emit[m]+=strength*g*(1-expf(-o*step))/step;
        }
    }
    void save(const string& path)
    {
        FILE* f=fopen(path.c_str(),"wb"); fwrite(out.data(),4,out.size(),f); fclose(f);
    }
};

static V3 around(float elevation,float bearing) { return {cosf(elevation)*cosf(bearing),sinf(elevation),cosf(elevation)*sinf(bearing)}; }

// What sets the air moving, and where its gas comes from.
struct Scene { Sim& s; V3 at; float release=0,size; Scene(Sim& sim):s(sim),size(opt("size",1)) {} virtual void act(float dt)=0; virtual float radius() const=0; virtual ~Scene() {} };

// A shell bursting as it enters the ground. Gas opens a bowl and throws the
// earth out along dozens of separate jets.
struct Shell : Scene {
    float gas,gasTime;
    Shell(Sim& sim):Scene(sim)
    {
        if (s.cube.empty()) s.swirl(97);
        at={0,(float)opt("burst",.55)*size,0};
        float R=opt("fireball",2.3)*size; gas=2.f/3*PI*R*R*R; gasTime=opt("gastime",.016)*sqrtf(size); release=0;
        // The share of the earth that is fine enough to stay up when the rest has come down.
        const float fines=opt("fines",1);
        int jets=opt("jets",120),each=opt("each",4200); std::normal_distribution<float> bell; std::uniform_real_distribution<float> flat(0,1);
        float top=opt("speed",100),mass=opt("jetmass",2.2)*size*size*size,spread=opt("spread",.012);
        auto throwJet=[&](V3 way,float speed,float kg,float narrow,int count,float pale,float shortest)
        {
            V3 a=unit(fabsf(way.y)<.9f ? V3{way.z,0,-way.x} : V3{1,0,0}); a=unit(a-way*dot(a,way));
            V3 b={way.y*a.z-way.z*a.y,way.z*a.x-way.x*a.z,way.x*a.y-way.y*a.x};
            float bend=bell(s.rng)*.03f;
            for (int n=0;n<count;n++)
            {
                float r=flat(s.rng); float pace=shortest+(1-shortest)*powf(r,.75f);
                // Widest at the root, drawn out to a point.
                float wide=narrow*(.35f+1.1f*sqrtf(1-r)),x=bell(s.rng)*wide,y=bell(s.rng)*wide+bend*pace;
                Parcel e; V3 d=unit(way+a*x+b*y);
                e.v=d*(speed*pace); e.p=at+d*(.35f*size*flat(s.rng)); e.p.y=max(e.p.y,.06f);
                e.mass=kg/count*(.6f+.8f*flat(s.rng))*(1.35f-.7f*r);
                float grade=flat(s.rng);
                if (grade<.42f) { e.stop=3.2f; e.kappa=14; e.shed=7; }
                else if (grade<.87f) { e.stop=8.5f; e.kappa=7; e.shed=2.6f; }
                else { e.stop=24; e.kappa=2.2f; e.shed=.9f; }
                e.stop*=size; e.pale=pale; e.hot=0;
                s.parcels.push_back(e);
            }
        };
        float golden=PI*(3-sqrtf(5));
        for (int n=0;n<jets;n++)
        {
            // Even cover of the fan from flat to upright, then disturbed.
            float f=(n+.5f)/jets,lift=asinf(clampf((float)opt("flat",.26)+(1-(float)opt("flat",.26))*powf(f,(float)opt("upright",.62)),0,1));
            float elevation=clampf(lift+bell(s.rng)*.07f,.16f,PI/2),bearing=n*golden+bell(s.rng)*.16f;
            float strong=expf(bell(s.rng)*.24f);
            float side=opt("side",.3),speed=top*sqrtf(size)*(side+(1.05f-side)*powf(sinf(elevation),1.5f))*strong;
            float rise=sinf(elevation); throwJet(around(elevation,bearing),speed,mass*strong*(.25f+1.1f*rise*rise),spread*(.7f+.7f*flat(s.rng)),each,.06f*fines,.05f);
        }
        // The body of the column: slower earth between the jets.
        int body=opt("body",150000); float bodyMass=opt("bodymass",95)*size*size*size;
        for (int n=0;n<body;n++)
        {
            float lean=(float)opt("cone",24)*PI/180*sqrtf(flat(s.rng)); V3 d=around(PI/2-lean,2*PI*flat(s.rng));
            Parcel e; e.v=d*((float)opt("bodyspeed",88)*sqrtf(size)*(.04f+.96f*powf(flat(s.rng),1.35f))*(1-.45f*lean)); e.p=at+d*(.5f*size*flat(s.rng)); e.p.y=max(e.p.y,.06f);
            e.mass=bodyMass/body; e.stop=(3+7*flat(s.rng))*size; e.kappa=9; e.shed=4; e.pale=.05f*fines; e.hot=0; s.parcels.push_back(e);
        }
        // The lip of the bowl peels away low and dark, and hides the fire behind it.
        int lip=opt("lip",60000); float lipMass=opt("lipmass",34)*size*size*size;
        for (int n=0;n<lip;n++)
        {
            float bearing=2*PI*flat(s.rng),lobe=.62f+.38f*sinf(bearing*7+1.3f)*sinf(bearing*3+.4f); V3 d=around(.16f+.62f*flat(s.rng),bearing);
            Parcel e; e.v=d*((float)opt("lipspeed",30)*sqrtf(size)*lobe*(.1f+.9f*powf(flat(s.rng),1.2f))); e.p=at*.5f+d*(.5f*size*flat(s.rng)); e.p.y=max(e.p.y,.05f);
            e.mass=lipMass/lip; e.stop=(2+4*flat(s.rng))*size; e.kappa=9; e.shed=4; e.pale=.12f*fines; e.hot=0; s.parcels.push_back(e);
        }
        // Dry dust leaps off the ground and races out under it.
        int ring=opt("ring",50000); float ringMass=opt("ringmass",26)*size*size,dry=opt("ringpale",1);
        for (int n=0;n<ring;n++)
        {
            float bearing=2*PI*flat(s.rng),lobe=.7f+.3f*sinf(bearing*5+2.1f)*sinf(bearing*11+.7f); V3 d=around(.02f+(float)opt("ringlift",.2)*flat(s.rng)*flat(s.rng),bearing);
            Parcel e; e.v=d*((float)opt("ringspeed",46)*sqrtf(size)*lobe*(.25f+.75f*sqrtf(flat(s.rng)))); e.p=V3{0,.06f,0}+d*((.6f+1.2f*flat(s.rng))*size); e.p.y=max(.05f,.05f+.2f*flat(s.rng));
            e.mass=ringMass/ring; e.stop=(2.2f+4.5f*flat(s.rng))*size; e.kappa=11; e.shed=6; e.pale=dry; e.hot=0; s.parcels.push_back(e);
        }
        // Clods arc out alone, each on a thread of its own dust.
        int clods=opt("clods",90);
        for (int n=0;n<clods;n++)
        {
            float e0=.35f+1.1f*flat(s.rng); V3 way=around(e0,2*PI*flat(s.rng)); float speed=(9+19*flat(s.rng))*sqrtf(size);
            Parcel e; e.v=way*speed; e.p=at+way*.4f; e.mass=.5f*size*size*size; e.stop=110; e.kappa=.35f; e.shed=.5f; e.pale=.2f; e.hot=0; s.parcels.push_back(e);
        }
    }
    void act(float dt) override
    {
        float t=s.time; float before=gas*(1-expf(-t/gasTime)),after=gas*(1-expf(-(t+dt)/gasTime)); release=(after-before)/dt;
        // The gas arrives white hot and carries soot.
        float fresh=(after-before); float r=radius(); if (fresh<gas*.002f) return;
        float soot=opt("gassoot",.12);
        int m=(int)ceilf(r/s.h)+1,ci=(int)((at.x-s.org.x)/s.h),ck=(int)((at.z-s.org.z)/s.h);
        for (int k=max(0,ck-m);k<min(s.Z,ck+m);k++) for (int j=0;j<min(s.Y,(int)((at.y+r)/s.h)+1);j++) for (int i=max(0,ci-m);i<min(s.X,ci+m);i++)
        {
            V3 c={s.org.x+(i+.5f)*s.h-at.x,(j+.5f)*s.h-at.y,s.org.z+(k+.5f)*s.h-at.z}; float d=len(c)/r; if (d>=1) continue;
            float a=1-d*d; v4& f=s.dust[s.at(i,j,k)]; v4 e=s.eddy(i*s.h*9,j*s.h*9+40*t,k*s.h*9); f[HEAT]=max(f[HEAT],(float)opt("flash",1.25)*powf(a,.7f)*clampf(.78f+.34f*e[0],0,1.25f)); f[SOIL]=max(f[SOIL],soot*a);
        }
    }
    float radius() const override { return opt("mouth",.75)*size; }
};

// Fuel and ammunition going up together inside a vehicle. The first charge
// throws the fuel out in tongues. It burns as it meets the air, swells and
// rolls up on its own heat under a cap of soot.
struct Fuel : Scene {
    float gas,gasTime;
    Fuel(Sim& sim):Scene(sim)
    {
        if (s.cube.empty()) s.swirl(97);
        at={0,(float)opt("burst",1.7)*size,0}; float R=opt("fireball",3)*size; gas=4.f/3*PI*R*R*R; gasTime=opt("gastime",.05)*sqrtf(size);
        std::normal_distribution<float> bell; std::uniform_real_distribution<float> flat(0,1); float pace=sqrtf(size),bulk=size*size*size;
        // The fuel leaves on every side at once. Its front is rough at every scale, from whole lobes down to
        // fingers, and it is loaded unevenly, so it folds as it burns and some of it is left dark. Mixed makes
        // some sides of it smooth and others rough.
        int drops=opt("drops",420000); float lobes=opt("lobes",.5),fingers=opt("fingers",.45),coarse=opt("coarse",34),fine=opt("fine",120),patchy=opt("patchy",.6),take=13.7f*(float)opt("take",0),upright=opt("upright",1),mixed=opt("mixed",0);
        for (int n=0;n<drops;n++)
        {
            float up=-.12f+1.12f*powf(flat(s.rng),upright),r=flat(s.rng); V3 d=around(asinf(up),2*PI*flat(s.rng));
            v4 big=s.eddy(d.x*coarse+11+take,d.y*coarse+5,d.z*coarse+23-take),small=s.eddy(d.x*fine+3+take,d.y*fine+31,d.z*fine+7);
            float strong=expf(lobes*big[0]+fingers*expf(mixed*big[2])*small[0]),speed=(float)opt("speed",30)*pace*strong*(.55f+.5f*max(0.f,up));
            Parcel e; e.v=d*(speed*(.12f+.88f*powf(r,.7f))); e.p=at+d*(1.1f*size*flat(s.rng)); e.p.y=max(e.p.y,.06f);
            e.mass=(float)opt("fuelmass",30)*bulk/drops; e.stop=(1.6f+(float)opt("reach",4.5)*flat(s.rng))*size; e.kappa=opt("soak",1.5); e.shed=opt("shed",7); e.pale=0;
            e.hot=opt("light",.6); e.fuel=(float)opt("fuel",6)*expf(patchy*(big[1]+small[1])-.2f); s.parcels.push_back(e);
        }
        // Pieces of the vehicle tumble out, burning and trailing smoke.
        int pieces=opt("pieces",22);
        for (int n=0;n<pieces;n++)
        {
            V3 way=around(.45f+.95f*flat(s.rng),2*PI*flat(s.rng)); float speed=(9+15*flat(s.rng))*pace; float kg=(1.5f+4*flat(s.rng))*bulk;
            for (int m=0;m<160;m++)
            {
                Parcel e; V3 o={bell(s.rng),bell(s.rng),bell(s.rng)}; e.v=way*speed+o*.35f; e.p=at+way*(.6f*size)+o*(.05f*size);
                e.mass=kg/160; e.stop=90+60*flat(s.rng); e.kappa=opt("trail",7); e.shed=.32f; e.pale=0; e.hot=opt("ember",1.1); s.parcels.push_back(e);
            }
        }
        int ring=opt("ring",40000); float ringMass=opt("ringmass",26)*size*size;
        for (int n=0;n<ring;n++)
        {
            float bearing=2*PI*flat(s.rng),lobe=.7f+.3f*sinf(bearing*5+2.1f)*sinf(bearing*11+.7f); V3 d=around(.02f+.16f*flat(s.rng)*flat(s.rng),bearing);
            Parcel e; e.v=d*((float)opt("ringspeed",30)*pace*lobe*(.25f+.75f*sqrtf(flat(s.rng)))); e.p=d*((1.4f+1.6f*flat(s.rng))*size); e.p.y=.05f+.25f*flat(s.rng);
            e.mass=ringMass/ring; e.stop=(2.2f+4.5f*flat(s.rng))*size; e.kappa=11; e.shed=6; e.pale=1; e.hot=0; s.parcels.push_back(e);
        }
    }
    void act(float dt) override
    {
        float t=s.time,before=gas*(1-expf(-t/gasTime)),after=gas*(1-expf(-(t+dt)/gasTime)); release=(after-before)/dt; if (after-before<gas*.002f) return;
        float r=radius(); int m=(int)ceilf(r/s.h)+1,ci=(int)((at.x-s.org.x)/s.h),ck=(int)((at.z-s.org.z)/s.h);
        for (int k=max(0,ck-m);k<min(s.Z,ck+m);k++) for (int j=0;j<min(s.Y,(int)((at.y+r)/s.h)+1);j++) for (int i=max(0,ci-m);i<min(s.X,ci+m);i++)
        {
            V3 c={s.org.x+(i+.5f)*s.h-at.x,(j+.5f)*s.h-at.y,s.org.z+(k+.5f)*s.h-at.z}; float d=len(c)/r; if (d>=1) continue;
            float a=1-d*d; v4& f=s.dust[s.at(i,j,k)]; v4 e=s.eddy(i*s.h*7,j*s.h*7+40*t,k*s.h*7);
            f[HEAT]=max(f[HEAT],(float)opt("flash",1.3)*powf(a,.6f)*clampf(.8f+.34f*e[0],0,1.25f)); f[FUEL]=max(f[FUEL],(float)opt("vapour",.7)*a);
        }
    }
    float radius() const override { return opt("mouth",1.5)*size; }
};

// A wreck that keeps burning. The flames pulse as they draw in air and the
// smoke leaves in rolls. Run it past its start, then keep a stretch that repeats.
// With seats it burns in that many separate places instead of one, each as wide as it happens to be. They flare up and
// die down one by one, and what burns in between is only what they set alight.
struct Wreck : Scene {
    struct Seat { float x,z,r,beat,phase; };
    vector<Seat> seats;
    Wreck(Sim& sim):Scene(sim)
    {
        if (s.cube.empty()) s.swirl(97); at={0,(float)opt("burst",1.5)*size,0}; std::uniform_real_distribution<float> flat(0,1);
        for (int n=0,many=(int)opt("seats",0);n<many;n++)
        {
            // Spread evenly along the bed, so none stands on another.
            float along=2*(n+.2f+.6f*flat(s.rng))/many-1,aside=(2*flat(s.rng)-1)*sqrtf(max(0.f,1-along*along));
            seats.push_back({along,aside,(float)opt("seat",.3)*(.5f+flat(s.rng)),1+3*flat(s.rng),2*PI*flat(s.rng)});
        }
    }
    float burning(float x,float z,float t) const
    {
        if (seats.empty()) return 1; float most=0;
        for (auto& e:seats) { float dx=(x-e.x)*(float)opt("long",1.7)*size,dz=(z-e.z)*(float)opt("across",1.1)*size,d=(dx*dx+dz*dz)/(e.r*e.r); if (d<1) most=max(most,(1-d)*smooth(-.9f,.7f,sinf(e.beat*t+e.phase)+.4f*sinf(2.3f*e.beat*t+2*e.phase))); }
        return min(1.f,2*most);
    }
    void act(float dt) override
    {
        release=0; float t=s.time,rx=opt("long",1.7)*size,rz=opt("across",1.1)*size,deep=opt("tall",.7)*size,lit=opt("lit",0),start=smooth(lit,lit+(float)opt("catch",.6),t),grain=opt("grain",11),steady=opt("steady",.3);
        int mx=(int)ceilf(rx/s.h)+1,mz=(int)ceilf(rz/s.h)+1,ci=(int)(-s.org.x/s.h),ck=(int)(-s.org.z/s.h);
        for (int k=max(0,ck-mz);k<min(s.Z,ck+mz);k++) for (int i=max(0,ci-mx);i<min(s.X,ci+mx);i++)
        for (int j=(int)((at.y-deep)/s.h);j<min(s.Y,(int)((at.y+deep)/s.h)+1);j++)
        {
            if (j<0) continue; float here=burning((s.org.x+(i+.5f)*s.h)/rx,(s.org.z+(k+.5f)*s.h)/rz,t); if (here<=0) break; float x=(s.org.x+(i+.5f)*s.h)/rx,y=((j+.5f)*s.h-at.y)/deep,z=(s.org.z+(k+.5f)*s.h)/rz,d=x*x+y*y+z*z; if (d>=1) continue;
            // It vents from one tear and then another, so the flames lick instead of standing.
            v4 e=s.eddy(i*s.h*grain+5*t,j*s.h*grain-17*t,k*s.h*grain+7*t); float a=min(1.f,2*(1-d))*smooth(.1f,1.1f,steady+e[1]+.35f*e[0])*start*here; v4& f=s.dust[s.at(i,j,k)];
            f[FUEL]+=dt*(float)opt("feed",9)*a; f[HEAT]=max(f[HEAT],(float)opt("flash",.8)*a); s.air[s.at(i,j,k)][1]+=dt*(float)opt("draught",14)*a;
        }
        // Smoke that strays to the sides blows away instead of filling the box.
        float room=opt("room",.45f*s.X*s.h); if (room<=0) return;
#pragma omp parallel for schedule(static)
        for (int k=0;k<s.Z;k++) for (int i=0;i<s.X;i++)
        {
            float x=s.org.x+(i+.5f)*s.h,z=s.org.z+(k+.5f)*s.h,r=sqrtf(x*x+z*z)/room; if (r<.5f) continue;
            v4 keep=::all(expf(-dt*5*smooth(.5f,1,r))); for (int j=0;j<s.Y;j++) s.dust[s.at(i,j,k)]*=keep;
        }
    }
    float radius() const override { return size; }
};

// The whole loss of a vehicle in one piece of air. The fuel bursts out of the opening and rises as a ball, and
// the opening goes on burning under it: the same fire, drawn up by the same draught.
struct Loss : Scene {
    Fuel ball; Wreck fire;
    Loss(Sim& sim):Scene(sim),ball(sim),fire(sim) { at=ball.at; }
    void act(float dt) override { ball.act(dt); fire.act(dt); release=ball.release; }
    float radius() const override { return ball.radius(); }
};

// Blast pressing on dry ground from above, as under a tank's muzzle. What lies
// loose leaps out in a low sheet and rolls on behind it.
struct Skirt : Scene {
    float gas,gasTime;
    Skirt(Sim& sim):Scene(sim)
    {
        if (s.cube.empty()) s.swirl(97);
        at={0,(float)opt("burst",2)*size,0}; float R=opt("fireball",2.2)*size; gas=4.f/3*PI*R*R*R; gasTime=opt("gastime",.02)*sqrtf(size);
        std::uniform_real_distribution<float> flat(0,1); float harmonic[9]={1,2,3,4,6,9,13,19,29},phase[9]; for (float& f:phase) f=2*PI*flat(s.rng);
        // Under a hull nothing gets out. The dust starts at its outline, so many metres from the middle.
        int ring=opt("ring",220000); float ringMass=opt("ringmass",60)*size*size,pace=sqrtf(size),hollow=opt("hollow",0);
        for (int n=0;n<ring;n++)
        {
            // Uneven ground gives more dust one way than another, in patches of every size.
            float bearing=2*PI*flat(s.rng),reach=1; for (int k=0;k<9;k++) reach+=.42f/sqrtf(harmonic[k])*sinf(harmonic[k]*bearing+phase[k]);
            reach=clampf(reach,.35f,1.9f); float gust=clampf(1+.6f*s.eddy(9*cosf(bearing)+3,17+5*flat(s.rng),9*sinf(bearing))[0],.2f,2.2f);
            V3 d=around(.02f+(float)opt("ringlift",.3)*flat(s.rng)*flat(s.rng),bearing);
            Parcel e; e.v=d*((float)opt("ringspeed",24)*pace*reach*gust*(.05f+.95f*powf(flat(s.rng),(float)opt("bunch",.8)))); e.p=d*((.2f+hollow+(float)opt("disc",2.4)*reach*sqrtf(flat(s.rng)))*size); e.p.y=.04f+.2f*flat(s.rng);
            // The ground gives way in patches, each a small jet of its own. One push over the whole
            // sheet would roll it up into a ring and leave the middle bare.
            float grain=opt("patch",5)/size; v4 way=s.eddy(e.p.x*grain+11,31,e.p.z*grain+5); float fierce=(float)opt("jets",14)*pace*(.25f+.75f*flat(s.rng)),spread=opt("spread",.8);
            e.v=e.v+V3{way[1]*spread,max(.06f,.55f+.8f*way[0]),way[2]*spread}*fierce;
            // Every grain also goes its own way. Patches that hold together come out as flat tongues with clean sides.
            float own=(float)opt("loosen",0)*len(e.v); if (own>0) { std::normal_distribution<float> bell(0,own); e.v=e.v+V3{bell(s.rng),.5f*fabsf(bell(s.rng)),bell(s.rng)}; }
            e.mass=ringMass/ring*max(.12f,1+(float)opt("uneven",.8)*way[3]); e.stop=(1.2f+(float)opt("reach",4.5)*flat(s.rng))*size; e.kappa=opt("soak",11); e.shed=opt("shed",5); e.pale=opt("ringpale",.7); e.hot=0; s.parcels.push_back(e);
        }
    }
    void act(float dt) override { float t=s.time; release=gas*(expf(-t/gasTime)-expf(-(t+dt)/gasTime))/dt; }
    float radius() const override { return opt("mouth",1)*size; }
};

// Gas leaving a gun, with the barrel pointing up the picture. It bursts out as a white tongue,
// catches fire again ahead of the muzzle and ends as a rolling head of pale smoke on a thin stem.
struct Jet : Scene {
    Jet(Sim& sim):Scene(sim)
    {
        if (s.cube.empty()) s.swirl(97);
        at={0,(float)opt("above",2),0}; std::normal_distribution<float> bell; std::uniform_real_distribution<float> flat(0,1);
        int grains=opt("grains",160000),streams=opt("streams",26); float mass=opt("smoke",5)*size*size*size,top=opt("speed",90)*sqrtf(size),cone=opt("cone",14)*PI/180,loose=opt("loose",1),golden=PI*(3-sqrtf(5));
        // A small gun never flashes twice in the same form: few tongues or many, close together or wide apart.
        const bool wild=opt("wild",0)>0; if (wild) { streams*=.4f+.9f*flat(s.rng); cone*=.3f+flat(s.rng); loose*=.6f+.9f*flat(s.rng); }
        vector<V3> way(streams); vector<float> strong(streams);
        // The gas tears into streams. Those at the edge are slower.
        for (int n=0;n<streams;n++) { float out=sqrtf((n+(wild ? flat(s.rng) : .5f))/streams); way[n]=around(PI/2-out*cone,n*golden+bell(s.rng)*(wild ? 3 : .3f)); strong[n]=expf(bell(s.rng)*(float)opt("lopsided",.28))*(1-.5f*out); }
        for (int n=0;n<grains;n++)
        {
            int m=n%streams; float r=flat(s.rng); V3 d=unit(way[m]+V3{bell(s.rng),bell(s.rng),bell(s.rng)}*(loose*(.03f+.07f*(1-r))));
            Parcel e; e.v=d*(top*strong[m]*(.04f+.96f*powf(r,(float)opt("bunch",.9)))); e.p=at+d*(.5f*size*flat(s.rng));
            e.mass=mass/grains; e.stop=(.8f+(float)opt("reach",4)*flat(s.rng))*size; e.kappa=opt("soak",5); e.shed=opt("shed",6); e.pale=opt("bright",.7); e.hot=opt("light",.5); e.fuel=opt("fuel",3); s.parcels.push_back(e);
        }
    }
    void act(float dt) override
    {
        // A gun breathes out once. Propellant burning inside a hull bursts out, roars, falters and dies.
        release=0; float t=s.time/sqrtf(size),roar=opt("roar",0),strong=roar>0 ? smooth(0,.05f,t)*(1-smooth(roar,1.7f*roar,t))*clampf(.85f+.4f*s.eddy(55*t,7,3)[1],.35f,1.2f) : expf(-t/(float)opt("hold",.045)); if (strong<.02f) return;
        // It never leaves evenly. Lumps of unburnt charge go by at the speed of the jet and tear its edge.
        float r0=opt("bore",.32)*size,tall=opt("tongue",1.5)*size,grain=opt("grain",9),run=opt("run",60),ragged=opt("ragged",0),push=opt("push",70)*sqrtf(size)*strong*(roar>0 ? 1+(float)opt("head",.8)*expf(-t/.16f) : 1);
        int m=(int)ceilf(2*r0/s.h)+1,ci=(int)(-s.org.x/s.h),ck=(int)(-s.org.z/s.h);
        for (int k=max(0,ck-m);k<min(s.Z,ck+m);k++) for (int j=(int)(at.y/s.h);j<min(s.Y,(int)((at.y+tall)/s.h)+1);j++) for (int i=max(0,ci-m);i<min(s.X,ci+m);i++)
        {
            float x=s.org.x+(i+.5f)*s.h,up=((j+.5f)*s.h-at.y)/tall,z=s.org.z+(k+.5f)*s.h,r=sqrtf(x*x+z*z)/(r0*(1+.9f*up)); if (r>=1 || up<0) continue;
            size_t n=s.at(i,j,k); float a=(1-r*r)*(1-up*up)*strong,take=1-expf(-dt*90*a); v4& f=s.dust[n]; v4 e=s.eddy(i*s.h*grain,j*s.h*grain-run*t,k*s.h*grain);
            s.air[n][1]+=(push*(1+.4f*ragged*e[1])-s.air[n][1])*take; s.air[n]+=v4{e[2],0,e[3],0}*all(.3f*ragged*push*take);
            f[HEAT]=max(f[HEAT],(float)opt("flash",1.3)*powf(a,.5f)*clampf(.8f+.4f*e[0],0,1.25f)); f[FUEL]=max(f[FUEL],(float)opt("vapour",.6)*a*max(.1f,1+ragged*e[1])); f[PALE]=max(f[PALE],(float)opt("thickness",.12)*a);
        }
    }
    float radius() const override { return size; }
};

// A house coming down. The roof falls and squeezes the rooms under it empty: slowly at first, then out over
// the ground on all sides as it lands. What falls sheds dust of its own and draws the air down behind it.
// The house is round here, since the picture does not know which way the real one is turned.
struct Fall : Scene {
    vector<std::pair<float,Parcel>> due; size_t next=0; float wide,tall,landed; const float least=.16f;
    Fall(Sim& sim):Scene(sim),wide((float)opt("wide",4.9)*size),tall((float)opt("tall",7)*size),landed(sqrtf((1-least)*tall/4.9f))
    {
        if (s.cube.empty()) s.swirl(97); at={0,(float)opt("burst",1.2)*size,0}; std::normal_distribution<float> bell; std::uniform_real_distribution<float> flat(0,1);
        int bricks=opt("bricks",300000); float mass=opt("mass",700)*size*size*size,pale=opt("plaster",.75),soak=opt("soak",5),rough=(float)opt("crumble",.6)*size;
        for (int n=0;n<bricks;n++)
        {
            // Two in three pieces are wall, the rest floor and roof. The side that was hit goes first.
            bool wall=flat(s.rng)<.66f; float turn=2*PI*flat(s.rng),out=wall ? 1 : sqrtf(flat(s.rng)); V3 way={cosf(turn),0,sinf(turn)};
            float y=wall ? flat(s.rng) : (flat(s.rng)<.5f ? .5f : 1); V3 p={way.x*out*wide+rough*bell(s.rng),max(.1f,y*tall+rough*bell(s.rng)),way.z*out*wide+rough*bell(s.rng)};
            v4 e=s.eddy(p.x*3+7,p.y*3,p.z*3+19),grit=s.eddy(p.x*9,p.y*9+4,p.z*9); float start=(.08f*(1-out*way.x)+.05f*clampf(.5f+.6f*e[0],0,1)+.05f*flat(s.rng))*landed;
            Parcel b; b.p=p; b.v=(wall ? way : V3{})*(2.4f*flat(s.rng)*sqrtf(size))+V3{bell(s.rng),0,bell(s.rng)}*.4f;
            float grade=flat(s.rng); b.mass=mass/bricks*max(.05f,1+1.4f*e[2])*max(.05f,1+1.6f*grit[1]); b.hot=0; b.pale=clampf(pale+.35f*e[1],0,1);
            if (grade<.4f) { b.stop=2.5f+3*flat(s.rng); b.kappa=soak; b.shed=3; }
            else if (grade<.8f) { b.stop=9+12*flat(s.rng); b.kappa=.5f*soak; b.shed=1.2f; }
            else { b.stop=60; b.kappa=.12f*soak; b.shed=.5f; }
            b.stop*=size; due.push_back({start,b});
        }
        std::sort(due.begin(),due.end(),[](auto& a,auto& b) { return a.first<b.first; });
    }
    void act(float dt) override
    {
        const float pace=sqrtf(size),wait=(float)opt("wait",.15)*pace; float t=s.time-wait; release=0; while (next<due.size() && due[next].first<=t+dt) s.parcels.push_back(due[next++].second);
        if (t<0) return;
        float roof=tall-4.9f*t*t,fast=9.8f*t,spent=(t-landed)/pace,done=t/landed; if (spent>0) { roof=least*tall; fast=9.8f*landed*expf(-spent/(float)opt("spill",.14)); } if (spent>3) return;
        // The air that was caught under the floors blows out through the heap and heaves its dust up in the middle.
        if (spent>0) release=(float)opt("heave",0)*size*size*pace*expf(-spent/(float)opt("heaving",.4));
        // The heap goes on smoking, and what the ground sent back up rises out of the middle.
        float well=spent>0 ? (float)opt("well",6)*pace*expf(-spent/(float)opt("rise",.5)) : 0,rate=1-expf(-dt*(spent>0 ? 2+20*expf(-spent/.25f) : 22));
        float squeeze=.5f*fast/roof*(float)opt("press",1),lip=(.05f+(float)opt("lip",.9)*smooth(.4f,.9f,done))*size,dense=(float)opt("dense",.9)*smooth(.15f,.75f,done)*(spent>0 ? expf(-spent/(float)opt("smokes",1)) : 1),torn=opt("torn",.9),rough=opt("rough",.35),grain=min((float)opt("grain",18)/size,1.8f/s.h),leak=opt("leak",.5);
        // How early the lowest storey gives, as a share of the fall. A tower stands on it while the rest still comes
        // down, and leaves some of its dust in the air above its roof.
        const float early=opt("early",.5); float crack=(float)opt("crack",1.4)*size*max(smooth(.85f,1.05f,done),(float)opt("trail",0)*smooth(early,early+.3f,done));
        // The roof caves in at one place, then at two more, before the rest follows. Its dust comes up out of those
        // ragged holes, each leaning its own way.
        const float cave=opt("cave",0),opens[3]={cave,cave+.09f,cave+.17f}; const V3 holes[3]={{-.34f*wide,0,.26f*wide},{.4f*wide,0,-.06f*wide},{-.04f*wide,0,-.5f*wide}},leans[3]={{-.5f,1,.2f},{.35f,.75f,.3f},{.15f,.85f,-.55f}};
        float across[3]; for (int n=0;n<3;n++) across[n]=wide*(.55f-.07f*n)*smooth(opens[n],opens[n]+.3f,done)+wide*smooth(.9f,1.04f,done); if (cave>0) crack=max(crack,2.2f*size*smooth(cave,cave+.12f,done));
        // The walls hold the dust in until they are down. Before that it gets out only along their foot, and
        // each length of wall that lands on its face squashes the air out from under it.
        const float shut=opt("shut",0),apron=(float)opt("apron",0)*size,sweep=(float)opt("sweep",8)*pace,knee=(float)opt("knee",1.1)*size,trailing=opt("trailing",1)+(1-(float)opt("trailing",1))*smooth(.9f,1.05f,done);
        float reach=max(lip,apron); int m=(int)ceilf((wide+reach)/s.h)+1,ci=(int)(-s.org.x/s.h),ck=(int)(-s.org.z/s.h);
#pragma omp parallel for schedule(dynamic,2)
        for (int k=max(0,ck-m);k<min(s.Z,ck+m);k++) for (int j=0;j<min(s.Y,(int)((roof+crack)/s.h)+1);j++) for (int i=max(0,ci-m);i<min(s.X,ci+m);i++)
        {
            float x=s.org.x+(i+.5f)*s.h,y=(j+.5f)*s.h,z=s.org.z+(k+.5f)*s.h,far=sqrtf(x*x+z*z),out=far-wide,over=y-roof; if (out>reach) continue;
            v4 big=s.eddy(x*7+30,y*9+12*t,z*7+8),e=s.eddy(x*grain,y*grain-26*t,z*grain+9*t); size_t n=s.at(i,j,k); v4& f=s.dust[n];
            float own=done+.17f*x/max(far,.1f)+.14f*big[1]; // the corner that was hit goes first
            if (apron>0 && out>0 && y<knee)
            {
                float a=smooth(0,.4f*size,out)*(1-smooth(.5f*apron,apron,out))*(1-smooth(.36f*knee,knee,y))*smooth(early,early+.12f,own)*(1-smooth(1,1.15f,done))*clampf(.55f+.6f*big[0],0,1),take=(1-expf(-dt*18))*a;
                if (take>1e-4f)
                {
                    float load=(float)opt("dense",.9)*(float)opt("kick",.8)*max(.1f,1+.7f*e[0]),go=sweep*(1+.4f*e[1]+(float)opt("lobes",0)*big[2])/max(far,.1f); f[PALE]+=max(0.f,load-f[PALE])*take;
                    v4 v=s.air[n],aim={x*go,.12f*sweep*(1+e[2]),z*go,0}; aim[3]=v[3]; s.air[n]=v+(aim-v)*all(take);
                }
            }
            if (out>lip) continue;
            // No wall stands above the roof of a tower on its way down.
            float hold=(over>0 && trailing<1 ? 0 : shut)*(1-smooth(.82f,1.02f,own))*(1-smooth(early-.1f,early+.2f,own)*(1-smooth(.7f*size,1.5f*size,y)))*(1-.8f*smooth(1.1f,1.8f,big[0]))*smooth(-.7f*size,-.25f*size,out);
            float wall=smooth(-1.6f*size,0,out),open=max(0.f,1+wall*torn*(1.3f*big[0]+.5f*e[1])),a=(1-smooth(0,lip,out))*(1-wall+wall*min(1.f,open))*(1-min(1.f,hold));
            if (hold>0) { f*=all(expf(-dt*70*hold)); float k=1/(1+dt*150*hold); s.air[n]*=v4{k,1,k,1}; }
            // The roof breaks up as it lands and dust pours out between the pieces.
            float gaps=over>0 ? clampf(.45f+.8f*big[2]+.35f*e[0],0,1) : 1; if (over>0) a*=gaps*(1-smooth(0,crack+1e-3f,over));
            // What trails above it on the way down is a ragged plume, narrower than the building.
            if (over>0 && trailing<1) { float down=smooth(.9f,1.05f,done); a*=down+(1-down)*(1-smooth(.25f*wide,1.05f*wide,far*max(.3f,1+.6f*big[1]+.4f*e[1]))); }
            V3 rush={x*squeeze*open,over>0 ? leak*fast : -y*fast/roof,z*squeeze*open}; if (cave>0 && over>-.6f*size)
            {
                float most=0; int which=0; for (int n=0;n<3;n++)
                {
                    float dx=x-holes[n].x,dz=z-holes[n].z,r=sqrtf(dx*dx+dz*dz)*max(.4f,1+.38f*big[n%2]+.2f*e[2]),in=across[n]>.1f ? 1-smooth(.55f*across[n],across[n],r) : 0; if (in>most) { most=in; which=n; }
                }
                a*=most; float gush=(float)opt("gush",9)*sqrtf(size)*(1-.6f*smooth(cave+.15f,1.02f,done))*max(.1f,1+.8f*big[1]+.5f*e[1]);
                rush=leans[which]*gush+V3{3.5f*big[0],0,3.5f*big[2]};
            }
            if (a<.01f) continue;
            // Inside a tower on its way down the dust stands where the floors crush, a storey or two over the ground.
            float landing=smooth(.9f,1.05f,done),inner=over>0 ? trailing : trailing<1 ? landing+(1-landing)*expf(-max(0.f,y*(1+.5f*big[0]))/((float)opt("crush",1.1)*size)) : 1;
            float load=dense*inner*max(.15f,1+.45f*big[1]+.45f*e[0]),share=clampf((float)opt("plaster",.75)+.3f*big[2],0,1),take=rate*a;
            f[PALE]+=max(0.f,load*share-f[PALE])*take; f[SOIL]+=max(0.f,load*(1-share)-f[SOIL])*take;
            float wild=rough*sqrtf(rush.x*rush.x+rush.z*rush.z)+.5f*well; v4 v=s.air[n],aim={rush.x+wild*e[0],rush.y+wild*e[1]+well*max(.1f,1+.9f*big[1]),rush.z+wild*e[2],0}; aim[3]=v[3]; s.air[n]=v+(aim-v)*all(take);
        }
    }
    float radius() const override { return opt("mouth",3.2)*size; }
};

// A smoke grenade that bursts over the ground. Burning pellets arc out of it, each with a white trail, and smoke on
// where they fall, until the trails have closed into a wall. When they have burnt out, holes open in it.
struct Screen : Scene {
    struct Pellet { V3 p,v; float feed,beat,life,reach; }; vector<Pellet> pellets;
    Screen(Sim& sim):Scene(sim)
    {
        if (s.cube.empty()) s.swirl(97);
        at={0,(float)opt("burst",1.5)*size,0}; std::uniform_real_distribution<float> flat(0,1);
        int count=opt("pellets",46); float speed=opt("speed",18)*sqrtf(size),low=opt("lowest",-.4),high=opt("highest",.85);
        for (int n=0;n<count;n++)
        {
            // The golden angle leaves no side bare.
            float up=low+(high-low)*(n+flat(s.rng))/count,turn=2.39996f*n+.7f*flat(s.rng),flatly=sqrtf(1-up*up);
            pellets.push_back({at,V3{cosf(turn)*flatly,up,sinf(turn)*flatly}*(speed*(.5f+.5f*flat(s.rng))),.55f+.9f*flat(s.rng),40*flat(s.rng),(float)opt("lasts",8.5)*(.75f+.4f*flat(s.rng)),(float)opt("reach",2.1)*size*(.55f+.8f*flat(s.rng))});
        }
    }
    // Smoke fills a stretch of air and takes on its speed.
    void lay(V3 a,V3 b,float wide,float load,float warm,V3 go,float rate,float dt,float ragged=.35f,float grain=9)
    {
        // The ragged edge reaches out further than the round one.
        const float reach=wide/max(.4f,1-1.5f*ragged);
        auto cell=[&](float v,float from,int most) { return (int)clampf((v-from)/s.h,0,most-1); };
        int i0=cell(min(a.x,b.x)-reach,s.org.x,s.X),i1=cell(max(a.x,b.x)+reach,s.org.x,s.X),j0=cell(min(a.y,b.y)-reach,0,s.Y),j1=cell(max(a.y,b.y)+reach,0,s.Y),k0=cell(min(a.z,b.z)-reach,s.org.z,s.Z),k1=cell(max(a.z,b.z)+reach,s.org.z,s.Z);
        V3 way=b-a; float l=dot(way,way); const float veil=opt("veil",.2);
#pragma omp parallel for schedule(dynamic,2) if (k1-k0>7)
        for (int k=k0;k<=k1;k++) for (int j=j0;j<=j1;j++) for (int i=i0;i<=i1;i++)
        {
            V3 q={s.org.x+(i+.5f)*s.h,(j+.5f)*s.h,s.org.z+(k+.5f)*s.h}; float along=l>1e-9f ? clampf(dot(q-a,way)/l,0,1) : 0,off=len(q-a-way*along); if (off>=reach) continue;
            v4 e=s.eddy(q.x*grain+5*s.time,q.y*grain-9*s.time,q.z*grain+3); float w=1-smooth(.35f,1,off/wide*max(.4f,1+ragged*(e[0]+.5f*e[3]))); if (w<=0) continue;
            size_t n=s.at(i,j,k); v4& f=s.dust[n]; float take=(1-expf(-dt*rate))*w; f[SOIL]+=max(0.f,load*(1+.5f*e[1])-f[SOIL])*take; f[PALE]+=max(0.f,veil*load-f[PALE])*take; f[HEAT]+=max(0.f,warm-f[HEAT])*take;
            v4 v=s.air[n],aim={go.x*(1+.6f*e[1]),go.y*(1+.6f*e[2]),go.z*(1+.6f*e[3]),0}; aim[3]=v[3]; s.air[n]=v+(aim-v)*all(take);
        }
    }
    void act(float dt) override
    {
        const float t=s.time,pace=sqrtf(size),dense=opt("dense",.7),wide=opt("trail",.1)*size,mouth=opt("vent",.42)*size,lasts=opt("lasts",8.5);
        // Hot and fierce at first. Once it has cooled it only boils over slowly and holds its place.
        const float young=expf(-max(0.f,t-.7f*pace)/((float)opt("early",1.1)*pace)),later=opt("later",.35),warm=(float)opt("warm",.1)*(later+(1-later)*young),rise=(float)opt("jet",4.5)*pace*(later+(1-later)*young),out=(float)opt("outward",1.5)*pace*(.6f+.4f*young);
        // The charge, then what the pellets give off together.
        release=((float)opt("puff",9)*expf(-t/(.06f*pace))+(float)opt("smoke",50)*smooth(.45f*pace,.9f*pace,t)*(young+(float)opt("steady",.18))*(1-smooth(.8f,1.1f,t/lasts)))*size*size*pace;
        if (t<.05f*pace) lay(at,at,(float)opt("charge",.4)*size,1.2f*dense,(float)opt("flash",1.1),{},60,dt,(float)opt("torn",.35),(float)opt("tear",9));
        const float ember=opt("ember",.9),trace=opt("trace",1),frayed=opt("frayed",.6),alight=(float)opt("alight",0)*pace;
        for (Pellet& a:pellets)
        {
            if (t>a.life) continue;
            float beat=clampf(1+.9f*s.eddy(a.beat+1.3f*t,a.beat,3)[0],.15f,2)*(1-smooth(.7f,1,t/a.life));
            if (a.p.y>.1f*size)
            {
                V3 was=a.p; a.v=a.v*(1/(1+dt*(len(a.v)/a.reach+.2f))); a.v.y-=9.8f*dt; a.p=a.p+a.v*dt; a.p.y=max(a.p.y,.09f*size);
                lay(was,a.p,wide,trace*dense,warm,a.v*.3f,90,dt,frayed,40); lay(a.p,a.p,.05f*size,.1f,ember,a.v*.3f,90,dt);
                continue;
            }
            // On the ground it vents upwards and away from the middle, and burns in sight until the smoke covers it.
            if (t<alight*a.feed) lay({a.p.x,.08f*size,a.p.z},{a.p.x,.08f*size,a.p.z},.06f*size,.1f,ember*beat,{},60,dt);
            float far=sqrtf(a.p.x*a.p.x+a.p.z*a.p.z)+1e-3f; V3 foot={a.p.x,.3f*mouth,a.p.z},top={a.p.x,mouth,a.p.z};
            lay(foot,top,mouth*(.7f+.5f*a.feed),dense,warm*a.feed*beat,V3{a.p.x/far*out,rise*a.feed*beat,a.p.z/far*out},14*beat,dt,(float)opt("ragged",.9),(float)opt("grain",26));
        }
        // It holds its ground: what drifts out of the wall wears away. Once the pellets have burnt out, holes open in it.
        const float worn=opt("worn",1.6)*smooth(.95f,1.25f,t/lasts),g=(float)opt("holes",9)*s.h,loose=opt("loose",1.8)*smooth(1,2.2f,t/pace),keep=1/((float)opt("hold",5.2)*size),roof=1/((float)opt("tall",6.5)*size);
#pragma omp parallel for schedule(dynamic,2)
        for (int k=0;k<s.Z;k++) for (int j=0;j<s.Y;j++) for (int i=0;i<s.X;i++)
        {
            size_t n=s.at(i,j,k); v4& f=s.dust[n]; if (f[SOIL]+f[PALE]<=1e-4f) continue;
            float x=s.org.x+(i+.5f)*s.h,y=(j+.5f)*s.h,z=s.org.z+(k+.5f)*s.h; v4 e=s.eddy(i*g,j*g+4*t,k*g),wear=all(expf(-dt*(worn*smooth(-.6f,1.4f,e[0])+loose*smooth(.75f,1.35f,sqrtf((x*x+z*z)*keep*keep+y*y*roof*roof)+.12f*e[1]))));
            wear[HEAT]=wear[FUEL]=1; f*=wear;
        }
    }
    float radius() const override { return (s.time<.3f ? .6f : (float)opt("mouth",2.6))*size; }
};

// Where the exhaust of a rocket meets the ground behind its launcher. The gas turns and races out over the ground on all
// sides, tears the loose dust along and rolls up, and what is still hot rises out of the middle.
struct Lift : Scene {
    float phase[9]; const float harmonic[9]={1,2,3,4,6,9,13,19,29}; vector<float> spent;
    Lift(Sim& sim):Scene(sim)
    {
        if (s.cube.empty()) s.swirl(97); at={0,(float)opt("burst",.5)*size,0}; std::uniform_real_distribution<float> flat(0,1); for (float& f:phase) f=2*PI*flat(s.rng);
    }
    float reach(float bearing) const { float r=1; for (int k=0;k<9;k++) r+=(float)opt("lobes",.42)/sqrtf(harmonic[k])*sinf(harmonic[k]*bearing+phase[k]); return clampf(r,.3f,1.9f); }
    void act(float dt) override
    {
        const float pace=sqrtf(size),t=s.time/pace,roar=opt("roar",.45),strong=smooth(0,.03f,t)*(1-smooth(.6f*roar,1.5f*roar,t))*clampf(.9f+.4f*s.eddy(31*t,5,9)[1],.4f,1.3f);
        release=(float)opt("gas",120)*strong*size*size*pace;
        if (strong>.01f)
        {
            const float wide=(float)opt("mouth",1.5)*size,tall=(float)opt("sheet",.9)*size,push=(float)opt("push",48)*pace,smoke=opt("smoke",.7),hot=opt("hot",1),grain=opt("grain",5),ragged=opt("ragged",.6),kick=opt("kick",.08);
            const int m=(int)ceilf(1.6f*wide/s.h)+1,ci=(int)(-s.org.x/s.h),ck=(int)(-s.org.z/s.h);
            #pragma omp parallel for schedule(dynamic,2)
            for (int k=max(0,ck-m);k<min(s.Z,ck+m);k++) for (int j=0;j<min(s.Y,(int)(tall/s.h)+1);j++) for (int i=max(0,ci-m);i<min(s.X,ci+m);i++)
            {
                float x=s.org.x+(i+.5f)*s.h,y=(j+.5f)*s.h/tall,z=s.org.z+(k+.5f)*s.h,out=sqrtf(x*x+z*z)+1e-3f,go=reach(atan2f(z,x)),r=out/(wide*(.55f+.45f*go)); if (r>=1 || y>=1) continue;
                size_t n=s.at(i,j,k); v4 e=s.eddy(x*grain,y*3-40*t,z*grain); float a=(1-r*r)*(1-y*y)*strong,take=1-expf(-dt*80*a),fast=push*go*min(1.f,2.5f*r)*(1+ragged*e[1]);
                v4 aim={x/out*fast,(kick+.25f*max(0.f,e[2]))*fast,z/out*fast,s.air[n][3]}; s.air[n]+=(aim-s.air[n])*all(take);
                v4& f=s.dust[n]; f[PALE]+=max(0.f,smoke*max(.15f,1+.8f*e[0])-f[PALE])*take; f[HEAT]=max(f[HEAT],hot*sqrtf(a)*clampf(.8f+.5f*e[3],0,1.3f));
            }
        }
        // The ground gives up its dust wherever the gas races over it, in patches, until there is no more.
        const float least=opt("least",7),loose=opt("loose",30),store=opt("store",5),patch=opt("patch",1.3); const int deep=max(1,(int)ceilf(.18f*size/s.h));
        // The books are kept on a grid of their own, since the simulation's widens as the cloud grows.
        const int side=512; const float tile=.15f*size; if (spent.empty()) spent.assign(side*side,0);
        if (t>2*roar) return; const float share=min(1.f,s.h*s.h/(tile*tile)); vector<std::pair<int,float>> taken((size_t)s.X*s.Z);
        #pragma omp parallel for schedule(static)
        for (int k=0;k<s.Z;k++) for (int i=0;i<s.X;i++)
        {
            float x=s.org.x+(i+.5f)*s.h,z=s.org.z+(k+.5f)*s.h; v4 w=s.air[s.at(i,min(1,deep-1),k)]; float over=sqrtf(w[0]*w[0]+w[2]*w[2])-least*pace; if (over<=0) continue;
            v4 e=s.eddy(x*patch/size,3,z*patch/size),g=s.eddy(x*7/size,9+3*t,z*7/size); int spot=side*clampi((int)(z/tile+.5f*side),0,side-1)+clampi((int)(x/tile+.5f*side),0,side-1); float gone=spent[spot],give=min(max(0.f,store*max(.05f,1+1.1f*e[0])-gone),dt*loose*min(2.f,over/(15*pace))*max(.1f,1+1.1f*g[1])); taken[(size_t)s.X*k+i]={spot,give*share};
            for (int j=0;j<deep;j++) { size_t n=s.at(i,j,k); s.dust[n][SOIL]+=give; s.air[n][1]+=give*(float)opt("hop",3)*max(0.f,.4f+g[2]); }
        }
        for (auto& [spot,give]:taken) spent[spot]+=give;
    }
    float radius() const override { return (float)opt("mouth",1.5)*size; }
};

// What a rocket leaves behind it, as if every metre had been laid at once. The motor blows its gas back the way
// it came. The still air tears at that, so a smooth jet rolls up into lumps, and the lumps drift apart.
// What one wheel or track tears loose as it goes by. The air that follows the hull churns it, so it climbs in folds,
// spreads and hangs. The game lays one behind the other, now on the left and now on the right.
struct Road : Scene {
    Road(Sim& sim):Scene(sim) { if (s.cube.empty()) s.swirl(97); at={0,.5f*size,0}; }
    void act(float dt) override
    {
        release=0; const float t=s.time,after=opt("after",.35); if (t>4*after) return;
        const float R=(float)opt("patchwide",1.3)*size,tall=(float)opt("tall",.55)*size,hull=(float)opt("hull",1.6)*size,rise=opt("rises",1.6),churn=opt("churn",1.8),out=opt("outwards",.6),
            grain=(float)opt("lumps",22)/size,load=opt("load",2),bright=opt("bright",.6),ragged=opt("ragged",.7);
        // Most of it as the wheel passes, the rest while the air behind it still pulls at the ground.
        const bool first=t==0; const float share=first ? 1 : (float)opt("tail",.6)*dt/after*expf(-t/after);
        const int m=(int)ceilf(2.2f*R/s.h),ci=(int)(-s.org.x/s.h),ck=(int)(-s.org.z/s.h);
        #pragma omp parallel for schedule(static)
        for (int k=max(0,ck-m);k<min(s.Z,ck+m);k++) for (int j=0;j<min(s.Y,(int)(2*hull/s.h));j++) for (int i=max(0,ci-m);i<min(s.X,ci+m);i++)
        {
            float x=s.org.x+(i+.5f)*s.h,y=(j+.5f)*s.h,z=s.org.z+(k+.5f)*s.h,r=sqrtf(x*x+z*z)/R; v4 e=s.eddy(x*grain+9*t,y*grain,z*grain),f=s.eddy(x*2.7f*grain+17,y*2.7f*grain+5*t,z*2.7f*grain+5);
            float near=1-smooth(.35f,1,r*(1+.35f*e[0])),lump=max(0.f,1-ragged+ragged*(e[1]+.7f*f[1]+.35f)),give=load*share*near*expf(-y/tall)*lump,pale=clampf(bright+.3f*e[2],0,1); size_t n=s.at(i,j,k);
            s.dust[n]+=v4{give*(1-pale),give*pale,0,0}; if (!first) continue;
            float core=(1-smooth(.5f,2,r))*expf(-powf(y/hull,4)); V3 way=r>1e-3f ? V3{x,0,z}*(1/(r*R)) : V3{0,0,0};
            s.air[n]+=v4{core*(churn*(e[0]+.6f*f[0])+out*way.x*expf(-y/tall)),core*(churn*(e[1]+.6f*f[1])+rise*near),core*(churn*(e[2]+.6f*f[2])+out*way.z*expf(-y/tall)),0};
        }
    }
    float radius() const override { return size; }
};

struct Trail : Scene {
    Trail(Sim& sim):Scene(sim)
    {
        if (s.cube.empty()) s.swirl(97); at={0,.5f*s.Y*s.h,0};
        const float bore=opt("bore",.13)*size,back=opt("back",10)*sqrtf(size),dense=opt("dense",.6),veil=opt("veil",.4),warm=opt("warm",0),wild=opt("wild",.5),torn=opt("torn",.6),turns=2*PI*s.rng()/4294967296.f;
        // The noise is a cube that repeats. It is cut on a slant, so that it only comes round again where the world does.
        const float way=Sim::C/(s.X*s.h),fine=way*roundf(s.X*s.h/(float)opt("curls",.9)),coarse=way*roundf(s.X*s.h/(float)opt("lumps",3)),slant=way*7;
        #pragma omp parallel for schedule(static)
        for (int k=0;k<s.Z;k++) for (int j=0;j<s.Y;j++) for (int i=0;i<s.X;i++)
        {
            float x=(i+.5f)*s.h,y=(j+.5f)*s.h-at.y,z=s.org.z+(k+.5f)*s.h,r=sqrtf(y*y+z*z)/bore; if (r>4) continue;
            v4 big=s.eddy(x*coarse,y*coarse+turns*9,z*coarse+x*slant),small=s.eddy(x*fine,y*fine+3*turns,z*fine+x*slant*3);
            float wide=max(.35f,1+torn*(.7f*big[3]+.4f*small[3])),in=expf(-(r/wide)*(r/wide)*(r/wide)*(r/wide)),push=back*expf(-.5f*r*r); size_t n=s.at(i,j,k);
            float load=dense*in*max(.1f,1+.5f*big[0]+.4f*small[0]); s.dust[n]=v4{load*(1-veil),load*veil,warm*in,0};
            s.air[n]=v4{-push*(1+.5f*wild*big[1]),0,0,0}+(big*all(.6f)+small)*all(wild*push*.5f); s.air[n][3]=0;
        }
    }
    void act(float) override {}
    float radius() const override { return size; }
};

// The air a rotor drives down turns on the ground and races out over it on all sides, and the swirls shed at its tips
// roll out with it. It lifts dust wherever it is fast enough. The film holds what comes loose in the time of two beats,
// so waves that start a beat apart add up to the steady cloud around a low helicopter.
struct Wash : Scene {
    Wash(Sim& sim):Scene(sim) { if (s.cube.empty()) s.swirl(97); at={0,(float)opt("hub",8)*size,0}; }
    void act(float dt) override
    {
        const float R=(float)opt("rotor",8.18)*size,push=opt("push",12.6),t=s.time,thick=max(1.6f*s.h,.4f),grain=(float)opt("lumps",.9)/size; release=0;
        // Tip swirls pair up on their way down, so they reach the ground as a slow beat.
        const float swing=(float)opt("swing",.35)*sinf(2*PI*(float)opt("pairs",1.7)*t+.6f*s.eddy(2*t,3,5)[0]),gusts=opt("gusts",.3);
        const int m=(int)ceilf(R/s.h)+1,ci=(int)(-s.org.x/s.h),ck=(int)(-s.org.z/s.h);
        #pragma omp parallel for schedule(static)
        for (int k=max(0,ck-m);k<min(s.Z,ck+m);k++) for (int j=(int)((at.y-thick)/s.h);j<=(int)((at.y+thick)/s.h);j++) for (int i=max(0,ci-m);i<min(s.X,ci+m);i++)
        {
            float x=s.org.x+(i+.5f)*s.h,z=s.org.z+(k+.5f)*s.h,r=sqrtf(x*x+z*z)/R; if (r>=1) continue;
            // Next to no lift at the hub, most of it far out on the blades.
            v4 e=s.eddy(x*grain,7*t,z*grain); v4& v=s.air[s.at(i,j,k)]; v[1]+=(-push*smooth(.1f,.75f,r)*(1-smooth(.94f,1,r))*(1+swing+gusts*e[1])-v[1])*(1-expf(-dt*40));
        }
        const float beat=opt("beat",1.4),open=(t-(float)opt("from",0))/(2*beat); if (open<=0 || open>=1) return;
        const float share=sinf(PI*open)*sinf(PI*open),least=opt("least",6.7),most=opt("most",22),loose=(float)opt("loose",6)*share/((most-least)*(most+least)*(most+least)),patch=(float)opt("patch",1.1)/size; const int deep=max(1,(int)ceilf(.2f/s.h));
        #pragma omp parallel for schedule(static)
        for (int k=0;k<s.Z;k++) for (int i=0;i<s.X;i++)
        {
            v4 w=s.air[s.at(i,1,k)]; float V=sqrtf(w[0]*w[0]+w[2]*w[2]); if (V<=least) continue;
            float x=s.org.x+(i+.5f)*s.h,z=s.org.z+(k+.5f)*s.h; v4 e=s.eddy(x*patch,3,z*patch),g=s.eddy(x*6/size,9+3*t,z*6/size);
            float give=dt*loose*(V-least)*(V+least)*(V+least)*max(.08f,1+.9f*e[0]+.6f*g[1]),pale=clampf((float)opt("bright",.65)+.3f*e[2],0,1);
            for (int j=0;j<deep;j++) { size_t n=s.at(i,j,k); s.dust[n]+=v4{give*(1-pale),give*pale,0,0}; s.air[n][1]+=dt*(float)opt("hop",12)*max(0.f,.3f+g[2]); }
        }
    }
    float radius() const override { return size; }
};

int main(int argc,char** argv)
{
    if (argc<3) { puts("blast <scene> <out> [key=value ...]"); return 1; }
    string scene=argv[1],folder=argv[2]; mkdir(folder.c_str(),0755);
    for (int n=3;n<argc;n++) { string a=argv[n]; size_t e=a.find('='); if (e!=string::npos) options[a.substr(0,e)]=atof(a.c_str()+e+1); }
    float width=opt("width",30),height=opt("height",24); int cells=opt("cells",160);
    int rows=((int)roundf(cells*height/width)+7)/8*8; float h=width/cells;
    // takes=N films the same moment (from) of N clouds that began differently, where frames=N films one cloud over time.
    const int seed=opt("seed",7),takes=opt("takes",0);
    ring=scene=="trail"; Sim s; double t0=now(); s.init(cells,rows,ring ? rows : cells,h,seed);
    auto begin=[&]() { return scene=="fuel" ? (Scene*)new Fuel(s) : scene=="wreck" ? (Scene*)new Wreck(s) : scene=="loss" ? (Scene*)new Loss(s) : scene=="skirt" ? (Scene*)new Skirt(s) : scene=="jet" ? (Scene*)new Jet(s) : scene=="fall" ? (Scene*)new Fall(s) : scene=="screen" ? (Scene*)new Screen(s) : scene=="lift" ? (Scene*)new Lift(s) : scene=="road" ? (Scene*)new Road(s) : scene=="wash" ? (Scene*)new Wash(s) : ring ? (Scene*)new Trail(s) : (Scene*)new Shell(s); };
    Camera lens; lens.init(s); Scene* act=begin();
    printf("grid %d x %d x %d, %.3f m cells, %zu parcels, ready in %.1f s\n",s.X,s.Y,s.Z,h,s.parcels.size(),now()-t0);
    int frames=takes ? takes : (int)opt("frames",64); float length=opt("length",6),bias=opt("bias",1.8),cfl=opt("cfl",4),longest=1/opt("rate",40);
    int steps=0,only=opt("every",1); bool grow=opt("grow",0)>0;
    FILE* meta=fopen((folder+"/times.txt").c_str(),"w"); fprintf(meta,"# width %g below %g pitch %g\n",lens.full,lens.full*lens.anchor,lens.pitch*180/PI);
    // A camera leaves its shutter open. What flies in that time draws out into streaks. The film averages the light of so many looks.
    const float exposure=opt("exposure",0); const int looks=exposure>0 ? (int)opt("looks",5) : 1; vector<float> seen;
    for (int f=0;f<frames;f++)
    {
        if (takes && f) { s.again(seed+f); lens=Camera(); lens.init(s); delete act; act=begin(); }
        float target=(float)opt("from",0)+(takes ? 0 : length*powf((float)f/(frames-1),bias));
        for (int look=0;look<looks;look++)
        {
            const float moment=target+exposure*look/looks;
            while (s.time<moment-1e-6f)
            {
                float top=s.fastest(); for (auto& e:s.parcels) top=max(top,.5f*len(e.v));
                float dt=min(moment-s.time,min(longest,cfl*h/max(1.f,top)));
                act->act(dt); s.fly(dt); s.refresh(); s.forces(dt); s.project(act->at,act->radius(),act->release); s.refresh(); s.advect(dt); s.rain(dt);
                if (float say=opt("say",0); say>0 && steps%(int)say==0)
                {
                    // Which cell of air sets the pace, how hot it is and what is in it.
                    size_t far=0; float most=0; for (size_t n=0;n<s.N;n++) { v4 v=s.air[n]; float q=v[0]*v[0]+v[1]*v[1]+v[2]*v[2]; if (q>most) { most=q; far=n; } }
                    int i=far%s.X,j=far/s.X%s.Y,k=far/s.X/s.Y; v4 v=s.air[far],d=s.dust[far]; float drop=0; for (auto& e:s.parcels) drop=max(drop,len(e.v));
                    printf("%.4f s, dt %.5f, air %.0f at %d %d %d (%.0f %.0f %.0f), swell %.2f, dust %.2f %.2f %.2f %.2f, fastest drop %.0f\n",s.time,dt,sqrtf(most),i,j,k,v[0],v[1],v[2],s.swell[far],d[0],d[1],d[2],d[3],drop); fflush(stdout);
                }
                s.time+=dt; steps++; if (grow && s.time>=(float)opt("growfrom",0) && s.full()) { s.widen(); lens.room(s); grow=false; printf("wider at %.3f s\n",s.time); }
            }
            if (f%only==0)
            {
                // Dust thins at a steady rate, the pale part more slowly, and is gone by the end.
                float since=max(0.f,target-(float)opt("from",0)-(float)opt("fadefrom",1)),fading=opt("fading",.8),gone=fading>0 ? 1-smooth(.75f*length,length,target-(float)opt("from",0)) : 1;
                Camera::Eye eye(expf(-fading*since)*gone+1e-4f,expf(-fading*(float)opt("linger",.75)*since)*gone+1e-4f,opt("cut",.05));
                // Coarse grains hide less for their weight than fine ones and fall out first, so what still hangs hides more of what is behind it.
                if (opt("ripe",0)>0) eye.kappa+=((float)opt("ripe",0)-eye.kappa)*smooth(0,opt("ripen",2.5),target-(float)opt("from",0));
                if (ring) lens.unroll(s,eye); else { if (opt("fit",1)>0 && look==0) lens.frame(s,eye); lens.shoot(s,eye); }
                if (looks>1)
                {
                    if (look==0) seen.assign(lens.out.size(),0);
                    for (size_t n=0;n<seen.size();n++) seen[n]+=lens.out[n]/looks;
                    if (look<looks-1) continue;
                    lens.out=seen;
                }
                char name[64]; snprintf(name,64,"/f%03d.raw",f); lens.save(folder+name);
            }
        }
        fprintf(meta,"%d %.5f %.4f\n",f,takes ? f : target,lens.W); fflush(meta);
        if (float line=opt("measure",0); line>0)
        {
            // How much of the dust still hangs below this height, how far out nine tenths of it reach, and how high.
            vector<double> high(s.Y,0),wide(s.X,0); double all=0;
            for (int k=0;k<s.Z;k++) for (int j=0;j<s.Y;j++) for (int i=0;i<s.X;i++)
            {
                v4 d=s.dust[s.at(i,j,k)]; float load=d[SOIL]+d[PALE]; if (load<=0) continue;
                float x=i+.5f-.5f*s.X,z=k+.5f-.5f*s.Z; high[j]+=load; wide[min(s.X-1,(int)sqrtf(x*x+z*z))]+=load; all+=load;
            }
            auto within=[&](vector<double>& v,double share) { double sum=0; for (size_t n=0;n<v.size();n++) if ((sum+=v[n])>=share*all) return (n+1)*s.h; return v.size()*s.h; };
            double low=0; for (int j=0;j<s.Y && (j+.5f)*s.h<line;j++) low+=high[j];
            printf("%.2f s: %.0f%% below %g m, nine tenths within %.1f m and under %.1f m, top %.1f m\n",s.time,100*low/max(all,1e-9),line,within(wide,.9),within(high,.9),within(high,.99));
        }
        if (f%8==0 || f==frames-1) { printf("frame %d t %.3f steps %d parcels %zu top %.1f  %.0f s\n",f,s.time,steps,s.parcels.size(),s.fastest(),now()-t0); fflush(stdout); }
    }
    fclose(meta);
    for (int n=0;n<8;n++) printf("%s %.1f  ",clockName[n],clockAt[n]); puts("");
}
