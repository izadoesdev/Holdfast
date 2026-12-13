using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class RoadChecks
    {
        public static void Run()
        {
            Crossing(new Vector2(185.5f,40.5f),true);
            Crossing(new Vector2(70.5f,40.5f),false);
        }

        static void Crossing(Vector2 center,bool straight)
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            layout.home=new Vector2(35,130);
            for (int i=0;i<layout.relays.Length;i++) layout.relays[i]=new Vector2(140,80+i*40);
            var game=new Skirmish(layout);
            // The western river runs through x=70 at this latitude. Put the
            // controlled fixture on open land and verify there is a through lane.
            // Force an oncoming truck to back out before it can pull aside.
            for (int x=-16;x<=16;x++)
            for (int side=-1;side<=1;side+=2)
                game.Map.Routes.Block(center+new Vector2(x,side*2),.51f,Travel.Wheel);
            SupplyRun Truck(int direction)
            {
                var site=center+Vector2.right*(direction*39.5f);
                var yard=center+new Vector2(-33*direction,12);
                var run=new SupplyRun(game.Map,site,yard);
                game.Sites.Add(new Site { Name="Road check",Type=Works.ForwardBase,Position=site,Run=run });
                return run;
            }
            var east=Truck(1);
            var west=Truck(-1);
            if (straight && !game.Map.Routes.OpenSegment(east.Position,west.Position,Travel.Wheel))
                throw new InvalidOperationException("Passage fixture blocked by terrain");
            float closest=float.MaxValue;
            string moment="";
            bool pulledOver=false;
            for (int t=0;t<900 && (east.Deliveries==0 || west.Deliveries==0);t++)
            {
                game.Tick();
                float d=Vector2.Distance(east.Position,west.Position);
                if (d<closest)
                {
                    closest=d;
                    moment=$"t={t}, {east.Position} -> {east.RoadTarget}, {west.Position} -> {west.RoadTarget}, yielding {east.Driver.YieldingTo!=null}/{west.Driver.YieldingTo!=null}";
                }
                pulledOver|=Mathf.Abs(west.Position.y-center.y)>4 || Mathf.Abs(east.Position.y-center.y)>4;
                // The river can send the trucks down parallel lanes separated
                // by a barrier. Check the actual oriented bodies on both routes.
                float Yaw(Vector2 axis) => Mathf.Atan2(axis.x,axis.y)*Mathf.Rad2Deg;
                if (Footprint.Overlap(east.Position,Yaw(east.Facing),2.6f,8.4f,
                    west.Position,Yaw(west.Facing),2.6f,8.4f,.05f))
                    throw new InvalidOperationException($"Truck bodies intersect at tick {t}: {east.Position} {east.Facing}, {west.Position} {west.Facing}");
                if (!game.Map.Routes.OpenSegment(east.Previous,east.Position,Travel.Wheel) ||
                    !game.Map.Routes.OpenSegment(west.Previous,west.Position,Travel.Wheel))
                    throw new InvalidOperationException("Truck crossed a passage wall");
            }
            if ((straight && (!pulledOver || closest<4.5f)) || east.Deliveries==0 || west.Deliveries==0)
                throw new InvalidOperationException($"Passage: gap {closest:F2}, east {east.Position} {east.State}, west {west.Position} {west.State}; {moment}");
            Debug.Log($"Road checks passed: both delivered, minimum gap {closest:F2} m");
        }
    }
}
