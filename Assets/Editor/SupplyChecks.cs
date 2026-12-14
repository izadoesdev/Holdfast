using System;
using UnityEngine;

namespace Siltline.Editor
{
    // The supply network with nobody touching it: trucks find the roads that
    // need stores, a paused road gets none, and a cut outpost sends a runner.
    public static class SupplyChecks
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Supply check failed: "+message);
        }

        static void Advance(Skirmish game,int seconds)
        {
            for (int i=0;i<seconds*20 && game.Winner==0;++i) game.Tick();
        }

        public static void Run()
        {
            Automatic();
            PartialLoad();
            Paused();
            Runner();
        }

        static (Site fob,Site post) Network(Skirmish game,Force f)
        {
            var fob=game.Prebuild(f,Works.ForwardBase);
            // A forward post, clear of the yard's loading road.
            float yaw=f.Side>0 ? 0 : 180;
            var spot=game.FindSite(f,Works.Outpost,f.Yard+new Vector2(f.Side*50,8),yaw,4);
            Require(spot.HasValue,"no room for an outpost");
            game.Complete(new Assignment { Type=Works.Outpost, Side=f.Side, Start=spot.Value, End=spot.Value, Yaw=yaw });
            var post=f.Sites[f.Sites.Count-1];
            Require(fob!=null && post!=null && post.Type==Works.Outpost && post.Host!=null,"no room for a FOB and an outpost");
            Require(post.Parent!=null && fob.Parent==f.Sites[0],"sites not linked to the main FOB");
            return (fob,post);
        }

        // With zero input, a new FOB and an outpost hold stores within six
        // minutes, and the resident force's FOB is supplied by the same rules.
        static void Automatic()
        {
            var game=new Skirmish(Vale.Load());
            var (fob,post)=Network(game,game.Company);
            var rival=game.Prebuild(game.Rival,Works.ForwardBase);
            Require(rival!=null,"no room for a resident FOB");
            string trace="";
            for (int t=0;t<360*20 && (fob.Ammo==0 || post.Ammo==0 || rival.Ammo==0);t++)
            {
                game.Tick();
                if (t%200==0) trace+=$" [{t/20}s {fob.Run.State} {fob.Run.Position} cargo {fob.Run.Cargo} idle {fob.Run.Idle} {fob.Run.Reason} dest {fob.Run.Destination?.Name} hq {game.Sites[0].Ammo} del {fob.Run.Deliveries}]";
            }
            Require(fob.Ammo>0,$"FOB never stocked at {fob.Position}, pad {fob.Run.Home}:{trace}");
            Require(post.Ammo>0,$"outpost at {post.Position} (parent {post.Parent?.Name}) never stocked: FOB {fob.Ammo}, HQ heard {fob.Reported}:{trace}");
            Require(rival.Ammo>0,$"resident FOB never stocked: {rival.Run.State} / {rival.Run.Reason}");
            Require(post.Reported>0 || fob.Reported>0,"headquarters never heard of a delivery");
        }

        static void PartialLoad()
        {
            var game=new Skirmish(Vale.Load());
            var fob=game.Prebuild(Works.ForwardBase);
            Require(fob!=null,"No room for a forward base");
            float opening=game.Supplies;
            float FreightIncome() => game.Supplies-opening-game.Inbound.Deliveries*game.Company.DeliveryStores;
            fob.Target=0;
            Advance(game,90);
            Require(fob.Run.Linked && fob.Run.Idle && FreightIncome()==0,
                "Opening an empty supply road must establish the link without earning supplies");
            fob.Target=Skirmish.Load/2;
            Advance(game,90);
            Require(fob.Ammo==fob.Target && fob.Run.Idle && FreightIncome()==SupplyRun.Shipment/2,
                $"Half load earned {FreightIncome()} supplies, stock {fob.Ammo}, truck {fob.Run.Reason}");
        }

        // A paused road gets no trucks; resuming it brings stores.
        static void Paused()
        {
            var game=new Skirmish(Vale.Load());
            var (fob,post)=Network(game,game.Company);
            game.SetPriority(post,Urgency.Paused);
            Advance(game,240);
            Require(post.Ammo==0,$"paused road still delivered {post.Ammo}");
            Require(fob.Ammo>0,"the FOB starved while the outpost road was paused");
            game.SetPriority(post,Urgency.High);
            for (int t=0;t<300*20 && post.Ammo==0;t++) game.Tick();
            Require(post.Ammo>0,$"resumed road never delivered: {fob.Run.State} / {fob.Run.Reason}");
        }

        // An outpost whose radio is cut reports only by runner.
        static void Runner()
        {
            var game=new Skirmish(Vale.Load());
            var (_,post)=Network(game,game.Company);
            var scouts=game.StageCheck(1,Role.Scout,post.Host.Door+Vector2.right*4);
            Require(game.Garrison(game.Groups[scouts.Id],post.Host),"posting refused");
            Advance(game,20);
            Require(game.Posted(post,PostDuty.Observer)==1 && game.Posted(post,PostDuty.Runner)==1,
                $"duties: observers {game.Posted(post,PostDuty.Observer)}, runners {game.Posted(post,PostDuty.Runner)}");
            game.Jam(post,600);
            Require(game.RadioCut(post),"radio not cut");
            int before=post.ReportedAt;
            for (int t=0;t<120*20 && post.ReportedAt==before;t++) game.Tick();
            Require(post.ReportedAt>before,"no report reached headquarters while the radio was cut");
            bool ran=false;
            foreach (var d in game.Headquarters.Log) ran|=d.Text.StartsWith("Runner from "+post.Name,StringComparison.Ordinal);
            Require(ran,"report did not come by runner");
        }
    }
}
