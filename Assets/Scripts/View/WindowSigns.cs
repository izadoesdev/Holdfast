using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // An enemy in a house has his own small diamond over the window he is known at. It goes with him to the next one and
    // says by itself whether he fires, keeps his head down, has been hit or is out of sight.
    public sealed partial class FieldHud
    {
        // Metres over the middle of the opening. The man, his flash and his smoke keep the opening to themselves.
        const float OverWindow=1;
        const float StruckSeconds=1.6f, DuckSeconds=1.2f, WindowPace=9, WindowMemory=2;

        // Where a man's sign stands and where it belongs since that tick, so that it walks along the wall instead of jumping.
        struct WindowMan
        {
            public Vector3 At,Goal;
            public int Known;
            public float Seen;
            // We saw him fall. An older report doesn't raise him again.
            public bool Down;
        }
        readonly Dictionary<int,WindowMan> windowSigns=new();
        readonly List<int> leftWindows=new();

        readonly HashSet<int> signedHouses=new();
        // Its men have signs of their own, so the house needs none that says an enemy is in there.
        bool Signed(Structure b) => signedHouses.Contains(b.Id) && !Known(b).entry.Active && !FriendlyHouse(Known(b));

        // Over his window, or over his head on a roof and in the middle of a room. A fixed gun keeps its own sign.
        Vector3? WindowPlace(Structure house,int post,Vector2 at,float storey)
        {
            if (house==null || house.HasFixedGun) return null;
            if (!house.HasPort(post) || house.IsRoof(post))
                return at.World(house.Foundation+house.Floor+storey+Profile.Roster[(int)Role.Line].Eye+OverWindow);
            var mouth=StructureFire.Mouth(house,post);
            // A wall that faces away shows nothing but its upper edge.
            var lens=play.Rig.Lens;
            bool away=Vector3.Dot(house.Facing(post).World(0),lens.orthographic ? lens.transform.forward : mouth-lens.transform.position)>0;
            mouth.y=away ? Mathf.Max(mouth.y+OverWindow,house.Foundation+house.Height) : mouth.y+OverWindow;
            return mouth;
        }

        // Whoever is in view has his sign at once. A report comes later, by voice or radio.
        void SeenInHouses()
        {
            signedHouses.Clear();
            var poses=play.View.EnemyPoses;
            for (int i=0;i<play.View.InSight.Count;i++)
            {
                var enemy=poses[i];
                ref readonly var pose=ref enemy.Motion;
                if (!enemy.Stats.Human || !pose.Indoors || pose.Health is Condition.Dead or Condition.Unable) continue;
                if (WindowPlace(Buildings[pose.Building],pose.Post,pose.Position,pose.Storey) is not { } place ||
                    !WindowSpot(enemy.Key,place,Game.Ticks,out var q)) continue;
                ref var sign=ref ManInHouse(pose.Building,enemy.Key,q);
                sign.Add(enemy.Key,0,seen:true);
                if (sign.MarkKey!=enemy.Key) continue;
                sign.Firing=pose.Firing;
                sign.Low=pose.Ducked || pose.FlinchAge is >=0 and <DuckSeconds;
                sign.Struck=pose.InjuryTick>=0 && (Game.Ticks-pose.InjuryTick)*Skirmish.Step<StruckSeconds;
            }
        }

        // True when a report is about somebody in a house: what is known of him stands there, and nowhere else.
        bool ReportedInHouse(in Sighting c,bool held)
        {
            if (!c.Stats.Human || c.Airborne) return false;
            if (play.View.LivePose(c.Key,out var pose)) return pose.Indoors && !Buildings[pose.Building].HasFixedGun;
            var house=Game.Map.StructureAt(c.Position);
            if (WindowPlace(house,c.Post,c.Position,house!=null && house.HasPort(c.Post) ? house.Storey(c.Post) : 0) is not { } place) return false;
            if (!WindowSpot(c.Key,place,c.At,out var q)) return true;
            ref var sign=ref ManInHouse(house.Id,c.Key,q);
            sign.Add(c.Key,Game.Ticks-c.At,seen:false,held);
            if (sign.MarkKey==c.Key) sign.Firing=c.Action==Sighting.Activity.Firing && Game.Ticks-c.At<=Person.BurstInterval;
            return true;
        }

        ref EnemyCluster ManInHouse(int house,int key,Vector2 q)
        {
            signedHouses.Add(house);
            var (side,unit)=Game.ContactUnit(key);
            ref var sign=ref MemberSign(ref contactLayout,side,scoutReports ? unit : -1,q);
            if (sign.Count==0)
            {
                sign.InWindow=true;
                sign.Plate=WindowPlate(q);
                reserved.Add(sign.Plate);
            }
            return ref sign;
        }

        // An older report doesn't take him back from the window he was seen at since.
        bool WindowSpot(int key,Vector3 goal,int known,out Vector2 at)
        {
            var man=new WindowMan { At=goal, Goal=goal, Known=known };
            if (windowSigns.TryGetValue(key,out var last) && FilmTime.Now-last.Seen<WindowMemory)
            {
                if (known<last.Known) man=last;
                man.At=Vector3.MoveTowards(last.At,man.Goal,Mathf.Max(WindowPace,3*Vector3.Distance(last.At,man.Goal))*frameDt);
            }
            man.Seen=FilmTime.Now;
            windowSigns[key]=man;
            return Project(man.At,out at) && !man.Down;
        }

        // Its lower tip points at the window. Close up it stays small, from high up it stays a dot one can find.
        Rect WindowPlate(Vector2 tip)
        {
            float wide=Cell(Signs.Small), high=wide*.55f;
            return new Rect(tip.x-wide*.5f,tip.y-high,wide,high);
        }

        void WindowSign(in EnemyCluster sign,bool inspect)
        {
            bool hot=inspect && sign.Contains(mouse);
            var tint=OpponentTint(sign.Side,Game.Viewer,hot?white:enemyMark);
            if (play.Picture.TryGetValue(sign.First,out var c))
            {
                tint=ReportInk(c,Game.Ticks,sign.Showing,tint);
                if (hot) hint=Join(ContactName(c)," · ",c.Source,sign.Showing ? " · In sight" : LastSeen(c));
            }
            else if (hot) hint="In sight";
            var p=sign.Plate.center;
            float wide=sign.Plate.width;
            if (sign.Firing) Muzzle(p,wide);
            Marked("hostile",p,sign.Firing?Color32.Lerp(tint,white,.55f):tint);
            // Out of sight, or his head down: nothing but the rim is left.
            if (!sign.Showing || sign.Low) Dot(p,Cell(Signs.Small)*.5f,Fade(ink,tint.a/255f));
            if (sign.Low) Stroke(p+new Vector2(-wide*.6f,-wide*.42f),p+new Vector2(wide*.6f,-wide*.42f),Mathf.Max(2.5f,Hairline),tint);
            if (sign.Struck) StruckOut(p,wide,1);
        }

        // Four short rays round the sign for as long as the burst lasts.
        void Muzzle(Vector2 p,float wide)
        {
            for (int pass=0;pass<2;pass++)
            for (int i=0;i<4;i++)
            {
                var way=new Vector2(i%2==0?1:-1,i<2?.62f:-.62f);
                Stroke(p+way*wide*.5f,p+way*wide*.82f,pass==0?5:2.5f,pass==0?ink:white);
            }
        }

        void StruckOut(Vector2 p,float wide,float strength)
        {
            var slash=new Vector2(.62f,-.5f)*wide;
            Stroke(p-slash,p+slash,6,Fade(ink,strength));
            Stroke(p-slash,p+slash,3,Fade(white,strength));
        }

        // Whoever falls at his window is struck out there for a moment, then his sign goes.
        void FallenAtWindows()
        {
            var poses=play.View.EnemyPoses;
            for (int i=0;i<play.View.InSight.Count;i++)
            {
                var enemy=poses[i];
                ref readonly var pose=ref enemy.Motion;
                if (!pose.Indoors || pose.Health is not (Condition.Dead or Condition.Unable) ||
                    !windowSigns.TryGetValue(enemy.Key,out var man)) continue;
                (man.Down,man.Known,man.Seen)=(true,Game.Ticks,FilmTime.Now);
                windowSigns[enemy.Key]=man;
                float age=(Game.Ticks-pose.InjuryTick)*Skirmish.Step;
                if (pose.InjuryTick<0 || age>=StruckSeconds || !Project(man.At,out var tip)) continue;
                float strength=1-age/StruckSeconds;
                var plate=WindowPlate(tip);
                Marked("hostile",plate.center,Fade(OpponentTint(enemy.Side,Game.Viewer,enemyMark),strength));
                StruckOut(plate.center,plate.width,strength);
            }
            foreach (var (key,man) in windowSigns) if (FilmTime.Now-man.Seen>WindowMemory || FilmTime.Now<man.Seen) leftWindows.Add(key);
            foreach (int key in leftWindows) windowSigns.Remove(key);
            leftWindows.Clear();
        }
    }
}
