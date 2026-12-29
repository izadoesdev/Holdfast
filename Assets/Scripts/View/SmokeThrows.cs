using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal Vector3? SmokeHand(int key)
        {
            foreach (var f in performing)
            {
                if (f.Person.Key!=key || !f.Shown || f.ClipName!="Throw" || HeldContact(f)) continue;
                return f.Act.Palm(Takes.HandR);
            }
            return null;
        }
    }

    public sealed partial class FieldEffects
    {
        // Opposite banks interleave. The same tube leads or trails at both ends.
        internal static float TubeDelay(int tube) => tube==0 ? 0 : .05f*(Mathf.Abs(tube)-1);

        static bool TracksCanister(FieldView field,Skirmish game,in Grenade round) =>
            field is { RevealEnemies:true } || field is not { AirFeed:true } && round.Side==game.Viewer;

        internal static bool SeesCanister(FieldView field,Skirmish game,in Grenade round,Vector3 point) =>
            TracksCanister(field,game,round) || (field?.ShowsBlast(point) ?? game.SeenBlast(point,game.Viewer));

        const float LaunchPuff=.1f;

        // Leave the posed palm, then converge on the simulated arc before its apex.
        internal static Vector3 SmokePoint(in Grenade round,float tick,Vector3? hand)
        {
            GrenadePoint(round,tick,out var point);
            return hand is Vector3 palm ?
                point+(palm-round.From)*Mathf.SmoothStep(1,0,(tick-round.Release)/3) : point;
        }

        // A small round body: a belt across the middle, both ends tapering, shaded from one side to the other.
        void Canister(Vector3 at,Vector3 u,Vector3 v,float belt,float taper,Color dark,Color lit) =>
            Canister(at,u,v,belt,taper,dark,lit,dark,lit);

        void Canister(Vector3 at,Vector3 u,Vector3 v,float belt,float taper,Color dark,Color lit,Color beltDark,Color beltLit)
        {
            var middle=v*belt;
            Quad(at-u*taper-v,at-u-middle,at+u-middle,at+u*taper-v,dark,lit);
            Quad(at-u+middle,at-u*taper+v,at+u*taper+v,at+u+middle,dark,lit);
            Quad(at-u-middle,at-u+middle,at+u+middle,at+u-middle,beltDark,beltLit);
        }

        void DrawSmokeThrows(Camera camera,Skirmish game,float now,Vector3 right,Vector3 up,float pixel,FieldView field)
        {
            float size=Mathf.Clamp(pixel*32,1,6);
            float marker=Mathf.InverseLerp(.018f,.06f,pixel);
            foreach (var (_,round) in game.SmokeThrows)
            {
                bool tracked=TracksCanister(field,game,round), fired=round.SmokeTube!=0;
                float tick=now-TubeDelay(round.SmokeTube)/Skirmish.Step;
                var hand=tracked && tick<round.Release+5 ? field.SmokeHand(round.ThrowerKey) : null;
                if (game.Ticks<round.Release && !hand.HasValue || fired && tick<round.Release) continue;
                // Each tube coughs out its grenade, which bursts over the ground instead of landing.
                if (fired && SeesCanister(field,game,round,round.From))
                    PlayOnce(Film.Jet,round.From,LaunchPuff,(tick-round.Release)*Skirmish.Step,(round.SmokeTube&2)!=0,
                        PowderSmoke,1.5f,1,round.LaunchDirection);
                float lands=round.Lands;
                if (fired && tick>=lands) continue;
                Vector3 At(float moment)
                {
                    var at=SmokePoint(round,moment,hand);
                    if (fired) at.y+=ScreenBurst*ScreenSize*Mathf.Pow(Mathf.InverseLerp(round.Release,lands,moment),3);
                    return at;
                }
                var point=At(tick);
                if (!InView(camera,point) || !SeesCanister(field,game,round,point)) continue;

                // A white band tells smoke from a frag grenade.
                var (u,v)=GrenadeAxes(round,tick,right,up,.048f*size,.095f*size);
                var band=new Color(.91f,.96f,1);
                if (tracked && tick>round.Release && tick<lands)
                {
                    var tail=At(tick-Mathf.Min(1.45f,.42f*size));
                    var glint=band;
                    glint.a=.56f;
                    Streak(tail,point,smokeForward,.017f*size,Color.clear,glint);
                }
                Canister(point,u,v,Mathf.Lerp(.18f,.42f,marker),.64f,new Color(.04f,.05f,.04f),new Color(.24f,.28f,.22f),
                    Color.Lerp(new Color(.35f,.39f,.39f),band,marker),band);

                // One thrown by hand lies there and vents. Its first jet bends into the wind as it settles.
                float age=(tick-lands)*Skirmish.Step;
                if (age<=0) continue;
                float jet=1-Mathf.SmoothStep(0,1,age/.5f);
                var rise=(Vector3.up+Wind*(.7f*age))*age;
                Vapour(point,right*.04f,point+rise,right*(.04f+age*.37f),
                    new Color(.7f,.71f,.68f,.8f*jet),new Color(.76f,.76f,.74f,0),
                    phase:-FlashDepth(right*.04f,rise,minRadius)*.35f);
            }
        }
    }
}
