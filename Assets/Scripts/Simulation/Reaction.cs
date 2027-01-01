using System;
using UnityEngine;

namespace Siltline
{
    // What a crew under fire is doing about it, as it reports it.
    internal enum Reaction : byte { None, Searching, ReturningFire, MovingOff, AvoidingLauncher, InCover }

    // One answer to one attack. It lasts while rounds keep coming and the hatches stay shut, and a new order ends it.
    [LanState]
    internal struct CrewReaction
    {
        internal Reaction Doing;
        internal int Since, Until, Order;
        // Where the fire seems to come from, as a direction. Zero while nobody aboard could tell.
        internal Vector2 From;
        // All of it so far came from an aircraft over there, and a window on that side has nothing to do with it.
        internal bool Aloft;
        // Off the road and out of sight until then, with the rest of the route still ahead.
        internal int LowUntil;
        // When something that can kill them last struck the hull or went close by. Zero once they have acted on it.
        internal int Struck;
        // The order on which this crew has already backed off once. From then on it pushes through.
        internal int BrokeOrder;
        internal int NextMove;
        // How often they have looked for cover round here on this order, and where they turned away first.
        internal int Tries;
        internal Vector2 Shied;
        // Where they stood when they last set off for cover.
        internal Vector2 Left;
        // The place he was sent to and has left for a while.
        internal Vector2? Post;
        // Routes already refused on the way back to the post. A new alarm abandons the return.
        internal System.Collections.Generic.List<Vector2> Approaches;
        // Whoever was seen firing at them.
        internal Person Shooter;
        // A launcher somebody aboard can see, and when its next round can come.
        internal Person Launcher;
        internal int LauncherDue;
        // Where it was last seen. The crew remembers that whether the desk heard of it or not.
        internal Sighting? Menace;
        // Short bursts at the likeliest windows over there. Nobody ordered them.
        internal AreaFire? Fire;

        internal readonly bool Active(int tick) => tick<Until;

        internal readonly void State(ref Skirmish.LanHash h)
        {
            h.Add((int)Doing); h.Add(Since); h.Until(Until); h.Add(Order); h.Exact(From); h.Add(Aloft);
            h.Until(LowUntil); h.Add(Struck); h.Add(BrokeOrder); h.Until(NextMove); h.Add(Tries); h.Exact(Shied); h.Exact(Left);
            h.Add(Approaches?.Count ?? -1);
            if (Approaches!=null) foreach (var at in Approaches) h.Exact(at);
            h.Add(Post.HasValue); if (Post is { } post) h.Exact(post);
            h.Add(Shooter?.Key ?? -1); h.Add(Launcher?.Key ?? -1); h.Until(LauncherDue);
            if (Menace is { } seen) { h.Add(seen.Key); h.Add(seen.At); h.Exact(seen.Position); }
            if (Fire is { } fire) { h.Exact(fire.at); h.Add(fire.target?.Places ?? -1); h.Add(fire.since); }
        }
    }

    // What a squad does about rounds from somebody none of them can see.
    [LanState]
    internal struct SquadAnswer
    {
        // The side they come from, when that began and when the last one came from there.
        internal Vector2 From;
        internal int Since, Last;
        // The likeliest place over there. It stays the same while they can fire at it.
        internal AreaFire? Fire;
        // Who of them gets a round there from where he is, one bit for each slot.
        internal int Lines;
        // The last place they fired at. Quiet doesn't mean that whoever shot from there has gone, so half of them keep an eye
        // on it until they are out of its sight or it is settled.
        internal AreaFire? Watched;

        internal readonly bool Active(int tick) => From!=default && tick-Last<Person.QuietTicks;

        // The first side stands until nothing has come from there for as long as a man stays pressed.
        internal void Hear(Vector2 from,int tick)
        {
            bool same=Vector2.Dot(from,From)>.7f;
            if (!Active(tick) || !same && tick-Last>=Person.PressureMemory) this=new SquadAnswer { From=from, Since=tick, Last=tick, Fire=Fire, Lines=Lines };
            else if (same) Last=tick;
        }

        // One of them has seen somebody go down over there. If there are more, their next round says so.
        internal void Settle(Vector2 way)
        {
            if (From!=default && Vector2.Dot(way.normalized,From)>.7f) this=default;
        }

        internal readonly void State(ref Skirmish.LanHash h)
        {
            h.Exact(From); h.Add(Since); h.Add(Last); h.Add(Lines);
            if (Fire is { } fire) { h.Exact(fire.at); h.Add(fire.target?.Places ?? -1); h.Add(fire.since); }
            if (Watched is { } place) { h.Exact(place.at); h.Add(place.target?.Places ?? -1); h.Add(place.since); }
        }
    }

    internal sealed partial class Person
    {
        // Since when he has been answering fire from somebody unseen, as a crew or with his squad.
        int? Answering(int tick) => !Team.Stats.Human ? Reaction.Active(tick) ? Reaction.Since : null :
            Team.Answer.Active(tick) ? Team.Answer.Since : null;

        // With no order to, the men who are not on their way fire. Of a squad on the move it is the half that covers the other.
        // Where only one half is left every second of those still walking stops for one burst and goes on. On the run nobody does.
        internal bool FreeToAnswer => !Launcher && !Pinned && (!Walking || Guards ||
            !Team.Overwatch && InTheOpen && (LastSuppression<Team.Answer.Since || Burst>0) &&
            Team.RunOrder!=LastOrder && Team.Accepted.Purpose!=MovePurpose.Withdraw && StopsFirst);
        // A burst at their place is his to fire, and nobody is in his sights before it.
        bool AnswerDue => !Fleeing && Target==null && AnswersFire && OnMark;
        // The first of them, the third and so on. A man alone is the first.
        bool StopsFirst
        {
            get
            {
                bool first=true;
                foreach (var p in Team.People)
                {
                    if (p==this) break;
                    if (p.InTheOpen && p.Mobile && !p.Pinned && !p.Launcher) first=!first;
                }
                return first;
            }
        }
        // Of those still on their feet the first, the third and so on.
        internal bool EverySecond
        {
            get
            {
                bool turn=true;
                foreach (var p in Team.People)
                {
                    if (p==this) break;
                    if (p.Mobile) turn=!turn;
                }
                return turn;
            }
        }
        // A round from here gets to the place they answer fire from.
        bool AnswerLine => (Team.Answer.Lines>>Slot&1)!=0;
        bool AnswersFire => AnswerLine && FreeToAnswer;

        // Order 0 is the one it arrives with.
        internal CrewReaction Reaction=new() { BrokeOrder=-1 };

        // The way the crew looks for whoever fires at it.
        internal Vector2 Suspected(int tick) => Reaction.Active(tick) ? Reaction.From : default;

        // Picked out, and not just gone below the sill.
        internal bool Found(int tick) => Target!=null && tick>=readyAt && !Target.Ducked;
        // Until then a crew that was shot at rakes the likeliest windows. A duel with another vehicle comes before that.
        internal bool Rakes(int tick) => Team.FireMark.HasValue && (Target==null ||
            Team.SuppressArea==null && Team.Vehicle!=null && Target.Team.Stats.Human && !Found(tick));

        // Rifle rounds on armour are only noise. Whatever goes through it, or anything at all without it, is another matter.
        // A gunship is built to stand it.
        internal bool Deadly(Weapon weapon) => !Team.Armored && !Team.Stats.Gunship || weapon is Weapon.Launcher or Weapon.Cannon or Weapon.Autocannon;

        // The last round out of any of its guns.
        internal int LastFired
        {
            get
            {
                int last=FireUntil-FireGestureTicks;
                if (Stations!=null) foreach (ref readonly var station in Stations.AsSpan()) last=Mathf.Max(last,station.FiredAt);
                return last;
            }
        }

        void Alert(int tick,Vector2 from,Person by)
        {
            if (Reaction.Order!=Team.LastOrder || !Reaction.Active(tick))
                Reaction=new CrewReaction { Doing=Siltline.Reaction.Searching, Since=tick, Order=Team.LastOrder,
                    BrokeOrder=Reaction.BrokeOrder, NextMove=Reaction.NextMove,
                    LowUntil=Reaction.Order==Team.LastOrder ? Reaction.LowUntil : 0,
                    Tries=Reaction.Order==Team.LastOrder ? Reaction.Tries : 0, Shied=Reaction.Shied, Left=Reaction.Left,
                    Struck=Reaction.Struck, Menace=Reaction.Menace, Post=Reaction.Order==Team.LastOrder ? Reaction.Post : null };
            Reaction.Until=tick+QuietTicks;
            // The first direction stands until a round comes in from clearly somewhere else.
            if (from==default) return;
            bool same=Reaction.From!=default && Vector2.Dot(from,Reaction.From)>.7f;
            Reaction.Aloft=by?.Airborne==true && (Reaction.Aloft || !same);
            if (same) return;
            Reaction.From=from.normalized;
            NextCheck=Mathf.Min(NextCheck,tick+1);
        }

        // Inside, a hit tells front, side or rear and nothing finer. Over its own engine a crew hears no rifle (FORMULAS.md).
        internal Vector2 StruckFace(in Shot shot)
        {
            var (front,side)=Shot.ArmorFace(Facing,shot.Weapon,shot.Muzzle,shot.Impact,default);
            var left=Vector2.Perpendicular(Facing);
            return front ? Facing : !side ? -Facing : Vector2.Dot((shot.Muzzle-shot.Impact).Ground(),left)>0 ? left : -left;
        }

        internal void Mind(Person met,int tick,bool outgunned)
        {
            var toward=met.Position-Position;
            Alert(tick,toward,met);
            Reaction.From=toward.normalized;
            if (outgunned) Reaction.Struck=Mathf.Max(1,tick);
        }

        internal void Meet(Person launcher,int tick,int due)
        {
            var toward=launcher.Position-Position;
            Alert(tick,toward,launcher);
            Reaction.From=toward.normalized;
            Reaction.Launcher=launcher;
            Reaction.LauncherDue=tick+due;
            Reaction.Menace=new Sighting(launcher,tick,ReportName);
        }

        internal void CarryOn(int was,int order)
        {
            LastOrder=order;
            if (Reaction.Order==was) Reaction.Order=order;
            if (Reaction.BrokeOrder==was) Reaction.BrokeOrder=order;
            if (MissileStop.order==was) MissileStop.order=order;
            if (Mathf.Abs(Crew.FireOrder)==was+1) Crew.FireOrder=Crew.FireOrder<0 ? -(order+1) : order+1;
        }

        // Ticks until this crew's gun can fire on its target.
        internal int GunReadyIn(int tick)
        {
            if (Target==null || !WeaponAvailable || Team.HoldFire) return int.MaxValue;
            return Mathf.Max(SwingTicks(Target.Position-Position),Mathf.Max(AcquiredAt,NextRound)-tick);
        }

        // Waiting out of sight keeps the route.
        bool LyingLow(int tick)
        {
            if (tick>=Reaction.LowUntil || Reaction.Order!=Team.LastOrder || Driver is not { ReverseStop:null }) return false;
            Velocity=Vector2.zero;
            Turn=0;
            return true;
        }
    }

    internal sealed partial class Section
    {
        internal SquadAnswer Answer;

        // What they fire at with nobody in sight: the ordered place, or else the one they suspect.
        internal AreaFire? FireMark => SuppressArea ?? (Vehicle!=null ? Leader.Reaction.Fire : Answer.Fire);

        // Under fire from two sides one man who has nothing to shoot at takes the second. The others stay on the first.
        internal void WatchBehind(Vector2 from,int tick)
        {
            Person free=null;
            float nearest=float.PositiveInfinity;
            foreach (var p in People)
            {
                if (!p.FreeToTurn(tick)) continue;
                var way=from-p.Position;
                // A quarter of the circle ahead of him is enough to find somebody in.
                if (Vector2.Dot(p.Facing,way.normalized)>.7f) return;
                if (p.Target!=null || way.sqrMagnitude>=nearest) continue;
                nearest=way.sqrMagnitude;
                free=p;
            }
            free?.TurnAbout(from,tick);
        }
    }

    public sealed partial class Skirmish
    {
        internal const int SearchedInVain=Laws.OpeningSeconds*Production.TicksPerSecond;

        void React(Person hull)
        {
            ref var state=ref hull.Reaction;
            var team=hull.Team;
            MindDanger(hull);
            // With nobody fit aboard it all waits until somebody is. Whoever is about to get out has nothing more to decide.
            if (state.Doing==Reaction.None || hull.CrewLost || !hull.Mobile || hull.Crew.FireOrder==-(team.LastOrder+1)) return;
            bool lost=state.Order!=team.LastOrder;
            // Whoever has come to a stop where they don't see him is there. To shunt for the last few metres would bring him back
            // into their sight. In front of a door he would have to roll off again, and before he has left he is nowhere yet.
            if (!lost && team.PausedFor is OrderPause.Evading or OrderPause.Watched && hull.TravelPending && hull.Driver?.ReverseStop==null &&
                (Ticks+team.Id)%5==0 && hull.Velocity.sqrMagnitude<.04f && (hull.Goal-hull.Position).sqrMagnitude<Look.CloseSquared &&
                (hull.Position-state.Left).magnitude>hull.Driver.HalfLength && !Map.Routes.AtDoor(hull.Position,hull.Facing,hull.Driver.Half) &&
                !Watched(team,hull.Position) &&
                (Mark(hull,hull.Goal)==null || Mark(hull,hull.Position).HasValue)) hull.Leave(Map,hull.Position,Ticks);
            // Off the road he has waited long enough. He drives on, whether they still fire or not. A truck has no armour to do
            // that with while they watch where he was sent.
            // Whoever has had enough gives up that road and looks for one that nobody covers.
            if (!lost && state.Post==null && Ticks>=state.LowUntil && team.PausedFor is OrderPause.Evading or OrderPause.Watched)
            {
                var post=team.Destination;
                if ((Spent(hull) || Commander.Unarmoured(team.Role) && Watched(team,post)) && hull.CanLeave(Ticks) &&
                    hull.Leave(Map,hull.Position,Ticks)) state.Post=post;
                else team.ResumeOrder(team.PausedFor,Ticks);
            }
            if (lost || !state.Active(Ticks))
            {
                // The fire has stopped. He goes on with his order, or where he has none left a house that is known to be held stays under fire.
                if (!lost && team.PausedFor==OrderPause.None && state.Fire is { house: { } held } && !team.HoldFire && ReportedIn(held,team.Side)>0)
                {
                    if ((Ticks+team.Id)%10==0) state.Fire=LikelyPlace(hull,state);
                    if (state.Fire.HasValue) return;
                }
                if (!lost && team.PausedFor is OrderPause.Evading or OrderPause.Watched)
                {
                    state.Doing=InCover(hull) ? Reaction.InCover : Reaction.MovingOff;
                    state.Fire=null;
                    if (state.Post is not { } post || hull.TravelPending && !hull.HeldUp ||
                        state.Approaches==null && (Ticks+team.Id)%Production.TicksPerSecond!=0) return;
                    if (!GoBack(hull,post)) return;
                    state.Post=null;
                    // With a new order on its way the old one can't be taken up. The pause ends with whichever comes first.
                    if (!team.ResumeOrder(team.PausedFor,Ticks)) return;
                }
                state=new CrewReaction { BrokeOrder=state.BrokeOrder, NextMove=state.NextMove, Order=state.Order, Tries=lost ? 0 : state.Tries, Shied=state.Shied, Left=state.Left };
                return;
            }
            // He keeps their heads down whatever else he does, also while he gets out of the way.
            if (team.HasFireOrder) state.Fire=null;
            else if (state.From!=default && (Ticks<=state.Since+1 || (Ticks+team.Id)%10==0)) state.Fire=LikelyPlace(hull,state);
            // Waiting off the road is for a place they don't see. In the open, or shot at behind their cover by somebody who does
            // see them there, they look for a better one or drive on.
            bool shotAt=state.Until-Ticks>Person.QuietTicks-SearchedInVain;
            bool lookedForExit=false;
            bool found=shotAt && team.PausedFor==OrderPause.Evading && !hull.TravelPending && (Ticks+team.Id)%5==0;
            if ((found || Ticks<state.LowUntil) && hull.Driver is { ReverseStop:null } && Watched(team,hull.Position))
            {
                state.LowUntil=0;
                state.Doing=Reaction.MovingOff;
                if (Leaves(ref state)) return;
            }
            // Behind something that hides them from everybody they know of, with no round coming in, they are where they wanted to be.
            if (team.PausedFor==OrderPause.Evading && !hull.TravelPending && hull.UnsafeUntil-Ticks<=Person.QuietTicks-SearchedInVain &&
                !Watched(team,hull.Position,team.Vehicle.OpenGun))
            {
                state.Struck=0;
                state.Doing=!team.HoldFire && (hull.Found(Ticks) || hull.Raking.HasValue) ? Reaction.ReturningFire : Reaction.InCover;
                return;
            }
            if (state.Launcher is { } launcher)
            {
                if (hull.Target==launcher) state.Menace=new Sighting(launcher,Ticks,hull.ReportName);
                if (!launcher.Mobile || launcher.Pinned || !launcher.Threatens(hull,Ticks)) state.Launcher=null;
                // Whoever fires first wins, but a machine gun wins against nobody behind a sill. Otherwise smoke, and out of its sight.
                else if (hull.Target!=launcher || team.Vehicle.OpenGun || Ticks+hull.GunReadyIn(Ticks)>state.LauncherDue)
                {
                    if (Ticks>=state.NextMove)
                    {
                        ScreenThreat(hull,launcher.Position-hull.Position,warning:true);
                        if (!(state.Tries>=2 && BreakOut(hull)))
                            BackOff(hull,launcher.Position,launcher.EyeHeight(Map,Ticks)+launcher.FloorHeight,launcher.Building,hide:false);
                    }
                    state.Doing=Reaction.AvoidingLauncher;
                    return;
                }
            }
            bool leaving=team.PausedFor is OrderPause.Evading or OrderPause.Watched && hull.TravelPending;
            // Hit or nearly: they do something about it this moment, whatever came of the round and wherever they were going.
            // Only a crew that has its gun on him and is unhurt so far fires its round first, and leaves its own view clear.
            if (state.Struck!=0 && !Duels(hull,state))
            {
                if (state.Struck==Ticks || state.Struck==Ticks-1) ScreenThreat(hull,state.From,warning:true);
                // A crew already on its way out keeps to that, unless whoever fires now sees where it is going.
                bool settled=leaving && !Watched(team,hull.Driver?.ReverseStop ?? (hull.TravelPending ? hull.Goal : hull.Position));
                if (settled || (Ticks-state.Struck)%5<=1 && Leaves(ref state)) (state.Doing,state.Struck)=(Reaction.MovingOff,0);
                else if (Ticks-state.Struck>=SearchedInVain) state.Struck=0;
            }
            if (state.Doing is Reaction.MovingOff or Reaction.AvoidingLauncher or Reaction.InCover && (Ticks<state.LowUntil || Ticks<state.NextMove && hull.TravelPending))
            {
                // The guns stay on them.
                if (state.Menace is Sighting menace && menace.Located(Ticks)) state.From=(menace.Position-hull.Position).normalized;
                if (InCover(hull)) state.Doing=Reaction.InCover;
                return;
            }
            state.Doing=!team.HoldFire && (hull.Found(Ticks) || hull.Raking.HasValue) ? Reaction.ReturningFire : Reaction.Searching;
            // Through is the quickest way out of a lane where nothing can hurt them. But nobody stands in one without hitting
            // back: with no round out for a while they go where they can shoot, or else out of sight. A gunner without a roof
            // over his head doesn't stay for a second exchange.
            bool exchanged=Ticks-state.Since>=SearchedInVain;
            bool spent=Spent(hull), outshot=spent || team.Vehicle.OpenGun && exchanged && shotAt;
            if (state.From==default || hull.TravelPending && !(spent && shotAt) ||
                Ticks<state.NextMove-(spent && !hull.TravelPending ? Person.QuietTicks-SearchedInVain : 0) || !outshot &&
                (!exchanged || hull.Target!=null && hull.NextRound>Ticks || Ticks-hull.LastFired<SearchedInVain) ||
                !shotAt && !Watched(team,hull.Position,spent)) return;
            var goal=team.Destination;
            if (!outshot && team.PausedFor is OrderPause.None or OrderPause.Evading && hull.CanLeave(Ticks) && TakeStand(hull,hull.Position))
            {
                if (team.PauseOrder(OrderPause.Evading,Ticks)) state.Post??=goal;
                state.Doing=Reaction.MovingOff;
            }
            else if (Leaves(ref state)) state.Doing=Reaction.MovingOff;

            bool Leaves(ref CrewReaction state)
            {
                // A spotted crew, a hit and a failed exchange can all ask for the same escape this tick.
                // A launcher can drop out between those requests, changing whose fire to avoid.
                if (state.From==default || lookedForExit) return false;
                lookedForExit=state.Launcher==null;
                if (state.Tries>=2 && BreakOut(hull)) return true;
                // Whoever they are running from is the one to hide from, also when it is only the man beside the launcher they have seen.
                return state.Launcher==null && state.Menace is Sighting menace && menace.Located(Ticks) && Covers(menace,hull.Position,team.Stats.Eye) ?
                    BackOff(hull,menace.Position,EyeOf(menace,out var room),room) :
                    (state.Launcher ?? state.Shooter) is { Mobile:true } shooter ?
                    BackOff(hull,shooter.Position,shooter.EyeHeight(Map,Ticks)+(shooter.Airborne ? shooter.Lift : shooter.FloorHeight),shooter.Building) :
                    state.Fire is { house: { } house } ? BackOff(hull,house.Center,TopWindow(house),house) :
                    BackOff(hull,hull.Position+state.From*FarAlarm,Laws.StandingEye,null);
            }
        }

        // Arrived, or waiting off the road with the rest of the route ahead.
        bool InCover(Person hull) => hull.Driver?.ReverseStop==null && hull.Velocity.sqrMagnitude<.04f &&
            (!hull.TravelPending || Ticks<hull.Reaction.LowUntil);

        // Driven off twice round here, they are done with hiding. Whoever can take more drives on to where he
        // was sent, the others go back to where they set out if nobody covers the way, and either keeps to it as long as they are
        // fired at.
        bool BreakOut(Person hull)
        {
            ref var state=ref hull.Reaction;
            var team=hull.Team;
            if (hull.Driver?.ReverseStop!=null || team.PausedFor==OrderPause.RoadClosed) return false;
            var post=state.Post ?? team.Destination;
            if (Commander.Unarmoured(team.Role) && Watched(team,post)) return false;
            bool back=Spent(hull);
            var to=back ? team.StepOff : post;
            if ((to-hull.Position).sqrMagnitude<Look.CloseSquared) return false;
            if (!hull.TravelPending || (hull.Goal-to).sqrMagnitude>=Look.CloseSquared)
            {
                if (!hull.CanLeave(Ticks) || !hull.Leave(Map,to,Ticks,back ? at=>Watched(team,at) : null,seconds:0,shotAt:back)) return false;
                if (back)
                {
                    if (team.PauseOrder(OrderPause.Evading,Ticks,OrderPause.Watched)) state.Post??=post;
                }
                else if (team.PausedFor==OrderPause.None || team.ResumeOrder(team.PausedFor,Ticks))
                {
                    team.Destination=post;
                    state.Post=null;
                }
            }
            state.NextMove=Ticks+Person.QuietTicks;
            return true;
        }

        // Its only big gun stands in the open and nobody is left at it but the man who has to drive.
        bool Silent(Person hull) => hull.Team.Vehicle.OpenGun && (hull.Crew.Occupant(1)<0 || hull.Crew.DriverAway) || Dry(hull);

        // Nothing aboard fires again before an attack is over. The big gun is empty or still takes that long to load, and
        // none of the others has a round for whoever is there.
        bool Dry(Person hull)
        {
            var spec=hull.Team.Vehicle;
            if (spec.Gun==null || hull.Ammo>0 && hull.NextRound-Ticks<Person.QuietTicks) return false;
            for (int i=0;i<(hull.Stations?.Length ?? 0);i++)
            {
                ref readonly var gun=ref spec.Secondary[i];
                if (hull.Stations[i].Ammo>0 && (gun.Seat<0 || hull.Crew.Occupant(gun.Seat)>=0) &&
                    (gun.Weapon==Weapon.MountedGun || hull.Target?.Team.Armored==true)) return false;
            }
            return true;
        }

        // It has whoever fires at it in its sights and can hurt him, and nothing has gone through the hull since he began.
        bool Duels(Person hull,in CrewReaction state) => !hull.Team.HoldFire && !hull.Team.Vehicle.OpenGun && !Spent(hull) &&
            hull.DamageTick<state.Since && hull.Found(Ticks) && hull.CanFireAt(hull.Target) &&
            Person.DirectWeapon(hull.Target.Team.Stats,hull.Team.Vehicle) &&
            Vector2.Dot(state.From,(hull.Target.Position-hull.Position).normalized)>.7f;

        // Nobody has to aim at them first. A crew that sees people with a launcher, or armour it can't hurt, knows what comes
        // next. A closed gun fights the launcher, an open one is no match for somebody behind a sill and gets out of the way.
        void MindDanger(Person hull)
        {
            if (hull.Target is not { Mobile:true, Pinned:false } met || hull.CrewLost || !Person.DirectWeapon(met.Team.Stats,hull.Team.Vehicle)) return;
            // A pilot who has nothing left for it simply flies on. He breaks off when somebody fires (Aviation.MindFire).
            bool outgunned=hull.Flight==null && (!hull.CanFireAt(met) || met.Team.Stats.CarriesLauncher && hull.Team.Vehicle.OpenGun);
            if (!outgunned && !met.Team.Stats.CarriesLauncher) return;
            ref var state=ref hull.Reaction;
            // The man beside a launcher doesn't take its place in what they remember.
            bool known=state.Menace is Sighting old && Ticks-old.At<Person.QuietTicks && System.Array.Exists(met.Team.People,p=>p.Key==old.Key);
            if (known && (Ticks+hull.Team.Id)%Production.TicksPerSecond!=0) return;
            if (!known) hull.Mind(met,Ticks,outgunned);
            var sight=new Sighting(met,Ticks,hull.ReportName);
            if (!known || Endangers(sight,hull.Team) || !Endangers(state.Menace.Value,hull.Team)) state.Menace=sight;
        }

        // One more like the last and it is over: half the hull has gone, or all of the crew but one, or the gun is silent.
        // They break off then and go on only by a way nobody covers.
        bool Spent(Person hull) => Shorthanded(hull) || hull.Injuries*2>=hull.Team.Durability;

        bool Shorthanded(Person hull) => Silent(hull) || hull.Crew.Wounded>0 && hull.Team.CrewSize-hull.Crew.Wounded<=1;

        // On fire, with nobody aboard who can put it out. As long as she drives they take her to whoever can mend her, by a
        // way the enemy doesn't cover, and once the fire is out they go on with their order. Without such a way they get out
        // where they have stopped. So does a crew that can't drive and has no answer to whoever still fires at it. Nobody
        // leaves a gun that is firing, and an order given to a burning vehicle is carried out first.
        void MindFire(Person hull)
        {
            var team=hull.Team;
            if (hull.Injuries==0 && !hull.Crew.Disabled && hull.Crew.FireOrder==0 || (Ticks+team.Id)%5!=0 ||
                !hull.Mobile || hull.CrewLost || hull.Flight!=null) return;
            bool burns=team.Vehicle.Burning(hull.Injuries), shotAt=hull.Reaction.Active(Ticks);
            if (!burns)
            {
                if (hull.Crew.FireOrder!=0) team.Respond("Fire is out");
                hull.Crew.FireOrder=0;
                if (!hull.Crew.Disabled || !shotAt || !Watched(team,hull.Position)) return;
            }
            int order=team.LastOrder+1;
            bool moves=hull.TravelPending && !hull.HeldUp, leaving=hull.Crew.FireOrder==-order;
            if (hull.Crew.FireOrder==0) hull.Crew.FireOrder=order;
            if (hull.Driver?.ReverseStop!=null || moves && !leaving && hull.Crew.FireOrder!=order || AtRepair(team,hull.Position)) return;
            if (!leaving)
            {
                if ((Ticks+team.Id)%Production.TicksPerSecond!=0 || burns && ToRepair(hull)) return;
                // No way out of here: they pull up as soon as nobody sees them.
                var stop=hull.Position+hull.Velocity*(hull.Velocity.magnitude/(2*VehicleLibrary.ServiceBrake));
                if (moves && !Watched(team,stop) && hull.Leave(Map,stop,Ticks)) hull.Crew.FireOrder=-order;
                // Getting out of the lane comes first, and a gun that hits back is worth staying for.
                if (moves || hull.Reaction.Struck!=0 || !Shorthanded(hull) && Ticks-hull.LastFired<SearchedInVain) return;
            }
            if (moves) return;
            hull.Crew.FireOrder=order;
            CallFire(hull);
            AbandonVehicle(hull);
        }

        // One more word on the radio when they act on it.
        void CallFire(Person hull)
        {
            var desk=Desk(hull.Team.Side);
            if (hull.Team.Vehicle.Burning(hull.Injuries)) desk.Net?.Struck(desk.Units[hull.Team.Id],Ticks,hull.Injuries);
        }

        bool AtRepair(Section team,Vector2 at) => Engineering.Repairing(team) || Mends(team.Company,at);
        bool Mends(Force f,Vector2 at) => ServiceSite(f,at,repair:true)!=null || ServiceTruck(f,at,repair:true)!=null;

        // The nearest base or supply truck that repairs, by a road nobody covers for longer than it takes to aim.
        bool ToRepair(Person hull)
        {
            var team=hull.Team;
            if (hull.TravelPending && AtRepair(team,hull.Goal)) return true;
            if (!hull.CanLeave(Ticks)) return false;
            var post=team.Destination;
            if (!TryExits(hull,()=>NextRepair(hull),at=>Watched(team,at),false)) return false;
            ref var state=ref hull.Reaction;
            if (state.Order!=team.LastOrder) (state.Order,state.Post)=(team.LastOrder,null);
            if (state.Post==null) CallFire(hull);
            if (team.PauseOrder(OrderPause.Evading,Ticks)) state.Post??=post;
            state.Doing=Reaction.MovingOff;
            state.NextMove=Ticks+Person.QuietTicks;
            return true;
        }

        Vector2? NextRepair(Person hull)
        {
            var team=hull.Team;
            var f=team.Company;
            float least=float.PositiveInfinity;
            var best=hull.Position;
            foreach (var site in f.Sites)
                if (Serves(f,site,repair:true)) Offer(site.Position,f.ResupplyReach);
            foreach (var driver in vehicles)
                if (driver!=hull && Serves(f,driver.Team,repair:true)) Offer(driver.Position,f.TruckReach);
            return float.IsPositiveInfinity(least) ? null : best;

            void Offer(Vector2 hub,float reach)
            {
                if (!Map.Routes.NearestReachable(hull.Position,hub,team.Stats.Travel,out var at,(int)reach-1) || Refused(at)) return;
                float road=Map.Routes.Least(hull.Position,at,team.Vehicle);
                if (road<least) (least,best)=(road,at);
            }
        }

        // One road between pictures for a stationary crew whose next fire check may send it for repair.
        // Leave still checks the current exit, destination and fire before taking any road.
        const int ExitTries=4;
        void ForeseeRepair(Person hull)
        {
            int until=Production.TicksPerSecond-(Ticks+hull.Team.Id)%Production.TicksPerSecond;
            if (until>ExitTries || !hull.Mobile || hull.Velocity!=Vector2.zero || !hull.Team.Vehicle.Burning(hull.Injuries) ||
                !hull.CanLeave(Ticks+until) || AtRepair(hull.Team,hull.Position)) return;
            refused.Clear();
            while (refused.Count<ExitTries && NextRepair(hull) is Vector2 place)
            {
                if (Map.Routes.Ask(hull.Driver,hull.Position,place,Routes.WreckSize(hull.Team))) break;
                refused.Add(place);
            }
        }

        // Prepare the later roads beside the first ones. Only Leave chooses, in order, after checking
        // the turn and exposure. A failed attempt puts the driver back in exactly the same place.
        bool TryExits(Person hull,Func<Vector2?> next,Predicate<Vector2> seen,bool shotAt,Vector2? home=null)
        {
            var roads=Map.Routes;
            refused.Clear();
            while (refused.Count<ExitTries)
            {
                int first=refused.Count;
                int batch=Environment.ProcessorCount==1 ? 1 : home.HasValue ? ExitTries : 2;
                while (refused.Count<first+batch && next() is Vector2 place) refused.Add(place);
                if (refused.Count==first) break;
                int last=refused.Count-1;
                if (last>first)
                {
                    roads.Forget();
                    var size=Routes.WreckSize(hull.Team);
                    roads.Ask(hull.Driver,hull.Position,refused[last],size);
                    if (home.HasValue) roads.Ask(hull.Driver,hull.Position,home.Value,size);
                    roads.LookAhead(Map);
                    try
                    {
                        for (int i=first;i<last;i++)
                            if (hull.Leave(Map,refused[i],Ticks,seen,shotAt:shotAt)) return true;
                    }
                    finally { roads.Forget(); }
                }
                if (hull.Leave(Map,refused[last],Ticks,seen,shotAt:shotAt)) return true;
                if (refused.Count<first+batch) break;
            }
            return false;
        }

        // Clear of the burning hull and out of the sight of everybody who was reported or fired at it, by a way they see
        // little of.
        Vector2? FromWreck(Person hull,Vector2 foot)
        {
            var known=hull.Reaction.From;
            if (known==default) return null;
            var threat=hull.Reaction.Menace?.Position ?? foot+known*FarAlarm;
            return Nearest(foot,foot,threat,Travel.Foot,at=>
            {
                float way=(at-foot).magnitude;
                if ((at-hull.Position).sqrMagnitude<Look.CloseSquared || Map.ClearView(threat,Laws.StandingEye,at,Laws.StandingEye) ||
                    SeenOnFoot(hull,at)) return float.PositiveInfinity;
                return way*(1+(SeenOnFoot(hull,Vector2.Lerp(foot,at,1/3f)) ? 1 : 0)+(SeenOnFoot(hull,Vector2.Lerp(foot,at,2/3f)) ? 1 : 0));
            });
        }

        // Whoever got out of that hull would be seen there by somebody with a weapon.
        bool SeenOnFoot(Person hull,Vector2 at,int within=int.MaxValue)
        {
            foreach (var seen in Desk(hull.Team.Side).Contacts.Values)
                if (seen.Located(Ticks) && Ticks-seen.At<within && !seen.ByEar && Person.FiringPlatform(seen.Stats,seen.Airborne) && Covers(seen,at,Laws.StandingEye)) return true;
            return hull.Reaction.Menace is Sighting own && own.Located(Ticks) && Ticks-own.At<within && Covers(own,at,Laws.StandingEye);
        }

        // He stays behind his cover while somebody who was just seen looks at the ground round it, and nobody shoots at him there.
        internal bool Besieged(Person man)
        {
            if (man.LeftHull==null || man.UnderFire(Ticks) || SeenOnFoot(man.LeftHull,man.Position)) return false;
            for (int turn=0;turn<8;turn++)
                if (SeenOnFoot(man.LeftHull,man.Position+Person.Rotate(Vector2.up,45*turn)*Look.Close,Person.QuietTicks)) return true;
            return false;
        }

        static float TopWindow(Structure house)
        {
            float top=0;
            for (int i=0;i<house.Capacity;i++) if (house.HasPort(i)) top=Mathf.Max(top,Look.PortLevel(house,i));
            return top;
        }

        // Somebody reported out in the open is in no house: without a window, only where he was seen counts.
        int ReportedIn(Structure house,int side)
        {
            int men=0;
            foreach (var seen in Desk(side).Contacts.Values)
                if (seen.Located(Ticks) && (seen.Post>=0 || house.Contains(seen.Position)) && Commander.ReportedWindow(house,seen)>=0) ++men;
            return men;
        }

        bool BackOff(Person hull,Vector2 threat,float height,Structure from,bool hide=true)
        {
            ref var state=ref hull.Reaction;
            // With no way out, look again in a second.
            state.NextMove=Ticks+Production.TicksPerSecond;
            var team=hull.Team;
            bool driving=hull.TravelPending;
            var post=team.Destination;
            var eye=(threat,height,from);
            // A truck driven off the place it was sent to stays in cover. Going back would only start it all again.
            bool done=state.Post==null && Commander.Unarmoured(team.Role) && (post-hull.Position).sqrMagnitude<9*9;
            // Back behind something, on along his own road, or else off to the side or round and away, whichever is quickest.
            // A man at an open gun first looks for a place where nobody at all sees him, then for one without launchers. In the
            // open only as a last resort. Whoever would still stand in front of somebody's rifle there drives on if his own
            // road leads out of the lane.
            bool open=team.Vehicle.OpenGun;
            float through=hull.RoadToCover(at=>!Map.ClearView(at,team.Stats.Eye,threat,height,null,from),out _);
            if (!(open && Away(true)) && (open && through<=Town.SearchRadius || !Away(false)))
            {
                // Everything round here is covered. A crew that can't take more goes back the way it came, unless it is through sooner.
                if (CanReturn() && hull.Leave(Map,team.StepOff,Ticks,Seen)) driving=false;
                else if (hide || !hull.EvadeStrike(Map,Ticks,eye)) return false;
            }
            state.NextMove=Ticks+Person.QuietTicks;
            // The same corner counts on. A new one farther along starts afresh.
            if ((hull.Position-state.Shied).sqrMagnitude>Town.SearchRadius*Town.SearchRadius) (state.Tries,state.Shied)=(0,hull.Position);
            ++state.Tries;
            state.Left=hull.Position;
            if (!team.PauseOrder(OrderPause.Evading,Ticks)) return true;
            if (done) team.Destination=hull.Asked=hull.Goal;
            else if (!driving) state.Post??=post;
            return true;

            bool CanReturn() => Spent(hull) && hull.CanLeave(Ticks) && !Watched(team,team.StepOff) &&
                Map.Routes.Least(hull.Position,team.StepOff,team.Vehicle)+hull.TurnRoad(team.StepOff-hull.Position)<through;

            bool Away(bool wary)
            {
                if (hull.EvadeStrike(Map,Ticks,eye,hide:true,avoid:at=>Watched(team,at,wary),through:through)) return true;
                if (!TryExits(hull,()=>WayOut(hull,eye,wary),Seen,true,!wary && CanReturn() ? team.StepOff : null)) return false;
                driving=false;
                return true;
            }

            bool Seen(Vector2 at) => Watched(team,at);
        }

        // The quickest way out of its sight for a hull that has to turn first. That may be a place on its own road.
        Vector2? WayOut(Person hull,(Vector2 at,float height,Structure room) threat,bool wary)
        {
            var team=hull.Team;
            if (!hull.CanLeave(Ticks)) return null;
            var from=hull.Position;
            float limit=hull.RoadToCover(at=>Hides(hull,threat,at,wary),out var ahead);
            return Nearest(from,from,threat.at,team.Stats.Travel,at=>
            {
                // Round and away, or backwards all the way.
                float way=Map.Routes.Least(from,at,team.Vehicle);
                float road=Mathf.Min(way+hull.TurnRoad(at-from),hull.BackRoad(way)+hull.TurnRoad(from-at));
                return road<limit && Hides(hull,threat,at,wary) ? road : float.PositiveInfinity;
            }) ?? (limit<=Town.SearchRadius ? ahead : null);
        }

        // The whole hull is out of its sight there, and out of everybody else's who counts.
        bool Hides(Person hull,(Vector2 at,float height,Structure room) threat,Vector2 at,bool wary)
        {
            var side=Vector2.Perpendicular((at-threat.at).normalized)*hull.Driver.HalfLength;
            return !Refused(at) && !Seen(at) && !Seen(at+side) && !Seen(at-side) && !Watched(hull.Team,at,wary);

            bool Seen(Vector2 at) => Map.ClearView(at,hull.Team.Stats.Eye,threat.at,threat.height,null,threat.room);
        }

        // Somebody was reported who sees that place and has a weapon that hurts them. A wary crew counts those too who can
        // only hit the man at an open gun.
        bool Watched(Section s,Vector2 at,bool wary=false,Vector2? from=null)
        {
            bool Exposed(in Sighting seen) => Covers(seen,at,s.Stats.Eye) &&
                !(from is Vector2 start && Covers(seen,start,s.Stats.Eye));
            foreach (var seen in Desk(s.Side).Contacts.Values)
                if (Endangers(seen,s,wary) && Exposed(seen)) return true;
            if (s.Vehicle==null) return false;
            ref readonly var state=ref s.Leader.Reaction;
            // The launcher they have seen for themselves counts before anybody has reported it.
            if (state.Menace is Sighting own && Endangers(own,s) && Exposed(own)) return true;
            if (state.Launcher is not { Mobile:true } launcher || !launcher.Threatens(s.Leader,Ticks)) return false;
            bool Seen(Vector2 point) => Map.ClearView(point,s.Stats.Eye,launcher.Position,
                launcher.EyeHeight(Map,Ticks)+launcher.FloorHeight,null,launcher.Building);
            return Seen(at) && !(from is Vector2 start && Seen(start));
        }

        // A marker fades within a minute. Whoever ran from a gun nobody has seen drive away stays where he is for as long as his
        // headquarters thinks it may still cover that place.
        bool StillWatched(Section s,Vector2 at)
        {
            if (Watched(s,at)) return true;
            foreach (var gun in s.Company.Heavy.All)
                if (gun.Report is Sighting seen && Harms(seen,s) && Covers(seen,at,s.Stats.Eye))
                {
                    Desk(s.Side).Units[s.Id].KeptBy=seen;
                    return true;
                }
            return false;
        }

        // The same for the way there. Behind the next corner it would only shoot at them again.
        bool WayWatched(Section s,Vector2 post)
        {
            for (float left=Vector2.Distance(s.Position,post);left>0;left-=10)
                if (StillWatched(s,Vector2.MoveTowards(post,s.Position,left))) return true;
            return StillWatched(s,post);
        }

        // Riflemen fight riflemen. It is armour and aircraft they can't stand in front of.
        bool Endangers(in Sighting seen,Section s,bool wary=false) => seen.Located(Ticks) && Harms(seen,s,wary);

        bool Harms(in Sighting seen,Section s,bool wary=false) => !seen.ByEar &&
            (s.Vehicle!=null || seen.Armored || seen.Airborne) && !Desk(s.Side).Surrendered(seen.Key) &&
            Person.FiringPlatform(seen.Stats,seen.Airborne) && (Person.DirectWeapon(seen.Stats,s.Vehicle,wary && s.Vehicle?.OpenGun==true) ||
                seen.Stats.ShouldersFor(seen.ObservedEquipment ?? Faction.Union,s.Vehicle,s.Leader.Airborne));

        bool Covers(in Sighting seen,Vector2 at,float eye)
        {
            if (!Look.InReach((seen.Position-at).sqrMagnitude,seen.CoverageIn(Map,Ticks))) return false;
            float height=EyeOf(seen,out var room);
            return Map.ClearView(at,eye,seen.Position,height,null,room);
        }

        float EyeOf(in Sighting seen,out Structure room)
        {
            // Indoors he looks out of the window he was seen at, storeys and all. If that one has gone he can be at any other.
            room=seen.Stats.Human ? Map.StructureAt(seen.Position) : null;
            int window=room==null ? -1 : Commander.ReportedWindow(room,seen);
            return room==null ? seen.Stats.Eye+seen.FlightHeight : window<0 ? TopWindow(room) : Look.PortLevel(room,window);
        }

        // The cheapest of the places round that one: folds in the ground, and the far sides of the houses.
        Vector2? Nearest(Vector2 from,Vector2 round,Vector2 threat,Travel travel,Func<Vector2,float> cost)
        {
            const int step=6;
            var away=(round-threat).normalized;
            float least=float.PositiveInfinity;
            Vector2? best=null;
            for (int far=step;far<=Town.SearchRadius && far<least;far+=step)
                for (int turn=0;turn<8;turn++) Offer(round+Person.Rotate(away,(turn+1)/2*((turn&1)==0 ? 45 : -45))*far);
            foreach (var house in Map.Structures)
                if (!house.Collapsed && (house.Center-round).sqrMagnitude<Town.SearchRadius*Town.SearchRadius)
                    Offer(house.Center+(house.Center-threat).normalized*(house.Radius+step));
            return best;

            void Offer(Vector2 at)
            {
                if ((at-from).magnitude-step>=least || !Map.Size.Inside(at) || !Map.Routes.NearestReachable(from,at,travel,out at,step)) return;
                float price=cost(at);
                if (price>=least) return;
                least=price;
                best=at;
            }
        }

        // Somebody reported whom his guns reach from there.
        Sighting? Mark(Person hull,Vector2 at)
        {
            var team=hull.Team;
            if (team.HoldFire || !hull.WeaponAvailable) return null;
            foreach (var seen in Desk(team.Side).Contacts.Values)
                if (seen.Located(Ticks) && !seen.ByEar && !seen.Airborne && (seen.Position-at).sqrMagnitude<=hull.RangeSquared &&
                    Person.DirectWeapon(team.Stats,seen.Vehicle) && Covers(seen,at,team.Stats.Eye)) return seen;
            return null;
        }

        // It goes back once nobody reported there covers the way. Until then it stays out of their sight and fights whom it can.
        bool GoBack(Person hull,Vector2 post)
        {
            ref var state=ref hull.Reaction;
            var team=hull.Team;
            // Not in a burning vehicle, nor while somebody is still at work on it.
            if (hull.Crew.FireOrder!=0 || hull.RepairPoints>0 && team.Company.Supplies>=team.RepairCost && AtRepair(team,hull.Position)) return false;
            // A truck, an ambulance or an excavator can't take a hit at all.
            bool spent=Spent(hull) || Commander.Unarmoured(team.Role), fights=!Shorthanded(hull);
            if (state.Approaches==null)
            {
                if (!Watched(team,post,!fights) && hull.TakeUpAgain(Map,post,Ticks,at=>Watched(team,at,!fights),spent ? 0 : Laws.OpeningSeconds)) return true;
                team.PauseOrder(OrderPause.Watched,Ticks,OrderPause.Evading);
                if (fights && (Ticks<state.NextMove || hull.Found(Ticks)) && !Watched(team,hull.Position) &&
                    Mark(hull,hull.Position) is Sighting mark)
                {
                    state.From=(mark.Position-hull.Position).normalized;
                    state.Aloft=false;
                    state.Fire=LikelyPlace(hull,state);
                    return false;
                }
                if (Ticks<state.NextMove) return false;
                // A distant post can be a drive across the city. Try one approach per tick after the fire stops.
                if (fights)
                {
                    state.Approaches=new(4);
                    return false;
                }
            }
            else
            {
                if (fights && TakeStand(hull,post,state.Approaches)) return false;
                state.Approaches=null;
            }
            // Nothing to shoot at and no covered way. A crew that can take a hit goes on all the same: it was sent there.
            if (!spent && hull.TakeUpAgain(Map,post,Ticks)) return true;
            // The last man of a crew brings the wounded back to where they set out by a way nobody covers. Without one he waits until
            // it has been quiet as long again, and then goes behind his own smoke.
            if (!fights && (team.StepOff-hull.Position).sqrMagnitude>Look.CloseSquared && hull.CanLeave(Ticks))
            {
                if (!Watched(team,team.StepOff) && hull.Leave(Map,team.StepOff,Ticks,at=>Watched(team,at))) return false;
                if (Ticks-state.Until>=Person.QuietTicks && hull.Leave(Map,team.StepOff,Ticks))
                {
                    if (state.From!=default) ScreenThreat(hull,state.From,warning:true);
                    return false;
                }
            }
            if (Watched(team,hull.Position,!fights))
                BackOff(hull,state.Menace?.Position ?? hull.Position+state.From*FarAlarm,Laws.StandingEye,null);
            return false;
        }

        // Out to a place near that one where he has somebody to shoot at and nothing that kills him looks on. Failing that,
        // nearer to it by more than it takes to start again. Never farther from it, or he would go to and fro between two of
        // them. Not every one of them has a way to it that they don't see.
        bool TakeStand(Person hull,Vector2 near,System.Collections.Generic.List<Vector2> approaches=null)
        {
            var team=hull.Team;
            hull.Reaction.NextMove=Ticks+Person.QuietTicks;
            float now=(hull.Position-near).magnitude, left=now-2*Look.Close;
            var tried=approaches ?? refused;
            if (approaches==null) tried.Clear();
            while (tried.Count<4 && Nearest(hull.Position,near,hull.Position,team.Stats.Travel,Worth) is Vector2 place)
            {
                if (hull.Leave(Map,place,Ticks,at=>Watched(team,at)))
                {
                    hull.Reaction.Approaches=null;
                    return true;
                }
                tried.Add(place);
                if (approaches!=null) return true;
            }
            return false;

            float Worth(Vector2 at) => (at-hull.Position).sqrMagnitude<Look.CloseSquared || Refused(at,tried) || Watched(team,at) ? float.PositiveInfinity :
                (at-near).magnitude is var gap && (now==0 || gap<now) && Mark(hull,at).HasValue ? gap :
                gap<left ? Town.SearchRadius+gap : float.PositiveInfinity;
        }
        bool Refused(Vector2 at,System.Collections.Generic.List<Vector2> tried=null) => (tried ?? refused).Exists(p=>(p-at).sqrMagnitude<Look.CloseSquared);
        [LanLocal("Working list")] readonly System.Collections.Generic.List<Vector2> refused=new(4);

        // Where somebody just went down, a house on that side where men were reported, the one with the most windows looking
        // at us, or whatever stands over there.
        AreaFire? LikelyPlace(Person hull,in CrewReaction state) => state.Aloft ? null :
            LikelyPlace(hull,state.From,state.Since,state.Fire);

        AreaFire? LikelyPlace(Person gunner,Vector2 side,int since,AreaFire? held)
        {
            bool mounted=gunner.Team.Vehicle!=null;
            float reach=AnswerRange(gunner);
            if (reach<=0) return null;
            var look=new Look(gunner,Ticks,true);
            AreaFire Place(Vector2 at,Structure house=null) =>
                new() { at=house?.Center ?? at, target=house, since=since, hard=since, open=Ticks, steady=true };
            if (mounted && gunner.Target is { Ducked:true } hidden && Place(hidden.Position,hidden.Inside ? hidden.Building : null) is var cover &&
                OpenTo(gunner,cover)) return cover;
            if (held is { } kept && !OpenTo(gunner,kept)) held=null;
            if (held is { house: { } }) return held;
            AreaFire? best=null;
            var most=(men:0,windows:0);
            foreach (var house in Map.Structures)
            {
                var way=house.Center-gunner.Position;
                float far=way.sqrMagnitude, ahead=Vector2.Dot(way,side);
                // A face of the hull covers 45 degrees to either side.
                if (far>reach*reach || ahead<=0 || 2*ahead*ahead<far || !house.Holdable || !house.HasPort(0) ||
                    house.Service!=null && !house.Service.SeenBy(gunner.Team.Side) || house.Entered(gunner.Team.Side)) continue;
                int windows=Bits(Facing(house,look.Eye,reach*reach));
                var worth=(men:windows>0 ? ReportedIn(house,gunner.Team.Side) : 0,windows);
                if (worth.CompareTo(most)<=0) continue;
                var order=Place(default,house);
                if (!OpenTo(gunner,order)) continue;
                most=worth;
                best=order;
            }
            // A wall or hedge they are laid on gives way only to a house where somebody was reported.
            if (held.HasValue && most.men==0) return held;
            if (best.HasValue)
            {
                gunner.ForgetWindows();
                return best;
            }
            // Only the side is known. They look along the walls and hedges there, 20 degrees to either side, and take the first they can hit.
            var from=mounted ? MainCradle(gunner,gunner.Position+side) : SuppressionMuzzle(gunner)+Knee(gunner);
            float height=from.y-Map.SightBase(gunner.Position,null);
            var along=Person.Rotate(side,Mathf.PingPong((Ticks-since)*.5f+20,40)-20);
            var seen=ShotPath.First(Map,from,from+(along*reach).World(mounted ? -height-3 : -2*height));
            if (!seen.Blocked) return null;
            var spot=Place(Vector2.MoveTowards(seen.Point.Ground(),gunner.Position,.5f));
            return OpenTo(gunner,spot) ? spot : null;
        }

        static float AnswerRange(Person gunner) => gunner.Team.Vehicle!=null ? RakeRange(gunner) :
            gunner.Ammo>AreaFire.Reserve(gunner.LoadLimit) ? gunner.Range : 0;

        // His gun gets a round onto that place from where he is, and none of our own people are in its way.
        bool OpenTo(Person gunner,in AreaFire order)
        {
            float reach=AnswerRange(gunner);
            if (reach<=0 || gunner.Inside && !(gunner.AtPost && gunner.Building.Faces(gunner.Post,order.at,readOnly:true))) return false;
            var look=new Look(gunner,Ticks,true);
            if (order.house is { } b ? !b.Holdable || b.Entered(gunner.Team.Side) ||
                (Facing(b,look.Eye,reach*reach)&~order.target.Masked(this,gunner))==0 :
                gunner.Team.Vehicle==null && !SafeSuppression(gunner,look.Eye,order.at,order.at)) return false;
            return gunner.Team.Vehicle!=null ? RakeAim(look,order,reach,out _) :
                DistanceSquared(order.at,look.Eye)<=reach*reach && SuppressionAim(look,order,out _,shift:Knee(gunner));
        }

        // Rounds from somebody none of them sees: they fire back at the likeliest place on that side until it has been quiet
        // for as long as ends an alarm. Whoever sees somebody fires at him instead.
        internal void AnswerFire(Section s)
        {
            ref var answer=ref s.Answer;
            if (answer.From==default) return;
            if (s.HoldFire || s.ForcedTarget.HasValue || s.Party>=0 || s.Riding!=null) { answer=default; return; }
            bool quiet=!answer.Active(Ticks);
            if (quiet) (answer.Fire,answer.Lines)=(null,0);
            if (Ticks>answer.Since+1 && (Ticks+s.Id)%10!=0) return;
            if (quiet)
            {
                // A plain loop: a lambda over s would cost a new object on every call, also on the ticks he does nothing.
                foreach (var p in s.People)
                    if (p.Mobile && answer.Watched is { } place && InReach(p,place)) return;
                answer=default;
                return;
            }
            var held=answer.Fire is { } on && Beyond(on.at) ? answer.Fire : null;
            (answer.Fire,answer.Lines)=(null,0);
            // The place they were ordered to fire at stays their mark, also from where they are shot at on the way.
            if (s.SuppressArea.HasValue) { Take(s.SuppressArea,~0); return; }
            // Where one of them saw somebody over there comes first, unless they are on such a place already.
            // With somebody elsewhere whom one of them sees, or has only just lost, they look for him and don't guess.
            AreaFire? spotted=null;
            foreach (var p in s.People)
            {
                if (!p.Mobile || p.Seen is not { ByEar:false, Airborne:false } seen || !seen.Stats.Human || Ticks-seen.At>=Person.QuietTicks) continue;
                if (!Beyond(seen.Position))
                {
                    if (p.Target!=null || Ticks-seen.At<Person.ContactMemory) return;
                    continue;
                }
                var house=seen.Post>=0 ? Map.StructureAt(seen.Position,.6f) : null;
                var at=house?.Center ?? seen.Position;
                if (held is { } now && (house!=null ? now.house==house : (now.at-at).sqrMagnitude<=4*Laws.PassRadius*Laws.PassRadius))
                {
                    spotted=null;
                    break;
                }
                spotted??=new AreaFire { at=at, target=house, since=answer.Since, hard=answer.Since, open=Ticks, steady=true };
            }
            // They stay on one place for as long as somebody with a hand free has a shot at it. Failing that it is one that any of
            // them could hit, for when he gets to it.
            int free=0;
            foreach (var p in s.People) if (Answers(p) && p.FreeToAnswer) free|=1<<p.Slot;
            foreach (int who in stackalloc[]{ free,~free })
            {
                if (who==0) continue;
                if (Take(spotted,who) || Take(held,who)) return;
                foreach (var p in s.People)
                    if ((who>>p.Slot&1)!=0 && Answers(p) && Take(LikelyPlace(p,answer.From,answer.Since,null),who)) return;
            }

            bool Beyond(Vector2 at)
            {
                var way=at-s.Position;
                float ahead=Vector2.Dot(way,s.Answer.From);
                return ahead>0 && 2*ahead*ahead>=way.sqrMagnitude;
            }
            bool Take(AreaFire? at,int who)
            {
                if (at is not { } area) return false;
                int lines=0;
                foreach (var p in s.People) if (Answers(p) && OpenTo(p,area)) lines|=1<<p.Slot;
                if ((lines&who)==0) return false;
                (s.Answer.Fire,s.Answer.Lines)=(area,lines);
                s.Answer.Watched=area;
                return true;
            }
            // He sees that place and it is no farther than they fire back.
            bool InReach(Person p,in AreaFire place)
            {
                var eye=new Look(p,Ticks,true).Eye;
                return DistanceSquared(place.at,eye)<=p.Range*p.Range && (place.house is { } b ?
                    b.Holdable && !b.Entered(s.Side) && Facing(b,eye,p.Range*p.Range)!=0 :
                    Map.ClearView(p.Position,Laws.StandingEye,place.at,Laws.StandingEye));
            }
            static bool Answers(Person p) => p.Mobile && !p.Pinned && !p.Launcher && (!p.Inside || p.AtPost);
        }

        // A squad in front of a tank or below a gunship that none of them can hurt runs out of its sight together. When it drives on and
        // sees them there they run again. They go back when it has left. An order to stay there, to fight that vehicle, or to run
        // somewhere until they are there, stands.
        internal void HideFromArmour(Section s)
        {
            if ((Ticks+s.Id)%Person.ScanInterval!=0) return;
            bool hiding=s.Hiding;
            if (!hiding && (s.Holding || s.Garrison!=null || s.Party>=0 || s.Work!=null || s.Accepted.Purpose==MovePurpose.Board || s.ForcedTarget.HasValue ||
                s.RunOrder==s.LastOrder && Array.Exists(s.People,p=>p.OnMarch && p.TravelPending) ||
                s.PausedFor is not (OrderPause.None or OrderPause.Regrouping or OrderPause.Together or OrderPause.ArmorAhead) &&
                !(s.PausedFor==OrderPause.Supplies && s.Accepted.Purpose==MovePurpose.Service))) return;
            bool under=UnderArmour(s,out var gun), running=hiding && Array.Exists(s.People,p=>p.Mobile && p.BreakingContact);
            if (under) Desk(s.Side).Units[s.Id].KeptBy=gun;
            if (hiding)
            {
                foreach (var p in s.People) p.GunAtWindow=p.AtPost && LooksIn(s,p);
                if (running || Lurks(s)) s.GunNear=Ticks;
                // The wall can hide the whole squad before the last man stops, then expose them again.
                if (running && s.Garrison==null) s.PauseOrder(under ? OrderPause.Breaking : OrderPause.Outgunned,Ticks,s.PausedFor);
                if (running && (s.Garrison!=null || !(under && InItsSight(s,gun,s.Destination))))
                {
                    // Whoever is there already and still in its view takes another place there.
                    if (under && s.Garrison==null) BehindOneWall(s,SightOf(s,gun),s.Destination,gun,settled:true);
                    return;
                }
                if (!under)
                {
                    s.PauseOrder(OrderPause.Outgunned,Ticks,OrderPause.Breaking);
                    if (s.BrokenApproach is Vector2 post && !Array.Exists(s.People,p=>p.Mobile && (p.Pinned || p.UnderFire(Ticks))) &&
                        Ticks-s.GunNear>=Person.QuietTicks && !StillWatched(s,s.StepOff) && !StillWatched(s,s.Destination) && !WayWatched(s,post)) TakeUpMarch(s,post,s.PausedFor);
                    return;
                }
            }
            else if (!under) return;
            var hidden=OutOfItsSight(s,gun,out var house);
            // Where they are going will do if it doesn't see that either and it is no farther.
            if (!hiding && hidden is Vector2 near && (s.Destination-s.Position).sqrMagnitude<=(near-s.Position).sqrMagnitude && !InItsSight(s,gun,s.Destination)) return;
            // A cloud covers them on the way. With nothing to get behind it has to do.
            SmokeOrder(Desk(s.Side).Units[s.Id],Vector2.MoveTowards(s.Position,gun.Position,ThreatScreenRange),true);
            if (hidden is not Vector2 refuge || !s.PauseOrder(OrderPause.Breaking,Ticks,s.PausedFor)) return;
            s.GunNear=Ticks;
            GoBehind(s,refuge,house,SightOf(s,gun),gun:gun);
        }

        // What that gun sees of a place, to ask later. A method of its own: a lambda in the caller would cost a new object
        // every time it is entered, also on the ticks that end before asking.
        Func<Vector2,bool> SightOf(Section s,Sighting gun) => at=>InItsSight(s,gun,at);

        // Off the way they were on to a place nobody there sees. The order they leave for it stays theirs.
        void GoBehind(Section s,Vector2 refuge,Structure house,Func<Vector2,bool> seen,bool run=true,Sighting? gun=null)
        {
            if (s.BrokenApproach==null)
            {
                s.BrokenApproach=s.Destination;
                s.Accepted.ResumePurpose=s.Accepted.Purpose;
                s.Accepted.ResumeRun=false;
                s.StepOff=s.Position;
            }
            s.Accepted.Purpose=MovePurpose.Withdraw;
            s.Garrison=house;
            s.Destination=refuge;
            s.MarchOrder=s.LastOrder;
            s.RunOrder=run ? s.LastOrder : -1;
            s.Heading=(refuge-s.Position).normalized;
            if (s.LaidAt>=0) s.PackBattery(Ticks);
            if (house==null)
            {
                AssignMarch(s,s.Heading,refuge,false);
                BehindOneWall(s,seen,refuge,gun);
            }
            foreach (var p in s.People)
                if (p.Mobile) p.Flee(Map,house);
        }

        // Told to take a house the enemy holds, without a round or a grenade left among them, they go to the last cover before it and
        // stay there on that order until somebody brings rounds. Then they storm it.
        internal void AwaitRounds(Section s)
        {
            if ((Ticks+s.Id)%Person.ScanInterval!=0 || !s.Stats.Human || s.Accepted is not { Kind:Intent.Garrison, Building:int id }) return;
            var house=Map.Structures[id];
            if (s.AwaitsRounds)
            {
                if ((house.Side==s.Side || !WantsRounds(s) && (s.Reserve*2>=s.Capacity || !StockAt(s))) &&
                    !Array.Exists(s.People,p=>p.Mobile && p.UnderFire(Ticks)))
                    TakeUpMarch(s,house.Door,OrderPause.Supplies,house);
                else if (UnderArmour(s,out var gun) && InItsSight(s,gun,s.Destination) && OutOfItsSight(s,gun,out _) is Vector2 aside)
                    GoBehind(s,aside,null,SightOf(s,gun),gun:gun);
                return;
            }
            if (s.Armed || s.Garrison!=house || house.Side==s.Side || Desk(s.Side).Units[s.Id].Assault!=null || Array.Exists(s.People,p=>p.Inside && p.Health!=Condition.Dead) ||
                !HeldByEnemy(house,s.Side) || !s.PauseOrder(OrderPause.Supplies,Ticks)) return;
            WaitForRounds(s,house);
        }

        static bool WantsRounds(Section s) => Array.Exists(s.People,p=>p.Mobile && !p.HasTube && p.Ammo==0 && p.Member.StoresFor(s.Equipment)>0);

        // Behind the nearest thing that the house they are to take can't see past.
        void WaitForRounds(Section s,Structure house)
        {
            bool seen=Seen(s.Position);
            GoBehind(s,(seen ? Nearest(s.Position,s.Position,house.Center,Travel.Foot,at=>Seen(at) ? float.PositiveInfinity : (at-s.Position).magnitude) :
                house.LastCover(Map,s.Position,house.Door)) ?? s.Position,null,Seen,seen);
            bool Seen(Vector2 at) => house.Reaches(Map,at) || Watched(s,at);
        }

        // Somebody within reach of them still has stores to hand over.
        bool StockAt(Section s)
        {
            var f=s.Company;
            foreach (var site in f.Sites) if (LocalStock(f,site,s.Position,f.ResupplyReach)) return true;
            foreach (var truck in Teams(s.Side))
                if (truck.SuppliesNearby && DistanceSquared(truck.Position,s.Position)<=Laws.Square(f.HandoverReach(truck.Stats))) return true;
            return false;
        }

        // They lie close together there: the first free place around it that the gun doesn't see either. The edge of what it can't see moves
        // on with it, the middle stays hidden longest.
        void BehindOneWall(Section s,Func<Vector2,bool> seen,Vector2 refuge,Sighting? gun,bool settled=false)
        {
            const float room=FightingInterval/2;
            foreach (var p in s.People)
            {
                if (!p.Mobile || settled && (p.Walking || !p.OnMarch || !seen(p.Position))) continue;
                bool Fits(Vector2 at) => Map.Routes.Free(at,Travel.Foot) && Map.Routes.OpenSegment(refuge,at,Travel.Foot) &&
                    !Array.Exists(s.People,q=>(settled ? q!=p : q.Slot<p.Slot) && q.Mobile && (q.MarchGoal-at).sqrMagnitude<Battlefield.SlotGapSquared) &&
                    !seen(at);
                // Try his own side of the wall first, then alternate left and right to avoid crossing his mates.
                var toward=p.Position==refuge ? s.Heading : (p.Position-refuge).normalized;
                Vector2? place=null;
                for (int k=0;k<=8*s.People.Length;k++)
                {
                    var at=refuge+Person.Rotate(toward,Production.Spread((k+7)%8)*45)*((k+7)/8*room);
                    if (!Fits(at)) continue;
                    // Prefer cover that lasts until he gets there. Keep the closest safe spot as a fallback.
                    place??=at;
                    if (gun is { Action:Sighting.Activity.Moving, Airborne:false } moving &&
                        Map.ClearView(GunOnArrival(s,moving,(p.Position-at).magnitude),Laws.StandingEye,at,Laws.StandingEye)) continue;
                    place=at;
                    break;
                }
                p.MarchGoal=place??refuge;
                if (settled) p.Accept(Map,p.MarchGoal,s.LastOrder);
            }
        }

        bool LooksIn(Section s,Person p)
        {
            foreach (var seen in Desk(s.Side).Contacts.Values)
                if (Endangers(seen,s) && p.Building.Faces(p.Post,seen.Position,readOnly:true) &&
                    Look.Through(Map,p.Building,p.Post,seen.Position,seen.Stats.Eye+seen.FlightHeight,smoke:false)) return true;
            return false;
        }

        // One of them sees or hears it drive about near them. Quiet for as long as ends an alarm, it has left.
        bool Lurks(Section s)
        {
            bool Near(Sighting? report) => report is Sighting seen && Ticks-seen.At<Person.ContactInterval && seen.Action!=Sighting.Activity.Still &&
                (seen.Armored || seen.Airborne) && Person.FiringPlatform(seen.Stats,seen.Airborne) && !Desk(s.Side).Surrendered(seen.Key) &&
                (seen.Position-s.Position).sqrMagnitude<Town.SearchRadius*Town.SearchRadius;
            return Array.Exists(s.People,p=>p.Mobile && (Near(p.Seen) || Near(p.Heard)));
        }

        // A scout drone sees whoever stands in the open and tells its guns. A squad that hears one looks up. With nothing else to do
        // it breaks up: one of them fires at it, the one nearest to it calls it out before he goes, and the others hide.
        internal void HideFromDrone(Section s)
        {
            foreach (var force in sides)
            {
                if (!s.Hostile(force.Side)) continue;
                foreach (var drone in Picture(force.Side)?.Drones ?? Teams(force.Side))
                {
                    if (drone.Role!=Role.Drone || Desk(force.Side).Units[drone.Id] is not { Scouting:true } flight) continue;
                    var point=ScoutPosition(drone);
                    if (drone.Drone.Defender?.Team!=s && !HeardBy(point,s.Side,DroneDb,s)) continue;
                    s.Overhead=(point,Ticks+Person.ContactInterval);
                    if (s.Garrison!=null || s.Holding || s.Flight>0) return;
                    if (s.Overheard.flight!=flight.DroneLaunch) s.Overheard=(flight.DroneLaunch,Ticks);
                    var gunner=drone.Drone.Defender ?? DroneGuard(drone);
                    Person lookout=null;
                    foreach (var p in s.People)
                        if (p!=gunner && p.Mobile && (lookout==null ||
                            DistanceSquared(p.Position,drone.DronePoint)<DistanceSquared(lookout.Position,drone.DronePoint))) lookout=p;
                    foreach (var p in s.People)
                        if (p!=gunner) p.HideFrom(Map,drone.DronePoint,drone.Drone.Height(Ticks),s.Overheard,p==lookout,Ticks);
                    return;
                }
            }
        }

        // The nearest house with room for all of them, or the nearest place behind something. Round a corner a gun that drives sees them
        // again, so what it costs is the way there and from there into the house. A place that is too narrow for them, or that it looks
        // into by the time they are there, costs its way once more.
        Vector2? OutOfItsSight(Section s,Sighting gun,out Structure house)
        {
            int men=0;
            foreach (var p in s.People) if (p.Mobile) ++men;
            float least=Town.SearchRadius;
            house=null;
            foreach (var b in Map.Structures)
            {
                float far=(b.Door-s.Position).magnitude;
                if (far>=least || b.Collapsed || !b.Holdable || b.Nest || b.Ring || b.Hostile(s.Side) || b.Service!=null && b.Service.Side!=s.Side ||
                    Map.TooHot(b.Door) || Array.FindAll(b.Holders,p=>p==null).Length<men) continue;
                (least,house)=(far,b);
            }
            bool drives=gun.Airborne || gun.Action==Sighting.Activity.Moving;
            var door=house?.Door;
            float Cost(Vector2 at)
            {
                if (InItsSight(s,gun,at)) return float.PositiveInfinity;
                float far=(at-s.Position).magnitude, cost=far;
                if (drives) cost+=door is Vector2 next ? (next-at).magnitude : far;
                var then=GunOnArrival(s,gun,far);
                if (Map.ClearView(then,Laws.StandingEye+gun.FlightHeight,at,Laws.StandingEye)) cost+=far;
                // Room for one beside another.
                var side=Vector2.Perpendicular((at-gun.Position).normalized)*FightingInterval/2;
                foreach (var beside in stackalloc[]{ at-side,at+side }) if (InItsSight(s,gun,beside)) cost+=far;
                return cost;
            }
            // First against the back wall of a house, on the side away from where the gun will be by then: they keep the house between
            // them with the fewest steps.
            Vector2? BehindHouse()
            {
                float best=float.PositiveInfinity;
                Vector2? wall=null;
                foreach (var b in Map.Structures)
                {
                    float far=(b.Center-s.Position).magnitude;
                    if (b.Collapsed || far>=Town.SearchRadius) continue;
                    var then=gun.Airborne ? gun.Position : GunOnArrival(s,gun,far);
                    var at=b.Center+(b.Center-then).normalized*(b.Radius+BodyGap);
                    if (!Map.Size.Inside(at) || !Map.Routes.NearestReachable(s.Position,at,Travel.Foot,out at,6) || Cost(at) is var cost && cost>=best) continue;
                    (best,wall)=(cost,at);
                }
                return wall;
            }
            if ((BehindHouse() ?? Nearest(s.Position,s.Position,gun.Position,Travel.Foot,Cost)) is not Vector2 open || house!=null && least<=Cost(open)) return door;
            house=null;
            return open;
        }

        // The vehicle has been moving since the sighting, including the time the report spent on the radio.
        Vector2 GunOnArrival(Section s,in Sighting gun,float metres)
        {
            if (gun.Action!=Sighting.Activity.Moving) return gun.Position;
            float seconds=(Ticks-gun.At)*Step+metres/s.Leader.ReliefPace(Condition.Fit,0);
            return gun.Position+gun.Facing*(gun.Stats.Speed*seconds);
        }

        // Which includes the one they see themselves and nobody has reported yet.
        bool InItsSight(Section s,in Sighting gun,Vector2 at) => Watched(s,at) ||
            Map.ClearView(gun.Position,Laws.StandingEye+gun.FlightHeight,at,Laws.StandingEye);

        // What the squad sees for itself comes before what it was told.
        internal bool UnderArmour(Section s,out Sighting gun)
        {
            foreach (var p in s.People)
                if (p.Mobile && p.Seen is Sighting seen && Ticks-seen.At<Sighting.ReportLife && Beaten(s,seen))
                {
                    gun=seen;
                    return true;
                }
            foreach (var seen in Desk(s.Side).Contacts.Values)
                if (Beaten(s,seen))
                {
                    gun=seen;
                    return true;
                }
            gun=default;
            return false;
        }

        // A missile carrier that reaches it fires only while somebody sees it for the crew.
        bool Spots(Section s,in Sighting seen)
        {
            foreach (var team in Allies(s.Side))
                if (team.Role==Role.AFT10 && !team.Safe && !team.Isolated && !team.HoldFire && team.Leader is { Mobile:true, Ammo:>0 } gun &&
                    gun.WithinWeaponRange(seen.Vehicle,DistanceSquared(gun.Position,seen.Position),gun.RangeSquared)) return true;
            return false;
        }

        // Most of them stand in its view, and nobody has anything that reaches it and goes through. A rifle at an open hatch is no answer to a tank.
        bool Beaten(Section s,in Sighting seen)
        {
            // A crew steering a drone it can send into that vehicle has its answer in the air.
            // The vehicle they are sent to take is out of the fight.
            int key=seen.Key;
            if (!Endangers(seen,s) || s.Company.Claims.Exists(c=>c.Squad.Id==s.Id && c.Hull.Key==key) || s.Role==Role.Drone && s.Company.Supplies>=DivePrice && s.CanScout(Ticks) || Spots(s,seen)) return false;
            int men=0, open=0;
            foreach (var p in s.People)
            {
                if (!p.Mobile) continue;
                if (seen.CanAnswer(p.Member,p.Ammo,p.OnBack,p.Grenades,p.Position) &&
                    (!p.ServesLauncher && !seen.Airborne || (seen.Position-p.Position).sqrMagnitude<=p.RangeSquaredTo(seen.Vehicle,seen.Airborne)) ||
                    !seen.ClosedArmour && p.Target is { } mark && mark.Key==seen.Key && p.CanFireAt(mark)) return false;
                ++men;
                // Once they hide what counts is whether it sees a man where he is now, low wall or not.
                if (!p.Inside && !p.InTrench && (s.Hiding ? Covers(seen,p.Position,p.EyeHeight(Map,Ticks)) : !p.Sheltered && Covers(seen,p.Position,Laws.StandingEye))) ++open;
            }
            return s.Hiding ? open>0 : open*2>men;
        }
    }
}
