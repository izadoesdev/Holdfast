using UnityEngine;

namespace Siltline
{
    internal static class FactionChecks
    {
        // Throws on the first broken rule, like the other field checks.
        internal static string Run(Vale vale)
        {
            (string union,string frontier)? opening=null;
            foreach (var alder in new[]{Faction.Union,Faction.Frontier})
            {
                var rules=new MatchRules(BattleMode.Conquest,versus:true,alderFaction:alder);
                var game=new Skirmish(vale,rules);
                int side=alder==Faction.Union ? 1 : -1;
                var union=game.Of(side);
                var frontier=game.Of(-side);
                if (rules.FactionFor(side)!=Faction.Union || union.Faction!=Faction.Union ||
                    rules.FactionFor(-side)!=Faction.Frontier || frontier.Faction!=Faction.Frontier)
                    throw new System.InvalidOperationException($"Factions: Alder {alder}: side {side} rules/force "+
                        $"{rules.FactionFor(side)}/{union.Faction}, side {-side} {rules.FactionFor(-side)}/{frontier.Faction}");

                string Crew(Force force)
                {
                    var crew=game.Teams(force.Side).Find(s=>s.Role==Role.Engineer);
                    return game.Desk(force.Side).Units[crew.Id].Call;
                }
                var calls=(union:Crew(union),frontier:Crew(frontier));
                if (calls.union==calls.frontier || (opening.HasValue && opening.Value!=calls))
                    throw new System.InvalidOperationException($"Factions: crew calls changed with map end or collided: {opening} / {calls}");
                opening=calls;

                string error=Slots(union,frontier) ?? Workshops(game,union) ?? Workshops(game,frontier)
                    ?? Stations(game,union,frontier);
                if (error!=null)
                    throw new System.InvalidOperationException($"Factions: Union {side}, Frontier {-side}, tick {game.Ticks}: {error}");
            }
            return "Union site workshops, depot slots and Frontier field trucks hold for both map ends";
        }

        static string Slots(Force union,Force frontier)
        {
            int Gain(Force f)
            {
                var depot=new Site { Side=f.Side, Type=Works.Depot };
                int before=f.Slots;
                f.Sites.Add(depot);
                int gain=f.Slots-before;
                f.Sites.Remove(depot);
                return gain;
            }
            int a=Gain(union), b=Gain(frontier);
            return a==b+1 ? null : $"Depot slots gained: Union {a}, Frontier {b}, expected difference 1";
        }

        // Use one crew already on the job. Only change the source of support
        // between ticks, keeping travel time and the blueprint the same.
        static string Workshops(Skirmish game,Force f)
        {
            var crew=game.Teams(f.Side).Find(s=>s.Role==Role.Engineer);
            var group=game.Desk(f.Side).Units[crew.Id];
            var home=f.Sites[0];
            var at=crew.Position+Vector2.right*(1.5f*f.Side);
            var job=new Assignment { Side=f.Side, Type=Works.Bunker, Start=at, End=at };
            f.AddWork(crew.Work=job);
            int Preview() => game.BuildSeconds(job.Type,0,group,at);
            int plain=Preview();
            var truck=game.StageCheck(f.Side,Role.Workshop,at+Vector2.right*(9*f.Side)).Leader;
            int powered=Preview();
            const float workshopRate=1.35f;
            float perHand=job.Plan.Rate(crew.Role);
            float work=job.Total/(perHand*crew.People.Length);
            float travel=Vector2.Distance(group.Position,at)/crew.Stats.Speed;
            if (powered>=plain || plain!=Mathf.CeilToInt(work+travel) ||
                powered!=Mathf.CeilToInt(work/workshopRate+travel))
                return $"{f.Faction} preview truck/alone {powered}/{plain}s, expected "+
                    $"{Mathf.CeilToInt(work/workshopRate+travel)}/{Mathf.CeilToInt(work+travel)}s";

            string Step(string source,bool boosted)
            {
                int seconds=Preview(), expected=boosted ? powered : plain;
                bool workshop=game.WorkshopAt(f.Side,at);
                float before=job.Done;
                game.Tick();
                float gain=job.Done-before;
                float normal=job.Workers*Skirmish.Step*perHand;
                float target=boosted ? normal*workshopRate : normal;
                if (workshop!=boosted || seconds!=expected || job.Workers==0 || Mathf.Abs(gain-target)>.00001f)
                    return $"{f.Faction} {source}: workshop {workshop}/{boosted}, preview {seconds}/{expected}s, "+
                        $"work {gain}/{target} for {job.Workers} builders";
                return null;
            }

            if (Step("truck alone",true) is string truckError) return truckError;
            bool union=f.Faction==Faction.Union;
            home.Ammo=1;
            if (Step("main FOB + truck",true) is string stacked) return stacked;
            truck.Position=at+Vector2.right*(36*f.Side);
            if (Step("main FOB",union) is string main) return main;
            if (union)
            {
                home.Lost=true;
                if (Step("lost main FOB",false) is string lostHome) return lostHome;
                home.Lost=false;
                home.Capture=.1f;
                if (Step("contested main FOB",false) is string contestedHome) return contestedHome;
                home.Capture=0;
            }
            home.Ammo=0;
            if (Step("empty main FOB",false) is string empty) return empty;

            foreach (var type in new[]{Works.ForwardBase,Works.Depot,Works.Outpost})
            {
                var site=new Site { Side=f.Side, Type=type, Ammo=1,
                    Position=at+Vector2.up*((f.ResupplyReach-1)*f.Side) };
                if (!site.Node || site.Goal<=0) return type+": missing default stock target";
                site.Target=0;
                if (!site.Node || site.Goal!=0) return type+": delivery target changed site service";
                f.Sites.Add(site);
                if (Step(type.ToString(),union) is string active) return active;
                if (union)
                {
                    site.Lost=true;
                    if (Step($"lost {type}",false) is string lost) return lost;
                    site.Lost=false;
                    site.Capture=.1f;
                    if (Step($"contested {type}",false) is string contested) return contested;
                    site.Capture=0;
                    site.Ammo=0;
                    if (Step($"empty {type}",false) is string dry) return dry;
                    site.Ammo=1;
                    site.Position+=Vector2.up*(2*f.Side);
                    if (Step($"beyond {type} reach",false) is string far) return far;
                }
                f.Sites.Remove(site);
            }
            crew.Work=null;
            f.Works.Remove(job);
            return union ? Trench(game,f,truck) : null;
        }

        static string Trench(Skirmish game,Force f,Person workshop)
        {
            var mole=game.Teams(f.Side).Find(s=>s.Role==Role.Mole);
            var group=game.Desk(f.Side).Units[mole.Id];
            var job=new Assignment { Side=f.Side, Type=Works.Trench };
            job.Path.Add(mole.Position+Vector2.right*(2*f.Side));
            job.Path.Add(job.Path[0]+Vector2.right*(12*f.Side));
            job.Measure();
            f.AddWork(mole.Work=job);
            int Preview() => game.BuildSeconds(job.Type,job.Length,group,job.Start);
            int plain=Preview();
            bool before=game.WorkshopAt(f.Side,job.Start);
            game.Tick();
            float first=job.Done;
            f.Sites[0].Ammo=1;
            workshop.Position=job.Start+Vector2.right*(9*f.Side);
            int supported=Preview();
            bool after=game.WorkshopAt(f.Side,job.Start);
            game.Tick();
            float second=job.Done-first;
            mole.Work=null;
            f.Works.Remove(job);
            if (before || !after || plain<=0 || supported!=plain || first<=0 || !Mathf.Approximately(first,second))
                return $"Excavator trench with FOB + truck vs alone: workshop {after}/{before}, "+
                    $"preview {supported}/{plain}s, work {second}/{first}";
            return null;
        }

        // Keep other helpers out of the measurement. One member can still
        // report, the second is dead and the third needs stabilising.
        static Section Patients(Skirmish game,int side,Vector2 at)
        {
            var team=game.StageCheck(side,Role.Medic,at);
            team.Leader.Wound(false);
            team.Leader.Duty=Duty.Resting;
            team.Leader.RestUntil=int.MaxValue;
            team.People[1].Health=Condition.Dead;
            team.People[2].Wound(true);
            return team;
        }

        // Force a roll call on each side of the same truck. Keep the first
        // receipt visible even when another report would normally follow.
        static string Reports(Skirmish game,Section team,Section enemy)
        {
            int sent=game.Ticks+1;
            team.NextReport=enemy.NextReport=sent;
            game.Tick();
            team.NextReport=enemy.NextReport=int.MaxValue;
            int friendly=Radio.Delay(team,team.Company.Yard,true);
            int opposing=Radio.Delay(enemy,enemy.Company.Yard,false);
            for (int i=0;i<Mathf.Max(friendly,opposing);i++) game.Tick();
            var own=game.Desk(team.Side).Units[team.Id];
            var other=game.Desk(enemy.Side).Units[enemy.Id];
            if (own.ReportedAt!=sent || other.ReportedAt!=sent ||
                own.ReceivedAt!=sent+friendly || other.ReceivedAt!=sent+opposing)
                return $"Truck report at {sent}: Frontier received {own.ReceivedAt}/{sent+friendly}, "+
                    $"Union {other.ReceivedAt}/{sent+opposing} (sent {own.ReportedAt}/{other.ReportedAt})";
            return null;
        }

        static string Stations(Skirmish game,Force union,Force frontier)
        {
            var map=game.Map;
            var field=game.OpenField(Vector2.right,p=>!map.OnRoad(p) && !map.OnRoad(p-Vector2.right*6) &&
                map.Routes.OpenSegment(p,p-Vector2.right*11,Travel.Wheel) &&
                map.Routes.Free(p+Vector2.down*8,Travel.Wheel));
            var park=field-Vector2.right*6;
            var other=game.StageCheck(union.Side,Role.Hauler,park);
            var enemy=Patients(game,union.Side,field+Vector2.up*8);
            game.Tick();
            if (game.FieldStation(other) || game.MobileRelay(enemy) || enemy.Leader.Aid!=0)
                return $"Union truck provided radio {game.MobileRelay(enemy)} or aid {enemy.Leader.Aid}, expected false/0";

            // All nearby Union observers are now down. Their command post
            // should learn nothing about a Frontier truck in the same place.
            other.Safe=true;
            enemy.Leader.Wound(true);
            game.Viewer=union.Side;
            var opposing=game.OwnDesk;
            int contacts=opposing.Contacts.Count;
            int side=frontier.Side;
            var team=Patients(game,side,park+Vector2.right*(frontier.TruckReach-1));
            var truck=game.StageCheck(side,Role.Hauler,park);
            var driver=truck.Leader;
            var group=game.Desk(side).Units[truck.Id];
            var patient=team.Leader;
            var dead=team.People[1];
            dead.Position=field+Vector2.down*3;
            var vehicle=game.StageCheck(side,Role.Warden,field+Vector2.down*8).Leader;
            vehicle.Wound(false);
            vehicle.Health=Condition.Injured;

            float Aid()
            {
                float before=patient.Aid;
                game.Tick();
                return patient.Aid-before;
            }

            string Inactive(string reason)
            {
                bool radio=game.MobileRelay(team);
                float aid=Aid();
                return radio || aid!=0 ? $"{reason}: radio {radio}, aid {aid}, expected false/0" : null;
            }

            truck.Reserve=0;
            if (Inactive("Empty truck") is string empty) return empty;
            // Remove the post before ticking so its own care cannot hide
            // the difference between the empty and the stocked truck.
            var post=new Site { Type=Works.Outpost, Side=side, Position=patient.Position };
            frontier.Sites.Add(post);
            bool cut=game.RadioCut(post);
            truck.Reserve=truck.Capacity;
            bool linked=!game.RadioCut(post);
            frontier.Sites.Remove(post);
            if (!cut || !linked)
                return $"Remote post radio with empty/stocked truck {!cut}/{linked}, expected false/true";
            float rate=Aid();
            bool own=game.MobileRelay(team), crossed=game.MobileRelay(enemy);
            if (!game.FieldStation(truck) || !own || crossed || rate<=0 || enemy.Leader.Aid!=0 ||
                patient.TreatedAt!=game.Ticks)
                return $"Parked truck: Frontier/Union radio {own}/{crossed}, aid {rate}/{enemy.Leader.Aid}";
            MedbayReport.Treat(patient,null,game.Ticks+1);
            patient.ReceiveAid(rate);
            float extra=Aid();
            float next=Aid();
            if (extra!=0 || Mathf.Abs(next-rate)>.000001f)
                return $"Truck aid after prior treatment: same tick {extra}/0, next tick {next}/{rate}";
            if (Reports(game,team,enemy) is string report) return report;
            if (dead.Health!=Condition.Dead || dead.Aid!=0 || vehicle.Aid!=0 ||
                dead.TreatedAt>=0 || vehicle.TreatedAt>=0 ||
                vehicle.Injuries!=1 || vehicle.Health!=Condition.Injured)
                return $"Truck aid, fallen/vehicle {dead.Aid}/{vehicle.Aid}, treatment ticks "+
                    $"{dead.TreatedAt}/{vehicle.TreatedAt}, damage {vehicle.Injuries}/1";
            var visible=new System.Collections.Generic.List<VisibleEnemy>();
            game.VisibleEnemies(1,visible);
            if (opposing.Contacts.Count!=contacts || visible.Count!=0)
                return $"Hidden station: Union contacts {opposing.Contacts.Count}/{contacts}, visible {visible.Count}/0";

            patient.Position+=Vector2.right*2;
            if (Inactive("Beyond truck reach") is string range) return range;
            patient.Position-=Vector2.right*2;
            // Same west road as MarchSurface. Move the receiver with the
            // truck so that distance cannot explain a loss of service.
            var road=new Vector2(14,94);
            if (!map.OnRoad(road)) return $"Missing road at {road}, parking at {park}";
            var inside=patient.Position;
            driver.Position=road;
            patient.Position=road+Vector2.right*8;
            if (Inactive("Parked on road") is string onRoad) return onRoad;
            driver.Position=park;
            patient.Position=inside;
            driver.Velocity=Vector2.right;
            if (Inactive("Rolling without a route") is string rolling) return rolling;
            driver.Stalled=true;
            if (Inactive("Travel pending at rest") is string pending) return pending;
            driver.Stalled=false;
            truck.Isolated=true;
            if (Inactive("Isolated truck") is string isolated) return isolated;
            truck.Isolated=false;
            truck.Wiped=true;
            if (Inactive("Lost crew") is string lost) return lost;
            truck.Wiped=false;
            var target=game.Desk(side).Units[team.Id];
            if (game.AssignSupply(group,frontier.Sites[0],target:target) is string error)
                return $"Truck {truck.Id} to group {team.Id} refused: {error}";
            if (Inactive("Parked on supply run") is string assigned) return assigned;
            game.CancelSupply(group);
            if (!driver.Accept(map,park-Vector2.right*5,driver.LastOrder) || !driver.Walking)
                return $"Truck route from {park} to {driver.Goal} failed, {driver.StepsLeft} steps";
            if (Inactive("Moving truck") is string moving) return moving;
            driver.StandDown(game.Ticks);
            driver.Position=park;
            float resumed=Aid();
            if (!game.MobileRelay(team) || Mathf.Abs(rate-resumed)>.000001f)
                return $"Reparked truck: radio {game.MobileRelay(team)}/true, aid {resumed}/{rate}";

            var clinic=new Site { Side=side, Type=Works.Clinic, Position=patient.Position+Vector2.up*9 };
            frontier.Sites.Add(clinic);
            truck.Reserve=0;
            float alone=Aid();
            truck.Reserve=truck.Capacity;
            float both=Aid();
            if (alone<=rate || Mathf.Abs(alone-both)>.000001f ||
                patient.Medbay!=game.Medbay(clinic) || patient.TreatedAt!=game.Ticks)
                return $"Best single treatment: truck {rate}, clinic {alone}, both {both}, treated tick {patient.TreatedAt}/{game.Ticks}";

            // A single tick can stabilise a casualty. No second provider
            // should begin healing the new injury during that same tick.
            patient.Wound(true);
            patient.Aid=1-alone*.5f;
            game.Tick();
            if (patient.Health!=Condition.Injured || patient.Aid!=0)
                return $"Same-tick treatment: {patient.Health}/Injured, extra aid {patient.Aid}/0";
            frontier.Sites.Remove(clinic);
            driver.Health=Condition.Dead;
            if (Inactive("Dead driver") is string deadDriver) return deadDriver;

            // An order can be in flight before the replacement starts moving.
            var replacement=game.StageCheck(side,Role.Hauler,field);
            var record=game.Desk(side).Units[replacement.Id];
            if (!record.FieldStation || !game.MobileRelay(team) || !game.Move(record,park-Vector2.right*5) ||
                !replacement.AwaitingOrder(record) || replacement.Leader.TravelPending)
                return $"Replacement order: issued {record.Issued}, received {replacement.LastReceived}";
            if (Inactive("Move order pending") is string orderPending) return orderPending;
            // Keep the last known status until a newer roll call arrives.
            if (!record.FieldStation) return "A pending move changed station status before the report";
            int sentAt=game.Ticks;
            replacement.NextReport=sentAt+1;
            for (int i=0;i<30*Production.TicksPerSecond && record.ReportedAt<=sentAt;i++) game.Tick();
            if (record.ReportedAt<=sentAt || record.FieldStation)
                return "A truck still reported a field station after leaving";
            return null;
        }
    }
}
