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
                bool heard=false;
                foreach (var (post,start) in fire.Vents)
                {
                    float age=(tick-start)*Skirmish.Step;
                    var outward=b.Facing(post).World(0);
                    var mouth=StructureFire.Mouth(b,post)+outward*.24f;
                    if (age<=0 || !smokeView.Contains(mouth+Vector3.up*4,10)) continue;
                    // The column may clear the roof while the opening itself
                    // stays hidden. Never light or sound an unwitnessed source.
                    bool seen=field.ShowsBlast(mouth);
                    if (!seen && (age<2 || !field.ShowsBlast(mouth+Vector3.up*5))) continue;
                    float seed=Variation(b.Id*.137f,post);
                    float fuel=Mathf.SmoothStep(0,1,fire.Fuel*Skirmish.Step/6);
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
                    int count=Particles+2;
                    float clock=age*count/life;
                    int newest=Mathf.FloorToInt(clock);
                    for (int j=0;j<count;j++)
                    {
                        int id=newest-j;
                        if (id<0) break;
                        float t=(clock-id)/count;
                        float n=Variation(seed,id&63);
                        float y=t*(11+1.8f*n-2*t);
                        if (!seen && y<5) continue;
                        float curl=Mathf.Sin(6*n+t*8);
                        var drift=Vector3.Lerp(draft,wind,Mathf.Clamp01(mouth.y+y-b.Foundation-b.WallHeight));
                        var at=mouth+Vector3.up*y+outward*Mathf.Min(1.06f,y*.9f)+drift*(t*t*life)+across*(curl*t);
                        float radius=.52f+t*(2.16f+1.05f*n);
                        float alpha=fuel*(1-t*t)*Mathf.SmoothStep(0,1,(y-.48f)/1.58f)*
                            Mathf.SmoothStep(0,1,(age-life*t+.2f)/.72f);
                        if (alpha<=0) continue;
                        float glow=heat*Mathf.Max(0,1-3.3f*t);
                        var low=new Color(.04f+.66f*glow,.032f+.12f*glow,.029f,alpha);
                        var high=new Color(.14f+.13f*t,.13f+.13f*t,.12f+.13f*t,alpha*.77f);
                        Volume(at,radius,low,high,id+post,life*t,impact:true);
                        if (Particles<8 || (id&1)!=0 || pixel>.07f) continue;
                        // Roll a smaller fold off the lit edge of the column.
                        var rim=at+(across*curl+Vector3.up*.42f+outward*.25f)*(.76f*radius);
                        high.a*=.58f;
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
            Illuminate(camera,throat,18*heat*pulse);
            Incandescent(mouth,across*width,Vector3.up*.71f,.75f*pulse,heat);
            // Hot gases jet out under the lintel, then turn upward along
            // the facade. The glowing room stays fixed behind that bend.
            float reach=heat*(.9f+.22f*Mathf.Sin(age*4+seed*9));
            int detail=Detail(camera.orthographicSize);
            for (int j=0;j<detail*3/4;j++)
            {
                float n=Variation(seed,j);
                float t=Mathf.Repeat(age*(.94f+.7f*n)+seed+j*.37f,1);
                float fold=Mathf.Sin(phase*.58f+4*t+j*2.4f);
                var foot=mouth+across*(width*(n-.5f)*1.35f+.12f*fold)+
                    (outward*(.17f+.8f*t*(2-t))+Vector3.up*(1.95f*t*t)+draft*(.56f*t*t))*reach;
                var tongue=(Vector3.up*(1.38f+1.24f*n)+outward*(.61f-.75f*t)+
                    across*(.34f*fold)+draft*(.15f+.34f*t))*reach;
                float size=width*(.6f+.36f*n)*(1-.54f*t);
                float alpha=heat*Mathf.Clamp01(t*9)*(1-t*t);
                var hot=new Color(4.1f-1.8f*t,1.31f*(1-t)*(1-t)+.13f,.052f,alpha);
                var cool=new Color(1.64f,.082f,.012f,alpha*.38f);
                Vapour(foot-up*(size*.62f),right*size,foot+tongue,right*(size*.21f),hot,cool);
                if ((j&1)==0)
                    Incandescent(foot+tongue*.27f,right*size,tongue*.46f,.86f-.32f*t,alpha);
            }

            if (pixel>.055f) return;
            // Cinders outlive the flame that shed them. Sample a separate
            // flight clock so they can drift free of each flickering tongue.
            for (int j=0;j<detail;j++)
            {
                float n=Variation(seed,j+17);
                float clock=age*(.58f+.47f*n);
                float t=Mathf.Repeat(clock+seed+j*.618f,1);
                if (t>clock) continue;
                float angle=j*2.4f+seed*9+t*5;
                var eddy=across*Mathf.Sin(angle)+outward*Mathf.Cos(angle);
                var lift=Vector3.up*(2.7f+2.4f*n)+outward*(1.3f-t)+draft*(1.7f*t);
                var head=throat+lift*t+eddy*(.35f+.58f*t);
                float alpha=heat*Mathf.Clamp01(t*7)*(1-t*t);
                float size=Mathf.Max(pixel*.62f,.011f+.011f*n);
                var glow=new Color(4.2f-1.6f*t,1.21f-.99f*t,.11f,alpha);
                Streak(head-(lift+eddy)*.031f,head,smokeForward,size,Color.clear,glow);
                glow.a*=.31f;
                FlashPuff(head,right*(size*3.7f),up*(size*3.7f),glow);
            }
        }
    }
}
