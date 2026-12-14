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
            int progress=Mathf.RoundToInt(town.Progress*100);
            if (town.Scoring!=0) return Phrase("Recover {0}%",100-progress);
            if (town.Owner!=0)
                return Phrase(town.Owner>0 ? "Losing {0}%" : "Clearing {0}%",progress);
            return Phrase(town.Claim>0 ? "You {0}%" : "Rival {0}%",progress);
        }

        string TownStatus(Town town) => town.Contested || town.Claim!=0 && town.Owner!=0
            ? Join(OwnerName(town.Owner)," / ",TownState(town)) : TownState(town);

        string TownHint(Town town) => Join(Join(town.Name,"  /  ",TownStatus(town)),
            town.Scoring==0 ? town.Owner!=0 ? "  /  Scoring paused" : "" :
                town.VacantSeconds>0 ? "  /  +1/s until the flag expires" : "  /  +1/s",
            "  /  Click to look, right-click to move");

        void TownBoard(float cx)
        {
            var r=new Rect(cx-215,10,430,74);
            PanelPlate(r,ink);
            // Both tracks use the victory goal, not the current leader's score.
            float track=r.width*.5f-8;
            float scale=track/Game.Rules.TownTarget;
            Block(r.x+5,r.y+1,track,3,steel);
            Block(cx+3,r.y+1,track,3,steel);
            float ours=Mathf.Min(track,Game.CompanyScore*scale);
            float theirs=Mathf.Min(track,Game.RivalScore*scale);
            if (ours>0) Block(r.x+5,r.y+1,ours,3,unitBlue);
            if (theirs>0) Block(r.xMax-5-theirs,r.y+1,theirs,3,accent);
            int blue=0,red=0;
            for (int i=0;i<Game.Towns.Count;++i)
            {
                var town=Game.Towns[i];
                if (town.Scoring>0) ++blue;
                if (town.Scoring<0) ++red;
                float width=(r.width-10)/Game.Towns.Count;
                var cell=new Rect(r.x+5+i*width,r.y+30,width-2,40);
                bool hot=Hitbox(cell,Action.Town,TownHint(town),i);
                if (hot) Paint(cell,raised);
                var owner=OwnerTint(town.Owner);
                var state=town.Contested || town.VacantSeconds>0 ? amber : town.Scoring==0 && town.Claim!=0 ? OwnerTint(town.Claim) : owner;
                Block(cell.x,cell.y,cell.width,2,owner);
                Text(town.Name,cell.center.x,cell.y+12,14,owner,Type.Heavy,Align.Center,max:width-5);
                Text(TownState(town),cell.center.x,cell.y+27,12,state,align:Align.Center,max:width-5);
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
                goal=Join(goal,"   ",Minutes(Game.Ticks/20));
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
