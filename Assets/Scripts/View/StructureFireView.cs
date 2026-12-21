using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldEffects
    {
        void DrawFire(Camera camera,FieldView field,float tick,float pixel,Vector3 right,Vector3 up)
        {
            foreach (var b in map.Structures)
            {
                if (b.Fire is not StructureFire fire) continue;
                float fuel=Mathf.SmoothStep(0,1,fire.Fuel*Skirmish.Step/6);
                bool heard=false;
                foreach (var (post,start) in fire.Vents)
                {
                    float age=(tick-start)*Skirmish.Step;
                    if (age<=0) continue;
                    var outward=b.Facing(post).World(0);
                    var mouth=StructureFire.Mouth(b,post)+outward*.24f;
                    if (!smokeView.Contains(mouth+Vector3.up*4,10)) continue;
                    // The column may clear the roof while the opening itself
                    // stays hidden. Never light or sound an unwitnessed source.
                    bool seen=field.ShowsBlast(mouth);
                    if (!seen && (age<2 || !field.ShowsBlast(mouth+Vector3.up*5))) continue;
                    float seed=Variation(b.Id*.137f,post);
                    var across=Vector3.Cross(Vector3.up,outward);
                    float gust=Landscape.Gust(tick*Skirmish.Step,mouth.x,mouth.z);
                    var wind=Wind*(.8f+.45f*gust);
                    // A headwind rolls along the facade before it clears the eaves.
                    var draft=wind-outward*Mathf.Min(0,Vector3.Dot(wind,outward));
                    float heat=fuel*Mathf.SmoothStep(0,1,age/.8f);
                    if (seen)
                    {
                        if (!heard) { Burning.Add(mouth); heard=true; }
                        float width=Mathf.Min(.82f,b.PortHalfWidth(post)+.13f);
                        WindowFlames(camera,mouth,outward,across,draft,right,up,width,age,heat,seed,pixel);
                    }

                    // Sample parcels by birth, so returning to the street or
                    // pausing the game never restarts the curl above the lintel.
                    // The first hot parcels reach the next storey before the
                    // slower, cooler smoke starts drifting across the street.
                    const float life=4;
                    float wallHeight=b.WallHeight;
                    int count=Particles+2;
                    float rimDetail=Mathf.InverseLerp(.08f,.05f,pixel);
                    float clock=age*count/life;
                    int newest=Mathf.FloorToInt(clock);
                    for (int j=0;j<count;j++)
                    {
                        int id=newest-j;
                        if (id<0) break;
                        float t=(clock-id)/count;
                        float n=Variation(seed,id&63);
                        float y=t*(12.5f+1.8f*n-3*t);
                        if (!seen && y<5) continue;
                        float curl=Mathf.Sin(6*n+t*8);
                        var drift=Vector3.Lerp(draft,wind,mouth.y+y-b.Foundation-wallHeight);
                        var at=mouth+Vector3.up*y+outward*Mathf.Min(.76f,y*.55f)+
                            drift*(t*t*life)+across*(curl*t*(1.1f+.71f*t));
                        float radius=.54f+t*(2.4f+1.05f*n);
                        float alpha=fuel*(1-t*t)*Mathf.SmoothStep(0,1,(y-.8f)/2.12f)*
                            Mathf.SmoothStep(0,1,(age-life*t+.2f)/.72f);
                        if (alpha<=0) continue;
                        float glow=heat*Mathf.Max(0,1-3.1f*t);
                        var low=new Color(.032f+.62f*glow,.026f+.13f*glow,.023f+.014f*glow,alpha);
                        var high=new Color(.094f+.14f*t,.086f+.14f*t,.081f+.14f*t,alpha*.84f);
                        Volume(at,radius,low,high,id+post,life*t,impact:true);
                        if (Particles<8 || (id&1)!=0 || rimDetail<=0) continue;
                        // Roll a smaller fold off the lit edge of the column.
                        var rim=at+(across*curl+Vector3.up*.42f+outward*.25f)*(.91f*radius);
                        high.a*=.57f*rimDetail;
                        Volume(rim,radius*(.42f+.21f*n),high,high,id+post+7,life*t,impact:true);
                    }
                }
            }
        }

        void WindowFlames(Camera camera,Vector3 mouth,Vector3 outward,Vector3 across,Vector3 draft,
            Vector3 right,Vector3 up,float width,float age,float heat,float seed,float pixel)
        {
            float phase=age*10+seed*37;
            float pulse=.91f+.12f*Mathf.Sin(phase)+.07f*Mathf.Sin(phase*2.4f);
            var throat=mouth+outward*.18f+Vector3.up*.28f;
            Illuminate(camera,throat,16*heat*pulse);
            Incandescent(mouth,across*width,Vector3.up*.79f,.79f*pulse,heat);
            // Root each tongue in the opening. A separate outward jet
            // projects as a flat streak when viewed from above the sill.
            float reach=heat*(1+.12f*Mathf.Sin(age*4+seed*9));
            int detail=Detail(smokeView.Height);
            int streams=2+detail/3;
            for (int j=0;j<streams;j++)
            {
                float n=Variation(seed,j);
                float clock=age*(.86f+.52f*n)+seed+j*.37f;
                float fold=Mathf.Sin(phase*(.45f+.21f*n)+j*2.4f);
                float lane=j==0 ? 0 : (j%2==0 ? 1 : -1)*(.22f+.4f*n);
                var foot=mouth+across*(width*lane)-outward*.1f-Vector3.up*(.31f+.09f*n);
                float height=(j==0 ? 3.1f : 1.55f+1.23f*n)+.42f*fold;
                var rise=Vector3.up*height+across*(.37f*fold+.23f*lane)+draft*(.19f*height);
                var tip=foot+reach*(rise+outward*(j==0 ? .73f : .25f+.45f*n));
                float size=width*Mathf.Min(1-Mathf.Abs(lane),j==0 ? .98f : .46f+.31f*n);
                // Keep the core against the sash. Turn the edges across the
                // rising flow so the whole fire never goes edge-on at once.
                var edge=j==0 ? across*size : SprayEdge(tip-foot,smokeForward,size);
                Flame(foot,tip,edge,j==0 ? .77f : .62f+.09f*n,heat*.9f,clock);
            }
            Cinders(throat,outward,across,draft,right,up,age,seed,heat,1,detail,pixel);
        }
    }
}
