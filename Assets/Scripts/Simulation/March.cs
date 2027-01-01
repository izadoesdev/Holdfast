using UnityEngine;

namespace Siltline
{
    // Sample the pavement once for both files. The road mask is a metre grid,
    // so take bearings from two cross sections, not a single cell edge.
    internal struct StreetMarch
    {
        internal Vector2 Centre, Axis;
        internal Structure LeftBlock, RightBlock;
        internal float Half;
        internal Vector2 Left => Vector2.Perpendicular(Axis);
        internal float Along(Vector2 p) => Vector2.Dot(p-Centre,Axis);
        internal float Across(Vector2 p) => Vector2.Dot(p-Centre,Left);
        internal int Next, OpenAt, Looked, CheckSide, DangerUntil;
        internal Role Danger;
        internal float Near, Far;
        internal bool Junction => Far>Near;
        internal bool Waiting(int tick) => OpenAt==0 || tick<OpenAt;

        internal void Notice(Sighting? report,int tick)
        {
            if (report is not Sighting seen || !Sighting.Recent(seen.At,-1,tick) ||
                !seen.Armored && !Profile.TankHunter(seen.Shape) && seen.Shape!=Role.AntiArmor) return;
            float across=Mathf.Abs(Across(seen.Position)),along=Along(seen.Position);
            if (across<=Half+2 || across>=100 || along<Near-4 || along>Far+4 ||
                seen.At+Sighting.ReportLife<=DangerUntil) return;
            Danger=seen.Shape;
            DangerUntil=seen.At+Sighting.ReportLife;
        }

        static bool Row(Battlefield map,Vector2 at,Vector2 left,out Vector2 centre,out float half)
        {
            centre=at;
            half=0;
            for (int i=1;!map.OnRoad(centre);i++)
            {
                if (i>22) return false;
                centre=at+left*((i+1)/2*(i%2==0 ? -1 : 1));
            }
            int a=1,b=1;
            while (a<10 && map.OnRoad(centre+left*a)) ++a;
            while (b<10 && map.OnRoad(centre-left*b)) ++b;
            half=(a+b-1)*.5f;
            centre+=left*((a-b)*.5f);
            return half>=1.5f && half<=5;
        }

        internal void Survey(Battlefield map,Vector2 at,Vector2 forward,int tick)
        {
            Next=tick+9;
            Half=0;
            var left=Vector2.Perpendicular(forward);
            if (!Row(map,at,left,out var a,out float half)) return;
            var probe=at+forward*6;
            if (!Row(map,probe,left,out var b,out _) || (a-b).sqrMagnitude>49)
            {
                if (!Row(map,at-forward*6,left,out var back,out _) || (a-back).sqrMagnitude>49) return;
                b=a+a-back;
            }
            LeftBlock=RightBlock=null;
            foreach (var building in map.ShotCandidates(a-Vector2.one*22,a+Vector2.one*22))
            {
                float d=(building.Center-a).sqrMagnitude;
                if (d>34*34 || !building.CanAdapt) continue;
                ref var block=ref (Vector2.Dot(building.Center-a,left)>0 ? ref LeftBlock : ref RightBlock);
                if (block==null || d<(block.Center-a).sqrMagnitude) block=building;
            }
            if (LeftBlock==null && RightBlock==null) return;
            Axis=Mathf.Abs(Vector2.Dot(b-a,left))<=.55f ? forward : (b-a).normalized;
            Centre=a;
            Half=half;
            var wing=Left*(half+3);
            for (int i=1;i<=34;i++)
            {
                var p=Centre+Axis*i;
                if (!map.OnRoad(p+wing) || !map.OnRoad(p-wing))
                {
                    if (Junction) break;
                    continue;
                }
                if (!Junction) Near=i-.5f;
                Far=i+.5f;
            }
            if (Far-Near<2 || Far-Near>11 || Near>22 || Far>=34) Far=Near=0;
            else
            {
                // Leave the flared ends of both kerbs clear as well.
                Near-=1.5f;
                Far+=1.5f;
            }
        }
    }

    // The scouts and the pair already crossing have the moving turn.
    internal enum MarchTurn : byte { Move, Cover, Wait, Scout, Cross }

    internal sealed partial class Section
    {
        internal StreetMarch Street;
        internal RoadUser Shield;
        internal Role? SideThreat;
        internal Person Preparing;

        internal bool SameColumn(Section armour) => Accepted.Escort!=0 && Accepted.Escort==armour.Accepted.Escort &&
            Accepted.OrderedAt==armour.Accepted.OrderedAt && (Destination-armour.Destination).sqrMagnitude<=32*32;

        // The planner sets a formation up within 30 m either side of the click. Who starts and ends inside that width goes as one.
        const float FormationWidth=60;
        // The reach of the escort rule as well: further on nobody helps those behind any more.
        internal const float SupportReach=40;
        // Somebody who hasn't got ten metres on in a minute holds nobody up, however much he shuffles about.
        const int Patience=60*Production.TicksPerSecond;
        Vector2 movedFrom;
        int movedAt;
        [LanLocal("Worked out for this step before anyone moves.")]
        internal float GroupLimit=float.PositiveInfinity;

        Vector2 MarchEnd => BrokenApproach ?? Destination;

        // The road the leader had to go when he set out on this order: what he had ahead when he first had one, and the way he had come by then.
        int roadOrder;
        float roadWhole;
        bool Road(out float left)
        {
            var lead=Leader;
            left=lead.RouteLeft;
            if (!lead.HasRoad) return false;
            if (roadOrder!=LastOrder) (roadOrder,roadWhole)=(LastOrder,left+(lead.Position-Accepted.From).magnitude);
            return true;
        }

        internal bool SentWith(Section other) => other!=this && Accepted.OrderedAt==other.Accepted.OrderedAt &&
            other.Accepted.Kind==Intent.Move && !other.Stats.Helicopter &&
            (Accepted.From-other.Accepted.From).sqrMagnitude<=FormationWidth*FormationWidth &&
            (MarchEnd-other.MarchEnd).sqrMagnitude<=FormationWidth*FormationWidth;

        bool StillComing(int tick) => !Wiped && !Isolated && !Safe && Carrier==null && Leader.Mobile && !Leader.Crew.Disabled && PausedFor!=OrderPause.Supplies &&
            tick-movedAt<Patience && (MarchEnd-Position).sqrMagnitude>=SupportReach*SupportReach/4;

        // One click sends them out together, so whoever gets ahead waits for those who can still come, and a vehicle for another
        // only eases off. Told to run, nobody waits.
        internal void KeepTogether(Skirmish game)
        {
            int tick=game.Ticks;
            if ((Position-movedFrom).sqrMagnitude>Skirmish.OpenInterval*Skirmish.OpenInterval) { movedFrom=Position; movedAt=tick; }
            GroupLimit=float.PositiveInfinity;
            bool waiting=PausedFor==OrderPause.Together, wait=false;
            // An attack has its own plan of who waits for whom.
            bool Attacking(Section unit) => game.Desk(Side).Units[unit.Id].Assault!=null;
            if (Accepted.Kind==Intent.Move && Accepted.Purpose==MovePurpose.Direct && RunOrder!=LastOrder && Party<0 && !Stats.Helicopter && !Attacking(this) &&
                PausedFor is OrderPause.None or OrderPause.Together && (MarchEnd-Position).sqrMagnitude>=SupportReach*SupportReach/4)
                foreach (var other in game.Teams(Side))
                {
                    if (!SentWith(other) || !other.StillComing(tick) || Attacking(other)) continue;
                    // He can't come while we stand in his way, and nobody gets past us nose to tail on a road.
                    var mine=Leader.Driver;
                    var his=other.Leader.Driver;
                    if (mine!=null && his!=null && (mine.Stops(his) || game.Map.OnRoad(Position) && mine.Leads(his))) continue;
                    // How far on he is than the other: by the road each still has to go, and until both have one by the same point.
                    // One number for the pair, so that two never wait for one another.
                    var end=(MarchEnd+other.MarchEnd)/2;
                    float Lead(Vector2 mine,Vector2 his) => (his-end).magnitude-(mine-end).magnitude;
                    bool byRoad=Road(out float left) & other.Road(out float theirs);
                    float lead=byRoad ? theirs-left : Lead(Position,other.Position);
                    float start=byRoad ? other.roadWhole-roadWhole : Lead(Accepted.From,other.Accepted.From);
                    // Supplies, medics and mortars belong behind the fighters.
                    float reach=Skirmish.Rank(Stats)==3 && Skirmish.Rank(other.Stats)<3 ? SupportReach/2 : SupportReach;
                    float room=Mathf.Max(reach,start)-lead;
                    float pace=other.Vehicle?.OffRoadSpeed ?? Commander.MarchPace(other.Stats);
                    if (mine!=null && his!=null)
                    {
                        // Vehicles don't halt for one another: a standing hull is in the way of all behind it. Whoever draws away
                        // drives no faster than the other can. The whole lead ahead, or while the other has got nowhere for five
                        // seconds, he drives half that, so that the others close up.
                        if (room<SupportReach/2)
                            GroupLimit=Mathf.Min(GroupLimit,room>0 && tick-other.movedAt<5*Production.TicksPerSecond ? pace : pace/2);
                        continue;
                    }
                    // They stop at the next cover, and start again once the others are well within reach.
                    if (room<=0 || room<SupportReach/2 && (waiting || Stats.Human && Leader.Sheltered)) wait=true;
                    GroupLimit=Mathf.Min(GroupLimit,pace*Mathf.Clamp01(2*room/SupportReach)+.78f*Mathf.Max(0,room-SupportReach/2));
                }
            if (wait) PauseOrder(OrderPause.Together,tick);
            else if (waiting && ResumeOrder(OrderPause.Together,tick) && Leader.Driver!=null) Leader.Driver.Still=0;
        }

        // Compare what is left to each man's own station, by road and straight. Only who is ahead both ways waits: round a wall
        // the straight line puts the wrong man in front, and one who takes a long way round isn't behind the others for it.
        // A wide frontage or a bend on one route stays within the room below.
        void GatherFile(int tick)
        {
            float back=0, along=0;
            // Somebody without a road yet, or resting: then all are measured straight only.
            bool byRoad=true;
            bool together=Accepted.Kind==Intent.Move && Accepted.Purpose!=MovePurpose.Withdraw &&
                MarchOrder==LastOrder && TrenchOrder!=LastOrder && !Accepted.Approach && Pickup==null &&
                PausedFor is OrderPause.None or OrderPause.Regrouping;
            // Told to run, the fit don't gather for a wounded man.
            if (RunOrder==LastOrder && System.Array.Exists(People,p=>p.Mobile && p.Health==Condition.Injured)) together=false;
            foreach (var p in People)
            {
                p.LineTurn=MarchTurn.Move;
                // One who has stopped short isn't coming. Who tries the whole way again is waited for again.
                if (together && p.OnMarch && p.TravelPending && !p.Short && !p.OutOfAttack)
                {
                    byRoad&=p.HasRoad;
                    along=Mathf.Max(along,p.RouteLeft);
                    back=Mathf.Max(back,(p.Goal-p.Position).magnitude);
                }
            }
            // Leave room for a whole file to deploy. Once separated, let
            // the rear close to one interval before setting off again.
            // Clear the bridge before waiting for a file on the other deck.
            bool wait=false;
            float room=PausedFor==OrderPause.Regrouping ? Skirmish.OpenInterval : Skirmish.LocalReach;
            if (back>room && (!byRoad || along>room))
                foreach (var p in People)
                    if (p.MarchingToGoal && !p.Short && (p.Goal-p.Position).magnitude<back-room && (!byRoad || p.RouteLeft<along-room) &&
                        !p.InPassage && !p.UnderFire(tick) && (p.BelowDeck || !Field.Bridge(p.Position)))
                    {
                        p.LineTurn=MarchTurn.Cover;
                        wait=true;
                    }
            if (wait) PauseOrder(OrderPause.Regrouping,tick);
            else if (PausedFor==OrderPause.Regrouping) ResumeOrder(OrderPause.Regrouping,tick);
        }

        // Select the covering half before anyone steps. A release at a line
        // takes priority over that assignment for the duration of the crossing.
        internal void ChooseTurns(Skirmish game)
        {
            game.HideFromArmour(this);
            game.AwaitRounds(this);
            game.HideFromDrone(this);
            game.AnswerFire(this);
            Stalk(game);
            GatherFile(game.Ticks);
            int tick=game.Ticks;
            if (Accepted.Kind==Intent.Move && PausedFor is OrderPause.None or OrderPause.ArmorAhead)
            {
                // Report a stopped file once. A sidestep while the way is still blocked isn't a restart.
                bool blocked=false, inMotion=false;
                foreach (var p in People)
                {
                    if (!p.MarchingToGoal) continue;
                    inMotion|=p.Velocity!=Vector2.zero;
                    blocked|=p.ArmorAhead(tick);
                }
                if (blocked && !inMotion) PauseOrder(OrderPause.ArmorAhead,tick);
                if (!blocked && PausedFor==OrderPause.ArmorAhead) ResumeOrder(OrderPause.ArmorAhead,tick);
            }
            if (Garrison!=null && OrderedStance==null && System.Array.Exists(People,p=>p.SeekingEntry && !p.Inside))
            {
                // A plain loop: a lambda over tick would cost a new object on every call of this method.
                if (RunInOrder!=LastOrder)
                    foreach (var p in People)
                        if (p.SeekingEntry && !p.Inside && p.Post>=0 && (Answer.Active(tick) || p.UnderFire(tick)))
                            (RunInOrder,RunInAll)=(LastOrder,false);
                if (!RunsFromArmour && (tick+Id)%Person.ScanInterval==0 && game.UnderArmour(this,out _))
                    (RunInOrder,RunInAll)=(LastOrder,true);
            }
            bool previous=Overwatch;
            Overwatch=false;
            Person relief=null;
            Preparing=Relief=null;
            Spacing=Mathf.Max(0,Spacing-Skirmish.Step/180);
            bool pairs=Stats.AssaultSquad && Accepted.Purpose!=MovePurpose.Withdraw;
            bool survey=MarchOrder==LastOrder && tick>=NextGroundCheck, review=survey;
            if (!pairs && !survey) return;
            if (survey) NextGroundCheck=tick+9+Id%4;
            int going=0, halves=0, watching=0, advancing=0;
            bool continuing=previous && tick<NextBound;
            bool rising=continuing && tick+Posture.ChangeTicks(Stance.Prone,Stance.Crouch)>=NextBound;
            bool handover=continuing && tick+Posture.ChangeTicks(Stance.Stand,Stance.Crouch)+Person.ScanInterval>=NextBound;
            bool alert=Answer.Active(tick), aimed=false;
            // Their rifles can't cover anybody against the vehicle they are sent to watch. They all go on.
            int? watched=Watching ? ForcedTarget?.Key : null;
            foreach (var p in People)
            {
                if (!p.Mobile) continue;
                if (survey && p.MarchingToGoal)
                {
                    var ground=game.GroundFor(this);
                    if (ground==MarchGround.Cover) CautiousUntil=tick+60;
                    PreferredGround=tick<CautiousUntil ? MarchGround.Cover : ground;
                    survey=false;
                }
                alert|=p.UnderPressure || p.Seen is Sighting seen && seen.Key!=watched && tick-seen.At<60 && p.InReachOf(seen);
                if (!pairs) continue;
                bool ready=p.CanShoot && p.Ammo>0;
                aimed|=ready && p.UnderFire(tick);
                if (!p.CanBound) continue;
                ++going;
                int half=1<<(p.Slot&1);
                halves|=half;
                if (ready) watching|=half;
                // The front man of the covering half gets a knee under him.
                // The others keep their rifles steady until the handover.
                if (rising && (p.Slot&1)==Bound && (Preparing==null || p.RouteLeft<Preparing.RouteLeft))
                    Preparing=p;
                if (!handover || (p.Slot&1)==Bound) continue;
                // One incoming rifle is down on his knee before the others leave.
                ++advancing;
                if (ready && tick<p.LookUntil && !p.InPassage && (p.OnMarch || Accepted.Approach) &&
                    p.PersonalFeed.ReloadUntil<=NextBound && (relief==null || p.NextRound<relief.NextRound)) relief=p;
            }
            if (review) PlanDash(alert || tick<CautiousUntil);
            if (!pairs) return;
            if (RunOrder==LastOrder) CheckScreen(game,tick);
            // Losing one target doesn't release the runners while another rifle covers the bound.
            bool covered=aimed || continuing && (watching & (1<<Bound))!=0;
            bool alternate=Accepted.Approach ? !Accepted.Covered :
                alert && Stalks==Stalking.None && !RunsFromArmour && (RunOrder!=LastOrder || covered && Screen==ScreenPhase.None);
            // Two of them see the others to the door. Once one is in, they come after him.
            Overwatch=alternate && (RunInOrder==LastOrder ? going>1 && !System.Array.Exists(People,p=>p.Mobile && p.Inside) : halves==3);
            if (Overwatch && advancing>=2) Relief=relief;
            if (!Overwatch || continuing) return;
            Bound=previous ? 1-Bound : watching==1 ? 0 : watching==2 ? 1 : (Leader.ScanTurn+Id)&1;
            // Give the runners a full bound after the last of them is up.
            int start=tick;
            foreach (var p in People)
                if (p.CanBound && (p.Slot&1)!=Bound) start=Mathf.Max(start,p.StandingAt(tick));
            NextBound=start+Person.RushTicks(Leader.ScanTurn+11*Bound);
        }

        // Whom they come up on by themselves in Auto, as if told to go quietly: low, slow and nobody fires. At the last step before
        // he would make them out they halt, and once all who have him in their sights are steady they fire together. That,
        // or somebody aiming or shooting, ends it at once. Whoever knows of them isn't stalked again on the same order.
        internal enum Stalking : byte { None, Closing, Aiming, Firing }
        internal Stalking Stalks;
        internal int StalkOver=-1;
        internal bool Quietly => Stealth || Stalks!=Stalking.None;

        bool MayStalk => Stats.Human && Tempo==Tempo.Auto && OrderedStance!=Stance.Stand && MarchOrder==LastOrder &&
            RunOrder!=LastOrder && TrenchOrder!=LastOrder && Accepted.Kind==Intent.Move && Accepted.Escort==0 && !Accepted.Approach &&
            Accepted.Purpose is MovePurpose.Direct or MovePurpose.Other && !ForcedTarget.HasValue && !SuppressionOrdered && !SuppressArea.HasValue;

        // Questions over the men, each in a method of its own: a lambda over tick inside Stalk would cost a new object on
        // every call of it, for every squad on every tick.
        bool StillAhead(int tick) => System.Array.Exists(People,p=>p.Mobile && p.LastReport is Sighting last && last.Located(tick) &&
            Person.FiringPlatform(last.Stats,last.Airborne) && Vector2.Dot(p.WayOn,last.Position-p.Position)>0);
        bool HasFound(int tick) => System.Array.Exists(People,p=>p.Mobile && p.Target!=null && tick>=p.AcquiredAt);
        bool StillLaying(int tick) => System.Array.Exists(People,p=>p.StillLaying(tick));

        void Stalk(Skirmish game)
        {
            int tick=game.Ticks;
            if (StalkOver!=LastOrder) StalkOver=-1;
            // Whoever's shot was blocked, they go on.
            if (!MayStalk || StalkOver==LastOrder || Stalks==Stalking.Firing) { End(Stalks==Stalking.Firing); return; }
            Person foe=null, near=null;
            float best=float.PositiveInfinity;
            bool known=false, ready=false, walks=false;
            foreach (var p in People)
            {
                if (!p.Mobile) continue;
                known|=p.UnderPressure || p.RecentlyFired(tick);
                // Whoever stands and waits for somebody comes no nearer either.
                walks|=p.Approaching && p.Velocity!=Vector2.zero;
                var mark=p.Target ?? (p.Seen is Sighting seen && tick-seen.At<Person.ContactMemory &&
                    game.PersonIndex(seen.Key) is >=0 and var index ? game.people[index] : null);
                if (mark is not { Mobile:true, Airborne:false } ||
                    !mark.Team.Hostile(this) || !Person.FiringPlatform(mark.Team.Stats,false)) continue;
                // His gun is up, whoever it is meant for.
                foreach (var other in mark.Team.People) known|=other.Mobile && other.Target!=null || other.InAction(tick);
                ready|=p.Target!=null;
                float d=(mark.Aperture-p.Aperture).sqrMagnitude;
                if (d<best) (best,foe,near)=(d,mark,p);
            }
            if (known || Answer.Active(tick)) { End(foe!=null || Stalks!=Stalking.None); return; }
            if (foe==null)
            {
                // Out of sight he is still there, until they are past the place or nobody can say any more where he is.
                if (Stalks!=Stalking.None && !StillAhead(tick)) End(false);
                return;
            }
            var eyes=new Look(foe,tick);
            float away=Mathf.Sqrt(best), edge=eyes.Finds(near,true);
            if (Stalks==Stalking.None)
            {
                if (!walks || away>eyes.Finds(near,false)) return;
                // Closer by is worth it only if their first shots gain an eighth, as with every other way round.
                var rifles=new Barrel(Stats,Equipment,0,false);
                if (edge>=away || ready && Laws.Hits(rifles,null,false,edge)<Laws.Hits(rifles,null,false,away)*1.125f) { StalkOver=LastOrder; return; }
                Stalks=Stalking.Closing;
                return;
            }
            if (Stalks==Stalking.Aiming)
            {
                // The first who has found him shows him to the others.
                if (HasFound(tick))
                    foreach (var p in People) p.Shown(tick);
                if (!ready) End(true);
                else if (!StillLaying(tick)) Stalks=Stalking.Firing;
                return;
            }
            if (!ready) return;
            // The next look he takes would find them, or they don't come any nearer.
            float step=near.Velocity.magnitude*Person.ScanInterval*Skirmish.Step;
            if (!walks || away-step<=edge || near.Velocity!=Vector2.zero && Vector2.Dot(near.Velocity,foe.Position-near.Position)<=0 ||
                System.Array.Exists(People,p=>p.LauncherShot(p.Target))) Stalks=Stalking.Aiming;

            void End(bool over)
            {
                Stalks=Stalking.None;
                if (over) StalkOver=LastOrder;
            }
        }

        // Where the way before them lies under fire they know about, they run until all of it is behind them. They settle that once,
        // when they come to it. Whoever is engaged fights or goes by halves. An order to run or to go quietly stands, and so does
        // the pace of the armour they walk with.
        void PlanDash(bool engaged)
        {
            if (engaged || !Stats.Human || Quietly || RunOrder==LastOrder || TrenchOrder==LastOrder || Accepted.Escort!=0 || Accepted.Approach ||
                Accepted.Purpose==MovePurpose.Withdraw)
            {
                DashLeft=-1;
                return;
            }
            if (System.Array.Exists(People,p=>p.Dashes)) return;
            var first=System.Array.Find(People,p=>p.OnMarch && p.Approaching);
            DashLeft=first?.Fears(Destination) is { } fire ? first.LeftBehind(fire) : -1;
        }

        void ReleaseFiles(Battlefield map,int tick,Person first)
        {
            bool cautious=PreferredGround==MarchGround.Cover || Overwatch;
            if (TrenchOrder==LastOrder || Accepted.Purpose==MovePurpose.Withdraw || Screen!=ScreenPhase.None ||
                Accepted.Kind!=Intent.Move || !cautious && !Street.Junction)
            {
                Street=default;
                return;
            }

            if (first!=null)
            {
                var direction=(Destination-StepOff).normalized;
                Street.Survey(map,first.Position,Vector2.Dot(first.Leg,direction)>.78f ? direction : first.Leg,tick);
            }
            // On a narrow road the hull leaves no scout lane on the pavement.
            if (!Street.Junction && (Shield==null || Street.Half<Shield.Half.y+1)) return;

            // A settled post inside the junction must not reserve a crossing lane.
            Person left=null,right=null,leftScout=null,rightScout=null;
            // Scouts look from either side of the stopped hull.
            float checkAt=Street.Near-(Shield==null ? 3.5f : Shield.HalfLength+1);
            int occupied=0,files=0,coming=0,ready=0;
            foreach (var p in People)
            {
                if (!p.OnMarch || !p.Approaching) continue;
                float across=Street.Across(p.Position),at=Street.Along(p.Position);
                if (Mathf.Abs(across)>16) continue;
                bool onLeft=across>0;
                bool covered=Shield!=null && Street.Along(Shield.At)>at;
                if (p.CanBound && (!Street.Junction || at<checkAt) &&
                    (covered || at>=Street.Near-19 && Street.Looked!=0 &&
                        Street.Along(p.Goal)>=Street.Far))
                {
                    ref var scout=ref (onLeft ? ref leftScout : ref rightScout);
                    if (scout==null || at>Street.Along(scout.Position)) scout=p;
                }
                if (!Street.Junction || at>Street.Far+1 || at<Street.Near-40 || Street.Along(p.Goal)<Street.Far) continue;
                if (at>=Street.Near)
                {
                    ++occupied;
                    p.LineTurn=MarchTurn.Cross;
                    continue;
                }
                files|=onLeft ? 1 : 2;
                ++coming;
                if (at<checkAt) continue;
                p.LineTurn=MarchTurn.Wait;
                ++ready;
                ref var head=ref (onLeft ? ref left : ref right);
                if (head==null || at>Street.Along(head.Position)) head=p;
            }
            if (Street.Junction && occupied+coming==0) { Street=default; return; }
            if (Street.OpenAt==0 || Shield!=null && occupied<2)
            {
                // With one pavement the second scout comes from behind the first.
                bool single=Shield==null && files!=3 && ready==1;
                if ((left==null || single) && leftScout!=null) leftScout.LineTurn=MarchTurn.Scout;
                if ((right==null || single) && rightScout!=null) rightScout.LineTurn=MarchTurn.Scout;
            }
            if (left==null && right==null || occupied>=2) return;
            if (Street.OpenAt==0)
            {
                Street.Looked|=(left!=null ? 1 : 0) | (right!=null ? 2 : 0);
                // Wait for the other file, or a second scout on a single pavement.
                if (Street.Looked==3 || Shield==null && files!=3 && (ready>=2 || coming==1)) Street.OpenAt=tick+12;
            }
            if (Street.Waiting(tick)) return;
            // Let the nose pull clear before the scouts dash alongside.
            if (Shield is { } driver && tick<Street.OpenAt+40 &&
                Vector2.Dot(driver.TravelAxis,Street.Axis)>.65f &&
                Street.Along(driver.At)+driver.HalfLength<Street.Near+2) return;
            if (left==null || right!=null && Street.Along(right.Position)>Street.Along(left.Position)) (left,right)=(right,left);
            left.LineTurn=MarchTurn.Cross;
            if (occupied==0 && right!=null) right.LineTurn=MarchTurn.Cross;
        }
    }

    internal sealed partial class RoadUser
    {
        internal Vector2 SideLook;
        internal bool CornerStop;
        Role? warning;

        // As it was at the end of the last step: this one has only begun, and nobody has met anybody in it yet.
        internal bool Stops(RoadUser other) => other.queued==this;

        // He is right behind us in our own lane, going our way.
        internal bool Leads(RoadUser other)
        {
            Vector2 back=At-other.At;
            // In a bend only one of the two points along the other's lane.
            float Aside(Vector2 lane) => Mathf.Abs(lane.x*back.y-lane.y*back.x);
            return Vector2.Dot(Facing,other.Facing)>0 && Vector2.Dot(back,Facing)>0 && back.sqrMagnitude<=Section.SupportReach*Section.SupportReach/4 &&
                Mathf.Min(Aside(Facing),Aside(other.Facing))<Half.y+other.Half.y;
        }

        internal void KeepWith(Section team)
        {
            // The player at the wheel waits for nobody.
            if (vehicle.Driving) return;
            if (team.PausedFor==OrderPause.Together) { CornerStop=true; crossingLimit=0; }
            else crossingLimit=Mathf.Min(crossingLimit,team.GroupLimit);
        }

        internal void CoverFiles(Section team,int tick)
        {
            // Files that wait for somebody else hold no vehicle back. It may be the one they wait for.
            if (vehicle==null || vehicle.Driving || !team.SameColumn(vehicle.Team) || team.PausedFor==OrderPause.Together ||
                team.MarchOrder!=team.LastOrder || team.Accepted.Purpose==MovePurpose.Withdraw) return;
            float left=(vehicle.Goal-At).magnitude, ahead=100, second=100;
            foreach (var p in team.People)
            {
                if (!p.OnMarch || (p.Position-At).sqrMagnitude>=40*40) continue;
                // Somebody behind his hull who has less left to go than he is not waited for.
                float distance=Mathf.Min(Vector2.Dot(At-p.Position,Facing),(p.Goal-p.Position).magnitude-left);
                if (distance<ahead) { second=ahead; ahead=distance; }
                else if (distance<second) second=distance;
            }
            // A vehicle on the next street cannot clear this junction for the scouts.
            if (ahead>=40 || team.Street.Junction && Mathf.Abs(team.Street.Across(At))>team.Street.Half+Half.y) return;
            // Men beside a parked hull cross on their own. It clears no corner for them.
            if (!Moving) return;
            team.Shield=this;
            if (Backing || ahead< -12) return;
            bool contact=team.PreferredGround==MarchGround.Cover || team.Overwatch || team.Street.Junction;
            bool engaged=contact || team.CautiousUntil>team.Accepted.OrderedAt;
            // A lone scout can dive for cover. Keep the second man in range too.
            if (engaged && second<40) ahead=Mathf.Max(ahead,Mathf.Min(ahead+4,second-1.5f));
            float limit=(engaged ? 2.75f : 5.6f)+(7-ahead)*.78f;
            ref var street=ref team.Street;
            if (street.Junction && street.Waiting(tick))
            {
                float room=street.Near-street.Along(At)-HalfLength-1;
                if (room>=-HalfLength)
                {
                    street.Notice(vehicle.Seen,tick);
                    street.Notice(vehicle.Heard,tick);
                    foreach (var p in team.People)
                    {
                        if (!p.Mobile) continue;
                        street.Notice(p.Seen,tick);
                        street.Notice(p.Heard,tick);
                    }
                    // The crew can check a missing corner, but never override
                    // a fresh warning or an explicit fire order.
                    if (tick<street.DangerUntil) warning=street.Danger;
                    else if (street.OpenAt==0 && Still>=5*Production.TicksPerSecond && street.Looked!=0)
                        street.CheckSide=street.Looked==1 ? -1 : 1;
                    if (!warning.HasValue && street.CheckSide!=0)
                    {
                        SideLook=(street.Left*street.CheckSide+street.Axis*.4f).normalized;
                        room+=2.6f;
                        limit=Mathf.Min(limit,1.55f);
                        if (room<.18f && street.OpenAt==0) street.OpenAt=tick+20;
                    }
                    if (room<.2f) CornerStop=true;
                    limit=Mathf.Min(limit,room*1.35f);
                }
            }
            crossingLimit=Mathf.Min(crossingLimit,Mathf.Max(0,limit));
        }
    }

    internal sealed partial class Person
    {
        internal MarchTurn LineTurn;
        internal int StandingAt(int tick) => Held(Stance.Stand,tick);
        internal bool MarchingToGoal => Walking && Duty==Duty.Moving && OnMarch;
        // His way to the place he was given is worked out, so what is left of it can be measured.
        internal bool HasRoad => Walking && Duty==Duty.Moving && destination==Goal && !pendingFoot;
        // On his way to a house he is as much in the open as on any other march, and stops to fire like anyone else. The last
        // bound to the door, or to a house that is held against them, he runs: nothing covers him sooner.
        bool HouseBound => SeekingEntry && Walking && Duty==Duty.Moving && !Inside && !pendingFoot &&
            RouteLeft is var left && !Charging(left) && left>FreePace*RushTicks(ScanTurn)*Skirmish.Step;
        internal bool InTheOpen => MarchingToGoal || HouseBound;
        internal bool CanBound => HasTeamOrder && Duty==Duty.Moving && Walking && !pendingFoot && !Inside &&
            Health==Condition.Fit && !Pinned;
        bool InStreet => OnMarch && Team.Street.Half>0;
        bool CoverHalf => Team.Overwatch && (Team.RunInOrder==LastOrder ? SeesThemIn : (Slot&1)==Team.Bound || Team.Relief==this);
        // The two with the longest way, and never more than go.
        bool SeesThemIn
        {
            get
            {
                int all=0,behind=0;
                foreach (var p in Team.People)
                {
                    if (!p.CanBound) continue;
                    ++all;
                    if (p!=this && (p.RouteLeft>RouteLeft || p.RouteLeft==RouteLeft && p.Slot>Slot)) ++behind;
                }
                return behind<Mathf.Min(2,all/2);
            }
        }
        bool Guards => CoverHalf && CanBound && Ammo>0 && !Team.HoldFire && WeaponAvailable;
        bool Covering => Guards && HasAim;
        bool ResumeCrossing => InStreet && Health==Condition.Fit && !Shaken && (!CoverHalf || LineTurn==MarchTurn.Scout);
        bool AtApproach => Team.Accepted.Approach && CanBound && (Building!=null || TrenchDuty);
        bool Crossing => AtApproach || OnMarch && Health==Condition.Fit && !Pinned &&
            (LineTurn==MarchTurn.Cross || LineTurn==MarchTurn.Scout && Team.Shield!=null);

        MarchTurn TurnAt(Battlefield map,int tick,float left)
        {
            if (OnMarch)
            {
                if (LineTurn==MarchTurn.Cover) return MarchTurn.Cover;
                if (Team.PausedFor==OrderPause.Together || LineTurn==MarchTurn.Wait || OrderedRun && Sheltered && Team.Screen==Section.ScreenPhase.Growing)
                    return MarchTurn.Wait;
                if (Duty==Duty.Moving && !Pinned && (LineTurn!=MarchTurn.Move ||
                    InStreet && !Sheltered && map.OnRoad(Position) && !InPassage)) return MarchTurn.Cross;
            }
            // The order releases the squad. At the door or below the lip, local entry takes over.
            ref var order=ref Team.Accepted;
            bool close=AtApproach && Vector2.Dot(order.Entry-Position,order.Entry-order.StepOff)>0 ||
                Team.Overwatch && left<=20 && TrenchDuty && !InTrench && CanBound;
            // Even the advancing half covers a close target until it loses the shot.
            if (InTheOpen && !pendingFoot && !Team.HoldFire && order.Purpose!=MovePurpose.Withdraw && UrgentShot(tick))
                return MarchTurn.Cover;
            if (Guards && !Withdrawing(tick) && left>6 && (close || HasAim || MarchThreat(tick).HasValue || Answering(tick).HasValue))
                return MarchTurn.Cover;
            return close ? MarchTurn.Cross : MarchTurn.Move;
        }

        // Up with a man who catches his breath, or the one who stays with him. Whoever is still behind walks up first.
        bool StandsBy => Marching && MarchLimit<.1f && (Team.RestHalt || Team.RestMate==this);

        bool WaitTurn(Battlefield map,int tick,float left,out bool dash)
        {
            if (Fleeing) return dash=false;
            var duty=AtTransport ? MarchTurn.Cross : TurnAt(map,tick,left);
            dash=duty==MarchTurn.Cross && (Team.PreferredGround==MarchGround.Cover || Team.Accepted.Approach || TrenchDuty) ||
                tick<alarmUntil && Team.Overwatch && CanBound;
            if (duty==MarchTurn.Wait && LineTurn==MarchTurn.Wait)
            {
                ref var road=ref Team.Street;
                Brace(map,road.Axis*.45f+road.Left*(road.Across(Position)>0 ? -1 : 1),tick);
            }
            // A rifleman fires from his marching posture. Changing it can use up the whole halt.
            else if (duty!=MarchTurn.Cross && PauseToAim(map,tick)) Brace(map,Target==null ? ShotFacing : LookFacing,tick,kneel:Launcher);
            // Round the corner he waits until it has gone. In front of its gun he runs for cover that is nearer than the vehicle, never at it.
            else if (Duty==Duty.Moving && ArmorAlert(tick) && BlockedByArmor(map.Routes,tick))
            {
                dash=Seen is { Armored:true } seen && tick-seen.At<Production.TicksPerSecond &&
                    (Goal-Position).sqrMagnitude<(armorAt-Position).sqrMagnitude && !map.ClearView(armorAt,Laws.StandingEye,Goal,Laws.StandingEye);
                if (dash) return false;
                Brace(map,armorAt-Position,tick);
            }
            else if (duty is not (MarchTurn.Wait or MarchTurn.Cover) && StandsBy)
            {
                // Down on a knee and looking outward, the leader up the road.
                if (Team.OrderedStance==null && Stance==Stance.Stand && !Sheltered) Take(Stance.Crouch,tick);
                var ahead=WayOn.normalized;
                Brace(map,MarchThreat(tick)-Position ?? (this==Team.Leader ? ahead :
                    ahead*.45f+Vector2.Perpendicular(ahead)*(Slot%2==0 ? 1 : -1)),tick,kneel:false);
            }
            else if (duty is MarchTurn.Wait or MarchTurn.Cover)
            {
                if (!Sheltered && UnderFire(tick) && Team.OrderedStance==null)
                    // A launcher is fired from the knee. Flat on the ground its gunner would never begin to aim.
                    Take(duty==MarchTurn.Cover && (Team.Preparing==this || !Pinned && CanShoot && LauncherShot(Target)) ? Stance.Crouch : Stance.Prone,tick);
                Brace(map,MarchThreat(tick)-Position ?? (Answering(tick).HasValue ? Team.Answer.From :
                    Team.Accepted.Approach ? Team.Accepted.Entry-Position : WayOn),tick);
            }
            else return false;
            return true;
        }

        // Keep the file clear of the back corners even while the carrier is
        // accelerating from rest. ShareRoad still has final say at a crossing.
        Vector2 ClearEscort(Routes nav,Vector2 desired,RoadUser driver)
        {
            var offset=Position-driver.At;
            float behind=-Vector2.Dot(offset,driver.Facing);
            if (behind< -driver.HalfLength-7-driver.Speed || behind>driver.HalfLength+7 ||
                behind>driver.HalfLength+1.5f && Vector2.Dot(desired,driver.Facing)<=driver.Speed) return desired;
            var left=Vector2.Perpendicular(driver.Facing);
            float gap=Vector2.Dot(offset,left);
            float room=driver.Half.y+1.2f-Mathf.Abs(gap);
            if (room<=0) return desired;
            var outwards=left*(gap<0 ? -1 : 1);
            if (!nav.OpenSegment(Position,Position+outwards*room,Travel.Foot)) return desired;
            desired+=outwards*Mathf.Max(0,room*2-Vector2.Dot(desired,outwards));
            if (behind<0) return desired;
            float closing=Vector2.Dot(desired,driver.Facing)-driver.Speed;
            float space=Mathf.Max(0,behind-driver.HalfLength-.55f);
            return desired-driver.Facing*Mathf.Max(0,closing-space*1.5f);
        }

        // The bearing is public geometry. Never pass the observed person,
        // the window number or the intended route to the view.
        internal Vector3 WatchStreet(int tick)
        {
            ref var street=ref Team.Street;
            if (street.Half==0 || !MarchingToGoal || LineTurn==MarchTurn.Cross ||
                LineTurn!=MarchTurn.Wait && (this==Team.Leader || (tick+ScanTurn*31)%90>=35)) return default;
            var block=street.Across(Position)>0 ? street.RightBlock : street.LeftBlock;
            if (block==null || block.Collapsed) return default;
            float best=36*36;
            Vector3 look=default;
            for (int i=0;block.HasPort(i);i++)
            {
                if (block.IsRoof(i)) continue;
                var ray=block.Window(i)-Position;
                if (Vector2.Dot(ray,block.Facing(i))>=0 || Vector2.Dot(ray,street.Axis)<-3) continue;
                float height=block.Storey(i);
                float cost=ray.sqrMagnitude+(height>0 ? 0 : 50);
                if (cost>=best) continue;
                best=cost;
                look=ray.World(height);
            }
            return look.normalized;
        }

        // Aim down the pavement and take the wall where it is reachable.
        // Both legs must stay open, including the return to the ordered path.
        bool StreetLane(Battlefield map,int tick,Vector2 end,Vector2 forward,float lead)
        {
            ref var street=ref Team.Street;
            if (street.Half==0 || Vector2.Dot(forward,street.Axis)<.65f) return false;
            float across=street.Across(Position);
            if (Mathf.Abs(across)>13) return false;
            float side=Mathf.Abs(across)>.8f ? Mathf.Sign(across) :
                MarchOffset.x!=0 ? Mathf.Sign(MarchOffset.x) : Slot%2==0 ? -1 : 1;
            if (Team.Shield is { } shield && MarchThreat(tick) is Vector2 from &&
                Vector2.Dot(shield.At-Position,shield.Facing)>shield.HalfLength+5 &&
                Mathf.Abs(street.Across(from))>8)
                side=-Mathf.Sign(street.Across(from));
            var point=Position+street.Axis*lead;
            float offset=street.Half+1.35f;
            var edge=point+street.Left*(side*offset-across);
            if (LineTurn!=MarchTurn.Cross)
                for (int i=1;i<=8;i++)
                {
                    var p=edge+street.Left*(side*i);
                    if (!map.Routes.Free(p,Travel.Foot)) { offset+=i-1.2f; break; }
                    if (map.NearBarrier(p) && CoveredHere(map,p,tick)) { offset+=i; break; }
                }
            float change=Mathf.Clamp(side*offset-across,-lead,lead);
            for (int i=0;i<3;i++,change*=.5f)
            {
                var via=point+street.Left*change;
                if (!OpenVia(map.Routes,via,end) ||
                    !map.Routes.ParkedClear(Position,end,Travel.Foot,via:via)) continue;
                laneAim=via;
                return true;
            }
            return false;
        }
    }
}
