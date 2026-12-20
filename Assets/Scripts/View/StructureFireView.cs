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
                        var at=mouth+Vector3.up*y+outward*Mathf.Min(1.12f,y*.95f)+
                            drift*(t*t*life)+across*(curl*t*(1.1f+.71f*t));
                        float radius=.54f+t*(2.4f+1.05f*n);
                        float alpha=fuel*(1-t*t)*Mathf.SmoothStep(0,1,(y-.8f)/2.12f)*
                            Mathf.SmoothStep(0,1,(age-life*t+.2f)/.72f);
                        if (alpha<=0) continue;
                        float glow=heat*Mathf.Max(0,1-2.71f*t);
                        var low=new Color(.032f+.91f*glow,.026f+.16f*glow,.023f+.014f*glow,alpha);
                        var high=new Color(.094f+.14f*t,.086f+.14f*t,.081f+.14f*t,alpha*.84f);
                        Volume(at,radius,low,high,id+post,life*t,impact:true);
                        if (Particles<8 || (id&1)!=0 || pixel>.07f) continue;
                        // Roll a smaller fold off the lit edge of the column.
                        var rim=at+(across*curl+Vector3.up*.42f+outward*.25f)*(.91f*radius);
                        high.a*=.72f;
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
            var throat=mouth+outward*.32f+Vector3.up*.35f;
            Illuminate(camera,throat,24*heat*pulse);
            // Keep the hottest sheet inside the reveal so a side view
            // still sees the frame and the flame escaping over the sill.
            var sill=mouth-outward*.16f-Vector3.up*.52f;
            Flame(sill,sill+Vector3.up*1.63f,across*(width*1.18f),.98f,heat,age*.82f+seed);
            Incandescent(mouth,across*(width*1.08f),Vector3.up*.82f,.89f*pulse,heat);
            // Hot gases jet out under the lintel, then turn upward along
            // the facade. The glowing room stays fixed behind that bend.
            float reach=heat*(1+.16f*Mathf.Sin(age*4+seed*9));
            int detail=Detail(smokeView.Height);
            int streams=2+detail/3;
            for (int j=0;j<streams;j++)
            {
                float n=Variation(seed,j);
                float clock=age*(.76f+.52f*n)+seed+j*.37f;
                float fold=Mathf.Sin(phase*(.45f+.21f*n)+j*2.4f);
                float lane=j==0 ? 0 : (j%2==0 ? 1 : -1)*(.28f+.51f*n);
                var lip=mouth+across*(width*lane)+Vector3.up*(.11f+.19f*n);
                var bend=lip+reach*(outward*(.73f+.49f*n)+Vector3.up*(.3f+.22f*n));
                float height=j==0 ? 3.21f : 1.75f+1.18f*n;
                var tip=bend+reach*(Vector3.up*(height+.48f*fold)+across*(.41f*fold+.3f*lane)+
                    draft*(.24f*height)+outward*(.38f-.61f*n));
                float size=width*(j==0 ? 1.36f : .69f+.34f*n);
                if (j<3) Flame(lip-Vector3.up*.3f,bend+Vector3.up*.74f,right*size,.99f,heat,clock);
                Flame(bend-Vector3.up*.32f,tip,right*size,j==0 ? .92f : .76f+.12f*n,
                    heat*(j==0 ? .98f : .81f),clock+.27f);
            }
            Cinders(throat,outward,across,draft,right,up,age,seed,heat,1,detail,pixel);
        }
    }
}
