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
                    float phase=age*11+seed*37;
                    float heat=fuel*Mathf.SmoothStep(0,1,age/2);
                    if (seen)
                    {
                        if (!heard) { Burning.Add(mouth); heard=true; }
                        float pulse=.87f+.12f*Mathf.Sin(phase)+.08f*Mathf.Sin(phase*2.4f);
                        float width=Mathf.Min(.82f,b.PortHalfWidth(post)+.13f);
                        Illuminate(camera,mouth+outward*.37f,16*heat*pulse);
                        Incandescent(mouth,across*width,Vector3.up*.72f,.7f*pulse,heat);
                        for (int j=0;j<Detail(camera.orthographicSize)/2;j++)
                        {
                            float n=Variation(seed,j);
                            float t=Mathf.Repeat(age*(1.1f+n)+seed+j*.37f,1);
                            float fold=Mathf.Sin(phase*.52f+5*t+j*2.4f);
                            var lift=Vector3.up*(1.2f+n)+outward*(1-t)*.8f+draft*t*.53f;
                            var foot=mouth+across*(width*(n-.5f)+.13f*fold)+lift*(t*t*heat);
                            float size=width*heat*(.78f-.38f*t);
                            float alpha=heat*(1-t*t)*Mathf.Clamp01(9*t);
                            var rise=(lift+across*(fold*.39f)+up*.35f)*size;
                            Incandescent(foot+rise*.29f,right*size,rise,.79f-.36f*t,alpha);
                            if (pixel>.055f) continue;
                            var ember=foot+lift*(1.6f*t)+draft*(t*t)+across*(.32f*fold);
                            Streak(ember-lift*.05f,ember,Vector3.Cross(right,up),.012f,Color.clear,
                                new Color(3.6f,.71f-.5f*t,.04f,alpha));
                        }
                    }

                    // Sample parcels by birth, so returning to the street or
                    // pausing the game never restarts the curl above the lintel.
                    float clock=age*Particles/5;
                    for (int j=0;j<Particles;j++)
                    {
                        int id=Mathf.FloorToInt(clock)-j;
                        if (id<0) break;
                        float t=(clock-id)/Particles;
                        float n=Variation(seed,id&63);
                        float y=t*(8+2*n);
                        if (!seen && y<5) continue;
                        float curl=Mathf.Sin(6*n+t*8);
                        var drift=Vector3.Lerp(draft,wind,Mathf.Clamp01(mouth.y+y-b.Foundation-b.WallHeight));
                        var at=mouth+Vector3.up*y+outward*Mathf.Min(1,y*.68f)+drift*(t*t*5)+across*(curl*t);
                        float alpha=fuel*(1-t*t)*Mathf.Clamp01(t*10)*Mathf.SmoothStep(0,1,(age-5*t)/2);
                        float glow=heat*Mathf.Max(0,1-4*t);
                        var low=new Color(.054f+.67f*glow,.044f+.12f*glow,.035f,alpha);
                        var high=new Color(.19f+.1f*t,.17f+.1f*t,.15f+.1f*t,alpha*.8f);
                        Volume(at,.43f+t*(2.3f+n),low,high,id+post,5*t,impact:true);
                    }
                }
            }
        }
    }
}
