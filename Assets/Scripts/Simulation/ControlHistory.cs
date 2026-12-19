using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // One command picture per army. Town scoring reads it before the public flag
    // colors are painted, independent of the camera, fog setting and local seat.
    internal sealed partial class ControlHistory
    {
        internal const int Cell=4, BorderLevel=128, SurveyTicks=5, ReportLife=30*Production.TicksPerSecond;
        internal int Revision { get; private set; }
        internal int ClaimHash { get; private set; }
        internal List<(int cell,int strength)> Seeds=new(256);

        // Each sweep reads its preceding cell and three cells in the preceding row.
        // Revisit short runs in that order until their outputs stop changing.
        const int Run=8;
        readonly int across, down, runs;
        readonly bool[] dirty, refresh, touched;
        readonly bool[] dirtyRows, refreshRows;
        // Carry the yard's full range through both sweeps. Only map colours and
        // saved claims saturate at 255.
        readonly (ushort own,ushort foe)[] sources, forward;
        readonly (byte own,byte foe)[] claims;
        internal readonly (ushort own,ushort foe)[] Strength;
        List<(int cell,int strength)> previous=new(256);

        internal ControlHistory(int width,int height,ControlHistory sharedField=null)
        {
            across=width;
            down=height;
            runs=(width+Run-1)/Run;
            dirty=new bool[runs*height];
            refresh=new bool[dirty.Length];
            dirtyRows=new bool[height];
            refreshRows=new bool[height];
            // Both histories can leave pixels to replace on a switch. Share only coverage.
            touched=sharedField?.touched??new bool[dirty.Length];
            sources=new (ushort,ushort)[width*height];
            forward=new (ushort,ushort)[sources.Length];
            Strength=new (ushort,ushort)[sources.Length];
            claims=new (byte,byte)[sources.Length];
        }

        internal void ClearClaims()
        {
            System.Array.Clear(claims,0,claims.Length);
            for (int i=0;i<Strength.Length;i++)
                HoldGround(ref claims[i],Strength[i].own,Strength[i].foe);
        }

        internal (byte own,byte foe) At(int cell)
        {
            var live=Strength[cell];
            return live.own>=BorderLevel && live.foe>=BorderLevel ? (Limit(live.own),Limit(live.foe)) : claims[cell];
        }

        internal void ResetDistrict()
        {
            System.Array.Clear(claims,0,claims.Length);
            ClaimHash=0;
            System.Array.Clear(touched,0,touched.Length);
            System.Array.Clear(refresh,0,refresh.Length);
            System.Array.Clear(refreshRows,0,refreshRows.Length);
            System.Array.Clear(forward,0,forward.Length);
            System.Array.Clear(Strength,0,Strength.Length);
            foreach (var (cell,_) in previous) sources[cell]=default;
            previous.Clear();
            Seeds.Clear();
        }

        void Mark(int cell,bool[] pending,bool[] rows)
        {
            int y=cell/across;
            rows[y]=true;
            pending[y*runs+cell%across/Run]=true;
        }

        internal bool Survey(byte[] cost,ref List<(int cell,int strength)> seeds)
        {
            // A moving report affects its old and new cells. Reordering can
            // mark extra runs, but a stationary source needn't start a sweep.
            bool changed=false;
            int common=Mathf.Min(previous.Count,seeds.Count);
            for (int i=0;i<common;i++)
            {
                var old=previous[i];
                var next=seeds[i];
                if (old==next) continue;
                Mark(old.cell,dirty,dirtyRows);
                if (next.cell!=old.cell) Mark(next.cell,dirty,dirtyRows);
                changed=true;
            }
            if (!changed && previous.Count==seeds.Count) return false;
            var longer=previous.Count>seeds.Count ? previous : seeds;
            for (int i=common;i<longer.Count;i++) Mark(longer[i].cell,dirty,dirtyRows);
            // Several reports can share a cell. Keep the strongest remaining one.
            foreach (var (cell,_) in previous) sources[cell]=default;
            foreach (var (cell,strength) in seeds)
            {
                ref var s=ref sources[cell];
                if (strength>0) s.own=(ushort)Mathf.Max(s.own,strength);
                else s.foe=(ushort)Mathf.Max(s.foe,-strength);
            }
            (seeds,previous)=(previous,seeds);
            ++Revision;
            Spread(1,cost,sources,forward);
            Spread(-1,cost,forward,Strength);
            return true;
        }

        void Spread(int direction,byte[] cost,(ushort own,ushort foe)[] input,(ushort own,ushort foe)[] output)
        {
            int rowStep=direction*across;
            for (int y=direction>0?0:down-1;(uint)y<down;y+=direction)
            {
                if (!dirtyRows[y]) continue;
                dirtyRows[y]=false;
                int row=y*across, start=y*runs;
                bool hasPrevious=(uint)(y-direction)<down;
                for (int k=direction>0?0:runs-1;(uint)k<runs;k+=direction)
                {
                    int run=start+k;
                    if (!dirty[run]) continue;
                    bool changed=false;
                    int left=k*Run, right=Mathf.Min(left+Run,across);
                    for (int x=direction>0?left:right-1;x>=left && x<right;x+=direction)
                    {
                        int i=row+x, step=cost[i];
                        if (step==255) continue;
                        bool side=(uint)(x-direction)<across;
                        var a=side ? output[i-direction] : default;
                        int r=a.own, g=a.foe;
                        if (hasPrevious)
                        {
                            int prev=i-rowStep;
                            var b=output[prev];
                            var c=side ? output[prev-direction] : default;
                            var d=(uint)(x+direction)<across ? output[prev+direction] : default;
                            int extra=(step*2+2)/5;
                            r=Mathf.Max(Mathf.Max(r,b.own),Mathf.Max(c.own,d.own)-extra);
                            g=Mathf.Max(Mathf.Max(g,b.foe),Mathf.Max(c.foe,d.foe)-extra);
                        }
                        var next=((ushort)Mathf.Max(input[i].own,r-step),(ushort)Mathf.Max(input[i].foe,g-step));
                        if (next==output[i]) continue;
                        output[i]=next;
                        if (direction<0)
                        {
                            var before=claims[i];
                            HoldGround(ref claims[i],next.Item1,next.Item2);
                            if (before!=claims[i])
                                ClaimHash=unchecked((ClaimHash ^ i)*16777619 ^ claims[i].own*256 ^ claims[i].foe);
                        }
                        changed=true;
                    }
                    // Changed forward values are the reverse sweep's input.
                    dirty[run]=changed && direction>0;
                    if (!changed) continue;
                    if (direction>0) dirtyRows[y]=true;
                    else refreshRows[y]=refresh[run]=true;
                    if ((uint)(k+direction)<runs) dirty[run+direction]=true;
                    if ((uint)(y+direction)>=down) continue;
                    dirtyRows[y+direction]=true;
                    int adjacent=run+direction*runs;
                    dirty[adjacent]=true;
                    if (k>0) dirty[adjacent-1]=true;
                    if (k+1<runs) dirty[adjacent+1]=true;
                }
            }
        }

        static byte Limit(int strength) => (byte)Mathf.Min(byte.MaxValue,strength);

        // Only a live overlap is contested. Keep the last uncontested field,
        // including its sub-cell edge, but never feed it back into Spread.
        internal static (byte own,byte foe) HoldGround(ref (byte own,byte foe) claim,int own,int foe)
        {
            if (own>=BorderLevel && foe>=BorderLevel) return (Limit(own),Limit(foe));
            if ((own>=BorderLevel && claim.foe>=BorderLevel) || (foe>=BorderLevel && claim.own>=BorderLevel))
                claim=default;
            if (own>claim.own) claim.own=Limit(own);
            if (foe>claim.foe) claim.foe=Limit(foe);
            // Between two old claims neither bilinear sampling nor a handover may invent a contest.
            const int neutral=BorderLevel-1;
            if (claim.own+claim.foe>2*neutral)
            {
                if (claim.own>claim.foe) claim.foe=(byte)Mathf.Max(0,2*neutral-claim.own);
                else claim.own=(byte)Mathf.Max(0,2*neutral-claim.foe);
            }
            return claim;
        }

        // Only the published terrain affects control, never unseen works or traffic.
        internal static byte[] Costs(Battlefield map)
        {
            int width=map.Width/Cell,height=map.Height/Cell;
            var costs=new byte[width*height];
            for (int y=0;y<height;y++)
            for (int x=0;x<width;x++)
            {
                var p=new Vector2((x+.5f)*Cell,(y+.5f)*Cell);
                int cell=y*width+x;
                if (map.OnRoad(p))
                {
                    costs[cell]=3;
                    continue;
                }
                float rise=Mathf.Abs(map.Bed(p+Vector2.right*2)-map.Bed(p-Vector2.right*2))+
                    Mathf.Abs(map.Bed(p+Vector2.up*2)-map.Bed(p-Vector2.up*2));
                costs[cell]=(byte)(5+Mathf.Min(6,Mathf.RoundToInt(rise*3)));
            }
            foreach (var prop in map.Layout.props)
                if (Battlefield.Tree(prop.model) && map.Size.Inside(prop.Point))
                {
                    ref byte cost=ref costs[(int)prop.Point.y/Cell*width+(int)prop.Point.x/Cell];
                    if (cost>=5 && cost<9) cost+=2;
                }
            return costs;
        }

        internal const int YardReach=96;

        // The route from each starting yard is fixed by the terrain. Measure it
        // once, without patrols or old claims, so they can never extend the bonus.
        internal byte[] YardSupport(byte[] cost,Vector2 yard)
        {
            Presence(cost,yard,YardReach,true);
            Survey(cost,ref Seeds);
            // Share half the overlap with a patrol's ordinary reach, up to
            // double its range. An isolated report gets no help.
            const int patrol=(int)(2*Skirmish.PresenceReach);
            var support=new byte[cost.Length];
            for (int i=0;i<support.Length;i++)
                support[i]=(byte)Mathf.Clamp((Strength[i].own+patrol-BorderLevel)/2,0,patrol);
            ResetDistrict();
            return support;
        }

        // Report strength falls by two units per metre at the source. Seed
        // the surrounding centres so motion within a cell moves the frontier.
        internal void Presence(byte[] cost,Vector2 at,float reach,bool friendly,byte[] support=null)
        {
            if (reach<=0) return;
            int left=Mathf.FloorToInt(at.x/Cell-.5f), bottom=Mathf.FloorToInt(at.y/Cell-.5f);
            for (int y=Mathf.Max(0,bottom);y<=Mathf.Min(down-1,bottom+1);y++)
            for (int x=Mathf.Max(0,left);x<=Mathf.Min(across-1,left+1);x++)
            {
                int cell=y*across+x;
                if (cost[cell]==255) continue;
                var delta=new Vector2((x+.5f)*Cell,(y+.5f)*Cell)-at;
                int strength=BorderLevel+Mathf.RoundToInt(2*(reach-delta.magnitude));
                if (support!=null) strength+=support[cell];
                Seeds.Add((cell,friendly ? strength : -strength));
            }
        }

        internal static bool Current(int at,int now) => at>=0 && (uint)(now-at)<=ReportLife;
        internal static bool Current(Group g,int now) => g.LostAt<0 && !g.Safe && g.Riding==null &&
            !g.Archived(now) && Current(g.ReportedAt,now);
    }

    public sealed partial class Skirmish
    {
        byte[] controlCost;
        byte[][] yardSupport;
        ControlHistory[] ground;
        internal ControlHistory CommandGround => ground?[MatchRules.IndexOf(Viewer)];

        void InitTownGround()
        {
            ground=new ControlHistory[sides.Length];
            for (int i=0;i<ground.Length;i++)
            {
                ground[i]=new ControlHistory(Map.Width/ControlHistory.Cell,Map.Height/ControlHistory.Cell,ground[0]);
                SurveyControl(ground[i],sides[i].Side);
            }
            foreach (var town in towns)
            {
                town.MapApproaches(Map,controlCost);
                town.Survey(ground);
            }
        }

        internal bool ControlNode(Force army,int index,int side,bool reveal)
        {
            var site=army.Sites[index];
            if (!site.Node) return false;
            if (side==army.Side) return !site.Lost;
            return site.Host?.Collapsed!=true && (reveal ? !site.Lost :
                site.SeenBy(side) && !Desk(side).SiteTaken(SiteKey(army.Side,index)));
        }

        internal void SurveyControl(ControlHistory field,int side,Dictionary<int,Sighting> picture=null,bool reveal=false)
        {
            if (controlCost==null)
            {
                controlCost=ControlHistory.Costs(Map);
                yardSupport=new byte[sides.Length][];
                for (int i=0;i<sides.Length;i++) yardSupport[i]=field.YardSupport(controlCost,sides[i].Yard);
            }
            var cost=controlCost;
            field.Seeds.Clear();
            int yards=0;
            foreach (var army in sides)
                for (int i=0;i<army.Sites.Count;i++)
                {
                    if (!ControlNode(army,i,side,reveal)) continue;
                    var site=army.Sites[i];
                    if (site.MainYard) yards|=1<<MatchRules.IndexOf(army.Side);
                    float reach=site.MainYard ? ControlHistory.YardReach : BaseReach(site);
                    field.Presence(cost,site.Position,reach,army.Side==side);
                }
            byte[] Support(int owner)
            {
                int i=MatchRules.IndexOf(owner);
                return (yards & (1<<i))!=0 ? yardSupport[i] : null;
            }
            var desk=Desk(side);
            var home=Support(side);
            foreach (var g in desk.Units)
                if (ControlHistory.Current(g,Ticks)) field.Presence(cost,g.Position,PresenceReach,true,home);
            foreach (var report in (picture??desk.Contacts).Values)
            {
                if (!ControlHistory.Current(report.At,Ticks)) continue;
                // Only the reported identity and position are known. A synthetic
                // contact has no uniform, so never use ContactSide's viewer fallback.
                bool identified=(uint)report.Key<people.Count || (uint)(report.Key-FirstReplacement)<replacementSides.Count;
                field.Presence(cost,report.Position,PresenceReach,false,identified ? Support(ContactSide(report.Key)) : null);
            }
            field.Survey(cost,ref field.Seeds);
        }
    }
}
