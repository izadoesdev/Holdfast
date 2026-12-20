using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // A remembered wreck or fading worker must never reveal work behind fog.
        Figure SalvageFigure(Person p)
        {
            if (p.Team.Side==game.Viewer) return groups[p.Team.Id][p.Slot];
            return observed.ContainsKey(p.Key) && sightings.TryGetValue(p.Key,out var f) ? f : null;
        }

        static Vector3 SalvageFace(Figure worker,VehicleRig wreck,out Vector3 outward)
        {
            var body=wreck.Body;
            var from=worker.DisplayPoint+Vector3.up*.85f;
            var face=body.TransformPoint(HullFace(wreck.Hull,body.InverseTransformPoint(from),out outward));
            outward=body.TransformDirection(outward);
            PlateContact(wreck,from,ref face,ref outward);
            return face+outward*.04f;
        }

        Vector3? SalvagePoint(Figure excavator)
        {
            if (game.Salvage.Count==0) return null;
            foreach (var job in game.Salvage)
                if (!job.Paid && SalvageFigure(job.Hand)==excavator &&
                    SalvageFigure(job.Wreck) is { Placed:true, Vehicle: { } rig })
                    return SalvageFace(excavator,rig,out _);
            return null;
        }

        int lastSalvageTick=-1;
        internal void DrawSalvage()
        {
            if (AirFeed || game.Salvage.Count==0 || lastSalvageTick==game.Ticks) return;
            lastSalvageTick=game.Ticks;
            foreach (var job in game.Salvage)
            {
                if (job.Paid || job.Hand.Duty!=Duty.Working || SalvageFigure(job.Hand) is not { Shown:true } worker ||
                    SalvageFigure(job.Wreck) is not { Shown:true, Vehicle: { } rig }) continue;
                if (worker.Vehicle==null)
                {
                    if (worker.Clip==null) continue;
                    float t=worker.Clip.normalizedTime;
                    if ((ContactsIn(worker.ClipName,t-.18f,t)&Beat.Handle)==0) continue;
                }
                var at=SalvageFace(worker,rig,out var normal);
                if (worker.Vehicle is VehicleRig arm && (arm.BucketEdge-at).sqrMagnitude>.55f*.55f) continue;
                effects.SalvageSparks(at,normal,game.Ticks);
                Foley?.Offer(FoleyTone.Bolt,at,.68f,worker.Phase);
            }
        }
    }

    public sealed partial class FieldEffects
    {
        internal void SalvageSparks(Vector3 at,Vector3 normal,int tick)
        {
            if (smokeView.Height>36 || !smokeView.Contains(at,1)) return;
            float floor=map.Elevation(at.Ground());
            var side=Vector3.Cross(normal,Vector3.up);
            for (int i=0;i<4;i++)
            {
                var launch=normal*(.45f+Noise())+side*(Noise()-.5f)*3+Vector3.up*(Noise()-.36f);
                Ember(at,launch*(1.4f+Noise()*2),tick,.19f+Noise()*.26f,9.8f,floor,.035f,i==0 ? Spark : Fragment);
            }
            if (tick%4==0) Cloud(at,Vector3.up*.8f+normal*.5f,tick,.76f,.09f,.34f,1.2f,new Color(.33f,.31f,.28f,.34f));
        }
    }

    public sealed partial class FieldHud
    {
        internal void HudSalvage()
        {
            if (ExpandedMap || play.Minimal || play.InAir) return;
            foreach (var job in Game.Salvage)
            {
                if (job.Unit.Side!=Game.Viewer) continue;
                int elapsed=Game.Ticks-job.Started;
                if (elapsed>=Skirmish.SalvageTicks+2*Production.TicksPerSecond) continue;
                var at=job.Wreck.Position;
                if (!Project(at.World(Game.Map.Natural(at)+2.6f),out var p)) continue;
                var r=new Rect(p.x-32,p.y-22,64,22);
                if (!FieldArea.Contains(r.min) || !FieldArea.Contains(r.max) || !Clear(r)) continue;
                reserved.Add(r);
                Paint(r,glass);
                Icon(11,r.x+4,r.y+3,16,job.Paid ? calm : focusGold);
                if (job.Paid) Text(Phrase("+{0}",Skirmish.SalvageSupplies),r.x+24,r.center.y,16,calm,Type.Mono);
                else
                {
                    Block(r.x+24,r.y+9,35,4,steel);
                    Block(r.x+24,r.y+9,35f*elapsed/Skirmish.SalvageTicks,4,focusGold);
                }
                if (r.Contains(mouse)) hint=job.Paid ? "Supplies recovered" : "Salvaging vehicle";
            }
        }
    }
}
