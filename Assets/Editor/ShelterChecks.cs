using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class ShelterChecks
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        public static void Run()
        {
            var vale=Vale.Load();
            vale.props=Array.Empty<Vale.Prop>();
            Array.Clear(vale.levels,0,vale.levels.Length);
            var map=new Battlefield(vale);
            var start=new Vector2(25.5f,213.5f);
            var goal=start+Vector2.right*18;
            Person Walker(int id,Vector2 at)
            {
                var p=new Section(id,1,Role.Scout,"Check",goal,-1,map,id*20).Leader;
                p.Previous=p.Position=p.Goal=at;
                return p;
            }

            var a=Walker(0,start);
            var b=Walker(1,start+Vector2.up*2);
            Require(a.Accept(map,goal,1),"Opening route failed");
            a.Step(map,1);
            Require(a.Position.x>start.x && a.Duty==Duty.Moving,"Calm walker interrupted");
            a.Strain=1;
            a.Step(map,2);
            Require(a.Duty==Duty.Resting && !a.Walking,"No shelter: continued old route");

            var center=start-Vector2.right*5;
            map.Excavate(center-Vector2.up*7,center+Vector2.up*7);
            var occupant=Walker(2,center+Vector2.right);
            for (int t=3;t<=75;++t)
            {
                a.Strain=1;
                a.Step(map,t);
            }
            Require(a.Duty==Duty.SeekingShelter && a.Position.x<start.x,"No movement under sustained strain");
            var first=a.Destination;
            Require(a.Accept(map,goal,1) && a.Destination==first,"Repeated order erased refuge");
            b.Strain=1;
            b.Step(map,75);
            var second=b.Destination;
            Require(b.Duty==Duty.SeekingShelter && (first-second).sqrMagnitude>=1.96f,"Duplicate claim");
            foreach (var point in new[]{first,second})
                Require(map.Sheltered(point) && (point-occupant.Position).sqrMagnitude>=1.96f &&
                    map.Routes.Reachable(start,point,Travel.Foot),"Unavailable shelter");
            for (int t=76;t<=215;++t)
            {
                a.Strain=b.Strain=1;
                a.Step(map,t);
                b.Step(map,t);
                Require(a.Destination==first && b.Destination==second,"Unnecessary refuge switch");
            }
            Require(a.Duty==Duty.Resting && b.Duty==Duty.Resting &&
                map.Sheltered(a.Position) && map.Sheltered(b.Position),"Did not settle");
            var revised=start+Vector2.down*8;
            for (int t=216;t<=650;++t)
            {
                if (t==295) Require(b.Accept(map,revised,2),"Fresh order refused");
                a.Step(map,t);
                b.Step(map,t);
                if (t==295) Require(b.Duty==Duty.Moving && b.Destination==revised,"Fresh order lost");
            }
            Require((a.Position-goal).sqrMagnitude<.1f && (b.Position-revised).sqrMagnitude<.1f,
                "Recovery lost the original or revised order");
            Debug.Log("Shelter checks passed");
        }
    }
}
