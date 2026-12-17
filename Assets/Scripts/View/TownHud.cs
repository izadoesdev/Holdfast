using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        static Color32 OpponentTint(int side,int viewer,Color32 first) => RivalSlot(side,viewer) switch
        {
            1=>new Color32(200,158,248,255),
            2=>new Color32(247,201,99,255),
            _=>first
        };
        Color32 OwnerTint(int side) => side==Game.Viewer ? territoryFriendly :
            side==0 ? quiet : OpponentTint(side,Game.Viewer,territoryEnemy);
        Color32 ContactTint(int key,Color32 fallback) => RivalCount>1 && play.View.InSight.Contains(key)
            ? OwnerTint(Game.ContactSide(key)) : fallback;
        Color32 TownTint(Town town) => town.Contested ? amber : OwnerTint(town.Owner);
        string OwnerName(int side) => side==Game.Viewer ? "Yours" : side==0 ? "Neutral" :
            Game.Rules.TeamCount>2 ? MatchRules.TeamName(side) : "Rival";
        string TownState(Town town,bool brief=false)
        {
            if (town.Contested) return brief ? "!" : "Contested";
            if (town.Empty) return Phrase(brief ? "{0}s" : "Empty {0}s",Town.Grace-town.VacantSeconds+1);
            if (town.Claimant==0)
                return brief && (Game.Rules.TeamCount==2 || town.Owner==0) ? null : OwnerName(town.Owner);
            if (brief) return Phrase("{0}s",town.PhaseLeft);
            if (town.Receding)
                return Phrase(town.Scoring!=0 ? "Recovery {0}s" : "Fading {0}s",town.PhaseLeft);
            if (town.Owner!=0)
                return Phrase(town.Owner==Game.Viewer ? "Lost in {0}s" : "Clear in {0}s",town.PhaseLeft);
            return Join(OwnerName(town.Claimant),Phrase(" in {0}s",town.PhaseLeft));
        }

        string TownStatus(Town town) => town.Contested || town.Empty || town.Claimant!=0 && town.Owner!=0
            ? Join(OwnerName(town.Owner)," / ",TownState(town)) : TownState(town);

        string TownHint(Town town) => Join(Join(town.Name,"  /  ",TownStatus(town)),
            town.Contested ? "  /  Scoring and capture paused" :
            town.Income!=0 ? town.Empty ? "  /  +1/s until the flag expires" : "  /  +1/s" :
            town.Scoring!=0 ? "  /  Last point paid" :
            town.Owner!=0 ? Phrase("  /  Neutral first, then {0}s to capture",Town.Seconds) : "",
            play.VehiclesOnly ? "  /  Right-click to move. Only infantry can hold flags." :
            "  /  Click to look, right-click to move");

        bool BellButton(ref Rect row,int index)
        {
            if (!Game.Own.FreeTowns || !Game.Towns[index].CanRingFor(Game.Viewer)) return false;
            row.width-=116;
            bool keep=Game.BusAt(Game.Towns[index]);
            StationButton(new Rect(row.xMax+4,row.y+2,112,row.height-4),keep?"Ring & keep":"Ring the bell",
                keep?Action.RingAndKeep:Action.RingBell,index,keep?calm:amber,Phrase(keep
                    ? "Command bus parked. Keep the flag and call {0} volunteers on the next delivery. Once per town."
                    : "Release the flag for {0} volunteers. Park a command bus here to keep it. Once per town.",
                DeliverySchedule.FirstRecruits));
            return true;
        }

        string TownTime(int seconds) => seconds<3600 ? Minutes(seconds) :
            Join(Number(seconds/60),seconds%60<10 ? ":0" : ":",Number(seconds%60));

        string TownOutlook(int winner,int seconds)
        {
            if (winner!=0)
                return Join(winner==Game.Viewer ? "You win in " : Join(OwnerName(winner)," wins in "),TownTime(seconds)," at this pace");
            if (seconds>0) return "No winner at this pace";
            if (Game.OwnScore==0 && Game.FoeScore==0)
                return Phrase("Hold {0}s with infantry for +1/s",Town.Seconds);
            for (int i=0;i<Game.Towns.Count;i++)
                if (Game.Towns[i].Empty)
                    return "Empty flags will expire";
            return "Scoring paused";
        }

        Color32 ClaimTint(Town town) => OwnerTint(town.Scoring!=0 || town.Claimant==0 ? town.Owner : town.Claimant);

        // The same bar appears on the scoreboard and the district map.
        // When defenders are scoring again, show their recovery towards full control.
        void TownProgress(Town town,float x,float y,float width,float height)
        {
            Block(x,y,width,height,steel);
            if (town.Claim==0) return;
            float progress=town.Scoring!=0 ? 1-town.Progress : town.Progress;
            Block(x,y,width*progress,height,ClaimTint(town));
        }

        // A–E follow district order, independent of the viewer or the current owner.
        void TownDiamond(int index,Vector2 p,float radius)
        {
            var town=Game.Towns[index];
            void Fill(float r,Color32 color) =>
                Quad(p+Vector2.down*r,p+Vector2.right*r,p+Vector2.up*r,p+Vector2.left*r,color,default);

            Fill(radius+1.5f,ground);
            Fill(radius,TownTint(town));
            bool hollow=town.Owner==0 && !town.Contested;
            if (hollow) Fill(radius-Mathf.Max(2,1/Scale),ground);
            Text(columns[index],p.x,p.y,radius+1,hollow?paper:ground,Type.Heavy,Align.Center);
        }

        void TownScore(Rect r,int side,int rate)
        {
            bool ours=side==Game.Viewer;
            int score=Game.Score(side);
            var tint=OwnerTint(side);
            string name=ours ? "You" : OwnerName(side);
            string income=Phrase("+{0}/s",rate);
            if (Game.Rules.TeamCount>2)
            {
                Text(name,r.x,r.y+10,13,paper,Type.Heavy,max:33);
                Text(Number(score),r.center.x+4,r.y+10,16,tint,Type.Heavy,Align.Center,max:r.width-62);
                Text(income,r.xMax,r.y+10,12,tint,align:Align.Right,max:25);
            }
            else
            {
                var align=ours ? Align.Left : Align.Right;
                float x=ours ? r.x : r.xMax;
                Text(Number(score),x,r.y+17,25,tint,Type.Heavy,align,max:r.width);
                Text(name,x,r.y+39,13,paper,Type.Heavy,align);
                Text(income,ours?r.xMax:r.x,r.y+39,13,tint,align:ours?Align.Right:Align.Left);
            }
            float progress=r.width*Mathf.Min(1,score/(float)Game.Rules.TownTarget);
            Block(r.x,r.yMax-4,r.width,2,steel);
            if (progress>0) Block(ours || Game.Rules.TeamCount>2 ? r.x : r.xMax-progress,r.yMax-4,progress,2,tint);
        }

        void TownBoard(float cx)
        {
            int teams=Game.Rules.TeamCount;
            float wing=teams>2 ? 0 : 75;
            var r=new Rect(cx-215,8,430,teams>2 ? 74 : 54);
            System.Span<int> rates=stackalloc int[teams];
            var (winner,seconds)=Game.TownForecast(rates);
            var surface=Fade(ink,.88f);
            Shade(r,Fade(slate,.86f),surface,vertical:true);

            // Register the fold target below the flags so its centre is always reachable.
            var strip=new Rect(r.x,r.yMax,r.width,teams>2 ? 24 : 40);
            if (CanFold)
            {
                Hitbox(strip,Action.ToggleScore,"Hide objective details");
                Hitbox(r,Action.ToggleScore,"Hide objective details");
            }
            else Hitbox(new Rect(r.x,r.y,r.width,r.height+strip.height),Action.Block);
            for (int i=0;i<teams;i++)
            {
                int side=MatchRules.SideAt(i);
                var box=teams>2 ? new Rect(r.x+i*r.width/teams+5,r.y,r.width/teams-10,24) :
                    new Rect(side==Game.Viewer ? r.x+8 : r.xMax-wing+5,r.y,wing-13,r.height);
                TownScore(box,side,rates[i]);
            }
            if (teams>2) r.yMin+=24;
            int count=Game.Towns.Count,held=0;
            float width=(r.width-2*wing)/count;
            for (int i=0;i<count;++i)
            {
                var town=Game.Towns[i];
                if (town.Owner==Game.Viewer) ++held;
                var cell=new Rect(r.x+wing+i*width,r.y,width,r.height);
                bool hot=Hitbox(cell,Action.Town,id:i);
                if (hot)
                {
                    hint=TownHint(town);
                    Paint(cell,Fade(amber,.12f));
                }
                string label=TownState(town,brief:true);
                float shift=label==null ? 0 : (Length(label,13,Type.Heavy)+3)*.5f;
                TownDiamond(i,new Vector2(cell.center.x-shift,r.y+18),13);
                if (label!=null)
                    Text(label,cell.center.x+15,r.y+18,13,town.Contested || town.Empty ? amber : ClaimTint(town),
                        Type.Heavy,Align.Center);
                Text(town.Name,cell.center.x,r.y+40,13,hot?amber:paper,Type.Heavy,Align.Center,max:width-4);
                if (town.Claim!=0) TownProgress(town,cell.x+4,r.yMax-4,width-8,2);
            }

            TownStrip(strip,held,winner,seconds,surface);
        }

        // Held counts ownership. A contested flag remains owned but stops paying.
        void TownStrip(Rect strip,int held,int winner,int seconds,Color32 surface)
        {
            bool tied=Mathf.Max(Game.OwnScore,Game.FoeScore)>=Game.Rules.TownTarget && Game.TownWinner()==0;
            string goal=tied ? "Tied" : Phrase("Goal {0}",Game.Rules.TownTarget);
            string status=Join(Pair(held,Game.Towns.Count)," held  ·  ",goal);
            if (play.Prefs.Clock.Enabled) status=Join(TownTime(Game.Ticks/20),"  ·  ",status);
            string outlook=tied && winner==0 ? "Next lead wins" : TownOutlook(winner,seconds);
            float left=Length(status,14,Type.Heavy);
            float right=Mathf.Min(Length(outlook,14),strip.width-left-44);
            float split=strip.center.x+(left-right)*.5f;
            float height=Mathf.Min(32,strip.height);
            float y=strip.center.y+(strip.height>height ? 2 : 0);
            Block(split-left-22,y-height*.5f,left+right+44,height,surface);
            Text(status,split-10,y,14,paper,Type.Heavy,Align.Right);
            Block(split,y-7,1,14,steel);
            Text(outlook,split+10,y,14,winner==0 ? paper : OwnerTint(winner),max:right);
        }

        void TownMarkers(Rect bounds,bool chartView)
        {
            for (int i=0;i<Game.Towns.Count;++i)
            {
                var town=Game.Towns[i];
                var tint=TownTint(town);
                Vector2 p;
                if (chartView)
                {
                    p=MapPoint(town.Center);
                    if (!ExpandedMap)
                    {
                        TownDiamond(i,p,10);
                        if (Hitbox(new Rect(p.x-7,p.y-7,14,14),Action.TownLabel,id:i)) hint=TownHint(town);
                        continue;
                    }
                    float diameter=2*Town.Radius*chart.width/Game.Map.Width;
                    Dot(p,diameter,Fade(tint,.12f));
                    Dot(p,diameter,Fade(tint,.7f),true);
                }
                else if (!Project(town.Center.World(Game.Map.Elevation(town.Center)),out p)) continue;

                // Keep clicks on the shared label so the ground and units stay
                // selectable. If the centre is occupied, move the ID to the label.
                var pin=new Rect(p.x-13,p.y-13,26,26);
                bool clear=bounds.Contains(pin.min) && bounds.Contains(pin.max) && Clear(pin);
                string title=clear ? town.Name : Join(columns[i],"  ",town.Name);
                string status=town.Contested || town.Empty || town.Claimant!=0 ? TownStatus(town) : null;
                if (status==null && town.Owner!=0) title=Join(title," · ",OwnerName(town.Owner));
                Marker(p,title,status,20,tint,Action.TownLabel,i,bounds,(chartView?11:10)<<16|i,chartView);
                if (!clear) continue;
                reserved.Add(pin);
                TownDiamond(i,p,11);
            }
        }

        // Project the actual ground boundary, not a screen-space circle: the
        // field tilts with the camera and the village streets change elevation.
        void TownBounds()
        {
            float margin=(Town.Radius+10)*h/play.Rig.Span;
            for (int i=0;i<Game.Towns.Count;++i)
            {
                var town=Game.Towns[i];
                Project(town.Center.World(Game.Map.Elevation(town.Center)),out var center);
                if (center.x < -margin || center.x>w-Side+margin || center.y < -margin || center.y>h+margin) continue;
                var tint=Fade(TownTint(town),.8f);
                int steps=play.Rig.Span>120 ? 24 : 64;
                Vector2 from=default;
                for (int k=0;k<=steps;++k)
                {
                    float a=k*(Mathf.PI*2/steps);
                    var at=town.Center+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*Town.Radius;
                    bool inside=Project(at.World(Game.Map.Elevation(at)+.15f),out var to);
                    if (inside && k%2==1)
                    {
                        Stroke(from,to,3,shadow);
                        Stroke(from,to,1.6f,tint);
                    }
                    from=to;
                }
            }
        }
    }
}
