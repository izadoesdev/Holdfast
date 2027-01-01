using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The light that fire, flashes and flares throw on the field.
    public sealed partial class FieldEffects
    {
        static readonly int Flashes=Shader.PropertyToID("_FieldFlashes"), FlownWays=Shader.PropertyToID("_FieldWays"), FieldLux=Shader.PropertyToID("_FieldLux"),
            FireLens=Shader.PropertyToID("_FireLens"), FireEye=Shader.PropertyToID("_FireEye");

        void Illuminate(Vector3 point,float candela,float radius,float limit=0,bool white=false) =>
            lamps.Add(point,candela,radius,limit,white);

        void Flame(Vector3 point,float radius,float strength) => lamps.Add(point,Laws.FlameCandela(radius,strength),radius);

        // A tracer crosses metres of street while one picture is taken, so its light lies along all of that way, in its own
        // colour. Smoke and dust get what the glowing head gives them.
        void Trace(Vector3 head,Vector3 along,float way,float speed,float radius,float candela,Color colour)
        {
            float seconds=Mathf.Max((lastTick-priorTick)*Skirmish.Step,1f/Set.Shutter), length=Mathf.Min(way,speed*seconds);
            if (length<=.01f) return;
            // An eye has taken up .4 of the colour, as of a flame's.
            var tint=Color.Lerp(colour/Mathf.Max(.001f,.2126f*colour.r+.7152f*colour.g+.0722f*colour.b),Color.white,.4f);
            lamps.Add(head,Laws.FlameCandela(radius,1),radius,candela,Mathf.Min(1,seconds/EyeSums),-length*along,candela/(speed*seconds),tint);
        }

        // Estimate the strongest light on level ground or smoke in view, weighted by the width of its pool.
        internal static float LightRank(float candela,float radius2,float height,float outside2,float span,float reach2)
        {
            float near=Mathf.Max(radius2,height*height+outside2), distance=Mathf.Sqrt(near);
            float facing=Mathf.Max(.25f,height/distance);
            return candela*facing/near*Mathf.Min(span,distance)*(1-Mathf.SmoothStep(0,1,2*outside2/reach2-1));
        }

        // Each light takes two rows in ReflectedSky. Collect while posing and drawing, then rank for this lens.
        sealed class Lamps
        {
            readonly Battlefield map;
            readonly float kept; // how much of a change in the light this land's picture keeps
            readonly Vector4[] flashes=new Vector4[2*6], ways=new Vector4[2*6];
            // `shines` is what ranks a light and sets how far it reaches. Over `way`, if it has any, it gives so many candela a metre.
            readonly List<(Vector3 point,float candela,float radius,float limit,bool white,float shines,Vector4 way,Color tint)> lights=new(16);
            readonly FireShade shade=new();
            bool litLastFrame;
            // How many times the light of the hour the lens has adapted to, as a logarithm.
            float adapted;

            internal Lamps(Battlefield map)
            {
                this.map=map;
                kept=Laws.Kept(map.Layout.Land.GroundShare);
            }

            internal void Add(Vector3 point,float candela,float radius,float limit=0,bool white=false)
            {
                if (candela>0 && radius>0) lights.Add((point,candela,radius,limit,white,candela,default,default));
            }

            // One that is gone with the picture reaches as far as an eye can tell, which adds it up with the dark after it (`sums`).
            internal void Add(Vector3 point,float candela,float radius,float shines,float sums,Vector3 way,float metre,Color tint) =>
                lights.Add((point,candela,radius,0,false,shines*sums,new(way.x,way.y,way.z,metre),tint));

            // How bright a lamp or its glow of so many cd/m² is drawn at this hour.
            internal float Drawn(float luminance) =>
                Laws.BesideGround(luminance,Mathf.Max(Laws.Moonlit.ground,Shader.GetGlobalFloat(FieldLux)),kept);

            // Whether any shines on the picture.
            internal bool Publish(in AirView view,FieldView field)
            {
                if (lights.Count==0 && !litLastFrame && adapted==0) return false;
                System.Array.Clear(flashes,0,flashes.Length);
                // Fade from one to half a percent of the light on the field. The hand flare has its own rule.
                float lux=Mathf.Max(Laws.Moonlit.ground,Shader.GetGlobalFloat(FieldLux)), threshold=.005f*lux;
                foreach (var (point,candela,radius,limit,white,shines,way,tint) in lights)
                {
                    float radius2=radius*radius, reach2=limit>0 ? limit : shines/threshold;
                    float outside2=view.OutsideSquared(point);
                    if (Mathf.Max(outside2,radius2)>=reach2) continue;
                    float rank=LightRank(shines,radius2,point.y-map.ViewedFloor(point.Ground()),outside2,2*view.Height,reach2);
                    if (rank<=Mathf.Abs(flashes[^1].w)) continue;
                    int index=flashes.Length-2;
                    while (index>0 && Mathf.Abs(flashes[index-1].w)<rank)
                    {
                        flashes[index]=flashes[index-2];
                        flashes[index+1]=flashes[index-1];
                        (ways[index],ways[index+1])=(ways[index-2],ways[index-1]);
                        index-=2;
                    }
                    flashes[index]=new(point.x,point.y,point.z,candela);
                    flashes[index+1]=new(radius2,reach2,1/reach2,white ? -rank : rank);
                    (ways[index],ways[index+1])=(way,tint);
                }
                lights.Clear();
                bool lit=flashes[0].w>0;
                float seen=lit ? Firelit(view,lux) : 0;
                if (lit) shade.Assign(field,flashes);
                if (lit || litLastFrame)
                {
                    Shader.SetGlobalVectorArray(Flashes,flashes);
                    Shader.SetGlobalVectorArray(FlownWays,ways);
                }
                litLastFrame=lit;
                // Rods take .4 seconds to follow (Durand and Dorsey), so a muzzle flash changes little. The eye does that with the battle paused too.
                adapted=Mathf.Lerp(seen,adapted,Mathf.Exp(-FilmTime.Step/.4f));
                if (Mathf.Abs(adapted-seen)<.001f) adapted=seen;
                Shader.SetGlobalFloat(FireLens,Laws.FireLens(lux,Mathf.Exp(adapted),kept));
                // By the same share the rods give way to the cones, and with them the blue of the night.
                Shader.SetGlobalFloat(FireEye,Laws.Rods(Laws.GivenBack*lux/Mathf.PI)*(1-Mathf.Exp(-adapted)));
                return lit;
            }

            // How many times the light of the hour flames put on the ground in the picture, as the mean of its logarithm over eight by
            // six places. That is what an eye adapts to: a small bright patch blinds it no more than a dark one.
            float Firelit(in AirView view,float lux)
            {
                float sum=0;
                int places=0;
                for (int i=0;i<48;i++)
                {
                    if (!view.Ground((i%8-3.5f)/4,(i/8-2.5f)/3,map,out var at)) continue;
                    float fire=0;
                    for (int j=0;j<flashes.Length && flashes[j].w>0;j+=2)
                    {
                        if (flashes[j+1].w<0) continue;
                        var way=(Vector3)flashes[j]-at;
                        float squared=Mathf.Max(way.sqrMagnitude,flashes[j+1].x);
                        if (squared<flashes[j+1].y) fire+=flashes[j].w*Mathf.Max(0,way.y)/(squared*Mathf.Sqrt(squared));
                    }
                    sum+=Mathf.Log(1+fire/lux);
                    places++;
                }
                return places>0 ? sum/places : 0;
            }

            internal void Dispose()
            {
                shade.Dispose();
                if (!litLastFrame) return;
                System.Array.Clear(flashes,0,flashes.Length);
                Shader.SetGlobalVectorArray(Flashes,flashes);
            }
        }
    }
}
