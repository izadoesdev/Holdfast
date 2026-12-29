#if !UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    // What the player's checks read off the picture.
    internal static partial class FieldWatch
    {
        internal static int CheckSill(this FieldView view,Section squad,Structure tower)
        {
            int sampled=0;
            foreach (var p in squad.People)
            {
                var f=view.groups[squad.Id][p.Slot];
                int i=f.LastPost;
                if (f.LastRoom!=tower.Id || !tower.HasSill(i) || !f.Shown || !p.AtPost ||
                    !f.WindowBlend || f.TuckWeight<.999f || !view.InfantryMuzzle(f,out var tip)) continue;
                float height=tip.y-tower.Foundation-tower.Floor-tower.Storey(i);
                if (height>=.86f) continue;
                float through=Vector2.Dot(tip.Ground()-tower.Port(i),tower.Facing(i));
                if (through>0) throw new InvalidOperationException($"Low rifle crossed post {i} by {through:F3} m at {height:F3} m");
                ++sampled;
            }
            return sampled;
        }

        internal static bool SurveySettled(this FieldView view) => view.sight.Settled;
        internal static bool Shows(this FieldView view,Person p) => p.Team.Side==view.game.Viewer ? p.Team.Id<view.groups.Count && view.groups[p.Team.Id][p.Slot].Shown :
            view.sightings.TryGetValue(p.Key,out var f) && f.Shown;

        // A staged truck can be filmed before its first display pass.
        internal static Vector2 FilmPosition(this FieldView view,Person person)
        {
            int id=person.Team.Id;
            if (person.Team.Side!=view.game.Viewer || (uint)id>=(uint)view.groups.Count) return person.Position;
            var group=view.game.OwnGroups[id];
            return group.ReportedAt>=0 ? view.Member(group,person.Slot).Ground() : person.Position;
        }

        internal static Vector2 FilmCenter(this FieldView view,Group group)
        {
            int count=group.Reports.Length;
            var sum=Vector2.zero;
            for (int i=0;i<count;i++) sum+=view.Member(group,i).Ground();
            return sum/count;
        }

        internal static Mesh[] CheckRematchGround(this FieldView view,Mesh[] previous)
        {
            view.land.CheckGround();
            var current=view.land.GroundMeshesForCheck();
            if (previous==null) return current;
            int reused=0;
            foreach (var mesh in current.Intersect(previous))
            {
                if (mesh.isReadable) throw new InvalidOperationException("Carried an excavated tile into a rematch");
                ++reused;
            }
            if (reused==0) throw new InvalidOperationException("Rebuilt the entire survey on a rematch");
            Debug.Log($"SURVEY reused {reused} of {current.Length} ground meshes");
            return current;
        }

        internal static void VerifySurvey(this FieldView view,bool on)
        {
            if (!on)
            {
                if (view.sight.Verified==0) throw new InvalidOperationException("No stationary observations exercised");
                Debug.Log($"Checked {view.sight.Verified} cached observations against fresh sight lines");
            }
            view.sight.VerifyRays(on);
        }

        // Read the submitted material override, including a wreck whose
        // suspension and debris have already stopped animating.
        internal static float HullTintForCheck(this FieldView view,int key)
        {
            var f=view.sightings[key];
            int hull=Array.IndexOf(f.Panels,FieldView.WearPart.Hull);
            var block=new MaterialPropertyBlock();
            f.Renderers[hull].GetPropertyBlock(block);
            return block.GetVector(FieldView.WearColor).x;
        }

        internal static bool HasPlateScan(this FieldView view,Person hull)
        {
            var f=view.groups[hull.Team.Id][hull.Slot];
            var block=new MaterialPropertyBlock();
            f.Renderers[Array.IndexOf(f.Panels,FieldView.WearPart.Hull)].GetPropertyBlock(block);
            return block.GetVector(FieldView.PlateWear).x>0;
        }

        internal static void ReplayEntry(this FieldView view,Structure house,Motion crossing)
        {
            var door=view.buildings[house.Id].Entry;
            door.Pass(crossing);
            door.Move(view.doorTime,.4f);
        }
        internal static bool MarkForCheck(this FieldView view,Shot shot,float size) => view.effects.WallMark(view,shot,size,out _,out _);
        internal static int VisibleWallSectors(this FieldView view,int id) => view.effects.VisibleWallSectors(id);
        internal static bool HasBurst(this FieldView view,int tick) => view.effects.HasBurst(tick);
        internal static int ActiveBursts(this FieldView view) => view.effects.ActiveBursts();
        internal static bool HasGroundMark(this FieldView view,Vector2 at) => view.effects.HasGroundMark(at);
        internal static bool ShowsRescue(this FieldView view,Person patient,Person helper)
        {
            var body=view.groups[patient.Team.Id][patient.Slot];
            var carrier=view.groups[helper.Team.Id][helper.Slot];
            return body.Shown && !body.CarryHidden && view.assistance.Contains((body,carrier)) &&
                (carrier.ClipName=="Drag" || carrier.ClipName=="Carry" && body.Transfer==1);
        }

        // Something blowing up, not the flash of a gun or a bullet's spurt of earth.
        static bool Explosion(in FieldEffects.Mote m) => m.Kind==FieldEffects.Kind.Burst && m.Film<=FieldEffects.Film.FuelB && m.Tint.b>0;

        internal static int ActiveBursts(this FieldEffects effects)
        {
            int count=0;
            for (int i=0;i<effects.moteCount;i++) if (Explosion(effects.motes[i])) ++count;
            return count;
        }

        internal static bool HasBurst(this FieldEffects effects,int tick)
        {
            for (int i=0;i<effects.moteCount;i++)
                if (effects.motes[i].Born==tick && Explosion(effects.motes[i])) return true;
            return false;
        }

        internal static bool HasGroundMark(this FieldEffects effects,Vector2 at)
        {
            for (int i=0;i<FieldEffects.ScarCount;i++)
                if (effects.wallStamps[i].Owner==0 && effects.scarTint[4*i].a!=0 && effects.scarAt[4*i].Ground()==at) return true;
            return false;
        }

        internal static int VisibleWallSectors(this FieldEffects effects,int id)
        {
            int count=0;
            for (int i=0;i<FieldEffects.ScarCount;i++)
                if (effects.wallStamps[i].Owner==id+1 && effects.scarTint[4*i].a!=0) ++count;
            return count;
        }
    }
}
#endif
