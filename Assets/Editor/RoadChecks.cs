using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class RoadChecks
    {
        public static void Run()
        {
            WreckClearance();
            InterruptedPass();
            Crossing(new Vector2(185.5f,40.5f),true);
            Crossing(new Vector2(70.5f,40.5f),false);
        }

        static void WreckClearance()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            var game=new Skirmish(layout);
            var at=new Vector2(185.5f,40.5f);
            var wreck=game.StageCheck(1,Role.Hauler,at).Leader;
            wreck.Wound(false,game.Ticks);
            while (game.Ticks<Person.WreckTicks-2) game.AdvancePoseClock();

            // Start in shallow contact. The last visible tick still separates
            // the hulls, but the first clear tick must not push the IFV back.
            var driver=game.StageCheck(1,Role.IFV,at-Vector2.right*5).Leader;
            var start=driver.Position;
            game.Tick();
            float push=start.x-driver.Position.x;
            if (push<=0 || push>.101f || wreck.Position!=at)
                throw new InvalidOperationException($"Wreck separation: push {push:F3} m, wreck at {wreck.Position}");
            var stopped=driver.Position;
            game.Tick();
            if (driver.Position!=stopped) throw new InvalidOperationException("Expired wreck still displaced a vehicle");
            var goal=at+Vector2.right*12;
            if (!driver.Accept(game.Map,goal,1)) throw new InvalidOperationException("Open lane refused");
            for (int t=0;t<300 && driver.Walking;t++) game.Tick();
            if (Vector2.Distance(driver.Position,goal)>.5f)
                throw new InvalidOperationException($"Vehicle blocked by expired wreck at {driver.Position}");
        }

        static void InterruptedPass()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            var map=new Battlefield(layout);
            var center=new Vector2(185.5f,40.5f);
            var a=new Section(0,1,Role.AFV,"Relay",center-Vector2.right*6,-1,map,0).Leader;
            var b=new Section(1,1,Role.Hauler,"Freight",center+Vector2.right*6,-1,map,1).Leader;
            var relay=new RoadUser(a,null);
            var freight=new RoadUser(b,null);
            void Approach(int tick)
            {
                relay.Begin(a.Position,Vector2.right,a.Walking,a.RoadTarget,1);
                freight.Begin(b.Position,Vector2.left,b.Walking,b.RoadTarget,1);
                relay.Meet(freight,map.Routes,tick);
            }
            a.Accept(map,center+Vector2.right*20,1);
            b.Accept(map,center-Vector2.right*20,1);
            Approach(1);
            if (freight.YieldingTo!=relay) throw new InvalidOperationException("Missing initial pull-over");
            // A blocked truck replans without reaching its turn. Reinstating
            // the same shoulder leg each time would hold the relay indefinitely.
            for (int tick=2;tick<=81;tick++) Approach(tick);
            if (!relay.Waiting) throw new InvalidOperationException("Relay moved before the shoulder was clear");
            b.Accept(map,b.Goal,1);
            Approach(82);
            if (freight.YieldingTo!=null || relay.YieldingTo!=freight || freight.Pace!=0)
                throw new InvalidOperationException("Blocked pull-over renewed instead of exchanging priority");

            // Freight turns onto another road before crossing the relay's
            // shoulder. A momentary bend must not break the agreement.
            var away=center+Vector2.right*14+Vector2.up*14;
            void TurnOff(int tick,Vector2 heading)
            {
                relay.Begin(a.Position,Vector2.right,true,a.RoadTarget,1);
                freight.Begin(away,heading,true,away+heading*20,1);
                freight.Meet(relay,map.Routes,tick);
            }
            for (int t=83;t<=100;t++) TurnOff(t,Vector2.up);
            TurnOff(101,Vector2.left);
            for (int t=102;t<=121;t++) TurnOff(t,Vector2.up);
            if (relay.YieldingTo!=freight) throw new InvalidOperationException("Transient turn broke the pass");
            TurnOff(122,Vector2.up);
            if (relay.YieldingTo!=null || relay.Waiting || freight.Waiting)
                throw new InvalidOperationException("Driver still waiting after the other route diverged");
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
