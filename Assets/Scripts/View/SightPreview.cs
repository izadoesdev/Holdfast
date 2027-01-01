using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Siltline
{
    internal struct SightHold
    {
        double? readyAt;

        // A shortcut consumes the press. Releasing its other key must not start a preview.
        internal void Sample(double now,bool pressed,bool alone)
        {
            if (!alone) readyAt=null;
            else if (pressed) readyAt=now+.15;
        }

        internal bool Ready(double now) => now>=readyAt;
    }

    public sealed partial class FieldGame
    {
        SightHold sightHold;
        Vector2 sightPress;
        double aimSince;
        // A quick right click sends at once. Held a moment longer, the same press shows first what they would see from there.
        // A right button held longer than a click takes.
        internal bool AimHeld => Aiming && FilmTime.Double>=aimSince+.2;
        bool LookingAhead => !CallsOff && !aimTrench && dropCarrier==null && townPlans.Count==0 && !Flying && AimHeld;
        internal bool CheckingSight => (Aiming ? LookingAhead : sightHold.Ready(FilmTime.Double)) && Live && CanInspectField && !Away &&
            !Watching && !Minimal && !hud.ExpandedMap && SelectedPerson<0;

        void ReadSightHold(Keyboard keyboard,Mouse mouse)
        {
            if (mouse?.leftButton.wasPressedThisFrame==true) sightPress=Pointer;
            var keys=Prefs.Keys;
            var key=keys.Physical(Action.CheckSight);
            // A trackpad order is a left press too, so only movement cancels it.
            bool drag=mouse!=null && (mouse.leftButton.isPressed || mouse.leftButton.wasReleasedThisFrame) &&
                (Pointer-sightPress).sqrMagnitude>Prefs.Drag.Value*Prefs.Drag.Value;
            bool held=Live && key!=Key.None && keys.Held(keyboard,Action.CheckSight);
            sightHold.Sample(FilmTime.Double,held && keyboard[key].wasPressedThisFrame,
                held && !drag && Alone());

            bool Alone()
            {
                bool shifted=keys.Shifted(Action.CheckSight);
                foreach (var other in keyboard.allKeys)
                {
                    if (other.keyCode==key || shifted && other.keyCode is Key.LeftShift or Key.RightShift) continue;
                    if (other.isPressed || other.wasPressedThisFrame) return false;
                }
                return true;
            }
        }
    }

    // This layer owns neither discoveries nor orders. It samples the same standing
    // target as GroundSight, starting with broad patches in the current picture.
    internal sealed class SightPreview
    {
        internal readonly Texture2D Texture;
        internal readonly List<Place> Places=new(8);
        internal readonly List<Sighting> Cover=new(8);
        internal readonly List<(Sighting seen,Place to)> Threats=new();
        internal Group Unit { get; private set; }
        internal Structure House { get; private set; }
        internal Vector2 Centre { get; private set; }
        internal string Blocker { get; private set; }
        internal bool Active => Unit!=null;

        readonly Battlefield.SurveyMask survey;
        readonly List<Look.Preview> eyes=new(8);
        // Where the leaders of the other selected units would stand.
        readonly List<(Group unit,Vector2 at)> company=new();
        readonly List<Sighting> incoming=new();
        readonly HashSet<int> drawn=new();
        Vector2 proposed,anchor,front;
        float moved;
        int revision,lastTick=-1,terrain,holes;
        bool smoke, repaint;
        const int Cell=GroundSight.Cell;
        int x,z,pitch;
        RectInt bounds;

        internal SightPreview(Battlefield map)
        {
            survey=new Battlefield.SurveyMask(map);
            Texture=GroundSight.Sheet("What they would see from there",map,TextureFormat.R8);
        }

        internal void Close()
        {
            Unit=null;
            House=null;
            lastTick=-1;
            Blocker=null;
            eyes.Clear();
            Threats.Clear();
        }

        internal bool Show(FieldGame play)
        {
            if (play==null || !play.CheckingSight || !play.Aiming && play.Hovered!=null || play.OverHud && (play.Aiming || play.HoveredStructure==null)) return false;
            var game=play.Game;
            var unit=play.First;
            if (unit==null || !game.CanOrder(unit) || unit.Stats.Helicopter) return false;
            // Leave time for placement, the upload and the marks on a 1.5 ms picture.
            long until=Timings.Wall+1000000;
            var point=play.Aiming ? play.AimPoint : play.WorldMouse;
            var heading=play.Aiming ? play.AimHeading : default;
            company.Clear();
            if (play.Aiming)
                foreach (var move in play.MovePreview)
                    if (move.Unit==unit) (point,heading)=(move.Point,move.Facing==default ? play.MoveFront : move.Facing);
                    else if (move.Refusal==null && !move.Unit.Stats.Helicopter) company.Add((move.Unit,move.Point));
            var house=!unit.Stats.Human ? null : play.Aiming ? play.HeldHouse : play.HoveredStructure;
            var target=play.Aiming ? null : play.Display.PointedReport();
            if (unit!=Unit && target.HasValue)
            {
                house=null;
                point=unit.Position;
            }
            if (house!=null) point=house.Center;
            if (!target.HasValue && !game.Map.Size.Inside(point)) return false;
            // Keep the last settled observation point while moving on to inspect a contact.
            if (target.HasValue || (point-proposed).sqrMagnitude>.01f)
            {
                proposed=point;
                moved=FilmTime.Now;
            }
            if (unit==Unit && (target.HasValue || FilmTime.Now-moved<.05f ||
                house==House && (point-anchor).sqrMagnitude<=.01f))
                (point,house)=(anchor,House);

            int now=game.PlacesRevision(unit);
            bool changed=unit!=Unit || house!=House || !point.Equals(anchor) || Vector2.Dot(heading,front)<.99f && heading!=front;
            var map=game.Map;
            bool refresh=changed || revision!=now;
            if (refresh || lastTick!=game.Ticks)
            {
                bool landscape=survey.Refresh(game.Armies,game.Viewer) || terrain!=map.SurveyRevision || holes!=survey.Holes.Version;
                if (refresh)
                {
                    if (!game.SightPlaces(unit,point,house,Places,Cover,survey,heading) || Places.Count==0) return false;
                    Unit=unit;
                    House=house;
                    anchor=point;
                    front=heading;
                    revision=now;
                    Centre=house?.Center ?? Places[0].At;
                    foreach (var place in Places)
                        if (house==null && place.Slot==unit.LeaderSlot) Centre=place.At;
                }
                terrain=map.SurveyRevision;
                holes=survey.Holes.Version;
                if (refresh || landscape) changed|=Observers(map);
                // A change elsewhere, even an unseen building site, must not blink out a settled picture.
                repaint|=landscape || smoke || map.Smoke.Count>0;
                smoke=map.Smoke.Count>0;
                Lines(game);
                lastTick=game.Ticks;
            }
            Blocker=target is Sighting foe ? Obstacle(foe) : null;
            Paint(play.Rig,changed,until);
            return true;
        }

        bool Observers(Battlefield map)
        {
            int count=Places.Count+company.Count;
            bool changed=eyes.Count!=count;
            for (int i=0;i<count;i++)
            {
                var (unit,at)=i<Places.Count ? (Unit,anchor) : company[i-Places.Count];
                var place=i<Places.Count ? Places[i] : new Place(unit.LeaderSlot,at,PlaceKind.Open,-1,0);
                var eye=new Look.Preview(map,survey,unit,place,i<Places.Count ? House : null,front!=default ? front : (at-unit.Position).normalized);
                if (i==eyes.Count) eyes.Add(eye);
                else
                {
                    var last=eyes[i];
                    changed|=!eye.Eye.Equals(last.Eye) || eye.Height!=last.Height || eye.Radius!=last.Radius;
                    eyes[i]=eye;
                }
            }
            if (eyes.Count>count) eyes.RemoveRange(count,eyes.Count-count);
            return changed;
        }

        void Lines(Skirmish game)
        {
            drawn.Clear();
            Threats.Clear();
            for (int i=0;i<Places.Count;i++)
            {
                var place=Places[i];
                game.ReportedFire(Unit,place.At,eyes[i].Height,false,survey,incoming,place.Post>=0 ? House : null,place.Post);
                foreach (var contact in incoming)
                    if (drawn.Add(contact.Key)) Threats.Add((contact,place));
            }
        }

        string Obstacle(in Sighting target)
        {
            var best=Look.Obstruction.Range;
            Structure bestWall=null;
            foreach (var eye in eyes)
            {
                var why=eye.Sight(target,out var wall);
                if (why==Look.Obstruction.Clear) return null;
                if (why==Look.Obstruction.Building) bestWall=wall;
                if ((int)why>(int)best) best=why;
            }
            if (bestWall!=null) return "Behind "+bestWall.Name;
            return best switch
            {
                Look.Obstruction.Range=>"Too far to see",
                Look.Obstruction.Window=>"Not visible from the windows",
                Look.Obstruction.Smoke=>"Behind smoke",
                Look.Obstruction.Ground=>"Behind rising ground",
                _=>"Behind cover"
            };
        }

        // Aligned patches share borders at every level. Complete the coarse pass
        // before spending any more rays on the first corner of the screen.
        void Paint(FieldCamera rig,bool changed,long until)
        {
            var lo=Vector2.positiveInfinity;
            var hi=Vector2.negativeInfinity;
            for (int i=0;i<4;i++)
            {
                var corner=rig.ViewCorner(new Vector2(i&1,i>>1));
                (lo,hi)=(Vector2.Min(lo,corner),Vector2.Max(hi,corner));
            }
            int width=Texture.width,height=Texture.height;
            int left=Mathf.Clamp(Mathf.FloorToInt(lo.x/Cell)-1,0,width-1);
            int right=Mathf.Clamp(Mathf.CeilToInt(hi.x/Cell)+1,left+1,width);
            int bottom=Mathf.Clamp(Mathf.FloorToInt(lo.y/Cell)-1,0,height-1);
            int top=Mathf.Clamp(Mathf.CeilToInt(hi.y/Cell)+1,bottom+1,height);
            bool outside=left<bounds.xMin || right>bounds.xMax || bottom<bounds.yMin || top>bounds.yMax;
            if (!changed && !outside && pitch==0 && !repaint) return;
            var pixels=Texture.GetPixelData<byte>(0).AsSpan();
            if (changed || outside)
            {
                repaint=false;
                pixels.Clear();
                bounds.SetMinMax(new Vector2Int(Math.Max(0,left-2),Math.Max(0,bottom-2)),
                    new Vector2Int(Math.Min(width,right+2),Math.Min(height,top+2)));
                pitch=Mathf.NextPowerOfTwo(Math.Max(bounds.width,bounds.height)/8+1);
                x=bounds.xMin;
                z=bounds.yMin;
            }
            else if (pitch==0)
            {
                repaint=false;
                pitch=1;
            }
            do
            {
                var at=new Vector2(x+Math.Min(pitch,bounds.xMax-x)*.5f,z+Math.Min(pitch,bounds.yMax-z)*.5f)*Cell;
                bool seen=false;
                foreach (var eye in eyes)
                    if (eye.Sight(at,out _)==Look.Obstruction.Clear) { seen=true; break; }
                int end=Math.Min(z+pitch,bounds.yMax);
                for (int row=z;row<end;row++)
                    pixels.Slice(row*width+x,Math.Min(pitch,bounds.xMax-x)).Fill(seen ? (byte)255 : (byte)0);
                x+=pitch;
                if (x>=bounds.xMax)
                {
                    x=bounds.xMin;
                    z+=pitch;
                    if (z>=bounds.yMax) { z=bounds.yMin; pitch/=2; }
                }
            } while (pitch>0 && Timings.Wall<until);
            Texture.Apply(false,false);
        }
    }
}
