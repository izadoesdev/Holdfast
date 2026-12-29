using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Siltline
{
    internal enum YardVisit { Solo, NewWar, Reinforce }

    // Only a draft until Start. Returning troops belong to the war and can't be sold or saved as purchases.
    internal sealed class ArmyDesk
    {
        internal readonly YardVisit Visit;
        internal readonly Vale Land;
        internal readonly MatchRules Rules;
        internal readonly MyArmy[] Presets;
        internal readonly Profile[][] Offers;
        readonly Faction[] fleet;
        internal Faction Equipment(int i) => i<Yard.Returning && !Yard.InYard[i].Human ?
            fleet[i-Yard.Returning+fleet.Length] : Yard.Faction;
        internal readonly List<(int index,int count)> Stacks=new();
        internal MyArmy Yard;
        internal (Profile unit,Faction army)[] Display;
        internal int Preset,Page;
        internal bool Changed,SaveFailed;
        internal string PresetKey => "MyArmyPreset."+Yard.Faction;
        internal string Error;
        internal Profile Kit=Profile.Find(Role.Line);
        internal int Tab=FieldHud.InfantryTab;
        internal bool Reinforcing => Visit==YardVisit.Reinforce;
        internal bool Grouped => Yard.InYard.Count>5;

        internal ArmyDesk(YardVisit visit,MatchRules rules,Vale land,MyArmy returning=null,Faction[] equipment=null)
        {
            (Visit,Rules,Land)=(visit,rules,land);
            fleet=equipment ?? Array.Empty<Faction>();
            Presets=Reinforcing ? Array.Empty<MyArmy>() : MyArmy.ReadyPresets(rules.AlderFaction,rules,land);
            Yard=returning ?? MyArmy.Load(rules,land);
            if (Yard==null) Choose(0);
            else
            {
                Preset=Array.FindIndex(Presets,p=>p.InYard.SequenceEqual(Yard.InYard));
                if (Preset<0 && returning==null)
                {
                    int prior=SavedOptions.Read(PresetKey,-1);
                    if ((uint)prior<Presets.Length) Preset=prior;
                }
                Refresh();
            }
            Offers=FieldHud.ArmyOffers(Yard);
        }

        internal void Choose(int index)
        {
            Preset=index;
            Yard=Presets[index].Snapshot().Open(Rules,Land);
            Refresh();
        }

        internal void Refresh()
        {
            Error=null;
            SaveFailed=false;
            Display=Yard.InYard.Select((unit,i)=>(unit,Equipment(i))).ToArray();
            Changed=Preset>=0 && !Yard.InYard.SequenceEqual(Presets[Preset].InYard);
            Page=0;
            Stacks.Clear();
            for (int i=0;i<Yard.InYard.Count;i++)
            {
                int stack=Grouped ? Stacks.FindIndex(s=>Yard.InYard[s.index]==Yard.InYard[i] && Equipment(s.index)==Equipment(i) &&
                    (s.index<Yard.Returning)==(i<Yard.Returning)) : -1;
                if (stack<0) Stacks.Add((i,1));
                else Stacks[stack]=(Stacks[stack].index,Stacks[stack].count+1);
            }
        }
    }

    public sealed partial class FieldGame
    {
        internal ArmyDesk Army { get; private set; }
        internal MyArmy Reinforcements;
        Keyboard naming;
        string originalName;
        internal bool Renaming => naming!=null;

        internal void OpenArmy(YardVisit visit)
        {
            if (Lan.Active) return;
            bool war=visit==YardVisit.Reinforce;
            if (Menu!=(war ? Panel.War : Panel.Setup)) return;
            var rules=visit switch {
                YardVisit.NewWar=>new MatchRules(BattleMode.TownControl,rival:Setup.Rival,alderFaction:Setup.AlderFaction),
                YardVisit.Reinforce=>War.PrepareNextRules(), _=>Setup };
            if (!MyArmy.Solo(rules)) return;
            var land=visit==YardVisit.Solo ? SelectedLayout : Vale.Load(ShortWar.Stages[war ? War.Stage : 0]);
            var returning=war ? War.Yard() : null;
            if (war)
            {
                if (returning==null) return;
                if (Reinforcements!=null)
                    foreach (var p in Reinforcements.InYard.Skip(Reinforcements.Returning)) returning.Add(p);
            }
            Army=new ArmyDesk(visit,rules,land,returning,war ? War.Fleet(false).Select(v=>v.equipment).ToArray() : null);
            Push(Panel.Army);
        }

        internal string PlayerEdit { get; private set; }

        void EditPlayerName()
        {
            if (Renaming) { EndName(); return; }
            if (Keyboard.current==null) return;
            PlayerEdit="";
            naming=Keyboard.current;
            naming.onTextInput+=NameLetter;
        }

        void NameLetter(char c)
        {
            if (PlayerEdit!=null)
            {
                if (PlayerEdit.Length<LanLink.NameLength && !char.IsControl(c))
                    PlayerEdit+=c==' ' ? c : LanLink.CleanName(c.ToString())[0];
                return;
            }
            if (Menu!=Panel.Army || char.IsControl(c) || (c!='?' && FieldHud.Index(c)==FieldHud.Index('?'))) return;
            Army.Yard.Name+=c;
        }

        void EndName(bool cancel=false)
        {
            if (naming==null) return;
            naming.onTextInput-=NameLetter;
            naming=null;
            if (PlayerEdit!=null)
            {
                if (!cancel && !string.IsNullOrWhiteSpace(PlayerEdit))
                    SavedOptions.MultiplayerName=Lan.PlayerName=PlayerEdit.Trim();
                PlayerEdit=null;
                return;
            }
            Army.Yard.Name=cancel || string.IsNullOrWhiteSpace(Army.Yard.Name) ? originalName : Army.Yard.Name.Trim();
        }

        void EditName(Keyboard k)
        {
            if (k.escapeKey.wasPressedThisFrame) EndName(true);
            else if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame) EndName();
            else if (k.backspaceKey.wasPressedThisFrame)
            {
                if (PlayerEdit!=null) { if (PlayerEdit.Length>0) PlayerEdit=PlayerEdit[..^1]; }
                else if (Army.Yard.Name.Length>0) Army.Yard.Name=Army.Yard.Name[..^1];
            }
        }

        void CloseArmy()
        {
            EndName();
            Army=null;
        }

        void ArmyOrder(Action action,int id)
        {
            var desk=Army;
            var yard=desk.Yard;
            bool entering=Renaming;
            EndName();
            switch (action)
            {
                case Action.ArmyName:
                    if (id==1)
                    {
                        int current=Array.FindIndex(desk.Presets,p=>p.Name==yard.Name);
                        yard.Name=desk.Presets[(current+1)%desk.Presets.Length].Name;
                        return;
                    }
                    if (entering || Keyboard.current==null) return;
                    naming=Keyboard.current;
                    originalName=yard.Name;
                    yard.Name="";
                    naming.onTextInput+=NameLetter;
                    return;
                case Action.ArmyPreset: desk.Choose(id); return;
                case Action.ArmyTab: desk.Tab=id; return;
                case Action.ArmyKit: desk.Kit=Profile.Orders[id]; return;
                case Action.ArmyPage: desk.Page=id; return;
                case Action.ArmyRemove:
                    if (yard.Remove(id)) desk.Refresh();
                    return;
                case Action.ArmyAdd:
                    if (yard.Add(Profile.Orders[id])) desk.Refresh();
                    else desk.Error="Keep enough supplies and people for infantry.";
                    return;
                case Action.ArmyStart:
                    if (desk.Reinforcing)
                    {
                        Reinforcements=yard;
                        Back();
                        return;
                    }
                    if (!desk.SaveFailed && !yard.Save())
                    {
                        desk.SaveFailed=true;
                        desk.Error="Can't save this army here.";
                        return;
                    }
                    if (!desk.SaveFailed) SavedOptions.Write(desk.PresetKey,desk.Preset);
                    ChosenArmy=yard;
                    if (desk.Visit==YardVisit.NewWar)
                    {
                        StartWar();
                        ChosenArmy=null;
                        if (!War.Active) desk.Error="Could not save the war.";
                    }
                    else
                    {
                        if (StartChoice!=BattleStart.Storm) StartChoice=BattleStart.Standard;
                        Deploy();
                    }
                    break;
            }
        }
    }

    public sealed partial class FieldHud
    {
        internal static Profile[][] ArmyOffers(MyArmy yard)
        {
            var offered=new HashSet<Profile>(yard.Offers);
            return tabs.Skip(InfantryTab).Select(tab=>tab.cards.Select(c=>Profile.Orders[c.Id]).Where(offered.Contains).ToArray()).ToArray();
        }

        void ArmyPage()
        {
            var desk=play.Army;
            if (play.AtTitle) CampBackdrop();
            var yard=desk.Yard;
            bool low=h<800;
            float edge=low?16:32,gap=low?8:12,pad=low?12:16,bar=low?66:68;
            float width=Mathf.Min(w*.48f,low?548:496),x=w-edge-width,left=x-gap-edge,bottom=h-edge-bar;
            float cap=Mathf.Min(left,low?668:552),header=low?80:88;
            var head=new Rect(edge,edge,cap,header);
            Plate(head,smoke,rim);
            Text("My army",edge+pad,head.center.y,Letters.Title,white,Type.Heavy);
            float nx=edge+Length("My army",Letters.Title,Type.Heavy)+3*pad;
            var name=Rect.MinMaxRect(nx,head.y+pad,head.xMax-pad,head.yMax-pad);
            if (!desk.Reinforcing && !play.Renaming)
            {
                var pick=new Rect(name.xMax-name.height,name.y,name.height,name.height);
                name.xMax=pick.x-4;
                bool change=MenuHit(pick,Action.ArmyName,1,"Choose a name");
                Plate(pick,change?tileHot:tileFace,rim);
                Sign("back",pick.center,Signs.Small,plain,mirrored:true);
            }
            bool edit=!desk.Reinforcing && MenuHit(name,Action.ArmyName);
            Plate(name,edit?tileHot:tileFace,play.Renaming?friendlyMark:rim);
            string label=desk.Reinforcing?"":play.Renaming?"Done":"Rename";
            float room=name.width-3*pad-Length(label,Letters.Body);
            string value=yard.Name;
            if (play.Renaming)
            {
                value+="|";
                while (value.Length>1 && Length(value,Letters.Head,Type.Heavy)>room) value=value.Substring(1);
            }
            Text(value,name.x+pad,name.center.y,Letters.Head,white,Type.Heavy,max:room);
            Text(label,name.xMax-pad,name.center.y,Letters.Body,friendlyMark,align:Align.Right);
            if (!desk.Reinforcing) ArmyPresets(desk,new Rect(edge,head.yMax+gap,cap,low?68:60));

            var footer=new Rect(edge,bottom,left,bar);
            Plate(footer,smoke,rim);
            var back=new Rect(edge+8,bottom+8,low?142:112,bar-16);
            Button(back,"Back",Action.Back);
            string where=Vale.Title(desk.Land.Id);
            Text(Join(MatchRules.FactionName(yard.Faction)," · ",where),back.xMax+pad,footer.center.y,Letters.Body,white,Type.Heavy);
            string other=desk.Reinforcing ? play.War.EnemyLeader : desk.Visit==YardVisit.NewWar ? "Short war" :
                desk.Rules.TeamCount>2 ? desk.Rules.Pairs ? "2 vs 2" : Join(Number(desk.Rules.TeamCount)," armies") :
                play.Opponent==FieldGame.AnyOpponent ? "Random opponent" : Join("vs ",MatchRules.FactionName((Faction)play.Opponent));
            Text(other,footer.xMax-pad,footer.center.y,Letters.Body,paper,align:Align.Right);
            var launch=new Rect(x,bottom,width,bar);
            string start=desk.SaveFailed ? "Start without saving the army" : desk.Reinforcing ? "Keep these units" : Join(desk.Visit==YardVisit.NewWar?"Start war at ":"Start at ",where);
            Button(launch,start,yard.CanStart?Action.ArmyStart:Action.Block,yard.CanStart);
            float high=low?160:168;
            ArmyStrip(desk,new Rect(edge,bottom-gap-high,left,high),pad,gap);
            var totals=new Rect(x,edge,width,low?70:90);
            Plate(totals,smoke,rim);
            Text("Left to spend",x+pad,totals.center.y-(low?0:9),Letters.Head,white,Type.Heavy);
            if (!low) Text("Keep what you don't spend",x+pad,totals.center.y+14,Letters.Small,plain);
            var balance=yard.LeftToSpend;
            Total("box",totals.xMax-(low?264:240),balance.supplies,"SUPPLIES");
            Total("people",totals.xMax-(low?110:105),balance.recruits,"PEOPLE");
            ArmyShop(desk,new Rect(x,totals.yMax+gap,width,bottom-2*gap-totals.yMax),low,pad);
            void Total(string sign,float at,int count,string word)
            {
                Sign(sign,new Vector2(at,totals.center.y),Signs.Middle,plain);
                Text(Number(count),at+23,totals.center.y-10,Letters.Head,white,Type.Heavy);
                Text(word,at+23,totals.center.y+14,Letters.Small,plain);
            }
        }

        void ArmyPresets(ArmyDesk desk,Rect row)
        {
            Plate(row,smoke,rim);
            float pitch=row.width/desk.Presets.Length;
            for (int i=0;i<desk.Presets.Length;i++)
            {
                var r=new Rect(row.x+i*pitch,row.y,pitch,row.height);
                bool on=i==desk.Preset,changed=on && desk.Changed;
                if (MenuHit(r,Action.ArmyPreset,i,changed?"Restore this starting army":"Replace the units in the yard")) Paint(r,fieldHover);
                if (i>0) Block(r.x,r.y+12,Hairline,r.height-24,rim);
                if (on) Underline(r);
                Text(desk.Presets[i].Name,r.center.x,r.center.y-(changed?Tall(Letters.Small)*.65f:0),
                    Letters.Body,white,Type.Heavy,Align.Center);
                if (changed) Text("Changed",r.center.x,r.center.y+Tall(Letters.Body)*.7f,Letters.Small,friendlyMark,align:Align.Center);
            }
        }

        void ArmyStrip(ArmyDesk desk,Rect strip,float pad,float gap)
        {
            Plate(strip,smoke,rim);
            var yard=desk.Yard;
            float y=strip.y+27,across=strip.width-2*pad;
            Text("In the yard",strip.x+pad,y,Letters.Head,white,Type.Heavy);
            int count=yard.InYard.Count;
            Text(Join(Number(count),count==1?" unit":" units"),strip.x+pad+Length("In the yard",Letters.Head,Type.Heavy)+pad,y,Letters.Body,plain);
            int fit=Mathf.Max(1,(int)((across+gap)/(Tall(Letters.Small)*9+gap)));
            int pages=(desk.Stacks.Count+fit-1)/fit;
            if (pages>1)
            {
                float wide=Length("Previous",Letters.Body,Type.Heavy)+2*pad;
                var b=new Rect(strip.xMax-pad-2*wide-gap,strip.y+4,wide,46);
                Button(b,"Previous",desk.Page>0?Action.ArmyPage:Action.Block,id:desk.Page-1);
                b.x+=wide+gap;
                Button(b,"Next",desk.Page+1<pages?Action.ArmyPage:Action.Block,id:desk.Page+1);
            }
            else if (count>0) Text(desk.Reinforcing?"Returning units stay":"Click a unit to remove it",
                strip.xMax-pad,y,Letters.Body,plain,align:Align.Right);
            if (count==0)
            {
                Text("Choose a unit from the shop",strip.x+pad,strip.center.y+20,Letters.Body,plain);
                return;
            }
            float pitch=(across+gap)/Mathf.Clamp(desk.Stacks.Count,Mathf.Min(5,fit),fit);
            for (int i=0;i<fit && desk.Page*fit+i<desk.Stacks.Count;i++)
            {
                var (index,n)=desk.Stacks[desk.Page*fit+i];
                var p=yard.InYard[index];
                var r=new Rect(strip.x+pad+i*pitch,strip.y+52,pitch-gap,strip.height-52-pad);
                bool kept=index<yard.Returning;
                bool hot=MenuHit(r,kept?Action.Block:Action.ArmyRemove,index,kept?"From the last battle":"Remove one");
                Plate(r,hot?tileHot:tileFace,hot?rimLit:tileRim);
                UnitSign(p,new Vector2(r.x+16,r.y+16),Signs.Small,plain);
                if (n>1) Text(Join("×",Number(n)),r.x+32,r.y+16,Letters.Body,white,Type.Heavy);
                if (!kept) Sign("close",new Vector2(r.xMax-16,r.y+16),Signs.Small,plain);
                var army=desk.Equipment(index);
                if (hot && play.View!=null && play.View.CampPoint(desk.Display,index,out var point))
                {
                    var screen=play.Rig.Lens.WorldToScreenPoint(point);
                    var tip=new Vector2(screen.x/Scale,h-screen.y/Scale);
                    if (screen.z>0 && tip.y<strip.y-Cell(Signs.Small)) Sign("down",tip,Signs.Middle,friendlyMark);
                }
                string name=CardName(p,p.OrderName(army));
                CardArt(new Rect(r.x+5,r.y+12,r.width-10,r.height-39),p,false,army,NameLift(r,name));
                Name(name,r.center.x,r.yMax-6,white,r.width-6);
            }
        }

        void ArmyShop(ArmyDesk desk,Rect shop,bool low,float pad)
        {
            var yard=desk.Yard;
            var army=yard.Faction;
            var left=yard.LeftToSpend;
            Plate(shop,smoke,rim);
            float header=low?56:60;
            int categories=tabs.Length-InfantryTab;
            for (int i=0;i<categories;i++)
            {
                int tab=i+InfantryTab;
                var r=new Rect(shop.x+i*shop.width/categories,shop.y,shop.width/categories,header);
                bool on=desk.Tab==tab;
                if (MenuHit(r,Action.ArmyTab,tab)) Paint(r,fieldHover);
                float x=r.center.x-Length(tabs[tab].title,Letters.Body,Type.Heavy)*.5f;
                Sign(tabs[tab].icon,new Vector2(x-8,r.center.y),Signs.Small,on?white:plain);
                Text(tabs[tab].title,x+10,r.center.y,Letters.Body,on?white:plain,Type.Heavy);
                if (on) Underline(r);
            }

            bool kits=desk.Tab==InfantryTab;
            var items=desk.Offers[desk.Tab-InfantryTab];
            float space=low?6:8,cols=low && kits?4:3,pitch=(shop.width-2*pad+space)/cols;
            float opt=kits ? low?56:62 : 0;
            float foot=shop.yMax-opt-(low?44:60),top=shop.y+header+space;
            float depth=Mathf.Min(pitch*1.12f,(foot-top)/Mathf.Ceil(items.Length/cols));
            string note=null;
            for (int i=0;i<items.Length;i++)
            {
                var p=items[i];
                if (p.Family==desk.Kit.Family) p=desk.Kit;
                var r=new Rect(shop.x+pad+i%cols*pitch,top+Mathf.Floor(i/cols)*depth,pitch-space,depth-space);
                int cost=p.CostFor(army),staff=p.PersonnelFor(army);
                bool dear=cost>left.supplies || staff>left.recruits;
                bool over=MenuHit(r, dear?Action.Block:Action.ArmyAdd,p.OrderId);
                var art=TileFace(r,Action.ArmyAdd,p.OrderId,over,over);
                var label=CardName(p,p.NameFor(army));
                art.yMax-=low?2:4;
                CardArt(art,p,false,army,NameLift(r,label));
                TileWords(r,label,Price(cost),cost>left.supplies,staff,p.Sign,left.recruits);
                if (p.OtherKit!=null)
                {
                    float size=Mathf.Max(32/Scale,Cell(Signs.Small)*2);
                    var pick=new Rect(r.xMax-size,r.y,size,size);
                    bool hot=MenuHit(pick,Action.ArmyKit,p.OrderId,"Choose the squad's guns");
                    Sign("down",new Vector2(r.xMax-4-Cell(Signs.Small)/2,r.y+2+Cell(Signs.Small)*1.5f),Signs.Small,hot||p==desk.Kit?friendlyMark:plain);
                    if (hot) over=false;
                }
                if (over) note=dear ? Missing(cost-left.supplies,staff-left.recruits) :
                    $"After adding · {left.supplies-cost} supplies · {left.recruits-staff} people";
            }
            if (kits)
            {
                var row=new Rect(shop.x+pad,foot,shop.width-2*pad,opt);
                Block(row.x,row.y,row.width,Hairline,rim);
                for (int n=1;n<=2;n++)
                {
                    var p=desk.Kit.Guns==n ? desk.Kit : desk.Kit.OtherKit;
                    var r=new Rect(row.x+(n-1)*row.width/2,row.y,row.width/2,row.height);
                    if (MenuHit(r,Action.ArmyKit,p.OrderId,p.NameFor(army))) Paint(r,fieldHover);
                    if (n==2) Block(r.x,r.y+12,Hairline,r.height-24,rim);
                    if (p==desk.Kit) Underline(r);
                    Text(n==1?"1 machine gun":"2 machine guns",r.x+8,r.center.y,low?Letters.Small:Letters.Body,
                        p==desk.Kit?white:plain,p==desk.Kit?Type.Heavy:Type.Book);
                    int cost=p.CostFor(army);
                    var tint=cost>left.supplies?shortfall:white;
                    Sign("box",new Vector2(r.xMax-(low?59:44),r.center.y),Signs.Small,tint);
                    Text(Price(cost),r.xMax-8,r.center.y,Letters.Body,tint,Type.Heavy,Align.Right);
                }
            }
            string reserve="Keep enough supplies and people for infantry.";
            if (!yard.CanStart) note??=reserve;
            if (desk.SaveFailed || note==null) note=desk.Error ?? note;
            if (note==null && desk.Visit==YardVisit.Solo && play.StartChoice is not (BattleStart.Standard or BattleStart.Storm))
                note=Join("Your army replaces ",startNames[(int)play.StartChoice]);
            if (note!=null) Text(note,shop.center.x,(shop.yMax+foot+opt)/2,low?Letters.Small:Letters.Body,
                white,align:Align.Center,max:shop.width-2*pad);

            static string Missing(int cost,int staff) => cost>0 && staff>0 ? $"Need {cost} more supplies and {staff} more people" :
                cost>0 ? $"Need {cost} more supplies" : $"Need {staff} more people";
        }
    }
}
