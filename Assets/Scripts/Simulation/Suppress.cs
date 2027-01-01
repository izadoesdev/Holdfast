using UnityEngine;

namespace Siltline
{
    // Where a squad keeps firing until told otherwise. If the enemy holds something there, the fire goes to the places he holds it from.
    internal struct AreaFire
    {
        internal Vector2 at;
        internal IStrongpoint target;
        // Only what goes in through a window gets past its walls.
        internal readonly Structure house => target as Structure;
        // Where our own people set off from. The places that look onto it come first.
        internal Vector2? lane;
        // When the order came, until when everybody fires hard, and when somebody could last still put a round on the mark.
        internal int since, hard, open;
        // The first hard burst of fire is over.
        internal bool steady;
        internal readonly void Hash(ref Skirmish.LanHash h)
        {
            h.Exact(at); h.Add(target?.Places ?? -1);
            h.Add(since); h.Add(hard); h.Add(open); h.Add(steady); h.Point(lane);
        }

        internal readonly int OpensAt(Person p) => since+4+p.CombatTiming*7%13;
        // What nobody spends on that, from the first round on.
        internal static int Reserve(int capacity) => capacity/3;
    }

    internal sealed partial class Section
    {
        internal AreaFire? SuppressArea;
        // Riflemen, gunners and hulls with a machine gun can keep a place under fire.
        internal bool CanCover => CanSuppress || Party<0 && Role is Role.Tank or Role.IFV or Role.AFV or Role.Warden;
    }

    internal sealed partial class Person
    {
        // Has a part in the squad's area fire. The last third of anyone's ammunition is not for that.
        // A cannon has none: the machine guns beside it and on the roof see to it.
        internal bool OnMark => Team.FireMark is { } area && !Cannoneer && (Team.SuppressArea.HasValue || Team.Vehicle!=null || AnswersFire) && !LauncherCalled && Ammo>AreaFire.Reserve(LoadLimit) &&
            (area.at-Aperture).sqrMagnitude<=RangeSquaredTo(null,false) && (!Inside || AtPost && Building.Faces(Post,area.at,readOnly:true));
        bool Cannoneer => Team.Role is Role.Tank or Role.IFV;

        // Fire stays on the mark unless somebody comes close or has this soldier under fire from anywhere else.
        // A cannon also takes whoever shows himself there, and armour anywhere.
        internal bool Strays(Person enemy,float distanceSquared,int tick,bool attacked)
        {
            if (Team.SuppressArea is not { } area || !(OnMark || Cannoneer) || distanceSquared<=Look.CloseSquared) return false;
            const float clear=2*Laws.PassRadius;
            if (area.target?.Contains(enemy.Position,0) ?? (enemy.Aperture-area.at).sqrMagnitude<=clear*clear) return !Cannoneer;
            return !attacked && !enemy.Threatens(this,tick) && !(Cannoneer && enemy.Team.Armored);
        }

        // The point the crew's turret is laid on, found anew every tick.
        internal Vector3? Raking;
        // The scout drone he shot down: where it was hit, its speed over the ground and when.
        internal (Vector3 at,Vector3 speed,int since)? ShotDown;
        // The window or other place the main gun is on, counted from one. Negative once its string is over.
        internal int RakeWindow;

        internal void ForgetWindows()
        {
            RakeWindow=0;
            if (Stations!=null)
                for (int i=0;i<Stations.Length;i++) Stations[i].Window=0;
        }

        // Free to give up this patch of ground for a better one a few steps away.
        internal bool CanTakePlace(int tick) => Mobile && !TravelPending && !Pinned && !Inside && !InTrench && Building==null &&
            Duty==Duty.Waiting && !Serving && !(Sheltered && UnderFire(tick)) && patient==null && Helper==null &&
            Team.Work==null && tick>=DiveUntil && tick>=ThrowUntil && tick>=FireUntil;

        internal void TakePlace(Battlefield map,Vector2 spot)
        {
            // The rest of the march formation closes on the new place, not on the old one.
            if (OnMarch) MarchGoal=spot;
            Goal=spot;
            Route(map,spot,Duty.Moving);
        }
    }

    public sealed partial class Skirmish
    {
        // Nobody fires at ground another squad has come this close to, unless that squad is this far to the side of the shot.
        // Windows have a distance of their own, 2 m: with this one the fire stops before anybody is across the street, and 192
        // attacks on a house win 40, 58 and 109 instead of 173, 174 and 190.
        const float LiftRange=20, ShiftClearance=15;
        // Everybody fires hard at first, then in turn. A mark nobody can reach any more is dropped.
        internal const int HardFire=2*Laws.OpeningSeconds*Production.TicksPerSecond;
        const int SuppressionLapse=2*Laws.RefreshSeconds*Production.TicksPerSecond;
        const int PlaceTurn=2*Production.TicksPerSecond;
        // Silent this long, a soldier looks for a place in the line that has a clear shot.
        const int MaskedWait=2*Production.TicksPerSecond;
        Battlefield.SurveyMask suppressionSurvey;

        void SurveyForSuppression(int side)
        {
            suppressionSurvey??=new Battlefield.SurveyMask(Map);
            suppressionSurvey.Refresh(sides,side);
        }

        internal string SuppressAreaOrder(Group unit,Vector2 at,bool apply,Vector2? lane=null,IStrongpoint target=null)
        {
            if (!CanCover(unit)) return "Select infantry, gunners or an armed vehicle";
            if (!Map.Size.Inside(at)) return "Choose ground inside the battlefield";
            var team=Team(unit);
            // The cursor must not probe for hidden trucks, works or supply sites.
            SurveyForSuppression(unit.Side);
            target??=SuppressedHouse(at,unit.Side);
            if (target!=null) at=target.Center;
            var order=new AreaFire { at=at, target=target, lane=target!=null ? lane : null, since=Ticks, hard=Ticks+HardFire, open=Ticks };
            bool armed=false,loaded=false,inRange=false,clear=false;
            foreach (var p in team.People)
            {
                if (!p.WeaponAvailable) continue;
                bool mounted=team.Vehicle!=null;
                // A held gun can take a mark now and open up when released.
                float reach=mounted && !p.CrewLost ? RakeRange(p,includeHeld:true) : 0;
                armed|=p.Ammo>0;
                if (mounted ? reach==0 : p.Ammo<=AreaFire.Reserve(p.LoadLimit)) continue;
                loaded=true;
                if (DistanceSquared(at,p.Aperture)>(mounted ? reach*reach : p.RangeSquaredTo(null,false))) continue;
                inRange=true;
                var look=new Look(p,Ticks,true);
                bool aimed=mounted ? RakeAim(look,order,reach,out var end,suppressionSurvey) :
                    SuppressionAim(look,order,out end,suppressionSurvey,Knee(p));
                if (aimed)
                {
                    clear=true;
                    if (target==null && !SafeSuppression(p,look.Eye,at,at)) continue;
                    if (mounted ? CrewLaneTaken(look,MainCradle(p,at),end,order.house) :
                        !ClearLane(look,SuppressionMuzzle(p),end,false,out _)) continue;
                }
                // Another window of the same house can look the right way.
                else if (mounted || !p.Inside || p.Building.Response(p,Map,(order.at,null),area:order)<0) continue;
                if (apply) Take();
                return null;
            }
            return !loaded ? armed && team.Vehicle==null ? "Only the last third of the ammunition is left" : "No shooter ready with ammunition" : !inRange ? Distant :
                clear || target!=null && target.Masked(this,team.Leader)!=0 ? "Friendlies in the line of fire" : "No clear line of fire";

            void Take()
            {
                CancelWatch(team);
                team.DirectFire(Ticks);
                foreach (var member in team.People)
                {
                    member.DropContact(Ticks);
                    member.ForgetWindows();
                }
                team.SuppressArea=order;
            }
        }

        internal bool CanCover(Group g) => Able(g) && Team(g).CanCover;

        // An enemy post that nobody has reported must not show under the cursor.
        Structure SuppressedHouse(Vector2 at,int side) => Map.StructureAt(at,.6f) is { Holdable:true } b && b.HasPort(0) &&
            (b.Service==null || b.Service.SeenBy(side)) ? b : null;

        // The order stands until a new one or until nobody can reach the mark. While an advance of our own masks it, it is kept:
        // without it the squad would go back to aimed fire at the same spot.
        void ReviewSuppression()
        {
            foreach (var roster in rosters)
            foreach (var team in roster)
            {
                if (team.SuppressArea is not { } order) continue;
                if (team.HoldFire || team.Safe || team.Wiped || team.Isolated || team.Riding!=null || order.house?.Entered(team.Side)==true)
                { team.SuppressArea=null; continue; }
                if ((Ticks+team.Id)%10!=0) continue;
                if (order.house!=null && order.lane==null)
                    foreach (var attack in assaults)
                        if (attack.House==order.house && attack.Runners.Side==team.Side && attack.Step==AssaultStep.Running)
                        {
                            order.hard=Ticks+HardFire;
                            break;
                        }
                order.steady=Ticks>=order.hard;
                if (order.house is { Holdable:false }) order.target=null;
                if (MarkOpen(team,order)) order.open=Ticks;
                GetOnLine(team,order);
                team.SuppressArea=order.steady && Ticks-order.open>=SuppressionLapse ? null : order;
            }
        }

        bool MarkOpen(Section team,in AreaFire order)
        {
            if (order.target is { } held && held.Open(this,team.Side) && held.Masked(this,team.Leader)!=0) return true;
            foreach (var p in team.People)
            {
                if (!p.Mobile) continue;
                if (order.target==null && DistanceSquared(p.Position,order.at)<=Laws.PassRadius*Laws.PassRadius) return false;
                if (team.Vehicle!=null)
                {
                    float reach=RakeRange(p,includeHeld:true);
                    if (reach>0 && (p.Walking || RakeAim(new Look(p,Ticks,true),order,reach,out _))) return true;
                }
                else if (p.Inside && p.Relief>=0 || p.OnMark &&
                    (p.Pinned || p.Ducked || p.Walking || SuppressionAim(new Look(p,Ticks,true),order,out _,shift:Knee(p)))) return true;
            }
            return false;
        }

        // A halted squad stands in a cluster, so the rear men have a comrade's back in front of the muzzle.
        // One at a time they move over until everybody has a lane of his own.
        void GetOnLine(Section team,in AreaFire order)
        {
            if (!team.Stats.Human || StaysAtVehicle(team)) return;
            foreach (var p in team.People)
            {
                if (!p.OnMark || p.Ducked || !p.CanTakePlace(Ticks) || Ticks-Mathf.Max(order.since,p.LastSuppression)<MaskedWait) continue;
                var look=new Look(p,Ticks,true);
                if (SuppressionAim(look,order,out var end,shift:Knee(p)) && ClearLane(look,FiringPoint(p),end,false,out _)) continue;
                if (FiringPlace(p,order) is not { } spot) continue;
                p.TakePlace(Map,spot);
                return;
            }
        }

        // The nearest free ground to either side with a view of the mark and nobody in front of or behind it.
        Vector2? FiringPlace(Person p,AreaFire order)
        {
            var muzzle=FiringPoint(p);
            return StepPlace(p,order.at,SideStep,spot =>
            {
                var look=new Look(p,Ticks,spot);
                var shift=Rise(p,spot)+Knee(p);
                return SuppressionAim(look,order,out var end,shift:shift) && !FriendlyInLane(look,muzzle+shift,end);
            });
        }

        // From where he stands to that spot, with the ground under it.
        Vector3 Rise(Person p,Vector2 spot) => (spot-p.Position).World(p.Team.Stats.Human ?
            p.SightGround(Map,spot)-p.SightGround(Map,p.Position) : Map.Bed(spot)-Map.Bed(p.Position));

        // Nine metres on foot, two of its own lengths for a vehicle.
        internal const float SideStep=6*Person.BodyReach;
        // Across the line first, then slanting towards the mark, straight on, and last back from it.
        static readonly int[] StepWays={ 90,-90,45,-45,0,135,-135,180 };

        static readonly int[] GunWays={ 0,180,45,-45,135,-135,90,-90 };

        // The nearest free ground within this distance from which it works, in nobody's line and not out of his cover.
        Vector2? StepPlace(Person p,Vector2 mark,float reach,System.Func<Vector2,bool> works,bool gun=false)
        {
            var from=p.Position;
            if (gun && p.Driver is { } vehicle)
            {
                // Clear a near obstruction by a half-width at a time. Prefer keeping the hull straight at equal distance.
                for (float d=vehicle.Half.y;d<=reach;d+=vehicle.Half.y)
                foreach (int angle in GunWays)
                {
                    var spot=from+Person.Rotate(p.Facing,angle)*d;
                    if (Free(spot)) return spot;
                }
                return null;
            }
            var ahead=(mark-from).normalized;
            float stride=p.Driver is { } hull ? 2*hull.HalfLength : Person.BodyReach;
            // Men spread to both sides. Vehicles abreast all try the same side first, so that none drives into the next.
            int flip=p.Driver==null && (p.ScanTurn&1)==0 ? 1 : -1;
            for (int way=0;way<StepWays.Length;way+=2)
            for (int i=2;i<2*Mathf.RoundToInt(reach/stride)+2;i++)
            {
                var spot=from+Person.Rotate(ahead,StepWays[way+(i&1)]*flip)*((i/2)*stride);
                if (Free(spot)) return spot;
            }
            return null;

            bool Free(Vector2 spot)
            {
                if (!Map.Size.Inside(spot) || !Map.Routes.OpenSegment(from,spot,p.Team.Stats.Travel) ||
                    (p.Driver is { } driver ? !Map.Routes.ParkingRoom(spot,(spot-from).normalized,driver.Half,from,true) :
                        !Map.Routes.ParkedClear(from,spot,Travel.Foot) || !Map.RoomFor(p,spot,reserved:true) ||
                        p.Sheltered && !p.CoveredHere(Map,spot,Ticks))) return false;
                return !InMatesLine(p,spot,mark) && works(spot);
            }
        }

        static bool InMatesLine(Person p,Vector2 spot,Vector2 mark)
        {
            foreach (var mate in p.Team.People)
            {
                if (mate==p || mate.Health==Condition.Dead) continue;
                var place=mate.Walking ? mate.Destination : mate.Position;
                if (Battlefield.DistanceToLine(place,spot,mark)<Person.BodyReach ||
                    Battlefield.DistanceToLine(spot,place,mark)<Person.BodyReach) return true;
            }
            return false;
        }

        // Whoever sees an enemy but has our own people, a vehicle or a bank before the muzzle gives them two seconds to clear.
        // Then he takes a step for the shot. Still on his feet he takes it at once, before he lies down, if the one in his way
        // stands still: one stride, where crawling clear and coming round again takes longer than those two seconds.
        // Whoever was told to fire at somebody goes round the corner for him, a launcher team also for armour that has been reported.
        void LookPast(Person p,bool aims,Person masked)
        {
            if (aims || masked==null && !p.HasNews(Ticks)) p.MaskedSince=0;
            else if (masked!=null && p.MaskedSince==0) p.MaskedSince=Ticks;
            if (!aims && masked!=null && (Ticks-p.MaskedSince>=MaskedWait || p.Upright(Ticks)) &&
                !Passing(p,masked)) StepForShot(p,masked);
            if (!aims && masked==null && p.Team.Stats.Human && p.Team.ForcedTarget is Sighting mark && Sighting.Recent(mark.At,-1,Ticks) &&
                PersonIndex(mark.Key) is >=0 and var index && p.CanFireAt(people[index])) StepForShot(p,people[index]);
            if (!aims && masked==null && p.Launcher && CanStepForShot(p) && ReportedArmor(p) is Sighting report)
                TakeStep(p,StepPlace(p,report.Position,LocalReach,ReachOf(p,report)));
        }

        bool Passing(Person p,Person foe)
        {
            bool wait=Ticks-p.MaskedSince<MaskedWait;
            if (p.Driver==null && !wait) return false;
            var look=new Look(p,Ticks);
            var to=DirectPoint(foe);
            var from=FiringPoint(p);
            var mate=FriendInLane(look,from,to);
            if (p.Driver!=null && mate==null && foe.Team.Stats.Human)
            {
                // A rifleman in the spread can veto the shot without touching the centre line.
                var muzzle=Muzzle(p,ref from,to,(to-from).Ground().normalized,out _,PrimaryExit(p));
                mate=FriendNearLane(look,muzzle,to);
            }
            return mate!=null && (p.Driver!=null && mate.Team.Stats.Human || wait && mate.Velocity!=Vector2.zero);
        }

        // One man of a squad at a time, and the next one only once he stands there.
        bool CanStepForShot(Person p)
        {
            var team=p.Team;
            if (Ticks<team.NextStep || p.OnLocalStep || !p.CanStepAside(Ticks) || !p.WeaponAvailable || p.CrewLost || p.Pinned ||
                p.InTrench || p.Sheltered && p.UnderFire(Ticks) || team.HoldFire || team.SuppressArea.HasValue ||
                SteeringMissile(p) || StaysAtVehicle(team)) return false;
            foreach (var mate in team.People)
                if (mate.OnLocalStep && mate.TravelPending) return false;
            return true;
        }

        bool StepForShot(Person p,Person foe)
        {
            if (!CanStepForShot(p)) return false;
            return TakeStep(p,StepPlace(p,foe.Position,p.Driver is { } hull ? 4*hull.HalfLength : SideStep,ShotAt(p,foe),gun:true));
        }

        // What a step is looked for with. Methods of their own, so the object is made only when a step is.
        System.Func<Vector2,bool> ShotAt(Person p,Person foe) => spot=>HasShotFrom(p,spot,foe);
        System.Func<Vector2,bool> ReachOf(Person p,Sighting report) => spot=>ReachesReport(p,spot,report);

        bool TakeStep(Person p,Vector2? spot)
        {
            p.Team.NextStep=Ticks+2*MaskedWait;
            if (spot is not { } at || !p.TakeLocalStep(Map,at,Ticks)) return false;
            p.MaskedSince=0;
            return true;
        }

        bool HasShotFrom(Person p,Vector2 spot,Person foe)
        {
            var look=new Look(p,Ticks,spot);
            if (DistanceSquared(spot,foe.Aperture)>p.RangeSquared || !look.Sees(Map,foe,retainWitness:false)) return false;
            Vector3? start=null;
            if (p.Driver==null || p.Team.Vehicle?.Gun==null) return !FriendlyBlocks(look,foe,ref start,out _,out _,shift:Rise(p,spot));

            var end=DirectPoint(foe);
            var heading=(spot-p.Position).normalized;
            if (Vector2.Dot(heading,p.Facing)<0) heading=-heading;
            if (!GunPosition(p,spot,heading,end,out var cradle) || !KeepsBlock(p.Place,spot,p) ||
                !p.Driver.CanReverse(Map.Routes,p.Position,spot)) return false;
            var shift=cradle-RoofCradle(p,(end.Ground()-spot).normalized,PrimaryExit(p));
            return !FriendlyBlocks(look,foe,ref start,out _,out _,shift:shift) &&
                ShotPath.Remaining(Map,cradle,end,false,0,0,this,p,foe).Passed && !ExposesHull(p,spot);
        }

        bool ExposesHull(Person hull,Vector2 to)
        {
            var from=hull.Position;
            int steps=Mathf.CeilToInt((to-from).magnitude/hull.Driver.Half.y);
            for (int i=steps;i>0;--i)
                if (Watched(hull.Team,Vector2.Lerp(from,to,(float)i/steps),from:from)) return true;
            return false;
        }

        Sighting? ReportedArmor(Person p)
        {
            Sighting? nearest=null;
            float limit=Laws.Square(p.Range+LocalReach);
            if (!p.HasTube || RadioOverride(p.Team.Side,p.Position)==false) return null;
            foreach (var report in Desk(p.Team.Side).Contacts.Values)
            {
                float d=DistanceSquared(p.Position,report.Position);
                if (!report.Armored || d>limit || d==limit && nearest?.Key<report.Key || !Desk(p.Team.Side).IsContact(report,Ticks) ||
                    !Person.DirectWeapon(p.Member,report.Vehicle,airborne:report.Airborne)) continue;
                nearest=report;
                limit=d;
            }
            return nearest;
        }

        bool ReachesReport(Person p,Vector2 spot,in Sighting report)
        {
            var look=new Look(p,Ticks,spot);
            if (DistanceSquared(spot,report.Position)>p.RangeSquared || !look.Covers(Map,report)) return false;
            // The rocket needs more room beside the corner than the eye does.
            var from=FiringPoint(p)+Rise(p,spot);
            var end=HullPoint(report.Shape,report.Facing,from,report.Position.World(Map.Natural(report.Position)+TorsoHeight(false,default)));
            bool lofted=Lofted(p);
            var path=ShotPath.Toss(Map,from,end,ShotPath.Arc(end-from,lofted));
            return !path.Blocked && !path.Outside && !FriendlyInLane(look,from,end,rocket:true,lofted:lofted);
        }

        internal Vector3 SuppressionMuzzle(Person p) => p.MountedNest!=null ? GunTip(p) : FiringPoint(p);

        // How much higher he can hold his rifle if he gets up on one knee.
        internal Vector3 Knee(Person p) => p.CanKneel(Ticks) ? Vector3.up*(TorsoHeight(true,Stance.Crouch)-p.RifleHeight(Ticks)) : default;

        bool SuppressionAim(Look look,in AreaFire order,out Vector3 end,Battlefield.SurveyMask survey=null,Vector3 shift=default) =>
            AreaAim(look,order,SuppressionMuzzle(look.Observer)+shift,look.Observer.RangeSquared,out end,survey);

        bool AreaAim(Look look,in AreaFire order,Vector3 muzzle,float reach2,out Vector3 end,Battlefield.SurveyMask survey=null)
        {
            if (order.target!=null) return PlaceAim(look,order,muzzle,reach2,out end,survey);
            return PatchAim(look,order.at,muzzle,out end,survey);
        }

        bool PatchAim(in Look look,Vector2 at,Vector3 muzzle,out Vector3 end,Battlefield.SurveyMask survey)
        {
            var p=look.Observer;
            var sight=look;
            float ground=Map.SightBase(at,null,survey);
            // The eyes may clear a sandbag while the lower barrel still hits it.
            bool Clear(float h) => sight.Reaches(Map,at,h,survey:survey) && (p.AtPost ||
                Map.SurveyGeometry(muzzle.Ground(),muzzle.y,at,ground+h,survey));
            float low=Map.BoardLift(at)+.08f;
            end=at.World(ground+low);
            if (Clear(low)) return true;

            // A hidden patch beyond an intervening wall is still out of sight.
            // Only lift the burst over the lip of the ordered patch itself.
            float high=Map.Natural(at)+TorsoHeight(true,Stance.Stand)-ground;
            var edge=Vector2.MoveTowards(at,look.Eye,Laws.PassRadius);
            if (high<=low || !Clear(high) ||
                !look.Reaches(Map,edge,Map.BoardLift(edge)+.08f,survey:survey)) return false;
            while (high-low>.02f)
            {
                float mid=(low+high)*.5f;
                if (Clear(mid)) high=mid;
                else low=mid;
            }
            end=at.World(ground+high);
            return true;
        }

        internal static float HeadHeight(Battlefield map,Vector2 at) => BodyHeight(map,at,true,Stance.Stand)+HeadOffset;

        // At the head of somebody standing in a trench there. Seen along the trench, its near end hides the ground but not him.
        internal bool HeadAim(in Look look,Vector2 at,Vector3 muzzle,out Vector3 end,Battlefield.SurveyMask survey)
        {
            float head=HeadHeight(Map,at);
            end=at.World(Map.SightBase(at,null,survey)+head);
            return look.Reaches(Map,at,head,survey:survey) && (look.Observer.AtPost ||
                Map.SurveyGeometry(muzzle.Ground(),muzzle.y,at,end.y,survey));
        }

        // The squad shares out the places in front of it and moves on to the next one every two seconds.
        // Every other turn goes to one where somebody has been reported, the rest first to those above our own people's lane.
        bool PlaceAim(in Look look,in AreaFire order,Vector3 muzzle,float reach2,out Vector3 end,Battlefield.SurveyMask survey)
        {
            var target=order.target;
            var p=look.Observer;
            int turn=Ticks/PlaceTurn+p.ScanTurn;
            ulong open=Facing(target,look.Eye,reach2)&~target.Masked(this,p), first=order.lane is { } lane ? open&Facing(target,lane) : 0;
            ulong manned=open&Reported(target,p.Team.Side);
            // As the defenders leave the windows to meet a breach, sweep the openings instead of topping up old reports.
            if (Desk(p.Team.Side).Units[p.Team.Id].Assault is { } plan && plan.Target==target &&
                !(plan.House is { Contested:true } house && house.Raid.For(p.Team)))
                for (ulong left=manned;Needed(plan,left) is >=0 and var place;left&=~(1ul<<place))
                    if (target.Aim(this,look,place,muzzle,out end,survey)) return true;
            if ((turn&1)==0 && manned!=0) first=(first&manned)!=0 ? first&manned : manned;
            return InTurn(look,target,first,first==0 ? 0 : turn>>1,muzzle,out end,survey) ||
                InTurn(look,target,open&~first,turn,muzzle,out end,survey);
        }

        // Where a round does most by the attack's own estimate: on somebody held down as soon as there is room for the whole of it,
        // then on whoever is nearest to going down. -1 with all of them held down for now.
        static int Needed(AssaultPlan plan,ulong places)
        {
            float refresh=Laws.PassStrain(0,true)*Laws.ExposedShare(Stance.Stand,true), most=0;
            int next=-1;
            for (int i=0;i<plan.Pressure.Length;i++)
            {
                if ((places>>i&1)==0) continue;
                var (_,strain,pinned)=plan.Pressure[i];
                float need=!pinned ? 1+strain : strain+refresh<=1 ? 3 : 0;
                if (need<=most) continue;
                most=need;
                next=i;
            }
            return next;
        }

        // The first of these places the gun can put a round into, beginning with the one whose turn it is.
        bool InTurn(in Look look,IStrongpoint target,ulong places,int turn,Vector3 muzzle,out Vector3 end,Battlefield.SurveyMask survey)
        {
            int count=Bits(places);
            for (int i=0;i<count;i++)
            {
                int skip=(turn+i)%count, place=0;
                for (;(places>>place&1)==0 || skip-->0;place++) { }
                if (target.Aim(this,look,place,muzzle,out end,survey)) return true;
            }
            end=default;
            return false;
        }

        float WindowHeight(Vector2 at,Structure house,int post,Battlefield.SurveyMask survey,out float height)
        {
            height=house.Storey(post)+house.PortHeight(post);
            return Map.SightBase(at,house,survey)+house.Floor+height;
        }

        internal bool OpenWindow(in Look look,Structure house,int post,Vector3 muzzle,out Vector3 end,Battlefield.SurveyMask survey)
        {
            var at=house.PortOrigin(post);
            end=at.World(WindowHeight(at,house,post,survey,out float height));
            return look.Reaches(Map,at,height,house,post,survey) && (look.Observer.AtPost ||
                Map.SurveyGeometry(muzzle.Ground(),muzzle.y,at,end.y,survey,null,house));
        }

        // Places as bits: those that look towards a point, and those where this side has a report of somebody.
        static ulong Facing(IStrongpoint target,Vector2 from,float reach2=float.MaxValue)
        {
            ulong places=0;
            for (int i=target.Places-1;i>=0;i--)
                if (target.Faces(i,from) && DistanceSquared(target.Place(i),from)<=reach2) places|=1ul<<i;
            return places;
        }

        ulong Reported(IStrongpoint target,int side)
        {
            ulong places=0;
            foreach (var seen in Desk(side).Contacts.Values)
                if (target.PlaceOf(seen) is var place && place>=0) places|=1ul<<place;
            return places;
        }

        // Fire moves on from a window with one of our own people beside it, or inside on its floor. A house we hold is no target.
        // Below the others we pass: their rounds go over our heads, and each is traced against everybody in its way.
        internal ulong OwnWindows(Structure house,int side)
        {
            const float beside=2;
            if (!Hostile(house.Side,side)) return ~0ul;
            ulong windows=0;
            foreach (var squad in Allies(side))
            {
                if (squad.Safe || squad.Isolated || squad.Riding!=null) continue;
                foreach (var mate in squad.People)
                {
                    if (mate.Health==Condition.Dead || mate.Recovered) continue;
                    bool inside=mate.Inside && mate.Building==house;
                    if (!inside && !house.Contains(mate.Position,beside)) continue;
                    float height=DirectPoint(mate).y-Map.SightBase(house.Center,house)-house.Floor;
                    for (int i=Mathf.Min(64,house.Holders.Length)-1;i>=0;i--)
                        if (house.HasPort(i) && Mathf.Abs(house.Storey(i)+house.PortHeight(i)-height)<FloorTolerance &&
                            (inside || DistanceSquared(house.PortOrigin(i),mate.Position)<=beside*beside)) windows|=1ul<<i;
                }
            }
            return windows;
        }

        // A crew keeps its gun on one place for a whole string and then swings to the next: the one where somebody
        // showed himself last, above our own people's lane before any other.
        bool CrewAim(in Look look,in AreaFire order,Vector3 muzzle,float reach,int gun,ref int window,out Vector3 end)
        {
            var hull=look.Observer;
            if (order.target is not { } target)
                return AreaAim(look,Traversed(hull,order,gun),muzzle,reach*reach,out end);
            ulong open=Facing(target,look.Eye,reach*reach)&~target.Masked(this,hull);
            if (window>0 && (open>>window-1&1)!=0 && target.Aim(this,look,window-1,muzzle,out end)) return true;
            int last=Mathf.Abs(window)-1, best=-1, freshest=int.MinValue;
            ulong above=order.lane is { } lane ? Facing(target,lane) : 0;
            foreach (var seen in Desk(hull.Team.Side).Contacts.Values)
            {
                int place=target.PlaceOf(seen);
                if (place<0 || (open>>place&1)==0) continue;
                int at=seen.At+((above>>place&1)!=0 ? 10*Production.TicksPerSecond : 0)-(place==last ? 60*Production.TicksPerSecond : 0);
                if (at<freshest || at==freshest && place>=best || !target.Aim(this,look,place,muzzle,out _)) continue;
                freshest=at;
                best=place;
            }
            if (best>=0)
            {
                window=best+1;
                return target.Aim(this,look,best,muzzle,out end);
            }
            // Nobody reported: from place to place in order.
            for (int i=1;i<=64;i++)
            {
                int place=last+i&63;
                if ((open>>place&1)==0 || !target.Aim(this,look,place,muzzle,out end)) continue;
                window=place+1;
                return true;
            }
            end=default;
            return false;
        }

        // Along the ground a shot skips on, so each of these is kept as clear as any other patch of ground.
        internal ulong Lifted(IStrongpoint target,Person shooter)
        {
            ulong places=0;
            for (int i=target.Places-1;i>=0;i--)
                if (!SafeSuppression(shooter,shooter.Aperture,target.Place(i),target.Place(i))) places|=1ul<<i;
            return places;
        }

        // Another squad closing in takes over the fight there. The fire may shift to its flank.
        static bool LiftFire(Vector2 friend,Vector2 from,Vector2 mark)
        {
            var gap=friend-mark;
            if (gap.sqrMagnitude>LiftRange*LiftRange) return false;
            var line=mark-from;
            float across=gap.x*line.y-gap.y*line.x;
            return across*across<ShiftClearance*ShiftClearance*line.sqrMagnitude;
        }

        // Keep both the ordered patch and the individual round clear, including wounded allies.
        bool SafeSuppression(Person shooter,Vector2 from,Vector2 at,Vector2 aim)
        {
            const float radius2=Laws.PassRadius*Laws.PassRadius;
            var pad=Vector2.one*(LiftRange+.01f);
            var low=Vector2.Min(from,Vector2.Min(at,aim))-pad;
            var high=Vector2.Max(from,Vector2.Max(at,aim))+pad;
            bool same=aim.Equals(at), spread=aim!=at;
            foreach (var squad in Allies(shooter.Team.Side))
            {
                if (squad.Safe || squad.Isolated || squad.Riding!=null) continue;
                bool human=squad.Stats.Human;
                // A hull can project farther into either lane than the patch radius.
                float hull=human ? 0 : squad.People[0].ShotReach;
                var min=low;
                var max=high;
                if (hull>LiftRange)
                {
                    var extra=Vector2.one*(hull-LiftRange);
                    min-=extra;
                    max+=extra;
                }
                foreach (var mate in squad.People)
                {
                    if (mate.Health==Condition.Dead || mate.Recovered) continue;
                    var point=mate.Position;
                    if (point.x<min.x || point.x>max.x || point.y<min.y || point.y>max.y) continue;
                    if (DistanceSquared(point,at)<=radius2 || !same && DistanceSquared(point,aim)<=radius2) return false;
                    if (human && squad!=shooter.Team && (LiftFire(point,from,at) || !same && LiftFire(point,from,aim))) return false;
                    if (mate==shooter) continue;
                    // Every round is tested against the exact shape of anyone still in action.
                    if (human && mate.Mobile) continue;
                    float gap=human ? Person.BodyReach : hull;
                    if (Battlefield.DistanceToLine(point,from,at)<gap ||
                        spread && Battlefield.DistanceToLine(point,from,aim)<gap) return false;
                }
            }
            return true;
        }

        void SuppressPosition(Person p,in AreaFire order)
        {
            var team=p.Team;
            if (!p.CanShoot || p.Ducked || Ticks<p.DiveUntil || Ticks<p.ThrowUntil) return;
            var origin=p.Aperture;
            var line=order.at-origin;
            var forward=line.normalized;
            p.LookFacing=forward;
            p.LookUntil=Ticks+Person.ContactInterval;
            if (Ticks>=p.FireUntil) p.ShotFacing=forward;
            // At a post he turns against the way it faces. Outside, the body has already followed his aim.
            if (p.Inside && !p.Walking) p.TurnOnFoot(forward);
            if (!p.ReadyToFire(Ticks) || p.Inside && Vector2.Dot(p.Facing,forward)<.95f) return;
            // Alternate neighbours on the opening sweep, where there is a neighbour. A renewed mark must not
            // stop a string that is already in progress.
            bool opening=p.LastSuppression<0 || order.since-p.LastSuppression>HardFire;
            int shift=opening && p.FiringFromCover && (p.Slot&1)!=0 && System.Array.Exists(team.People,q=>(q.Slot&1)==0 && q.OnMark) ? 2*Production.TicksPerSecond : 0;
            if (Ticks<order.OpensAt(p)+shift) return;

            var patch=order;
            if (order.target==null) patch.at=Sweep(p,order.at,p.BurstRound,p.RangeSquared);
            var start=DirectPoint(p);
            var muzzle=SuppressionMuzzle(p);
            if (order.target==null && !SafeSuppression(p,start.Ground(),order.at,patch.at)) return;
            var look=new Look(p,Ticks);
            // With the ground or a comrade in front of his barrel he gets up on one knee.
            bool lower=p.CanKneel(Ticks);
            bool flat=SuppressionAim(look,patch,out var end,
                shift:lower ? Vector3.up*(TorsoHeight(true,Stance.Prone)-p.RifleHeight(Ticks)) : default);
            if (!flat && !(lower && SuppressionAim(look,patch,out end,shift:Knee(p))) ||
                muzzle!=start && !ShotPath.Remaining(Map,start,muzzle,false,0,0,this,p).Passed ||
                !ClearLane(look,muzzle,end,false,out bool kneel) || (kneel || !flat) && !p.KneelToFire(Ticks)) return;
            if (!RakePath(p,muzzle,p.Range,order,ref end,out var path,out _) || !p.SpendRound()) return;

            var mode=p.Cycle(Ticks,line.magnitude,p.Roll(),null,true,out byte offset);
            p.SuppressiveBurst=true;
            p.ShotFacing=(end-muzzle).Ground().normalized;
            if (!p.AtPost) muzzle+=Vector3.ClampMagnitude((path.Point-muzzle)*.35f,RifleBarrel);
            var weapon=p.UsesMachineGun ? Weapon.Machinegun : Weapon.Rifle;
            PublishRake(p,muzzle,end,path,null,order,weapon,VehicleMount.Main,p.Range,offset,mode);
        }

        // Where the round will go. False when it must not be fired or never gets there.
        bool RakePath(Person p,Vector3 muzzle,float range,in AreaFire order,ref Vector3 end,out ShotPath path,out Person shielded)
        {
            path=default;
            shielded=null;
            float reach=(end-muzzle).sqrMagnitude;
            if (order.house!=null)
            {
                // Some rounds go in through the opening, the rest strike the wall around it.
                end+=(Vector2.Perpendicular((end.Ground()-p.Aperture).normalized)*((p.Roll()-.5f)*1.8f)/p.MovementAccuracy()).World((p.Roll()-.5f)*.9f/p.MovementAccuracy());
                end=muzzle+(end-muzzle).normalized*range;
            }
            path=ShotPath.Remaining(Map,muzzle,end,false,0,0,this,p);
            // The wall shields whoever stands behind an opening just as it does from aimed fire.
            if (path.Contact is { Inside: true } guard &&
                p.Roll()>=ShotPath.BodyArea(guard,guard.Stance,Ticks,guard.Facing,false)/ShotPath.StandingArea*.2f)
            {
                shielded=guard;
                path=ShotPath.Remaining(Map,muzzle,end,false,0,0,this,p,guard);
            }
            // A stray round of the burst may pass the corner of the house and land behind it. Holding it back would break the burst.
            bool stopped=path.Blocked && (order.house==null || path.Wall!=order.house && (path.Point-muzzle).sqrMagnitude<reach);
            return !stopped && !(path.Outside && order.house==null) && !path.HitsFriend(p);
        }

        // Open on the mark, then walk the burst across it without following a contact.
        Vector2 Sweep(Person p,Vector2 at,int round,float reach2)
        {
            var origin=p.Aperture;
            var forward=(at-origin).normalized;
            float across=Mathf.PingPong(p.ScanTurn%8+round*.8f,4)-2;
            var spot=at;
            spot+=Vector2.Perpendicular(forward)*across+forward*(p.Roll()-.5f)*2;
            return !Map.Size.Inside(spot) || DistanceSquared(spot,origin)>reach2 ? at : spot;
        }

        // How far the loaded machine guns of a hull reach: the main gun if it is one, else those beside and above the cannon.
        internal static float RakeRange(Person hull,bool includeHeld=false)
        {
            var spec=hull.Team.Vehicle;
            float reach=hull.Team.Stats.MountedGun && (includeHeld || !hull.WeaponHeld(VehicleMount.Main)) &&
                hull.Ammo>AreaFire.Reserve(hull.LoadLimit) &&
                (!spec.OpenGun || hull.Crew.Occupant(1)>=0) ? spec.Gun.Range : 0;
            if (hull.Stations!=null)
                for (int i=0;i<hull.Stations.Length;i++)
                    if (CanRake(hull,i,includeHeld)) reach=Mathf.Max(reach,spec.Secondary[i].Gun.Range);
            return reach;
        }

        static bool CanRake(Person hull,int station,bool includeHeld=false)
        {
            ref readonly var gun=ref hull.Team.Vehicle.Secondary[station];
            return gun.Weapon==Weapon.MountedGun && (includeHeld || !hull.WeaponHeld(gun.Id)) &&
                gun.Seat>=0 && hull.Crew.Occupant(gun.Seat)>=0 &&
                hull.Stations[station].Ammo>AreaFire.Reserve(gun.Gun.Capacity);
        }

        Vector3 MainCradle(Person hull,Vector2 at) => RoofCradle(hull,(at-hull.Position).normalized);

        bool RakeAim(in Look look,in AreaFire order,float reach,out Vector3 end,Battlefield.SurveyMask survey=null) =>
            AreaAim(look,order,MainCradle(look.Observer,order.at),reach*reach,out end,survey);

        // On open ground the crew traverses slowly from side to side, each gun a little apart from the next.
        AreaFire Traversed(Person hull,in AreaFire order,int gun)
        {
            var mark=order;
            var across=Vector2.Perpendicular((order.at-hull.Position).normalized);
            mark.at+=across*(Mathf.PingPong(hull.ScanTurn%8+gun*2+Ticks*.12f,4)-2);
            return Map.Size.Inside(mark.at) ? mark : order;
        }

        // The machine gun that decides where the turret points: the coax if it can fire, else the main gun.
        ref int TurretWindow(Person hull)
        {
            if (hull.Stations!=null)
                for (int i=0;i<hull.Stations.Length;i++)
                    if (hull.Team.Vehicle.Secondary[i].Shared && CanRake(hull,i)) return ref hull.Stations[i].Window;
            return ref hull.RakeWindow;
        }

        // The turret stays on the window whose turn it is. Guns beside and above a cannon fire from their own stations.
        void RakeFromHull(Person hull,in AreaFire order)
        {
            var bearing=(order.at-hull.Position).normalized;
            float reach=hull.WeaponAvailable && !hull.CrewLost ? RakeRange(hull) : 0;
            var look=new Look(hull,Ticks);
            ref int window=ref TurretWindow(hull);
            if (reach>0 && CrewAim(look,order,MainCradle(hull,order.at),reach,0,ref window,out var aim))
            {
                var delta=aim-MainCradle(hull,order.at);
                float flat=Mathf.Max(.1f,delta.Ground().magnitude);
                bearing=delta.Ground()/flat;
                hull.GunSlope=delta.y/flat;
                hull.Raking=aim;
                hull.LookFacing=bearing;
                hull.LookUntil=Ticks+Person.ContactInterval;
            }
            if (hull.Raking.HasValue) hull.RiseToGun(Ticks);
            // An autocannon joins in with short bursts at a house, and keeps half its rounds for armour.
            bool cannon=hull.Team.Role==Role.IFV && hull.Raking.HasValue && hull.Ammo>hull.LoadLimit/2 && order.house!=null;
            if (!hull.Traverse(Ticks,bearing) && !BearsRoughly(hull,order,ref bearing) || !hull.Raking.HasValue || !cannon && !hull.OnMark || !ClearsDeck(hull) ||
                !hull.ReadyToFire(Ticks) || Ticks<order.OpensAt(hull)) return;
            // Each barrel checks its own path from the same aim point, even within a tick.
            do
            {
                Vector3 start=default, end=hull.Raking.Value;
                var exit=PrimaryExit(hull);
                var muzzle=Muzzle(hull,ref start,end,bearing,out _,exit);
                float range=hull.Team.Vehicle.Gun.Range;
                if (!ClearBarrel(look,start,muzzle,end,order) || !RakePath(hull,muzzle,range,order,
                    ref end,out var path,out var shielded) || !hull.SpendRound()) return;
                CyclePrimary(hull,null,(order.at-hull.Position).magnitude,true,out byte offset);
                if (hull.Burst==0)
                {
                    if (cannon) hull.NextRound+=CannonRest;
                    else hull.RakeWindow=-Mathf.Abs(hull.RakeWindow);
                }
                hull.ShotFacing=(end-muzzle).Ground().normalized;
                PublishRake(hull,muzzle,end,path,shielded,order,cannon ? Weapon.Autocannon : Weapon.MountedGun,exit,range,offset);
            } while (cannon && hull.Burst>0 && hull.NextRound==Ticks && hull.Ammo>hull.LoadLimit/2);
        }

        // The first rounds go out once the barrel points somewhere at the place, and walk in from there.
        bool BearsRoughly(Person hull,in AreaFire order,ref Vector2 bearing)
        {
            if (hull.Raking is not { } mark) return false;
            var from=MainCradle(hull,order.at);
            var delta=mark-from;
            var way=delta.Ground();
            float flat=way.magnitude;
            if (Vector2.Dot(hull.TurretFacing,way)<=0 ||
                Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(hull.TurretFacing),way))>(order.house?.Half.magnitude ?? Look.Close/2)) return false;
            bearing=hull.TurretFacing;
            hull.Raking=from+(bearing*flat).World(delta.y);
            return true;
        }

        const int CannonRest=Production.TicksPerSecond;

        bool ClearBarrel(in Look look,Vector3 cradle,Vector3 muzzle,Vector3 end,in AreaFire order) =>
            (order.target!=null || SafeSuppression(look.Observer,cradle.Ground(),order.at,end.Ground())) &&
            (cradle==muzzle || !FriendlyInLane(look,cradle,muzzle) && !ShotPath.First(Map,cradle,muzzle).Blocked) &&
            !CrewLaneTaken(look,muzzle,end,order.house);

        // Fire along the ground scatters far to both sides of the mark. Rounds for a window stay close to it.
        bool CrewLaneTaken(in Look look,Vector3 muzzle,Vector3 end,Structure house) =>
            house!=null ? FriendlyInLane(look,muzzle,end) : FriendNearLane(look,muzzle,end)!=null;

        // String after string for as long as the belt lasts.
        void RakeFromStation(in Look look,int index,Vector3 end,in AreaFire order)
        {
            var hull=look.Observer;
            ref var state=ref hull.Stations[index];
            ref readonly var gun=ref hull.Team.Vehicle.Secondary[index];
            var cradle=StationCradle(hull,index,state.Facing);
            var muzzle=StationMuzzle(hull,index);
            if (!ClearBarrel(look,cradle,muzzle,end,order) ||
                !RakePath(hull,muzzle,gun.Gun.Range,order,ref end,out var path,out var shielded)) return;
            // Keep the station's pull intact across a change of bearing or rate.
            var clock=FireClock.For(gun.Gun.Machine,FireMode.Suppress,hull.Settled(null,true,Ticks));
            int count=gun.Gun.Burst;
            if (state.Burst==0) state.Burst=count;
            int round=count-state.Burst;
            --state.Ammo;
            state.Burst=state.Ammo==0 ? 0 : state.Burst-1;
            state.FiredAt=Ticks;
            state.Ready=Ticks+gun.Gun.MachineWait(round,state.Burst>0,clock.Period(count),!order.steady,out byte offset);
            state.Service(clock);
            if (state.Burst==0) state.Window=-Mathf.Abs(state.Window);
            PublishRake(hull,muzzle,end,path,shielded,order,Weapon.MountedGun,gun.Exit,gun.Gun.Range,offset);
        }

        void PublishRake(Person shooter,Vector3 muzzle,Vector3 end,in ShotPath path,Person shielded,in AreaFire order,
            Weapon weapon,VehicleMount exit,float range,byte offset,FireMode mode=FireMode.Suppress)
        {
            shooter.LastSuppression=Ticks;
            bool hit=path.Contact!=null && !path.Hull;
#if UNITY_EDITOR
            // Nobody was aimed at, so whoever is hit had no part of the pattern.
            if (hit && Laws.Small(weapon)) SmallArmsSample?.Invoke(path.Contact.Team,new Laws.Pattern(0,0),true);
#endif
            var intended=order.house!=null ? Strike.Pass : Strike.Ground;
            var strike=path.StrikeAt(hit,intended);
            var shot=PublishShot(shooter,muzzle,end,path,weapon,strike,hit,path.Contact,exit,offset);
            var wall=path.ImpactWall(strike,path.Contact);
            if (shot.Travelling)
                QueueFlight(shot,shielded,wall,false,end,intended,path.Time,range,shooter:shooter,recipient:path.Contact,rake:true);
            else Impact(shot,path.Contact,wall,false,mode,shots.Count-1,shooter);
        }

        internal void HashSuppress(ref LanHash h)
        {
            foreach (var roster in rosters)
            foreach (var team in roster)
                if (team.SuppressArea is { } order)
                {
                    h.Add(team.Side); h.Add(team.Id); order.Hash(ref h);
                }
        }
    }
}
