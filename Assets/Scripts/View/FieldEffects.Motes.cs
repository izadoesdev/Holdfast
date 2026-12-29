using UnityEngine;

namespace Siltline
{
    // Everything that flies loose: puffs, clods, chips, sparks and drops, with the clouds that are one film each. They
    // share one pool, which draws them oldest first.
    public sealed partial class FieldEffects
    {
        internal Mote[] motes=new Mote[3072];
        internal int moteCount, moteLive;

        // A clump is earth or paving, a shard has a colour of its own, a splinter is long and thin.
        internal enum Kind : byte { Puff, Dust, Chip, Spark, Drop, Clump, Shard, Splinter, Burst, Haze, Settled, Trail, Mist }

        // Born is a game tick, so the field's effects pause and speed up with
        // the battle; the rest are seconds, metres and metres per second.
        internal struct Mote
        {
            public Vector3 At, Velocity;
            public Color Tint;
            public float Born, Life, Size, Grow, Fall, Drag, Land, Trail;
            public float Least; // a spark is drawn at least so many arc minutes wide
            public float Starts, Rate, Hang; // a film that starts here, runs so fast and slows down, and thins to a third in so many seconds
            public float Sinks; // so many seconds go by first in which it runs evenly up to there, while what raises the dust comes down
            public float Behind; // it is drawn before clouds that lie less than so many metres further back
            public float Swell; // a cloud that draws in air is 1.4 times as wide and half as thick after so many seconds (Mixes)
            public Vector3 Onward; // and by the time it is twice as wide it has come so far. For a piece of trail, the flight of the one before it
            public float Later, Rise, Apart; // mist: how it thins (DrawPuff), how many metres its warmth has lifted it when it is gone, and how far off its neighbours are if it throws their shadow too
            public Vector3 Carried; // the wind that blew there when it was let out, which a puff of mist keeps for the few seconds it lasts
            public Debris Bounce;
            public Descent Before;
            public Outflow Out;
            public bool Aloft; // it lies on a roof, not on the ground
            public Kind Kind;
            public bool Solid => Kind is Kind.Clump or Kind.Shard or Kind.Splinter;
            public float Length => Kind==Kind.Splinter ? 3*Size : Size;
            public byte Turn;
            public Film Film;
        }

        // Dust that the air under a rotor drives out along the ground. That air spreads over an ever wider ring, so it slows as
        // one over the distance, and it has spent itself after a few seconds. A house stops what comes up against it.
        internal readonly struct Outflow
        {
            const float Spent=4;
            readonly Vector2 way;
            readonly float from,push,reach;
            // From so many metres off the middle, pushed at so many metres a second times metres, no further out than reach.
            internal Outflow(Vector2 way,float from,float push,float reach) => (this.way,this.from,this.push,this.reach)=(way,from,push,reach);

            internal Vector2 Gone(float seconds) => push<=0 ? default : way*(Mathf.Min(reach,
                Mathf.Sqrt(from*from+2*push*Spent*(1-Mathf.Exp(-seconds/Spent))))-from);
        }

        // What a piece of a roof did before it left the eave, where its age is 0: it flew, and then slid. Going back from
        // the eave needs only the two speeds it can't tell by itself.
        internal readonly struct Descent
        {
            readonly Vector3 pull,fell;
            readonly float slid;
            public readonly float Time;
            public Descent(Vector3 pull,Vector3 fell,float slid,float flew) => (this.pull,this.fell,this.slid,Time)=(pull,fell,slid,slid+flew);

            public Vector3 Where(Vector3 eave,Vector3 leaves,float fall,float ago)
            {
                float slide=Mathf.Min(ago,slid), flight=ago-slide;
                return eave-leaves*slide+pull*(.5f*slide*slide)-fell*flight+Vector3.down*(.5f*fall*flight*flight);
            }
        }

        // A burst is one picture and a trail a few. Other discarded motes go to a spare that is never drawn.
        Mote spare;

        // For a film of the bare fall: neither dust nor smoke, only what is solid.
        internal bool Dustless;

        ref Mote Add(Kind kind,Vector3 at,Vector3 velocity,float born,float life,float size,Color tint)
        {
            if (Dustless && kind is Kind.Burst or Kind.Haze or Kind.Dust or Kind.Puff or Kind.Mist or Kind.Trail || kind!=Kind.Burst && kind!=Kind.Trail && Particles<12 && Noise()*12>=Particles)
            {
                spare=default;
                return ref spare;
            }
            if (moteCount==motes.Length) System.Array.Resize(ref motes,moteCount*2);
            ref var m=ref motes[moteCount++];
            m=default;
            m.Kind=kind; m.At=at; m.Velocity=velocity; m.Born=born; m.Life=life; m.Size=size; m.Tint=tint;
            m.Land=float.MaxValue;
            m.Turn=(byte)(Noise()*PuffCount);
            return ref m;
        }

        // Smoke or dust that slows as it spreads and drifts with the wind.
        void Cloud(Vector3 at,Vector3 velocity,float born,float life,float size,float grow,float drag,Color tint)
        {
            ref var m=ref Add(Kind.Puff,at,velocity,born,life,size,tint);
            m.Grow=grow;
            m.Drag=drag;
        }

        const float ClodRadius=.56f;
        // Resolve only visible loose particles. The floor at the source is a
        // launch constraint, never a horizontal plane across the whole field.
        void Clod(Vector3 at,Vector3 velocity,float born,float floor,float size,Color tint,float rest=.35f,Kind kind=Kind.Chip)
        {
            ref var m=ref Add(kind,at,velocity,born,rest,size,tint);
            if (m.Life<=0) return;
            m.Fall=9.8f;
            LandClod(ref m,rest,floor);
        }

        void LandClod(ref Mote m,float rest,float floor=float.NegativeInfinity)
        {
            const float lifetime=8;
            Land(ref m,floor,m.Size*ClodRadius,lifetime);
            m.Life=Mathf.Min(lifetime,m.Land+rest);
        }

        // The grain of a spark is .3 mm wide by eye. A sphere this small and fast has a drag of about .7 (docs/FORMULAS.md).
        static readonly float SparkReach=Laws.GrainReach(.0003f,.7f);

        // A spark or fragment, drawn as the streak it leaves in `trail` seconds. The air stops it within a few metres.
        // The specks of a burst ride on its gas instead.
        void Ember(Vector3 at,Vector3 velocity,float born,float life,float floor,float trail,Color tint,bool blown=false,float least=0)
        {
            ref var m=ref Add(Kind.Spark,at,velocity,born,life,0,tint);
            m.Fall=9.8f; m.Trail=trail; m.Least=least;
            if (m.Life<=0) return;
            Land(ref m,floor,.008f,life,blown ? 0 : SparkReach);
        }

        void Land(ref Mote m,float floor,float radius,float limit,float reach=0)
        {
            m.At.y=Mathf.Max(m.At.y,floor+radius);
            m.Bounce=new Debris(map,impactSurface,m.At,m.Velocity,m.Fall,radius,limit,reach:reach);
            m.Land=m.Bounce.Stop;
        }

        // Once detached, a piece no longer follows the rocking body. Solve
        // both contacts once, retaining the same path over pauses and zooms.
        internal readonly struct TumblingPiece : IFlight
        {
            readonly Vector3 start,velocity;
            public readonly Debris Flight;
            public TumblingPiece(Battlefield field,LandingSurface surface,Vector3 at,Vector3 speed,float resilience,float lifetime=2,
                float radius=.037f)
            {
                start=at;
                velocity=speed;
                Flight=new Debris(field,surface,at,speed,9.8f,radius,lifetime,resilience);
            }
            public Vector3 At(float age) => Flight.Where(start,velocity,9.8f,age);
        }

        // Solve once at emission. Evaluating the two arcs at a game-clock age
        // takes no terrain queries and gives the same pose after a skipped frame.
        internal readonly struct Debris
        {
            public readonly float Hit,Stop;
            public readonly Vector3 Normal,Contact;
            readonly Vector3 rebound,rest;
            readonly float reach; // how far the air lets it fly (Laws.GrainReach), 0 for what is too heavy to care

            // It comes down on something that isn't ground, and stays there.
            public Debris(Vector3 contact,Vector3 normal,float hit)
            {
                Hit=Stop=hit;
                Normal=normal;
                Contact=rest=contact;
                rebound=Vector3.zero;
                reach=0;
            }

            public Debris(Battlefield field,LandingSurface surface,Vector3 at,Vector3 velocity,
                float fall,float radius,float limit,float resilience=1,float reach=0)
            {
                this.reach=reach;
                // An arc that outlives the piece has no new surface to align to.
                Normal=Vector3.up;
                Hit=Landing(field,surface,at,velocity,fall,radius,limit,reach,out Contact,ref Normal);
                Stop=Hit;
                rest=Contact;
                rebound=Vector3.zero;
                if (Hit>=limit) return;

                // Lose the normal impulse to compression, and part of the
                // tangent to friction. Hard decking skips, loose soil sticks.
                var spot=Contact.Ground();
                bool hard=field.Bridge(spot) || field.OnRoad(spot);
                float elasticity=resilience*(hard ? .36f : .21f);
                velocity=Slowed(velocity,fall,Hit,reach);
                float incoming=-Vector3.Dot(velocity,Normal);
                if (incoming*elasticity<.235f) return;
                var tangent=velocity+Normal*incoming;
                float loss=(hard ? .19f : .41f)*incoming;
                rebound=Normal*(incoming*elasticity)+Vector3.MoveTowards(tangent,Vector3.zero,loss);
                Stop=Hit+Landing(field,surface,Contact,rebound,fall,radius,limit-Hit,reach,out rest,ref Normal);
            }

            public Vector3 Where(Vector3 at,Vector3 velocity,float fall,float age)
            {
                if (age>=Stop) return rest;
                return age<Hit ? Arc(at,velocity,fall,age,reach) : Arc(Contact,rebound,fall,age-Hit,reach);
            }

            internal bool Settled(float age,out Vector3 point)
            {
                point=rest;
                return age>=Stop;
            }

            internal bool GroundMoved(Battlefield field,LandingSurface surface,float radius)
            {
                var spot=rest.Ground();
                if (!field.NearExcavation(spot,1)) return false;
                surface.SampleImpact(field,spot,field.CutWeight(spot));
                float height=surface.Support(rest,radius,out var normal);
                return Mathf.Abs(height-rest.y)>.002f || Vector3.Dot(normal,Normal)<.999f;
            }

            // Use the last arc. A vertical drop can skip downhill after contact.
            internal Quaternion RestingFrame(Vector3 velocity,float fall)
            {
                bool bounced=Stop>Hit;
                if (bounced) velocity=rebound;
                velocity.y-=fall*(bounced ? Stop-Hit : Stop);
                var side=Vector3.Cross(velocity,Normal);
                if (side.sqrMagnitude<.0001f)
                    side=Vector3.Cross(Mathf.Abs(Normal.x)<.9f ? Vector3.right : Vector3.forward,Normal);
                return Quaternion.LookRotation(-Normal,side);
            }

            // The throw and the fall are slowed each on its own. For sparks that is right to 35 cm on average.
            static Vector3 Arc(Vector3 at,Vector3 velocity,float fall,float t,float reach)
            {
                var p=at+(reach>0 ? velocity.normalized*Laws.Coasted(velocity.magnitude,t,reach) : velocity*t);
                p.y-=reach>0 ? Laws.Fallen(fall,t,reach) : .5f*fall*t*t;
                return p;
            }

            static Vector3 Slowed(Vector3 velocity,float fall,float t,float reach)
            {
                if (reach>0) velocity/=1+velocity.magnitude*t/reach;
                velocity.y-=reach>0 ? Laws.FallSpeed(fall,t,reach) : fall*t;
                return velocity;
            }

            static float Landing(Battlefield field,LandingSurface surface,Vector3 at,Vector3 velocity,
                float fall,float radius,float limit,float reach,out Vector3 point,ref Vector3 normal)
            {
                // Sweep horizontally in less than a terrain cell. Sample the
                // costly triangle patch only near contact, including when a
                // rising particle encounters an uphill bank before its apex.
                float step=.29f/Mathf.Max(.7f,velocity.Ground().magnitude);
                for (float lo=0;lo<limit;lo+=step)
                {
                    float hi=Mathf.Min(limit,lo+step);
                    point=Arc(at,velocity,fall,hi,reach);
                    var p=point.Ground();
                    float cut=field.CutWeight(p);
                    if (point.y>Mathf.Max(0,field.Natural(p)+Battlefield.Deformation(cut))+.28f+radius) continue;
                    surface.SampleImpact(field,p,cut);
                    if (point.y>surface.Support(point,radius,out _)) continue;
                    // The interval is at most 29 cm and lies in this patch.
                    for (int i=0;i<8;i++)
                    {
                        float mid=.5f*(lo+hi);
                        point=Arc(at,velocity,fall,mid,reach);
                        if (point.y>surface.Support(point,radius,out _)) lo=mid;
                        else hi=mid;
                    }
                    point=Arc(at,velocity,fall,hi,reach);
                    point.y=surface.Support(point,radius,out normal);
                    return hi;
                }
                point=Vector3.zero;
                return float.PositiveInfinity;
            }
        }

        void Motes(FieldView field,float tick,bool dug)
        {
            // Compact in emission order after resolving landings, including skipped frames.
            moteLive=0;
            Frame.Each((e:this,field,tick,dug),moteCount,static (x,i) =>
            {
                var (e,field,tick,dug)=x;
                ref var m=ref e.motes[i];
                if (m.Life<=0) return;
                float age=(tick-m.Born)*Skirmish.Step;
                // A cut during flight can remove the predicted landing surface.
                if (dug && m.Solid && !m.Aloft && m.Land<=m.Life && m.Bounce.GroundMoved(e.map,e.impactSurface,m.Size*ClodRadius))
                    e.LandClod(ref m,m.Life-m.Land);
                // It stays where it stops, even if that moment was skipped.
                if (m.Solid && !m.Aloft && m.Bounce.Settled(age,out var rest))
                {
                    e.Strew(m,rest);
                    m.Kind=Kind.Settled;
                    m.Life=Mathf.Min(m.Life,m.Bounce.Hit+ContactDustLife);
                }
                if (m.Kind==Kind.Drop && age>=m.Land)
                {
                    e.Stain(m.Bounce.Contact.Ground(),m.Velocity.Ground().normalized,m.Size*4,.87f);
                    return;
                }
                if (age>=m.Life) return;
                if (i!=e.moteLive) e.motes[e.moteLive]=m;
                ++e.moteLive;
                if (age<-m.Before.Time || !field.InPicture(m.At)) return;
                switch (m.Kind)
                {
                    case Kind.Burst: e.DrawBurst(m,age); break;
                    case Kind.Haze: e.DrawHaze(m,age); break;
                    case Kind.Trail: e.DrawTrail(m,age); break;
                    case Kind.Dust: case Kind.Puff: case Kind.Mist: e.DrawPuff(m,age); break;
                    case Kind.Drop: e.DrawDrop(m,age); break;
                    case Kind.Spark: e.DrawSpark(m,age); break;
                    default: e.DrawPiece(m,age); break;
                }
            });
            moteCount=moteLive;
        }

        static Vector3 Where(in Mote m,float age)
        {
            if (age<0) return m.Before.Where(m.At,m.Velocity,m.Fall,-age);
            if (m.Fall>0) return m.Bounce.Where(m.At,m.Velocity,m.Fall,age);
            float t=Mathf.Min(age,m.Land);
            float travel=m.Drag>0 ? (1-Mathf.Exp(-m.Drag*t))/m.Drag : t;
            var p=m.At+m.Velocity*travel;
            // Drag eases the initial velocity toward the wind. A new parcel
            // leaves at its source velocity instead of acquiring wind twice.
            if (m.Kind is Kind.Puff or Kind.Dust or Kind.Mist) p+=(m.Kind==Kind.Mist ? m.Carried : Wind)*(t-travel);
            if (m.Rise>0) p.y+=m.Rise*Mathf.Pow(t/m.Life,2f/3); // Laws.SmokeRise
            return p;
        }

        // Loose pieces and puffs stay a pixel or so across however far out the view is.
        float Speck => pixel*1.3f;

        void DrawPuff(in Mote m,float age)
        {
            float k=age/m.Life;
            var p=Where(m,age);
            var c=m.Tint;
            // Keep physical spread at play zoom. Only unresolved
            // grains need a minimum screen footprint.
            float size=Mathf.Max(Speck,m.Size+m.Grow*age);
            c.a=Mathf.Clamp01(age*14)*(1-k)*(m.Kind==Kind.Mist ? c.a+m.Later*k : c.a*(1-.4f*k));
            if (c.a<HalfAlphaStep) return;
            // White mist over white snow shows by its shadow more than by itself.
            if (m.Apart>0) Shade(p,size,c.a,m.Apart);
            if (m.Kind==Kind.Dust)
            {
                var spread=smokeRight*(size*1.44f);
                var height=smokeUp*(size*(.37f+.36f*k));
                if (smokeView.Contains(p,spread,height))
                    Vapour(p-height,spread,p+height,spread,c,c,phase:-FlashDepth(height,height,minRadius));
            }
            else Volume(p,size,c,c,m.Turn,age);
        }

        void DrawDrop(in Mote m,float age)
        {
            var p=Where(m,age);
            var c=m.Tint;
            var tail=Where(m,Mathf.Max(0,age-.033f));
            float width=Mathf.Max(m.Size*.57f,pixel*.46f);
            Streak(tail,p,smokeForward,width,new Color(c.r,c.g,c.b,.35f),c);
        }

        void DrawPiece(in Mote m,float age)
        {
            // At birth every clump coincides inside the core.
            float flown=age+m.Before.Time;
            if (flown==0 && m.Solid) return;
            var p=Where(m,age);
            var c=m.Tint;
            float speck=Speck, s=Mathf.Max(m.Size,speck);
            if (m.Kind!=Kind.Chip && m.Size>Mathf.Max(.1f,speck))
                ContactDust(m.Bounce,age-m.Bounce.Hit,m.Size*4,m.Turn);
            if (m.Kind==Kind.Settled) return;
            if (age>m.Land) c.a*=1-(age-m.Land)/Mathf.Max(.01f,m.Life-m.Land);
            Vector3 u,w;
            if (age>=m.Land)
            {
                // At rest the chip lies along the slope and stays
                // put as the camera moves, instead of facing it.
                var turn=m.Bounce.RestingFrame(m.Velocity,m.Fall);
                u=turn*Vector3.right*s;
                w=turn*Vector3.up*(.7f*s);
                p.y-=.42f*m.Size;
            }
            else
            {
                // A short exposure follows the actual arc, including the bounce.
                var travel=Vector3.ProjectOnPlane(p-Where(m,Mathf.Max(-m.Before.Time,age-.0125f)),smokeForward);
                if (travel.sqrMagnitude>.00001f)
                {
                    var axis=travel.normalized*s;
                    u=axis+travel*.5f;
                    w=Vector3.Cross(smokeForward,axis)*.65f;
                    p-=travel*.5f;
                }
                else
                {
                    u=puffRight[m.Turn]*s;
                    w=puffUp[m.Turn]*(s*.7f);
                }
            }
            // Draw loose grit with the weather mesh so smoke can
            // soften its edges instead of solid diamonds on top.
            if (m.Kind==Kind.Chip) { Puff(p,u,w,c); return; }
            var spin=Turn(m.Turn+flown*(8+m.Turn));
            var across=u*spin.x+w*(1.32f*spin.y);
            if (m.Length>s) across+=across.normalized*(m.Length-s);
            var edge=ClodEdge(smokeForward,across,s,spin.x);
            var lit=c*(1+.57f*spin.x);
            lit.a=c.a;
            QueueBillow(new Billow { Center=p, Across=across, Rise=edge, Low=c, High=lit, Clump=true, Phase=spin.y });
            // A larger piece sheds a thin flake. Both follow
            // the same fall, with a little lateral separation
            // before the first contact. Only the solid lands.
            float until=Mathf.Min(m.Before.Time+m.Bounce.Hit,.68f);
            if (m.Kind!=Kind.Splinter && flown<until && m.Size>pixel*.75f)
            {
                var spread=turns[(m.Turn*7)&(TurnSteps-1)];
                var split=new Vector3(spread.x,.35f+.4f*spread.y,spread.y);
                float offset=flown*(1.45f+6*m.Size);
                var flake=c;
                flake.a*=Mathf.Min(1,(until-flown)*6);
                var sliver=(w*spin.x-u*spin.y)*.64f;
                QueueBillow(new Billow { Center=p+split*offset, Across=sliver,
                    Rise=Vector3.Cross(smokeForward,sliver)*.51f, Low=flake, High=flake, Clump=true });
            }
        }

        // A streak has no length at birth.
        void DrawSpark(in Mote m,float age)
        {
            if (age==0) return;
            float k=age/m.Life;
            var p=Where(m,age);
            var c=m.Tint;
            // The solid layer renders before every smoke parcel,
            // even those behind this fragment. Sort the swept
            // segment with the soil, using its own depth and age.
            float start=m.Fall>0 && age>=m.Bounce.Hit ? m.Bounce.Hit : 0;
            var half=(p-Where(m,Mathf.Max(start,age-m.Trail)))*.5f;
            var edge=Vector3.Cross(half,smokeForward);
            if (edge.sqrMagnitude<1e-10f) return;
            c.a*=1-k*k;
            var cold=c;
            cold.a*=.18f;
            // The tapered weather texture covers only the centre
            // of the quad at full strength.
            QueueBillow(new Billow { Center=p-half, Rise=half, Across=edge.normalized*(2.2f*Mathf.Max(pixel*.73f,Seen(.009f,m.Least))), Low=cold, High=c });
        }

        const float ContactDustLife=.36f;
        void ContactDust(in Debris path,float after,float scale,int seed)
        {
            if (after<0 || after>=ContactDustLife) return;
            float r=scale*(.21f+after*1.4f);
            var at=path.Contact.Ground();
            float kick=(map.Bridge(at) ? .12f : map.OnRoad(at) ? .32f : .46f)*(1-after/ContactDustLife);
            var dust=Soil(kick);
            Volume(path.Contact+Vector3.up*(r*.25f),r*.82f,dust,dust,seed,after);
        }

        // Tumbling soil has thickness even when its broad face turns edge-on.
        internal static Vector3 ClodEdge(Vector3 view,Vector3 across,float size,float turn) =>
            Vector3.Cross(view,across).normalized*(size*(.54f+.24f*Mathf.Abs(turn)));
    }
}
