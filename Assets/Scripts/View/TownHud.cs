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
        Color32 TownTint(Town town) => Game.Rules.Mode==BattleMode.Holdout || Game.IsGate(town) ? amber :
            Game.Rules.Mode==BattleMode.Breakthrough && town.RouteHeld ? OwnerTint(1) :
            town.Contested ? amber : OwnerTint(town.Owner);
        string OwnerName(int side) => side==Game.Viewer ? "Yours" : side==0 ? "Neutral" :
            Game.Rules.TeamCount>2 ? MatchRules.TeamName(side) : "Rival";
        string TownState(Town town)
        {
            var intel=play.View.Observe(town);
            return TownState(town,intel.Empty,intel.Claim);
        }

        string TownState(Town town,bool empty,Town.BlockState claim,bool brief=false)
        {
            if (town.Contested) return brief ? "!" : "Contested";
            if (empty) return Phrase(brief ? "{0}s" : "Empty {0}s",Town.Grace-town.VacantSeconds+1);
            if (claim==null)
                return brief && (Game.Rules.TeamCount==2 || town.Owner==0) ? null : OwnerName(town.Owner);
            if (brief) return Phrase("{0}s",claim.PhaseLeft);
            if (claim.Receding)
                return Phrase(claim.Scoring!=0 ? "Recovery {0}s" : "Fading {0}s",claim.PhaseLeft);
            if (claim.Owner!=0)
                return Phrase(claim.Owner==Game.Viewer ? "Losing block · {0}s" : "Clearing block · {0}s",claim.PhaseLeft);
            return claim.Claimant==Game.Viewer ? Phrase("Taking block · {0}s",claim.PhaseLeft) :
                Join(OwnerName(claim.Claimant),Phrase(" · {0}s",claim.PhaseLeft));
        }

        string TownStatus(Town town,bool marker=false)
        {
            if (Game.Rules.Mode==BattleMode.Holdout) return Phrase("{0} of 2 home",Game.Evacuated);
            if (Game.IsGate(town)) return Phrase("{0} of 2 across",Mathf.Min(Game.AcrossGate,2));
            if (Game.Rules.Mode==BattleMode.Breakthrough && town.RouteHeld) return "Route open";
            var intel=play.View.Observe(town);
            var claim=intel.Claim;
            if (town.Contested || intel.Empty || claim!=null) return TownState(town,intel.Empty,claim);
            if (marker && Game.Rules.Towns && town.Owner!=0) return null;
            if (intel.Seen!=Town.AllBlocks)
            {
                int unseen=0;
                for (int i=0;i<Town.BlockCount;i++) if (intel.Block(i)==null) ++unseen;
                return Join(OwnerName(town.Owner),Phrase(" · {0} unseen",unseen));
            }
            if (town.Owner!=0)
            {
                int count=0;
                for (int i=0;i<Town.BlockCount;i++)
                    if (intel.Block(i).Owner==town.Owner) ++count;
                return Join(OwnerName(town.Owner)," · ",count==1 ? "1 block" : Phrase("{0} blocks",count));
            }
            int holder=0;
            for (int i=0;i<Town.BlockCount;i++)
            {
                int side=intel.Block(i).Owner;
                if (side==0) continue;
                if (holder!=0 && holder!=side) return "Split";
                holder=side;
            }
            if (!Game.Rules.Towns) return holder==0 ? "Unclaimed" : Join(OwnerName(holder)," · 1 block");
            if (holder==0) return intel.Required(Game.Viewer)==1 ? "Take 1 block" : "Take 2 blocks";
            return holder==Game.Viewer ? "1 of 2 held" : Join(OwnerName(holder)," · 1 block");
        }

        string TownHint(Town town)
        {
            string tip=Game.Rules.Mode switch
            {
                BattleMode.Holdout=>Game.Viewer==1 ? "Stop a supply truck here with infantry on foot, then return to Alder." :
                    "Deny the pickup or intercept the truck on its way home.",
                BattleMode.Breakthrough when Game.IsGate(town)=>Game.Viewer==1 ?
                    "Get two fit soldiers from each of two squads across on foot. Keep your route open." :
                    "Keep Alder’s squads out of the two eastern blocks.",
                _ when play.OuterStreets=>"Right-click to spread along the outer streets.",
                _ when play.HasInfantry && !play.HasCombatInfantry=>
                    "Support can defend or contest. Send a combat squad to capture.",
                BattleMode.Breakthrough=>Game.Viewer==1 ? Join("Hold one block to open a route to ",Game.EastGate.Name,".") :
                    "Contest Alder’s block here to cut this route.",
                _ when play.VehiclesOnly=>"Dismount infantry to take blocks.",
                _ when play.First is Group first && first.Stats.Human && !Profile.Indirect(first.Role)=>
                    "Right-click to spread squads. Alt + right-click for outer streets.",
                _ when play.View.Observe(town).Required(Game.Viewer)==1=>"One block earns +1/s if unopposed.",
                _=>"Right-click to spread squads. Lead with 2 blocks for +1/s."
            };
            return Join(Join(town.Name,"  /  ",TownStatus(town)),"  /  ",tip);
        }

        string TownTime(int seconds) => seconds<3600 ? Minutes(seconds) :
            Join(Number(seconds/60),seconds%60<10 ? ":0" : ":",Number(seconds%60));

        string TownOutlook(int winner,int seconds)
        {
            if (winner!=0)
                return Join(winner==Game.Viewer ? "You win in " : Join(OwnerName(winner)," wins in "),TownTime(seconds)," at this pace");
            if (seconds>0) return "No winner at this pace";
            if (Game.OwnScore==0 && Game.FoeScore==0)
                return "1 block inside your lines, 2 elsewhere";
            for (int i=0;i<Game.Towns.Count;i++)
                if (play.View.Observe(Game.Towns[i]).Empty)
                    return "Empty blocks lose control";
            return "Scoring paused";
        }

        Color32 BlockTint(Town.BlockState b) => b.Contested ? amber : OwnerTint(b.Owner);

        void TownProgress(Town town,float x,float y,float width,float height)
        {
            if (Game.Rules.Mode==BattleMode.Holdout || Game.IsGate(town)) return;
            TownProgress(play.View.Observe(town),x,y,width,height);
        }

        void TownProgress(Town.Observation intel,float x,float y,float width,float height)
        {
            float step=width/Town.BlockCount;
            for (int i=0;i<Town.BlockCount;i++)
            {
                var b=intel.Block(i);
                float left=x+i*step;
                if (b==null)
                {
                    Block(left+step*.25f,y,step*.5f,1,quiet);
                    continue;
                }
                Block(left,y,step-1,height,b.Owner==0 && !b.Contested ? steel : BlockTint(b));
                if (b.Claimant!=0)
                    Block(left,y,(step-1)*Mathf.Abs(b.Claim)/Town.Seconds,height,OwnerTint(b.Claimant));
            }
        }

        // A–E follow district order, independent of the viewer or the current owner.
        void TownDiamond(int index,Vector2 p,float radius,Color32? tint=null)
        {
            var town=Game.Towns[index];
            void Fill(float r,Color32 color) =>
                Quad(p+Vector2.down*r,p+Vector2.right*r,p+Vector2.up*r,p+Vector2.left*r,color,default);

            Fill(radius+1.5f,ground);
            Fill(radius,tint ?? TownTint(town));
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
            var (winner,seconds)=Game.TownForecast(rates,play.View.RevealEnemies);
            var surface=ink;
            Shade(r,slate,surface,vertical:true);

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
                var intel=play.View.Observe(town);
                var claim=intel.Claim;
                string label=TownState(town,intel.Empty,claim,brief:true);
                float shift=label==null ? 0 : (Length(label,13,Type.Heavy)+3)*.5f;
                TownDiamond(i,new Vector2(cell.center.x-shift,r.y+18),13);
                if (label!=null)
                {
                    var tint=town.Contested || intel.Empty ? amber : OwnerTint(claim?.Claimant ?? town.Owner);
                    Text(label,cell.center.x+15,r.y+18,13,tint,Type.Heavy,Align.Center);
                }
                Text(town.Name,cell.center.x,r.y+40,13,hot?amber:paper,Type.Heavy,Align.Center,max:width-4);
                TownProgress(intel,cell.x+4,r.yMax-5,width-8,3);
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
            bool outer=chartView && ExpandedMap && play.OuterStreets;
            for (int i=0;i<Game.Towns.Count;++i)
            {
                var town=Game.Towns[i];
                Vector2 p;
                if (chartView)
                {
                    if (ExpandedMap && ZoomedDistrict && !Grow(district,Town.SearchRadius).Contains(town.Center)) continue;
                    p=MapPoint(town.Center);
                    if (!ExpandedMap)
                    {
                        TownDiamond(i,p,11);
                        if (Hitbox(new Rect(p.x-7,p.y-7,14,14),Action.TownLabel,id:i)) hint=TownHint(town);
                        continue;
                    }
                    if (layer==MapLayer.Control || outer || town.Contested ||
                        hover==(Action.TownLabel,i) || hover==(Action.Town,i) ||
                        chart.Contains(mouse) && (p-mouse).sqrMagnitude<60*60)
                        DrawBlocks(town,p,chart,true,outer);
                    Marker(p,town.Name,null,20,TownTint(town),Action.TownLabel,i,bounds,11<<16|i,true,32);
                    continue;
                }
                else if (!Project(town.Center.World(Game.Map.Elevation(town.Center)),out p)) continue;

                // Keep clicks on the shared label so the ground and units stay
                // selectable. If the centre is occupied, move the ID to the label.
                var pin=new Rect(p.x-13,p.y-13,26,26);
                bool clear=bounds.Contains(pin.min) && bounds.Contains(pin.max) && Clear(pin);
                string title=clear ? town.Name : Join(columns[i],"  ",town.Name);
                string status=TownStatus(town,marker:true);
                if (status==null) title=Join(title," · ",OwnerName(town.Owner));
                var tint=TownTint(town);
                Marker(p,title,status,20,tint,Action.TownLabel,i,bounds,10<<16|i);
                if (!clear) continue;
                reserved.Add(pin);
                TownDiamond(i,p,11,tint);
            }
        }

        string BlockCaption(Town town,int i) => BlockCaption(town,i,play.View.Observe(town).Block(i));

        string BlockCaption(Town town,int i,Town.BlockState b)
        {
            string state=Game.IsGate(town) ? "Cross here" : b==null ? "Unobserved" : b.Contested ? "Contested" :
                b.Receding ? Phrase("Fading · {0}s",b.PhaseLeft) :
                b.Claimant==Game.Viewer ? Phrase(b.Owner==0 ? "Taking · {0}s" : "Clearing · {0}s",b.PhaseLeft) :
                b.Claimant!=0 ? Join(OwnerName(b.Claimant),Phrase(" · {0}s",b.PhaseLeft)) :
                b.Empty ? Phrase("{0}s left",Town.Grace-b.VacantSeconds+1) :
                b.Owner==Game.Viewer && b.GraceUsed>0 ? Phrase("Grace · {0}s",Town.Grace-b.GraceUsed) : OwnerName(b.Owner);
            return Join(town.BlockName(i),"   ",state);
        }

        // Draw in ground coordinates. The block captions are ink only so an
        // order on a street, building or trench still reaches that location.
        void DrawBlocks(Town town,Vector2 junction,Rect bounds,bool map,bool outer)
        {
            bool gate=Game.IsGate(town);
            bool pickup=Game.Rules.Mode==BattleMode.Holdout;
            bool captions=!pickup && (map ? layer==MapLayer.Control && DistrictWindow.width<=320 : play.Rig.Span<=245);
            int inspected=map && ZoomedDistrict && layer==MapLayer.Control ? town.BlockAt(InspectionPoint) : -1;
            var intel=play.View.Observe(town);
            for (int i=0;i<Town.BlockCount;i++)
            {
                if (gate && i is not (1 or 2)) continue;
                var b=intel.Block(i);
                var points=town.Outline(i);
                var tint=gate || pickup ? amber : b==null ? quiet : BlockTint(b);
                var stroke=i==inspected ? focusGold : Fade(tint,map ? .78f : .67f);
                float thickness=i==inspected ? 2 : map ? 1 : 1.5f;
                // Pickup spans all of Wells, so omit its internal street edges.
                var (start,stop)=pickup ? town.OuterLots(i) : (0,points.Count);
                Debug.Assert(start!=0 || points[0].Equals(town.Center));
                var first=start==0 ? junction : SupportScreen(points[start],map);
                var a=first;
                for (int j=start+1;j<=stop;j++)
                {
                    var to=j==points.Count ? first : SupportScreen(points[j],map);
                    if (SpanIn(bounds,a,to,out var from,out var end)) Trace(from,end,stroke,thickness);
                    a=to;
                }
                if (outer)
                {
                    var edge=SupportScreen(town.OuterPost(i),map);
                    if (bounds.Contains(edge) && Clear(new Rect(edge.x-6,edge.y-6,12,12)))
                    {
                        Dot(edge,12,ink);
                        Dot(edge,8,amber);
                        Dot(edge,4,ink);
                    }
                }
                if (!captions || map && !gate && (b==null || !b.Contested && b.Claimant==0 && !b.Empty && b.GraceUsed==0)) continue;
                var p=SupportScreen(town.BlockCenter(i),map);
                float top=p.y-36;
                if (p.x<bounds.xMin || p.x>=bounds.xMax || top<bounds.yMin || top+22>=bounds.yMax) continue;
                string caption=BlockCaption(town,i,b);
                float width=Length(caption,13,Type.Heavy)+18;
                var box=new Rect(p.x-width*.5f,top,width,22);
                if (!bounds.Contains(box.min) || !bounds.Contains(box.max) || !Clear(box)) continue;
                Tag(caption,box.center,b!=null && b.Claimant!=0 && !b.Contested ? OwnerTint(b.Claimant) : tint,13);
                reserved.Add(box);
            }
        }

        void TownBounds()
        {
            float margin=(Town.SearchRadius+10)*h/play.Rig.Span;
            var area=Grow(FieldArea,margin);
            bool outer=play.OuterStreets;
            for (int i=0;i<Game.Towns.Count;i++)
            {
                var town=Game.Towns[i];
                var junction=SupportScreen(town.Center,false);
                if (area.Contains(junction)) DrawBlocks(town,junction,FieldArea,false,outer);
            }
        }
    }
}
