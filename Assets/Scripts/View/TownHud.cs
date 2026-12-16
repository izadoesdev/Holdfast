using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        Color32 OwnerTint(int side) => side>0 ? unitBlue : side<0 ? accent : paper;
        static string OwnerName(int side) => side>0 ? "Yours" : side<0 ? "Rival" : "Neutral";
        string TownState(Town town)
        {
            if (town.Contested) return "Contested";
            if (town.VacantSeconds>0 && town.Scoring!=0) return Phrase("Empty {0}s",Town.Grace-town.VacantSeconds+1);
            if (town.Claim==0) return OwnerName(town.Owner);
            if (town.Receding)
                return Phrase(town.Owner!=0 ? "Recovery {0}s" : "Fading {0}s",town.PhaseLeft);
            if (town.Owner!=0)
                return Phrase(town.Owner>0 ? "Lost in {0}s" : "Clear in {0}s",town.PhaseLeft);
            return Phrase(town.Claim>0 ? "Yours in {0}s" : "Rival in {0}s",town.PhaseLeft);
        }

        string TownStatus(Town town) => town.Contested || town.Claim!=0 && town.Owner!=0
            ? Join(OwnerName(town.Owner)," / ",TownState(town)) : TownState(town);

        string TownHint(Town town) => Join(Join(town.Name,"  /  ",TownStatus(town)),
            town.Contested ? "  /  Scoring and capture paused" :
            town.Income!=0 ? town.VacantSeconds>0 ? "  /  +1/s until the flag expires" : "  /  +1/s" :
            town.Scoring!=0 ? "  /  Last point paid" :
            town.Owner!=0 ? Phrase("  /  Neutral first, then {0}s to capture",Town.Seconds) : "",
            play.VehiclesOnly ? "  /  Right-click to move. Only infantry can hold flags." :
            "  /  Click to look, right-click to move");

        void BellButton(Rect row,int index)
        {
            bool keep=Game.BusAt(Game.Towns[index]);
            StationButton(new Rect(row.xMax+4,row.y+2,112,row.height-4),keep?"Ring & keep":"Ring the bell",
                keep?Action.RingAndKeep:Action.RingBell,index,keep?calm:amber,Phrase(keep
                    ? "Branik parked. Keep the flag and call {0} volunteers on the next delivery. Once per town."
                    : "Release the flag for {0} volunteers. Park a Branik here to keep it. Once per town.",
                DeliverySchedule.FirstRecruits));
        }

        string TownTime(int seconds) => seconds<3600 ? Minutes(seconds) :
            Join(Number(seconds/60),seconds%60<10 ? ":0" : ":",Number(seconds%60));

        string TownOutlook(int winner,int seconds)
        {
            if (winner!=0)
                return Join(winner>0 ? "At this pace you win in " : "At this pace the rival wins in ",TownTime(seconds));
            if (seconds>0) return "Neither side wins at this pace. Hold another flag.";
            if (Game.CompanyScore+Game.RivalScore==0)
                return Phrase("Hold a flag with infantry for {0}s to earn 1 point/s.",Town.Seconds);
            for (int i=0;i<Game.Towns.Count;i++)
                if (Game.Towns[i].VacantSeconds>0 && Game.Towns[i].Scoring!=0)
                    return "Empty flags will expire. Hold a flag with infantry to score.";
            return "Scoring paused. Hold a flag without opposition to score.";
        }

        void TownBoard(float cx)
        {
            var r=new Rect(cx-215,10,430,92);
            PanelPlate(r,ink);
            if (CanFold) Hitbox(r,Action.ToggleScore,"Hide objective details");
            // Both tracks use the victory goal, not the current leader's score.
            float track=r.width*.5f-8;
            float scale=track/Game.Rules.TownTarget;
            Block(r.x+5,r.y+1,track,3,steel);
            Block(cx+3,r.y+1,track,3,steel);
            float ours=Mathf.Min(track,Game.CompanyScore*scale);
            float theirs=Mathf.Min(track,Game.RivalScore*scale);
            if (ours>0) Block(r.x+5,r.y+1,ours,3,unitBlue);
            if (theirs>0) Block(r.xMax-5-theirs,r.y+1,theirs,3,accent);
            var (blue,red,winner,seconds)=Town.Forecast(Game.Towns,Game.Rules.TownTarget,Game.CompanyScore,Game.RivalScore);
            Text(TownOutlook(winner,seconds),cx,r.y+36,14,winner==0 ? paper : OwnerTint(winner),
                Type.Heavy,Align.Center,max:r.width-20);
            for (int i=0;i<Game.Towns.Count;++i)
            {
                var town=Game.Towns[i];
                float width=(r.width-10)/Game.Towns.Count;
                var cell=new Rect(r.x+5+i*width,r.y+48,width-2,40);
                bool hot=Hitbox(cell,Action.Town,TownHint(town),i);
                ControlFace(cell,hot);
                var owner=OwnerTint(town.Owner);
                var state=town.Contested || town.VacantSeconds>0 ? amber : town.Scoring==0 && town.Claim!=0 ? OwnerTint(town.Claim) : owner;
                Block(cell.x,cell.y,cell.width,2,owner);
                Text(town.Name,cell.center.x,cell.y+12,15,owner,Type.Heavy,Align.Center,max:width-5);
                Text(TownState(town),cell.center.x,cell.y+28,13,state,align:Align.Center,max:width-5);
                if (town.Claim!=0)
                {
                    Block(cell.x+4,cell.yMax-3,cell.width-8,3,steel);
                    float progress=town.Scoring==0 ? town.Progress : 1-town.Progress;
                    Block(cell.x+4,cell.yMax-3,(cell.width-8)*progress,3,town.Scoring==0?OwnerTint(town.Claim):owner);
                }
            }
            float y=r.y+15;
            Text("YOU",r.x+10,y,14,unitBlue,Type.Heavy);
            Code(Number(Game.CompanyScore),r.x+95,y,unitBlue,17,Align.Right);
            Code(Phrase("+{0}/s",blue),r.x+104,y,unitBlue);
            Text("RIVAL",r.xMax-10,y,14,accent,Type.Heavy,Align.Right);
            Code(Number(Game.RivalScore),r.xMax-99,y,accent,17);
            Code(Phrase("+{0}/s",red),r.xMax-109,y,accent,12,Align.Right);
            string goal=Game.CompanyScore>=Game.Rules.TownTarget && Game.RivalScore==Game.CompanyScore ?
                "TIED / NEXT LEAD" : Phrase("GOAL {0}",Game.Rules.TownTarget);
            if (play.Prefs.Clock.Enabled && Game.CompanyScore<Game.Rules.TownTarget)
                goal=Join(goal,"   ",TownTime(Game.Ticks/20));
            Code(goal,cx,y,amber,12,Align.Center);
        }

        void TownMarkers(Rect bounds,bool chartView)
        {
            for (int i=0;i<Game.Towns.Count;++i)
            {
                var town=Game.Towns[i];
                var tint=town.Contested ? amber : OwnerTint(town.Owner);
                Vector2 p;
                if (chartView)
                {
                    p=MapPoint(town.Center);
                    float diameter=2*Town.Radius*chart.width/Battlefield.Width;
                    Dot(p,diameter,Fade(tint,.15f));
                    Dot(p,diameter,tint,true);
                    if (!ExpandedMap)
                    {
                        Dot(p,12,ink);
                        Dot(p,8,OwnerTint(town.Owner));
                        if (town.Contested) Text("!",p.x,p.y,13,ink,Type.Heavy,Align.Center);
                        if (Hitbox(new Rect(p.x-7,p.y-7,14,14),Action.TownLabel,id:i)) hint=TownHint(town);
                        continue;
                    }
                }
                else if (!Project(town.Center.World(Game.Map.Elevation(town.Center)),out p)) continue;
                string status=TownStatus(town);
                Marker(p,town.Name,status,20,tint,Action.TownLabel,i,bounds,(chartView?11:10)<<16|i,chartView);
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
                var tint=Fade(town.Contested?amber:OwnerTint(town.Owner),.8f);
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
