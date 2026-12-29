using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // A squad's last stand as the player sees it: one mark on its badge, one click that sends the nearest free squad,
    // and word when that squad is there.
    internal sealed class Relief
    {
        internal sealed class Stand
        {
            internal Group Held, Helper;
            internal Town Town;
            internal int Block, Until;
            // The helper's order count before it was sent, and when that was.
            internal int Before, SentAt;
            internal Vector2 Goal;
        }

        internal readonly List<Stand> Stands=new();
        int next;

        internal void End()
        {
            Stands.Clear();
            next=0;
        }

        internal Stand Of(int unit) => Stands.Find(stand=>stand.Held.Id==unit);

        // Tells who has been reached. A stand stays marked through a pause in the fire as long as every other fire report.
        internal Stand Update(Skirmish game)
        {
            int now=game.Ticks;
            if (now<next) return null;
            next=now+Production.TicksPerSecond/2;
            foreach (var g in game.OwnGroups)
            {
                if (game.LastStand(g) is not var (town,block)) continue;
                var stand=Of(g.Id);
                if (stand==null) Stands.Add(stand=new Stand { Held=g });
                (stand.Town,stand.Block,stand.Until)=(town,block,now+Group.FireQuietTicks);
            }
            Stand reached=null;
            for (int i=Stands.Count-1;i>=0;i--)
            {
                var stand=Stands[i];
                if (stand.Helper is { } helper)
                {
                    bool ordered=helper.Issued>stand.Before;
                    if (ordered && !helper.Pending && stand.Held.Ready && stand.Town.BlockAt(helper.Position)==stand.Block) reached=stand;
                    // Lost, sent elsewhere, refused by the host or stuck on the way: the stand asks again.
                    // While taking cover the reported destination is the refuge.
                    else if (!helper.Ready || now>=stand.SentAt+Group.FireQuietTicks && (!ordered ||
                        helper.Details.Pause==OrderPause.None && ((helper.Destination-stand.Goal).sqrMagnitude>64 ||
                        !helper.Pending && !helper.EnRoute))) stand.Helper=null;
                }
                if (reached==stand || !stand.Held.Ready || stand.Helper==null && now>=stand.Until) Stands.RemoveAt(i);
            }
            return reached;
        }
    }

    public sealed partial class FieldGame
    {
        internal readonly Relief Relief=new();

        void SendRelief(int unit)
        {
            if (Relief.Of(unit) is not { Helper: null } stand) return;
            if (Game.ReliefPlan(stand.Held,stand.Town,stand.Block) is not { } plan) { Result("No squad is free",null); return; }
            var (helper,goal,seconds)=plan;
            int before=helper.Issued;
            var receipt=Order(new(Request.Move,helper){Point=goal,Flag=true});
            if (receipt.Error==null) (stand.Helper,stand.Goal,stand.Before,stand.SentAt)=(helper,goal,before,Game.Ticks);
            Result(receipt,$"{helper.Call} coming · ~{TimeLabel.Seconds(Mathf.CeilToInt(seconds))}");
        }

        void WatchRelief()
        {
            if (Relief.Update(Game) is not { } stand) return;
            string word=stand.Helper.Call+" has reached "+stand.Held.Call;
            Game.OwnDesk.LogAt(Game.Ticks,DeskUpdate.Info,word,position:stand.Held.Position,unit:stand.Helper.Id);
            Notify(word);
        }
    }

    public sealed partial class FieldHud
    {
        // On the badge's free corner, so the badge itself still selects the squad.
        void HudRelief()
        {
            foreach (var stand in play.Relief.Stands)
            {
                int id=stand.Held.Id;
                if (!tracks[id].PlateVisible || play.Mode!=Tool.Select) continue;
                var r=tracks[id].Rect;
                var mark=new Rect(r.x-11,r.y-23,22,22);
                if (!Clear(mark,true)) continue;
                reserved.Add(mark);
                bool coming=stand.Helper!=null;
                bool hot=Hitbox(mark,coming ? Action.Block : Action.Relieve,null,id);
                Paint(mark,ink);
                Sign(coming ? "run" : "reinforce",mark.center,Signs.Small,coming ? friendlyMark : hot ? white : white);
                if (!hot) continue;
                if (stand.Helper is { } runner)
                    hint=runner.Details.Pause!=OrderPause.None ? Join(runner.Call," · ",runner.Activity) :
                        Join(runner.Call," coming · ~",TimeLabel.Seconds(Mathf.CeilToInt(Game.ReliefSeconds(runner,stand.Goal,stand.Town,stand.Block))));
                else if (Game.ReliefPlan(stand.Held,stand.Town,stand.Block) is { } plan)
                    hint=Join("Click to send ",plan.helper.Call," · ~",TimeLabel.Seconds(Mathf.CeilToInt(plan.seconds)));
                else hint="Last stand  ·  No squad is free";
            }
        }
    }
}
