using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // What being overrun does to a site. It stays standing: the generator stops, and with it lamps, stove and radio, and
    // the stores get thrown about. All of it follows Site.Capture, so a claim that is broken off or won back runs the
    // same steps backwards and ends with the picture it began with. Only hits break something (Site.Broken).
    public sealed partial class FieldView
    {
        // Set with Scenery on a site without current. Glazing.shader leaves its lamp heads dark.
        const uint Dead=1u<<29;

        // One site as this viewer last saw it.
        sealed partial class SiteLook
        {
            public float Claim=-1, Time;
            public bool Broken, Dark;
            public int Looked=-1;
            public SpilledStores Spill;
            // The service bay of a helipad, what bombs left of it, and the crew's work on a new one.
            public Transform Bay, Ruin;
            public CourseMesh Mending;
            public float Fell;
            // What hit a camp, the heaviest first, and what lies there since (WorkScars.cs).
            public readonly List<Structure.WallHit> Hits=new();
            public readonly Scars Scars=new();
            public Transform Body;
            public bool Lost;
            public int Struck;
            public float Left=1, Floor;
            public uint Soot, Cloth;
        }

        readonly Dictionary<Site,SiteLook> looks=new();
        readonly DeckWear decks=new();
        readonly List<MeshRenderer> siteParts=new();

        void DrawSite(Force f,List<Transform> bodies,int i)
        {
            var site=f.Sites[i];
            // The ring is already a complete structure with its own mast.
            // Only a converted house needs a service sign at its doorway.
            if (site.Plan.Ring)
            {
                if (site.Host is { Cleared:false } ring && ring.Id<buildings.Count && ring.Service==site)
                    buildings[ring.Id].Station?.Show(StationState(site,game.Viewer));
                return;
            }
            bool shown=ShowsSite(site);
            var yard=site.MainYard ? yards[MatchRules.IndexOf(f.Side)] : null;
            if (yard!=null) (yard.Shown,yard.Held)=(shown,shown);
            if (!shown)
            {
                if (!bodies[i]) return;
                SiteChanged(site);
                looks[site].Spill?.Dispose();
                looks[site].Scars.Dispose();
                looks.Remove(site);
                Object.Destroy(bodies[i].gameObject);
                bodies[i]=null;
                return;
            }
            bool first=!bodies[i] || contactViewer!=game.Viewer;
            if (!site.MainYard && first) CampWork(site.Plan,site.Position,site.Yaw);
            if (!bodies[i])
            {
                var look=new SiteLook();
                looks[site]=look;
                if (site.Host!=null)
                {
                    var at=Footprint.ToWorld(new Vector2(0,-.72f),site.Host.Doorway,site.Yaw);
                    bodies[i]=Finished(site.Plan.Model+"Sign",at,site.Yaw,PaintSide(f.Side));
                }
                else bodies[i]=Finished(site.Plan.Model,site.Position,site.Yaw,PaintSide(f.Side));
                if (site.Plan.Pad) look.Bay=PlaceBay(site,f,bodies[i]);
                SiteChanged(site,bodies[i]);
            }
            Overrun(site,f,i,bodies[i],first);
            if (yard!=null) yard.Held=!looks[site].Dark;
        }

        Transform PlaceBay(Site site,Force force,Transform deck)
        {
            var plan=Blueprint.PadBay;
            var body=Finished(plan.Model,Landing.Bay(site.Position,site.Yaw),site.Yaw,PaintSide(force.Side));
            var sock=body.Find(plan.Model+"_Sock");
            if (sock) sock.rotation=Quaternion.LookRotation(Landscape.Breeze);
            body.SetParent(deck,true);
            return body;
        }

        void Overrun(Site site,Force f,int i,Transform body,bool first)
        {
            var look=looks[site];
            float now=game.Ticks+tickFraction, dt=first ? -1 : (now-look.Time)*Skirmish.Step;
            look.Time=now;
            // An army keeps the last picture of a site it can't see. One look a second, as often as the count moves.
            bool seen=f==game.Own || RevealEnemies || game.Relative(f.Side)>0;
            if (!seen && (first || look.Looked!=game.Ticks/Production.TicksPerSecond))
            {
                look.Looked=game.Ticks/Production.TicksPerSecond;
                seen=(first || look.Claim!=site.Capture || look.Broken!=site.Broken || look.Struck!=site.Struck || site.Plan.Pad) && game.Watched(site,game.Viewer);
            }
            if (seen) (look.Claim,look.Broken)=(site.Capture,site.Broken);
            else if (first)
            {
                bool taken=RivalSiteTaken(f,i);
                (look.Claim,look.Broken)=(taken ? 1 : 0,taken && site.Broken);
            }

            bool dark=!Site.Runs(look.Claim);
            if (site.Plan.Pad) DrawBay(site,f,look,body,seen || first,dt);
            if (dark!=look.Dark)
            {
                look.Dark=dark;
                body.GetComponentsInChildren(true,siteParts);
                foreach (var part in siteParts)
                {
                    uint paint=part.GetShaderUserValue();
                    if ((paint&Scenery)!=0 && part.sharedMaterial!=Trenches.Earth)
                        part.SetShaderUserValue(dark ? paint|Dead : paint&~Dead);
                }
                stovesChanged=true;
                if (HasLamp(site)) lampsChanged=true;
            }
            if (site.Host!=null) return;
            if (!site.Plan.Pad) DrawHits(site,f,look,body,seen);
            if (look.Spill==null && look.Claim>=SpilledStores.First)
            {
                var plan=site.Plan.Pad ? Blueprint.PadBay : site.Plan;
                look.Spill=new SpilledStores(game.Map,plan,f.Faction,site.Plan.Pad ? game.Map.ReportedBay(site,false) :
                    game.Map.ServiceCover(site,f.Faction),look.Bay ? look.Bay : body);
            }
            // Where bombs have been, their own debris lies.
            look.Spill?.Show(look.Broken ? 0 : look.Claim,look.Broken ? -1 : dt,kit);
        }

        // Bombs bring the bay down. The crew that holds the pad again clears the wreck and puts up a new one, and mends the
        // mat, in the time it takes to win the site back.
        void DrawBay(Site site,Force f,SiteLook look,Transform deck,bool seen,float dt)
        {
            float left=look.Broken ? look.Claim : 1;
            if (seen) decks.Draw(site,deck,look.Bay.position.y-deck.position.y,left);
            if (look.Broken && !look.Ruin)
            {
                look.Ruin=Wreck(Blueprint.PadBay.Model,f.Faction,look.Bay.position,site.Yaw);
                look.Ruin.SetParent(deck,true);
                look.Fell=dt<0 ? float.NegativeInfinity : look.Time;
                look.Bay.GetComponentsInChildren(true,siteParts);
                look.Mending=SiteCourses.Assemble(kit,look.Bay,siteParts.ToArray(),faction:f.Faction);
            }
            if (!look.Ruin) return;
            look.Bay.gameObject.SetActive(left<1);
            look.Mending.Show(1-left,dt);
            if (look.Broken)
            {
                look.Ruin.localScale=new Vector3(1,Mathf.Max(.01f,left),1);
                uint dust=SiteDust(Settled(look.Fell));
                look.Ruin.GetComponentsInChildren(siteParts);
                foreach (var part in siteParts) part.SetShaderUserValue(dust);
                return;
            }
            look.Bay.gameObject.SetActive(true);
            look.Mending.Show(1);
            Object.Destroy(look.Mending.Panels.gameObject);
            Object.Destroy(look.Mending.Mesh);
            Object.Destroy(look.Ruin.gameObject);
            look.Ruin=null;
        }
    }

    // Whoever takes a site goes through its stores: tins, boxes, cans and papers land round the stacks one by one while
    // the claim runs, and are put back one by one when it runs back. Small things to look at, no cover and in nobody's way.
    internal sealed class SpilledStores
    {
        internal const float First=.3f;
        const float Last=.95f, Flight=.7f, Floor=.052f;

        // Where the stacks stand and how large they are: stores(), generator() and the clinic's case in Art/works.py,
        // Art/free_works.py and Art/helipad.py, in the model's own metres after the import has mirrored x.
        internal static readonly Dictionary<string,Vector3[]> Stacks=new()
        {
            ["Command"]=new Vector3[]{ new(4.39f,-2.05f,.565f),new(-4.314f,-3.445f,.649f) },
            ["FreeCommand"]=new Vector3[]{ new(4.65f,-.95f,.79f) },
            ["Depot"]=new Vector3[]{ new(-1.911f,-1.126f,.901f),new(-1.911f,-2.649f,.901f) },
            ["FreeDepot"]=new Vector3[]{ new(3.491f,-2.39f,.76f),new(.845f,-2.39f,.76f),new(-2.23f,-1.08f,.82f),new(-2.23f,-2.66f,.82f) },
            ["Clinic"]=new Vector3[]{ new(2.969f,-2.974f,.5f) },
            ["FreeClinic"]=new Vector3[]{ new(-3.19f,2.74f,.5f) },
            ["Relay"]=new Vector3[]{ new(-1.49f,-1.779f,.5f) },
            ["FreeRelay"]=new Vector3[]{ new(-1.39f,-1.69f,.5f) },
            ["HelipadBay"]=new Vector3[]{ new(1.32f,4.73f,1),new(-1.32f,4.73f,1) },
        };

        // Twelve to a stack: lids, boxes, cans on their sides, tins and sheets of paper.
        static readonly (Tile tile,Vector3 size)[] things=
        {
            (Tile.Plank,new(.62f,.028f,.46f)), (Tile.Crate,new(.36f,.21f,.25f)), (Tile.Cream,new(.21f,.006f,.297f)),
            (Tile.Cargo,new(.46f,.165f,.34f)), (Tile.Cream,new(.3f,.16f,.22f)), (Tile.Panel,new(.28f,.18f,.15f)),
            (Tile.Crate,new(.52f,.26f,.33f)), (Tile.Cream,new(.21f,.006f,.297f)), (Tile.Plank,new(.5f,.028f,.31f)),
            (Tile.Panel,new(.17f,.47f,.35f)), (Tile.Cream,new(.297f,.006f,.21f)), (Tile.Cargo,new(.31f,.14f,.24f))
        };

        struct Piece { public Vector3 From, To; public float At, Turn, Share; public bool Placed; }

        readonly Piece[] pieces;
        readonly Battlefield map;
        readonly Battlefield.Scenery shape;
        readonly Transform body;
        readonly Vector2 half;
        readonly Mesh mesh=new() { name="Spilled stores" };
        readonly MeshRenderer part;
        bool drawn;

        internal SpilledStores(Battlefield map,Blueprint plan,Faction faction,in Battlefield.Scenery shape,Transform body)
        {
            this.map=map;
            this.shape=shape;
            this.body=body;
            half=plan.ModelSize*.5f;
            var stacks=Stacks.TryGetValue(Blueprint.ModelFor(plan.Model,faction),out var known) ? known : System.Array.Empty<Vector3>();
            pieces=new Piece[stacks.Length*things.Length];
            for (int i=0;i<pieces.Length;i++)
            {
                var stack=stacks[i%stacks.Length];
                pieces[i]=new Piece { From=new(stack.x,1.3f*stack.z,stack.y), At=Mathf.Lerp(First,Last,(i+.5f)/pieces.Length), Turn=360*Chance(i,1) };
            }
            part=FieldView.AttachMesh(body,mesh,FieldView.WorksPaint);
            part.SetShaderUserValue(FieldView.Scenery);
        }

        // Always the same for the same site, however often it is drawn.
        float Chance(int i,int k) => Mathf.Repeat(Mathf.Sin(shape.Center.x*12.9898f+shape.Center.y*78.233f+i*37.719f+k*11.137f)*43758.547f,1);

        // Without a time step the things lie where they belong at once.
        internal void Show(float claim,float dt,Blockwork kit)
        {
            bool moved=!drawn;
            for (int i=0;i<pieces.Length;i++)
            {
                if (claim>=pieces[i].At && !pieces[i].Placed) Place(i);
                float goal=claim>=pieces[i].At ? 1 : 0;
                if (pieces[i].Share==goal) continue;
                pieces[i].Share=dt<0 ? goal : Mathf.MoveTowards(pieces[i].Share,goal,dt/Flight);
                moved=true;
            }
            if (!moved) return;
            drawn=true;
            kit.Start();
            for (int i=0;i<pieces.Length;i++)
            {
                ref var piece=ref pieces[i];
                if (piece.Share==0) continue;
                var (tile,size)=things[i/Mathf.Max(1,pieces.Length/things.Length)];
                // Thrown up a little from the top of the stack, then down to the ground.
                float t=piece.Share;
                var at=Vector3.Lerp(piece.From,piece.To,t);
                at.y=Mathf.Lerp(piece.From.y,piece.To.y+size.y*.5f,t*t)+.9f*t*(1-t);
                kit.Block(0,tile,at,size,Quaternion.Euler(220*(1-t),piece.Turn+140*(1-t),0));
            }
            FieldView.Bake(kit,mesh.name,mesh);
            part.enabled=kit.Points.Count>0;
        }

        // On free ground round the stack, on the site's own floor or out in the open beside it.
        void Place(int i)
        {
            ref var piece=ref pieces[i];
            for (int k=2;k<66;k+=2)
            {
                float angle=2*Mathf.PI*Chance(i,k), off=.9f+2.7f*Chance(i,k+1);
                var at=new Vector3(piece.From.x+off*Mathf.Cos(angle),Floor,piece.From.z+off*Mathf.Sin(angle));
                if (!Free(ref at)) continue;
                (piece.To,piece.Placed)=(at,true);
                return;
            }
            piece.At=float.PositiveInfinity; // No room for it here. It stays in its box.
        }

        bool Free(ref Vector3 at)
        {
            // Not over the edge of the floor.
            float beyond=Mathf.Max(Mathf.Abs(at.x)-half.x,Mathf.Abs(at.z)-half.y);
            if (Mathf.Abs(beyond)<.35f) return false;
            if (beyond>0)
            {
                var ground=body.TransformPoint(at).Ground();
                if (!map.Routes.Free(ground,Travel.Foot)) return false;
                at.y=body.InverseTransformPoint(ground.World(map.PhysicalHeight(ground))).y+.01f;
            }
            foreach (var other in pieces)
                if (other.Placed && (other.To-at).sqrMagnitude<.45f*.45f) return false;
            for (int k=0;k<5;k++)
            {
                var p=body.TransformPoint(at+(k==0 ? default : new Vector3(k<3 ? .3f : -.3f,0,(k&1)==0 ? .3f : -.3f)));
                if (ShotPath.Crosses(shape,p+Vector3.up*1.6f,p+Vector3.up*.03f)) return false;
            }
            return true;
        }

        internal void Dispose() => Object.Destroy(mesh);
    }
}
