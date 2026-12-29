using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // The vehicle or wreck on screen that something came down on or went off under.
        internal VehicleRig HullAt(Vector3 point)
        {
            foreach (var team in groups)
                if (team.Length>0 && Holds(team[0])) return team[0].Vehicle;
            foreach (var f in sightings.Values)
                if (CurrentPose(f) && Holds(f)) return f.Vehicle;
            return null;

            bool Holds(Figure f)
            {
                // It has driven on a little since the rules looked.
                const float drawn=.4f;
                if (!f.Shown || f.Vehicle is not { } rig) return false;
                var off=rig.Body.InverseTransformPoint(point)-rig.Hull.center;
                var half=rig.Hull.extents;
                return Mathf.Abs(off.x)<=half.x+drawn && Mathf.Abs(off.z)<=half.z+drawn && Mathf.Abs(off.y)<=half.y+1;
            }
        }
    }

    // What a burst went off on. Its dust and the pieces that fly are those of whatever was there.
    public sealed partial class FieldEffects
    {
        struct Target
        {
            public Structure Wall;
            public int Roof;
            public bool Camp;
            public CoverMaterial Stuff;
            public FieldView.VehicleRig Hull, Over; // it struck this one, or went off under it
        }

        // The rules tell only where a bomb or a grenade ended. Only what the viewer sees there counts.
        Target Under(Skirmish game,FieldView view,Vector3 point)
        {
            var spot=point.Ground();
            float height=point.y-map.ImpactFloor(spot);
            var hull=view.HullAt(point);
            if (hull!=null && height>.5f) return new Target { Hull=hull };
            var wall=map.StructureAt(spot,.6f);
            return new Target
            {
                Wall=wall, Roof=RoofStyle(view,wall), Camp=Camp(game,view,spot), Over=hull,
                Stuff=wall!=null ? Heap(wall) : height>.25f ?
                    ShotPath.First(map,point+Vector3.up*.4f,point-Vector3.up*.3f).Material : CoverMaterial.None
            };
        }

        static CoverMaterial Heap(Structure wall) =>
            wall is { Collapsed:true, Shell: not null } ? CoverMaterial.Stone : CoverMaterial.None;

        // A bomb, a drone or a missile from above on a vehicle.
        void Shaken(FieldView.VehicleRig hull,Vector3 center,float born,float size)
        {
            Vector3 from=center+Vector3.up*2, at=center, normal=default;
            if (!FieldView.PlateContact(hull,from,ref at,ref normal)) normal=Vector3.up;
            var up=Vector3.ProjectOnPlane(Vector3.up,normal).normalized;
            Rattle(hull,born,size,true);
            Skim(at+normal*.12f,normal,Vector3.down,up==Vector3.zero ? Vector3.forward : up,born,size,46);
            // The scar belongs to the hit that did the harm.
            if (hull.ImpactTick==(int)born) MarkHull(hull,from,at,normal,(int)born,size);
        }

        int spills;

        // Bags torn out of a wall, by a shell or under a tank, let go of their sand.
        void Spill(FieldView view,int tick,bool resumed)
        {
            int first=resumed ? map.Spills.Count : Mathf.Max(0,spills-map.ClearedSpills);
            spills=map.ClearedSpills+map.Spills.Count;
            for (int i=first;i<map.Spills.Count;i++)
            {
                var (type,a,b,push)=map.Spills[i];
                if (type!=Works.Sandbags) continue; // a barrier breaks with its own effect
                var middle=(a+b)*.5f;
                var seen=middle.World(map.Natural(middle)+.5f);
                if (!InView(lens,seen) || !view.ShowsBlast(seen)) continue;
                int metres=Mathf.Max(1,Mathf.RoundToInt((b-a).magnitude));
                for (int k=0;k<metres;k++)
                {
                    var spot=Vector2.Lerp(a,b,(k+.5f)/metres);
                    float floor=map.Natural(spot);
                    var at=spot.World(floor+.5f);
                    Spurt(at,push.World(.6f),tick,.1f,Dusty(1));
                    Loosen(at,.12f,tick+.1f/Skirmish.Step,Dusty(1));
                    for (int j=0;j<BagLumps;j++)
                        Unbag(at+Scatter()*.3f,push.World(0)*(1+3*Noise())+Vector3.up*(1.5f+2.5f*Noise())+Scatter(),tick,floor,j%2==0);
                }
            }
        }

        int yardGaps;

        // Blocks torn out of a yard wall tumble to the far side, and the mortar hangs in the gap for a while.
        void Blocks(FieldView view,int tick,bool resumed)
        {
            int first=resumed ? map.YardGaps.Count : yardGaps;
            yardGaps=map.YardGaps.Count;
            for (int i=first;i<yardGaps;i++)
            {
                var gap=map.YardGaps[i];
                var middle=(gap.A+gap.B)*.5f;
                var seen=middle.World(map.Natural(middle)+1);
                if (!InView(lens,seen) || !view.ShowsBlast(seen)) continue;
                var (dust,grit)=Masonry(map.Home(gap));
                float high=map.Layout.yards[gap.Yard].Height;
                int metres=Mathf.Max(1,Mathf.RoundToInt((gap.B-gap.A).magnitude));
                for (int k=0;k<metres;k++)
                {
                    var spot=Vector2.Lerp(gap.A,gap.B,(k+.5f)/metres);
                    float floor=map.Natural(spot);
                    for (int j=0;j<8;j++)
                    {
                        float up=high*Noise();
                        Clod(spot.World(floor+up)+Scatter()*.2f,gap.Push.World(0)*(1+3.5f*Noise())+Vector3.up*(1.2f*Noise())+Scatter(),tick,floor,
                            .08f+.13f*Noise(),Broken(grit),LumpRest,Kind.Shard);
                    }
                    Settle((spot+gap.Push*.5f).World(floor),.3f+.2f*Noise(),tick+Drop(.5f*high),dust);
                }
            }
        }

        // What a metre of torn bags lets fly: as much sacking as sand that has set.
        const int BagLumps=6;
        void Unbag(Vector3 at,Vector3 velocity,float born,float floor,bool sacking) =>
            Clod(at,velocity,born,floor,.07f+.09f*Noise(),sacking ? Broken(Sacking) : Lump(Dusty(1)),LumpRest,sacking ? Kind.Shard : Kind.Clump);

        List<(Skirmish.BrokenWork kind,Vector2 start,Vector2 end,int tick)> witnessed;
        int broken;

        // What else men put up in the field and a burst takes away. The rules say what the viewer saw go, and where it stood.
        void Breaks(Skirmish game,FieldView view,bool resumed)
        {
            var seen=game.Picture(game.Viewer).Breaks;
            int first=resumed || seen!=witnessed ? seen.Count : broken;
            (witnessed,broken)=(seen,seen.Count);
            for (int i=first;i<seen.Count;i++)
            {
                var (kind,start,end,tick)=seen[i];
                var middle=(start+end)*.5f;
                var center=middle.World(map.Natural(middle)+.5f);
                if (InView(lens,center) && view.InPicture(center)) Scatter(kind,start,end,tick);
            }
        }

        // The parts are those of WallLayout and FieldView.Emplace. Long pieces are three times as long as their size.
        void Scatter(Skirmish.BrokenWork kind,Vector2 start,Vector2 end,float born)
        {
            float length=(end-start).magnitude;
            var earth=Soil(start.World(map.Natural(start)));
            switch (kind)
            {
                case Skirmish.BrokenWork.Wire:
                    Throw(new(new(.13f,.12f,.11f),Kind.Splinter,.04f,.1f),10,.8f,1);
                    Throw(new(new(.13f,.12f,.11f),Kind.Splinter,.12f,.18f),.7f,.5f,.8f);
                    Dust(.05f,Dusty(.6f));
                    break;
                case Skirmish.BrokenWork.Barrier:
                    Throw(new(Unpacked(earth.g)*.5f,Kind.Clump,.08f,.27f),26,1.2f,.8f);
                    Throw(new(new(.24f,.25f,.24f),Kind.Splinter,.08f,.2f),8,1.2f,1);
                    Dust(.22f,earth);
                    break;
                case Skirmish.BrokenWork.TankTraps:
                    Throw(new(new(.12f,.09f,.07f),Kind.Splinter,.28f,.4f),1.5f,.8f,.6f);
                    Throw(new(new(.12f,.09f,.07f),Kind.Splinter,.05f,.12f),5,.8f,1);
                    Sparks(12);
                    Dust(.08f,Dusty(.8f));
                    break;
                case Skirmish.BrokenWork.Roadblock:
                    Throw(new(Concrete.grit,Kind.Shard,.1f,.32f),3,.4f,.7f);
                    Throw(new(new(.13f,.12f,.11f),Kind.Splinter,.14f,.3f),1.5f,1,.8f);
                    Throw(new(new(.5f,.33f,.02f),Kind.Splinter,.14f,.28f),1,1,.9f);
                    Sparks(4);
                    Dust(.09f,Concrete.dust);
                    break;
                case Skirmish.BrokenWork.Observation:
                    Throw(new(new(.13f,.12f,.11f),Kind.Splinter,.16f,.24f),1.5f,1.4f,.8f);
                    Throw(new(Timber.grit,Kind.Splinter,.06f,.14f),4,.6f,1);
                    Throw(new(new(.05f,.055f,.04f),Kind.Shard,.06f,.18f),3,1.7f,1);
                    Dust(.06f,Dusty(.6f));
                    break;
                case Skirmish.BrokenWork.Camouflage:
                    Throw(new(Timber.grit,Kind.Splinter,.18f,.28f),.8f,2,.7f,.5f*length);
                    Throw(new(new(.11f,.13f,.05f),Kind.Splinter,.1f,.28f),6,3,.6f,.5f*length,3);
                    Throw(new(new(.2f,.17f,.09f),Kind.Splinter,.1f,.28f),3,3,.6f,.5f*length,3);
                    Dust(.06f,Dusty(.6f));
                    break;
            }

            Vector2 Along(float share) => Vector2.Lerp(start,end,share);

            // So many pieces to the metre, from up to so high. Cloth falls slower than the rest.
            void Throw(Covering of,float each,float high,float speed,float depth=.3f,float fall=Gravity)
            {
                var across=Vector2.Perpendicular(end-start).normalized;
                for (float left=each*length;left>Noise();left--)
                {
                    var spot=Along(Noise())+across*(depth*(2*Noise()-1));
                    float floor=map.Natural(spot);
                    ref var m=ref Add(of.Kind,spot.World(floor+.1f+high*Noise()),Lofted(speed),born,LumpRest,of.Size(Noise()),Broken(of.Grit));
                    if (m.Life<=0) continue;
                    m.Fall=fall;
                    LandClod(ref m,LumpRest,floor);
                }
            }

            void Sparks(float each)
            {
                for (float left=each*length;left>Noise();left--)
                {
                    var spot=Along(Noise());
                    float floor=map.Natural(spot);
                    Ember(spot.World(floor+.6f),Lofted(2),born,.2f+.3f*Noise(),floor,.04f,Spark);
                }
            }

            void Dust(float size,Color tint)
            {
                int metres=Mathf.Max(1,Mathf.RoundToInt(length*.6f));
                for (int k=0;k<metres;k++)
                {
                    var spot=Along((k+.5f)/metres);
                    Loosen(spot.World(map.Natural(spot)+.3f),size,born+.05f/Skirmish.Step,tint);
                }
            }
        }

        Vale.Prop[] trees;

        // A round that strikes a trunk shakes leaves and twigs out of the crown. The tree stays as it was.
        void Leaves(Vector3 at,float born,float blow)
        {
            const float crown=2.8f; // metres, on a tree of size 1, as Landscape.ClearCrown has it
            trees??=System.Array.FindAll(map.Layout.props,p => Battlefield.Tree(p.model));
            var spot=at.Ground();
            float nearest=float.PositiveInfinity;
            Vale.Prop tree=default;
            foreach (var p in trees)
                if ((p.Point-spot).sqrMagnitude is var gap && gap<nearest) (nearest,tree)=(gap,p);
            if (nearest>crown*crown*tree.size*tree.size || Architecture.Cover(tree) is not { } trunk) return;
            float root=map.Natural(tree.Point), top=trunk.High.y*tree.size;
            for (int k=0;k<3+24*blow;k++)
            {
                var from=(tree.Point+Turn(2*Mathf.PI*Noise())*(crown*tree.size*Mathf.Sqrt(Noise()))).World(root+top*(.5f+.5f*Noise()));
                ref var m=ref Add(Kind.Splinter,from,.6f*Scatter()+.4f*Wind,born+2*Noise(),LumpRest,.03f+.05f*Noise(),Broken(new(.1f,.14f,.035f)));
                if (m.Life<=0) continue;
                m.Fall=2;
                LandClod(ref m,LumpRest);
            }
            if (blow>.2f) Loosen(tree.Point.World(root+.7f*top),.12f*blow,born+.05f/Skirmish.Step,Dusty(.5f));
        }
    }
}
