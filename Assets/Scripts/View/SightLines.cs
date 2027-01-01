using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        readonly List<(string word,float reach,float minimum)> sightWeapons=new(6);
        readonly List<(string text,Vector2? arc)> sightLabels=new(6);

        // Use the marker the player actually sees, including a displaced last report.
        // Its uncertainty on the ground is not a mouse hit area.
        internal Sighting? PointedReport(bool inspect=false)
        {
            if (EnemyUnderPointer(out _) is VisibleEnemy enemy)
            {
                if (inspect) return new Sighting(enemy,Game.EquipmentFaction(enemy.Key));
                if (play.Picture.TryGetValue(enemy.Key,out var visible)) return visible;
            }
            var p=ToHud(play.Pointer);
            for (int i=drawnEnemies-1;i>=0;i--)
            {
                ref var mark=ref enemies[i];
                if (mark.Contains(p) && play.Picture.TryGetValue(mark.Showing ? mark.MarkKey : mark.First,out var seen) &&
                    (inspect ? !seen.ByEar : seen.Located(Game.Ticks))) return seen;
            }
            return null;
        }

        partial void ForecastLayer(ref bool drawn)
        {
            if (!play.CheckingSight) { Draw(static h => h.ReachLine()); return; }
            if (play.View.Forecast.Active)
            {
                drawn=true;
                Draw(static h => h.DrawSightLines(h.play.View.Forecast));
            }
            if (!play.Aiming) Draw(static h => h.UnitReach());
        }

        // Over ground the selected unit could fire at from where it stands, a thin line shows how far that goes.
        // While an attack is aimed it also stands there for a pointer beyond it.
        void ReachLine()
        {
            bool attack=play.Mode==Tool.ForceTarget;
            if (play.OverHud || play.Aiming || ExpandedMap || !attack && (!play.CanVisit || play.Hovered!=null)) return;
            var unit=play.First;
            if (unit==null || unit.LostAt>=0 || unit.Safe || unit.Riding!=null || unit.Stats.Unarmed || unit.Stats.Helicopter || !attack && unit.ActiveOrder) return;
            float reach=WeaponReach(unit.Stats,unit.Equipment,Carried(unit).weapon);
            var way=play.WorldMouse-unit.Position;
            if (reach<=0 || !attack && way.sqrMagnitude>reach*reach) return;
            const int Steps=24;
            const float Half=30*Mathf.Deg2Rad;
            float middle=Mathf.Atan2(way.y,way.x);
            Vector2 last=default;
            for (int i=0;i<=Steps;i++)
            {
                float t=2f*i/Steps-1, angle=middle+t*Half;
                var point=unit.Position+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*reach;
                if (i>0 && WholeDistrict.Contains(last) && WholeDistrict.Contains(point) &&
                    SpanIn(FieldArea,MoveScreen(last),MoveScreen(point),out var a,out var b)) Trace(a,b,Fade(friendlyMark,.7f*(1-t*t)),1.25f);
                last=point;
            }
        }

        // The farthest sight and weapon of everybody who can still use his.
        (float sight,float weapon) Carried(Group unit)
        {
            float light=Game.Map.SightShare(Game.Ticks), sight=0, weapon=0;
            var kit=InfantryKit.For(unit.Equipment);
            for (int i=0;i<unit.Reports.Length;i++)
            {
                ref readonly var man=ref unit.Reports[i];
                if (man.At<0 || !man.OnField || !man.Capable) continue;
                var room=man.Building<0 ? null : Game.Structures[man.Building];
                var glass=Person.Instrument(unit.Stats,unit.Equipment,unit.Member(i).Family,room!=null,room?.GunPost(man.Post)==true);
                sight=Mathf.Max(sight,glass.Reach(light,kit.Night(unit.Stats,i)));
                weapon=Mathf.Max(weapon,man.WeaponRange);
            }
            return (sight,weapon);
        }

        static float WeaponReach(Profile stats,Faction equipment,float weapon)
        {
            if (Profile.Indirect(stats.Family)) weapon=stats.RangeFor(equipment).max;
            if (stats.VehicleFor(equipment) is VehicleSpec hull)
                foreach (var mount in hull.Secondary) weapon=Mathf.Max(weapon,mount.Gun.Range);
            return weapon;
        }

        void UnitReach()
        {
            if (play.Hovered==null && PointedReport(inspect:true) is Sighting seen &&
                play.View.ContactMark(seen,out var point,out _,out _))
            {
                var equipment=seen.ObservedEquipment ?? Faction.Union;
                var room=seen.Post<0 ? null : Game.Map.StructureAt(seen.Position,0);
                bool fixedGun=room?.GunPost(seen.Post)==true && !Profile.IsLauncher(seen.Shape);
                var glass=Person.Instrument(seen.Stats,equipment,seen.Shape,room!=null,fixedGun);
                ReachRings(point,seen.Stats,equipment,seen.MainReach(fixedGun),seen.EstimatedReach(glass,Game.Map.SightShare(Game.Ticks)),enemyMark);
                return;
            }
            var unit=play.Hovered ?? play.First;
            if (unit==null || !unit.HasReports || unit.LostAt>=0 || unit.Safe) return;
            var (sight,weapon)=Carried(unit);
            if (sight>0) ReachRings(unit.Position,unit.Stats,unit.Equipment,weapon,sight,friendlyMark);
        }

        void ReachRings(Vector2 at,Profile stats,Faction equipment,float weapon,float sight,Color32 tint)
        {
            sight=Game.Map.SightLimit(Game.Ticks,sight);
            weapon=WeaponReach(stats,equipment,weapon);
            void Show(float reach,string label,bool dashed)
            {
                if (reach<=0) return;
                var arc=SupportRing(FieldArea,false,at,reach,tint,dashed);
                SightTag(Join(label,Metres(reach)),arc ?? new Vector2(FieldArea.xMax,FieldArea.center.y),tint);
            }
            Show(sight,"Sight ",true);
            if (!stats.Unarmed) Show(weapon,"Weapon ",false);
        }

        void SightWeapon(string word,float reach,float minimum=0)
        {
            var weapon=(word,reach,minimum);
            if (reach>0 && !sightWeapons.Contains(weapon)) sightWeapons.Add(weapon);
        }

        // A man leaving a fixed gun takes his own weapon to the new position.
        void SightWeapons(Group group,IReadOnlyList<Siltline.Place> places,Structure house)
        {
            sightWeapons.Clear();
            var role=group.Role;
            if (Profile.Indirect(role))
            {
                var (min,max)=group.Stats.RangeFor(group.Equipment);
                SightWeapon(Profile.RocketBattery(role) ? "Rockets" : role==Role.Sokol ? "Howitzer" : "Mortar",max,min);
            }
            if (group.Vehicle is VehicleSpec vehicle)
            {
                if (vehicle.Gun!=null)
                    SightWeapon(role==Role.AFT10 ? "Missile" : group.Stats.MountedGun ? "Roof MG" :
                        Phrase("{0} mm gun",vehicle.MainCaliber),vehicle.Gun.Range,group.Stats.MinRange);
                foreach (var mount in vehicle.Secondary)
                    SightWeapon(mount.Weapon switch
                    {
                        Weapon.Launcher=>"Missile",
                        Weapon.Cannon=>"Cannon",
                        Weapon.Rifle or Weapon.Marksman or Weapon.Machinegun or Weapon.Autocannon or Weapon.MountedGun=>
                            mount.Gun.Machine==FireClass.Heavy ? "Heavy MG" : "MG"
                    },mount.Gun.Range);
                return;
            }
            for (int i=0;i<places.Count;i++)
            {
                var spot=places[i];
                var member=group.Member(spot.Slot).Family;
                if (Profile.IsLauncher(member)) SightWeapon("Launcher",group.ATWeapon.Range);
                else
                {
                    bool fixedGun=house?.GunPost(spot.Post)==true;
                    string word=fixedGun ? "Fixed MG" : member==Role.Guard ? "MG" : member==Role.Sniper ? "Marksman" : "Rifle";
                    SightWeapon(word,Person.RangeAgainstInfantry(member,fixedGun));
                }
            }
        }

        Vector2 SightWindow(Structure room,int post)
        {
            float y=room.Foundation+Look.PortLevel(room,post);
            Place(room.Window(post).World(y),out var point);
            return point;
        }

        Vector2 SightSource(in Sighting seen)
        {
            if (seen.Post>=0 && Game.Map.StructureAt(seen.Position,0) is Structure room && Commander.ReportedWindow(room,seen)>=0)
                return SightWindow(room,seen.Post);
            float y=Game.Map.GroundHeight(seen.Position)+seen.FlightHeight+seen.Stats.Eye;
            Place(seen.Position.World(y),out var point);
            return point;
        }

        Vector2 SightEnd(in Siltline.Place to,Structure house)
        {
            if (house?.HasPort(to.Post)!=true) return MoveScreen(to.At);
            // Stacked posts share map coordinates. An offscreen post has no foot marker.
            foreach (var foot in moveFeet)
                if (foot.spot.Slot==to.Slot) return foot.point;
            return SightWindow(house,to.Post);
        }

        void DrawSightLines(SightPreview preview)
        {
            var group=preview.Unit;
            var centre=preview.Centre;
            SightWeapons(group,preview.Places,preview.House);
            sightLabels.Clear();
            // A held click asks one thing, how far they reach from there. The other ranges come with the key.
            if (play.Aiming && sightWeapons.Count>1)
            {
                sightWeapons.Sort(static (a,b)=>b.reach.CompareTo(a.reach));
                sightWeapons.RemoveRange(1,sightWeapons.Count-1);
            }
            // A gun and its missile can share a limit. Draw their arc once, then label it above the lines.
            for (int i=0;i<sightWeapons.Count;i++)
            {
                var (word,reach,min)=sightWeapons[i];
                for (int j=sightWeapons.Count-1;j>i;j--)
                {
                    var other=sightWeapons[j];
                    if (other.reach!=reach || other.minimum!=min) continue;
                    word=Join(word," / ",other.word);
                    sightWeapons.RemoveAt(j);
                }
                if (min>0) SupportRing(FieldArea,false,centre,min,white,true);
                var arc=SupportRing(FieldArea,false,centre,reach,friendlyMark);
                string distance=min>0 ? MissionReach(group.Stats,group.Equipment) : Metres(reach);
                sightLabels.Add((Join(word," ",distance),arc));
            }

            // Several units bring their own places and signs.
            bool several=play.Aiming && play.MovePreview.Count>0;
            if (group.Stats.Human && !several)
            {
                moveFeet.Clear();
                previewPosts.Clear();
                PreviewPeople(group,preview.Places,preview.Cover,preview.House,true);
            }
            foreach (var (seen,to) in preview.Threats)
                if (SpanIn(FieldArea,SightSource(seen),SightEnd(to,preview.House),out var a,out var b))
                    Trace(a,b,enemyMark,1.25f);
            if (several) { }
            else if (group.Stats.Human)
            {
                DrawFeet();
                if (preview.House==null) OpenSides();
            }
            else
            {
                var point=MoveScreen(centre);
                if (OnField(point)) TargetMark(point,friendlyMark,18);
            }
            if (play.Selection.Count>1 && !play.Aiming) SightTag(group.Call,mouse+Vector2.up*38,friendlyMark);
            if (preview.Blocker!=null) SightTag(preview.Blocker,mouse+Vector2.up*38,white);
            var edge=new Vector2(FieldArea.xMax,FieldArea.center.y);
            foreach (var (text,arc) in sightLabels)
                if (!play.Aiming || arc.HasValue) SightTag(text,arc ?? edge,friendlyMark);
        }

        void SightTag(string text,Vector2 at,Color32 tint)
        {
            var size=TagBox(text,at,Letters.Body,FieldArea).size;
            var box=MoveBox(at,size.x+6,size.y+6);
            if (box.width>0) Tag(text,box.center,tint,Letters.Body);
        }
    }
}
