using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class BridgeChecks
    {
        internal static void Run(Vale vale)
        {
            DistrictCheck(vale,Faction.Union);
            DistrictCheck(Vale.Load(vale.Id==District.RedSalt ? District.Foundry : District.RedSalt),Faction.FreeTowns);
            // Reproduce Unity's inline records even when the cloud reader leaves absent fields null.
            foreach (var district in new[]{District.RedSalt,District.Foundry})
            {
                var json=RuleData.Text(Vale.SurveyPath(district)).text;
                var empty=district==District.Foundry ? "{}" : "{\"water\":[],\"decks\":[]}";
                var dry=Vale.ReadSurvey(district,json.Insert(json.IndexOf('{')+1,"\"river\":"+empty+","));
                var battle=new Skirmish(dry,new MatchRules(BattleMode.Conquest,versus:true));
                battle.Tick();
                if (dry.river!=null || battle.Bridges.Count!=4 || !float.IsNegativeInfinity(battle.Map.WaterLevel))
                    throw new InvalidOperationException(district+" lost the dry crossings");
            }
            SpecialistCharge();
            River();
        }

        static void River()
        {
            static void Check(bool ok,string issue)
            {
                if (!ok) throw new InvalidOperationException("River crossing / "+issue);
            }
            var layout=CheckTerrain.Flat();
            // Old Bridge alignment, with open approaches and a second road downstream.
            var a=new Vector2(241.56f,779.72f);
            var b=new Vector2(496.51f,810.13f);
            var axis=(b-a).normalized;
            var supports=new float[14];
            for (int i=0;i<supports.Length;i++) supports[i]=(b-a).magnitude*(i+1)/(supports.Length+1);
            layout.river=new RiverSurvey {
                water=new RiverSurvey.Water[] { new() {
                    bank=new Vector2[] { new(270,0),new(465,0),new(465,1024),new(270,1024) },
                    level=-3,depth=5,islands=Array.Empty<RiverSurvey.Island>() },
                    new() { bank=new Vector2[] { new(80,100),new(160,100),new(160,120),new(80,120) },
                        level=-3,depth=5,islands=Array.Empty<RiverSurvey.Island>() } },
                decks=new RiverSurvey.Deck[] {
                    new() { course=new[]{a,b},width=7,truss=true,spans=supports },
                    new() { course=new[]{a-Vector2.up*500,b-Vector2.up*500},width=20,spans=supports } }
            };
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true));
            var span=game.Bridges[7];
            var map=game.Map;
            var roads=map.Routes;
            var water=span.Center+Vector2.up*20;
            foreach (var part in game.Bridges)
                foreach (var point in new[]{part.A,part.A+part.Axis*.01f,part.B-part.Axis*.01f,part.B})
                    Check(map.Natural(point)==part.River.height,$"wheel dropped through a joint at {point}");
            Check(map.Bed(water)==-8 && map.Natural(span.Center)==0,"water and deck levels");
            Color Reflection()
            {
                var rows=FieldView.RiverRows(map,out int width,out int count);
                Check(count==2 && rows[width+1].a==0,"downstream course");
                return rows[2+(int)(span.Center-a).magnitude];
            }
            Check(Reflection().b==1 && map.Bed(a+axis*2)<map.Natural(a+axis*2),"deck missing or flush with asphalt");
            var mesh=FieldView.RiverSurface(map,p=>map.Bed(map.Size.Clamp(p,0)));
            for (int i=0;i<mesh.points.Count;i++)
                Check(Mathf.Approximately(mesh.flow[i].w,mesh.points[i].x),"streak drifts sideways in straight water");
            int ditch=mesh.points.FindIndex(p=>p.x<170 && p.z==110 && map.InRiver(p.Ground()));
            Check(ditch>=0 && mesh.flow[ditch].x==0 && mesh.flow[ditch].y==0,"closed ditch has a current");
            var reeds=new HashSet<int>();
            foreach (var (root,_,_) in FieldView.Reeds(map,mesh.points,mesh.flow))
            {
                if (root.x<water.x) reeds.Add((int)root.z);
                var at=root.Ground();
                Check(!map.Bridge(at) && !map.Paved(at) && Mathf.Approximately(root.y,map.Bed(at)),
                    "floating reeds or blocked road");
            }
            // Unbroken west bank between the crossings.
            int planted=0,bare=0;
            bool stand=false,gap=false;
            for (int z=350;z<750;z++)
            {
                planted=reeds.Contains(z) ? planted+1 : 0;
                bare=planted==0 ? bare+1 : 0;
                stand|=planted>=12;
                gap|=bare>=6;
            }
            Check(stand && gap,"missing reed stand or open mud");
            var vertices=mesh.points.ToArray();
            Check(new HashSet<Vector3>(vertices).Count==vertices.Length,"separate vertices at a water seam");
            var triangles=mesh.faces.ToArray();
            Check(triangles.Length/3<(465-270)*map.Height,"flat river still tessellated by metre");
            double area=0;
            for (int i=0;i<triangles.Length;i+=3)
            {
                var origin=vertices[triangles[i]];
                float twice=Vector3.Cross(vertices[triangles[i+1]]-origin,vertices[triangles[i+2]]-origin).y;
                Check(twice>0,"inverted water triangle");
                area+=twice*.5;
            }
            Check(area>=(465-270)*map.Height,"hole in the river");
            bool Wet(Vector2 at) => ConstructionChecks.Supports(vertices,triangles,new(-at.x,at.y),map.WaterLevel);
            Check(Wet(new Vector2(water.x,-24)) && Wet(new Vector2(water.x,map.Height+24)) &&
                !Wet(new Vector2(a.x,-24)),"water stopped at the map edge or flooded the bank");
            Check(Wet(water) && !Wet(a) && mesh.flow.Exists(v=>v.z>0 && v.y<0),"river mesh coverage or flow");
            foreach (var mode in new[]{Travel.Foot,Travel.Wheel})
                Check(!roads.Free(water,mode) && roads.OpenSegment(a,b,mode),"water or deck access "+mode);
            Check(!roads.OpenSegment(new(250,600),new(480,600),Travel.Foot),"a straight walk goes over the river");
            Check(!map.AboveGround(water.World(-2),water.World(-4)) && map.CollisionFloor(water)==-3 &&
                map.PhysicalHeight(water)==-8,"round missed water or bed moved");
            Check(!roads.Free(new Vector2(water.x,.5f),Travel.Foot) &&
                !roads.Free(new Vector2(water.x,map.Height-.5f),Travel.Foot),"ford at frame edge");
            Check(map.AboveGround(span.Center.World(-1),water.World(-1)),"clear shot underneath");
            bool Across(float height)
            {
                var side=Vector2.Perpendicular(axis)*(span.HalfWidth+.5f);
                return map.ClearWalls((span.Center-side).World(height),(span.Center+side).World(height));
            }
            Check(!Across(1) && Across(-1),"steel rail and clear underside");
            foreach (var deck in new[]{span,game.Map.Bridges.Find(s=>!s.River.truss)})
            {
                var side=Vector2.Perpendicular(deck.Axis)*(deck.HalfWidth+.5f);
                var kit=new Blockwork();
                deck.Build(kit);
                var shadow=FieldView.SpanShadow(kit);
                var faces=shadow.faces.ToArray();
                kit.Indices.Clear();
                kit.Fill(0,kit.Points.Count);
                Check(faces.Length==kit.Indices.Count && shadow.points.Count*2<kit.Points.Count,"span shadow budget");
                for (int i=0;i<faces.Length;i++)
                    Check(shadow.points[faces[i]]==kit.Points[kit.Indices[i]],"shadow lost a bridge member");
                int road=FieldView.RoadFace(kit);
                for (int i=road;i<road+4;i++)
                {
                    var corner=kit.Points[i];
                    Check(Mathf.Abs(corner.x)==deck.HalfWidth && Mathf.Abs(corner.z)==deck.Reach && corner.y==0,
                        "street surface stops short of the bearing");
                }
                float level=deck.River.truss ? 1 : .7f;
                var hit=ShotPath.Toss(map,deck.Center.World(level),(deck.Center+side).World(level),default);
                Check(hit.Material==(deck.River.truss ? CoverMaterial.Metal : CoverMaterial.Stone),
                    "missing bridge material "+hit.Material);
            }
            var wreck=game.StageCheck(1,Role.Hauler,span.Center+Vector2.Perpendicular(axis)*2.15f).Leader;
            wreck.Facing=axis;
            wreck.Wound(true,game.Ticks,wreck.Team.Durability);
            foreach (var role in new[]{Role.Hauler,Role.Tank,Role.Line})
            {
                var team=game.StageCheck(1,role,a-axis*12);
                team.Leader.Facing=axis;
                Check(game.Move(game.Groups[team.Id],b+axis*25),role+" refused");
                bool crossed=false;
                bool AcrossBank() => Array.TrueForAll(team.People,p=>Vector2.Dot(p.Position-b,axis)>0);
                for (int i=0;i<240*Production.TicksPerSecond;i++)
                {
                    game.Tick();
                    if (map.Bridge(team.Position)) crossed=true;
                    if (AcrossBank()) break;
                }
                Check(crossed && AcrossBank(),$"{role} stopped at {Array.Find(team.People,p=>Vector2.Dot(p.Position-b,axis)<=0)?.Position}");
            }
            // Askew in the middle of the deck it still leaves room for a man on either side, though no whole metre of it. The next
            // bridge is 500 m away.
            foreach (float askew in new[]{0f,5f,-5f})
            {
                wreck.Position=wreck.Previous=span.Center;
                wreck.Facing=wreck.PreviousFacing=Person.Rotate(axis,askew);
                var team=game.StageCheck(1,Role.Line,span.Center-axis*40);
                Check(game.Move(game.Groups[team.Id],span.Center+axis*40),"walk past a wreck refused");
                Check(game.AdvanceUntil(120*Production.TicksPerSecond,()=>Array.TrueForAll(team.People,p=>Vector2.Dot(p.Position-span.Center,axis)>10)),
                    $"a wreck {askew} degrees askew stopped {Array.Find(team.People,p=>Vector2.Dot(p.Position-span.Center,axis)<=10)?.Position}");
            }
            // The tank pushed it out of its way. Lay it on the deck again for the charge.
            wreck.Position=wreck.Previous=span.Center+Vector2.Perpendicular(axis)*2.15f;
            wreck.Facing=axis;
            var squad=game.StageCheck(1,Role.Line,span.Center);
            Check(game.DemolishOrder(game.Groups[squad.Id],span.Center,true)==null,"wire span");
            var fallen=squad.Leader;
            int due=span.Fuse;
            while (game.Ticks<due) game.Tick();
            Check(Reflection().b==0,"missing span still reflected");
            Check(Across(1),"rail left behind in gap");
            Check(fallen.Health==Condition.Dead && wreck.Scrapped,"lost deck retained its occupants");
            Check(span.Ruined && game.Bridges[6].Open && game.Bridges[8].Open,"independent failure");
            foreach (var mode in new[]{Travel.Foot,Travel.Wheel})
                Check(!roads.OpenSegment(a,b,mode) && roads.Reachable(a,b,mode),"second crossing "+mode);
            var engineers=game.StageCheck(1,Role.Engineer,span.B+span.Axis*6);
            string error=game.Decks.Order(game.Groups[engineers.Id],span.Center,true);
            Check(error==null,"engineers refused: "+error);
            for (int i=0;i<120*Production.TicksPerSecond && !span.Open;i++) game.Tick();
            Check(span.Open && span.Temporary && roads.OpenSegment(a,b,Travel.Wheel),"repair");
            Check(Reflection().b==1 && Reflection().a==0,"repair still reflects the old truss");
            Check(fallen.Scrapped && new Motion(fallen,1,game.Ticks).Recovered,"lost man returned on the new deck");
            var bank=new Vector2(268.5f,783);
            var foot=game.StageCheck(1,Role.Line,bank-Vector2.up*10);
            var leader=foot.Leader;
            Check(game.Move(game.Groups[foot.Id],bank+Vector2.up*12),"bank order refused");
            bool below=false;
            for (int i=0;i<60*Production.TicksPerSecond && leader.Position.y<bank.y+7;i++)
            {
                game.Tick();
                if (leader.BelowDeck && leader.SightGround(map,leader.Position)<-2) below=true;
            }
            Check(below && !leader.BelowDeck && leader.Position.y>=bank.y+7,
                $"underpass at {leader.Position}, below={below}");
        }

        static void SpecialistCharge()
        {
            static void Check(bool ok,string issue)
            {
                if (!ok) throw new InvalidOperationException("Team charge / "+issue);
            }
            var flat=CheckTerrain.Flat();
            flat.props=new[]{new Vale.Prop { model="Farm",x=210,z=211,size=1,radius=3.6f }};
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var map=game.Map;
            var at=new Vector2(300,300);
            var gun=game.StageCheck(-1,Role.TOS1A,at).Leader;
            var team=game.StageCheck(1,Role.Specialist,at-Vector2.up*6);
            var group=game.Groups[team.Id];
            var carrier=team.People[1];
            carrier.Position=carrier.Previous=at-Vector2.up*5;
            gun.Team.HoldFire=team.HoldFire=true;
            const FieldOp op=FieldOp.Demolish;
            string Plant(Group g,Vector2 point) => game.FieldOrder(g,op,point,true,game.FieldTicket(g,op,point));
            Check(team.ChargeCarrier==carrier && game.OffersField(group,op),"missing carrier or order");
            var before=game.LanFingerprint();
            int ticket=game.FieldTicket(group,op,at);
            Check(game.FieldOrder(group,op,at,false)==null && game.LanFingerprint()==before,"preview changed the battle");
            gun.Velocity=Vector2.up;
            Check(Plant(group,at)!=null,"moving launcher accepted");
            gun.Velocity=default;
            carrier.Health=Condition.Unable;
            Check(Plant(group,at)!=null,"another soldier used the casualty's charge");
            carrier.Health=Condition.Fit;
            map.AddSmoke(((at+carrier.Position)*.5f).World(0),game.Ticks-60);
            map.AdvanceSmoke(game.Ticks);
            Check(Plant(group,at)!=null,"planted through smoke");
            map.Smoke.Clear();
            Check(game.FieldOrder(group,op,at,true,ticket+1)!=null && !team.ChargeSpent,"stale order took the charge");
            var stock=game.Supplies;
            Check(Plant(group,at)==null && team.ChargeSpent && Plant(group,at)!=null && game.Supplies==stock,
                "retry, duplicate or cost");

            var depot=new Site { Type=Works.Depot,Side=-1,Position=at+Vector2.right*100,Name="Depot" };
            game.Rival.Sites.Add(depot);
            map.BlockRect(depot.Position,0,depot.Plan.Width,depot.Plan.Depth,footprint:true);
            map.AddService(depot,game.Rival.Faction);
            var second=game.StageCheck(1,Role.Specialist,depot.Position-Vector2.up*9);
            var raiders=game.Groups[second.Id];
            second.People[1].Position=second.People[1].Previous=depot.Position-Vector2.up*8;
            depot.Ammo=depot.Goal;
            Check(Plant(raiders,depot.Position)!=null,"unreported depot accepted");
            depot.Seen=true;
            depot.Ammo=0;
            Check(Plant(raiders,depot.Position)!=null && !second.ChargeSpent,"empty depot took the charge");
            depot.Ammo=depot.Reported=depot.Goal;
            Check(Plant(raiders,depot.Position)==null && second.ChargeSpent,"stocked depot refused");
            int due=game.Ticks+Skirmish.DemolitionSeconds*Production.TicksPerSecond;
            for (int tick=game.Ticks;tick<due-1;tick++) game.Tick();
            Check(gun.Injuries==0 && depot.Ammo==depot.Goal,"early detonation");
            game.Tick();
            Check(gun.Injuries>0 && depot.Ammo==0 && depot.Reported>0 && !depot.Lost,
                "gun damage, depot stock or reporting delay");

            var house=map.Structures.Find(b=>b.Model=="Farm");
            // His squad stands well off, or one of them has the place beside the door.
            var guard=game.StageCheck(-1,Role.Line,house.Door+Vector2.up*60).Leader;
            guard.Position=guard.Previous=house.Door;
            Check(guard.Hold(map,house,1),"defender entry");
            int now=game.Ticks;
            for (int i=0;i<300 && !guard.AtPost;i++) guard.Step(map,++now);
            house.Census();
            var entry=game.StageCheck(1,Role.Specialist,house.Door);
            entry.Garrison=house;
            entry.Accepted=new OrderDetails { Kind=Intent.Garrison,Building=house.Id };
            entry.LastOrder=entry.LastReceived=1;
            var hand=entry.People[1];
            hand.Position=hand.Previous=house.Door;
            Check(guard.AtPost && hand.Hold(map,house,1),"held door approach");
            for (int i=0;i<150 && !(house.Contested && hand.AtDoor(map) && !hand.TravelPending);i++) hand.Step(map,++now);
            entry.HoldFire=true;
            Check(!house.ForceDoor(now) && !entry.ChargeSpent,"ignored hold fire");
            entry.HoldFire=false;
            Check(house.ForceDoor(now+1) && house.DoorForced && entry.ChargeSpent && entry.ChargeCarrier==null,
                "entry did not use the team's charge");
        }

        static void DistrictCheck(Vale vale,Faction faction)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:faction));
            var map=game.Map;
            var roads=map.Routes;
            void Check(bool ok,string issue)
            {
                if (!ok) throw new InvalidOperationException(vale.Name+" bridge / "+issue);
            }
            Check(game.Bridges.Count==4,"missing crossing sites");
            var span=game.Bridges[0];
            var bypass=game.Bridges[1];
            var other=game.Bridges[2];
            foreach (var crossing in game.Bridges)
            {
                foreach (var mode in new[]{Travel.Foot,Travel.Wheel})
                    Check(roads.OpenSegment(crossing.A,crossing.B,mode)==crossing.Open,"wrong initial access");
                Check(!roads.Buildable(crossing.Center),"works can block a deck");
            }
            Check(span.Open && !bypass.Open && !bypass.Ruined && other.Open &&
                map.Size.Mirror(span.Center)==other.Center,"asymmetric opening");
            var top=span.Height(span.Center);
            var ear=new FieldAcoustics();
            bool Listen()
            {
                ear.Listen(map,span.Center,Vector2.right,7,false);
                return ear.PathsChanged;
            }
            float Mark() => FieldMarks.MarkHeight(map,span.Center,false);
            Check(Mark()-top>BridgeSpan.TrackLift-.001f && Listen() && !Listen(),"unstable deck marker or sound path");
            Check(map.Elevation(span.Center)==top && top-map.Bed(span.Center)>1 &&
                !map.AboveGround(span.Center.World(top+1),span.Center.World(top-.4f)),"missing deck collision");
            Check(game.DemolishOrder(game.Groups[0],span.Center,true)!=null,"remote charge");
            var unit=game.StageCheck(1,Role.Line,span.A-span.Axis*2);
            var squad=game.Groups[unit.Id];
            var stock=game.Supplies;
            game.Company.Supplies=Skirmish.DemolitionCost-1;
            Check(game.DemolishOrder(squad,span.Center,true)!=null && span.Fuse==0 &&
                game.Supplies==Skirmish.DemolitionCost-1,"unfunded charge");
            game.Company.Supplies=stock;
            // Whoever is over a wall or in the middle of a throw has no hands for the wire.
            void Busy(Action<Person> start,Action<Person> end,string issue)
            {
                foreach (var p in unit.People) start(p);
                Check(game.DemolishOrder(squad,span.Center,false)!=null,"wired "+issue);
                foreach (var p in unit.People) end(p);
            }
            Busy(p=>p.ClimbTicks=1,p=>p.ClimbTicks=0,"while climbing");
            Busy(p=>p.ThrowUntil=game.Ticks+1,p=>p.ThrowUntil=game.Ticks,"in the middle of a throw");
            var hash=game.StateHash();
            Check(game.DemolishOrder(squad,span.Center,false)==null && stock==game.Supplies && span.Fuse==0 &&
                hash==game.StateHash(),"preview changed battle");
            Check(game.DemolishOrder(squad,span.Center,true)==null &&
                game.DemolishOrder(squad,span.Center,true)!=null && game.Supplies==stock-Skirmish.DemolitionCost,
                "charge cost or duplicate");
            int due=span.Fuse;
            for (int i=game.Ticks;i<due-1;i++) game.Tick();
            Check(span.Open,"early detonation");
            game.Tick();
            Check(span.Ruined && !map.Bridge(span.Center) &&
                map.AboveGround(span.Center.World(top+1),span.Center.World(top-.4f)),"charge left a solid deck");
            Check(Mark()<top-1 && Listen() && !Listen(),"marker or sound retained the fallen deck");
            foreach (var mode in new[]{Travel.Foot,Travel.Wheel})
            {
                var path=new List<Vector2>();
                Check(!map.PassableGoal(span.Center,mode) && !roads.OpenSegment(span.A,span.B,mode) &&
                    roads.Plan(span.A,span.B,mode,path,true) && path.Count>1,"no detour for "+mode);
                var previous=span.A;
                foreach (var point in path)
                {
                    Check(roads.OpenSegment(previous,point,mode),"detour crosses a gap");
                    previous=point;
                }
                Check(previous==span.B,"detour stopped short");
            }
            Check(game.OpenBridge(bypass) && !game.OpenBridge(bypass) &&
                roads.OpenSegment(bypass.A,bypass.B,Travel.Wheel) && !span.Open,"bypass did not open independently");
            roads.Scenery(span.Center,1,Travel.Wheel,false);
            Check(game.OpenBridge(span) && span.Temporary && !span.Ruined &&
                !roads.Free(span.Center,Travel.Wheel) && roads.Free(span.Center,Travel.Foot),"repair erased another obstacle");
            Check(Mark()-top>BridgeSpan.TrackLift-.001f && Listen() && !Listen(),"marker or sound missed the replacement deck");
            roads.Scenery(span.Center,1,Travel.Wheel,true);
            Check(roads.OpenSegment(span.A,span.B,Travel.Wheel),"restored crossing still closed");

            var gunner=game.StageCheck(-1,Role.IFV,other.A-other.Axis*30).Leader;
            for (int i=0;i<200;i++)
                game.Explode(BlastCharge.Mortar,other.Center.World(other.Height(other.Center)),null,source:new HitSource(gunner,BattleCause.Gunfire));
            Check(other.Strength==100,"rounds meant for somebody on the bridge wore it down");
            game.Detonate(other.Center);
            Check(other.Open && other.Strength<100,"mortar did not weaken the span");
            var truck=game.StageCheck(1,Role.Hauler,other.Center-other.Axis*3).Leader;
            var parked=game.StageCheck(1,Role.Hauler,other.A-other.Axis*4.5f).Leader;
            var walker=game.StageCheck(1,Role.Sniper,other.Center+other.Axis*4).Leader;
            game.DamageBridges(BlastCharge.Hellfire,other.Center.World(other.Height(other.Center)));
            game.Tick();
            Check(other.Ruined && roads.Free(truck.Position,Travel.Wheel) && other.Along(truck.Position)<0 &&
                !Routes.Overlap(Role.Hauler,truck.Position,truck.Facing,Role.Hauler,parked.Position,parked.Facing) &&
                roads.Free(walker.Position,Travel.Foot) && other.Along(walker.Position)>0,"stranded or swapped banks");
        }
    }
}
