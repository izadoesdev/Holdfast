using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The few things a battle turns on, said large for two seconds: a town changes hands, a squad or vehicle is
    // confirmed lost, the headquarters falls. The whole loss notice goes to the last report.
    public sealed partial class FieldHud
    {
        const float MomentSeconds=2.2f, MomentIn=.14f, MomentOut=.4f;
        // Losses this close together are one blow and share one line.
        const float SameBlow=1.2f;

        sealed class Turning
        {
            internal int Town=-1, Before, Count=1;
            internal Dispatch Report;
            internal Group Unit;
            // The sign of an enemy loss. Ours show the unit itself.
            internal string Sign;
            // What gives way in the line: towns and the like to nothing, a loss of ours to them, our successes to both.
            internal int Rank;
            internal float Lasts=MomentSeconds;
            internal bool Signed => Town>=0 || Unit!=null || Sign!=null;
            internal string Name, Verdict, Detail, Brief;
            internal bool Won;
            internal Vector2? At;
            // The real second it came up. Waiting ones have none yet.
            internal float Since=-1;
        }

        readonly List<Turning> moments=new();
        Skirmish momentsOf;
        int[] momentOwners;
        int momentSerial;

        void BattleMoments()
        {
            if (!play.Aiming && moments.Count>0) DrawMoment(moments[0],FilmTime.Now-moments[0].Since);
        }

        // Resolve the headline before measuring the alert rail so the same loss never takes both places.
        void ReadMoments()
        {
            var log=Game.OwnDesk.Log;
            int newest=log.Count>0 ? log[0].Serial : 0;
            if (momentsOf!=Game || momentOwners.Length!=Game.Towns.Count)
            {
                moments.Clear();
                momentsOf=Game;
                momentOwners=new int[Game.Towns.Count];
                for (int i=0;i<momentOwners.Length;i++) momentOwners[i]=Game.Towns[i].Owner;
                momentSerial=newest;
            }
            for (int i=0;i<momentOwners.Length;i++)
            {
                var town=Game.Towns[i];
                if (town.Owner==momentOwners[i]) continue;
                TownMoment(town,momentOwners[i]);
                momentOwners[i]=town.Owner;
            }
            for (int i=log.Count-1;i>=0;i--)
            {
                var item=log[i];
                if (item.Serial<=momentSerial) continue;
                if (item.Kind==DeskUpdate.HeadquartersLost) HeadquartersMoment(item);
                else if (item.Kind is DeskUpdate.DroneLost or DeskUpdate.EnemyDroneDown)
                {
                    bool won=item.Kind==DeskUpdate.EnemyDroneDown;
                    Rise(new Turning { Report=item, At=item.Position, Won=won, Name=won?"ENEMY DRONE":"SCOUT DRONE",
                        Verdict=won?"DOWN":"LOST", Detail=Game.OwnDesk.Units[item.Unit].Call });
                }
                else if (item.Unit>=0 && item.Kind is DeskUpdate.Destroyed or DeskUpdate.SquadLost) LossMoment(item);
                else if (item.Kind==DeskUpdate.EnemySurrender) SurrenderMoment(item);
                else if (item.Subject==null) continue;
                else if (item.Kind==DeskUpdate.Course) CourseMoment(item);
                else if (item.Kind==DeskUpdate.Delivery) GroupMoment(item);
                else if (item.Kind==DeskUpdate.Taken) ExitMoment(item);
                else KillMoment(item);
            }
            momentSerial=Mathf.Max(momentSerial,newest);
            momentBox=default;
            if (play.Aiming) return;
            while (moments.Count>0)
            {
                var m=moments[0];
                if (m.Since<0) m.Since=FilmTime.Now;
                if (FilmTime.Now-m.Since<m.Lasts) break;
                moments.RemoveAt(0);
            }
        }

        // At the end only the news of the deciding place is told, and it stays as long as the lens does.
        BattleReport decided;
        void HoldDeciding()
        {
            if (decided==play.Report || play.Report==null || moments.Count==0) return;
            decided=play.Report;
            var at=play.DecidedAt;
            float Away(Turning m) => m.At is { } spot ? (spot-at).sqrMagnitude : float.MaxValue;
            var last=moments[0];
            foreach (var m in moments) if (Away(m)<=Away(last)) last=m;
            (last.Since,last.Lasts)=(FilmTime.Now,FieldGame.HoldSeconds);
            moments.Clear();
            moments.Add(last);
        }

        void TownMoment(Town town,int before)
        {
            bool won=Game.Relative(town.Owner)==1, lost=Game.Relative(before)==1;
            // A town nobody holds any more only counts if it was ours.
            if (town.Owner==0 && !lost) return;
            int ours=0,theirs=0;
            var rival=Game.Foe;
            foreach (var other in Game.Towns) if (Game.Relative(other.Owner)==1) ++ours;
            for (int i=0;i<Game.Armies.Count;i++)
            {
                var army=Game.Armies[i];
                if (Game.Relative(army.Alliance)==1) continue;
                int held=0;
                foreach (var other in Game.Towns) if (other.Owner==army.Alliance) ++held;
                if (held>theirs) (theirs,rival)=(held,army);
            }
            // The newest word on a town replaces the one still waiting.
            moments.RemoveAll(m => m.Town==town.Index);
            string tally=Join(ours==0?"You hold no towns":Phrase(ours==1?"You hold {0} town":"You hold {0} towns",ours)," · ",
                Join(Game.Rules.AllianceName(rival.Alliance)," ",Number(theirs)));
            Rise(new Turning { Town=town.Index, Before=before, Won=won, At=town.Center, Name=Upper(town.Name),
                Verdict=won?"TAKEN":lost?"LOST":Upper(Join("Taken by ",Game.Rules.AllianceName(town.Owner))), Detail=tally });
        }

        void LossMoment(in Dispatch item)
        {
            // Successes wait behind our losses, so the last loss need not be the last in line.
            var last=moments.FindLast(m => m.Unit!=null);
            bool together=last!=null && (last.Since<0 || FilmTime.Now-last.Since<SameBlow);
            var loss=together ? last : new Turning { Verdict="LOST", Rank=1 };
            // The newest explained loss owns the words, the map pulse and the jump.
            if (item.Cause.HasValue || !loss.Report.Cause.HasValue) loss.Report=item;
            var report=loss.Report;
            var unit=Game.OwnDesk.Units[report.Unit];
            loss.Unit=unit;
            loss.At=report.Position;
            loss.Detail=LossLine(report.Cause);
            loss.Brief=null;
            if (together)
            {
                loss.Name=Phrase("{0} UNITS",++loss.Count);
                loss.Brief=loss.Detail;
                loss.Detail=Join(UnitType(unit)," · ",loss.Detail);
                if (loss.Since>=0) loss.Since=FilmTime.Now-MomentIn;
                return;
            }
            loss.Name=Upper(UnitType(unit));
            Rise(loss);
        }

        // Enemy armour one of our own saw finished, with the plate it went through.
        void KillMoment(in Dispatch item)
        {
            var last=moments.FindLast(m => m.Report.Kind is DeskUpdate.EnemyDestroyed or DeskUpdate.EnemyAbandoned);
            bool together=last!=null && (last.Since<0 || FilmTime.Now-last.Since<SameBlow);
            var kill=together ? last : new Turning { Won=true, Rank=2, Sign="tank" };
            kill.Report=item;
            kill.At=item.Position;
            kill.Brief=item.Cause?.Text;
            string call=item.Unit<0 ? null : Game.OwnDesk.Units[item.Unit].Call;
            string how=call==null ? kill.Brief : kill.Brief==null ? call : Join(call," · ",kill.Brief);
            if (together)
            {
                kill.Name=Phrase("{0} VEHICLES",++kill.Count);
                kill.Verdict="DOWN";
                kill.Detail=how==null ? item.Subject : Join(item.Subject," · ",how);
                if (kill.Since>=0) kill.Since=FilmTime.Now-MomentIn;
                return;
            }
            kill.Name=Upper(item.Subject);
            kill.Verdict=item.Kind==DeskUpdate.EnemyAbandoned ? "ABANDONED" : item.Cause?.Face switch
            {
                "rear" => "REAR KILL", "left flank" or "right flank" => "SIDE KILL", _ => "DESTROYED"
            };
            kill.Detail=how;
            Rise(kill);
        }

        // Who is on course to win, with the town that would turn it. The click goes there.
        void CourseMoment(in Dispatch item)
        {
            int split=item.Text.IndexOf(" / ",System.StringComparison.Ordinal), from=item.Subject.Length+1;
            moments.RemoveAll(m => m.Since<0 && m.Report.Kind==DeskUpdate.Course);
            Rise(new Turning { Report=item, At=item.Position, Won=!item.Urgent, Sign="town", Name=Upper(item.Subject),
                Verdict=Upper(split<0 ? item.Text[from..] : item.Text[from..split]), Detail=split<0 ? null : item.Text[(split+3)..] });
        }

        // Those of one lot who give up together share a line.
        void SurrenderMoment(in Dispatch item)
        {
            bool headquarters=item.Subject!=null;
            string name=headquarters ? Upper(Join(item.Subject," HQ")) : "ENEMY";
            moments.RemoveAll(m => m.Since<0 && m.Name==name);
            Rise(new Turning { Report=item, At=item.Position, Won=true, Rank=headquarters ? 0 : 2, Sign=headquarters ? "town" : "people",
                Name=name, Verdict=headquarters ? "FALLEN" : "SURRENDERS", Detail=item.Text[(item.Text.LastIndexOf('/')+1)..].TrimStart() });
        }

        void GroupMoment(in Dispatch item)
        {
            bool won=Game.Relative(1)==1;
            Rise(new Turning { Report=item, At=item.Position, Won=won, Rank=won ? 2 : 1, Sign="people",
                Name=Upper(item.Subject), Verdict="HOME", Detail=DisplayFacts(item.Text) });
        }

        void ExitMoment(in Dispatch item)
        {
            for (int b=0;b<Town.BlockCount;b++)
            {
                if (Game.EastGate.BlockCenter(b)!=item.Position) continue;
                bool won=Game.Relative(Game.EastGate.Block(b).Owner)==1;
                string name=Upper(Join(item.Subject," exit"));
                // The newest word on an exit replaces the one still waiting.
                moments.RemoveAll(m => m.Since<0 && m.Name==name);
                Rise(new Turning { Report=item, At=item.Position, Won=won, Rank=won ? 2 : 1, Sign="town",
                    Name=name, Verdict=won?"HELD":"LOST", Detail=DisplayFacts(item.Text) });
            }
        }

        void HeadquartersMoment(in Dispatch item)
        {
            int stop=item.Text.IndexOf(". ",System.StringComparison.Ordinal);
            Rise(new Turning { Report=item, At=item.Position, Name="HQ", Verdict="LOST", Detail=stop<0?null:item.Text[(stop+2)..] });
        }

        // Three in line are enough. The one on show stays. Behind it, the lesser gives way, in the number and in the order.
        void Rise(Turning next)
        {
            if (moments.Count>=3)
            {
                int least=Mathf.Max(moments[1].Rank,moments[2].Rank);
                if (next.Rank>least) return;
                moments.RemoveAt(moments[1].Rank==least ? 1 : 2);
            }
            int turn=moments.Count==0 ? -1 : moments.FindIndex(1,m => m.Rank>next.Rank);
            moments.Insert(turn<0?moments.Count:turn,next);
        }

        float MomentSize => Tall(Letters.Title);

        const float MomentSpacing=1.5f;
        float MomentWords(Turning m,Letters size) => Length(m.Name,size,Type.Heavy,MomentSpacing)+Length(m.Verdict,size,Type.Heavy,MomentSpacing)+
            Tall(size)*.36f*(m.Signed ? 2 : 1)+(m.Signed ? Cell(Signs.Large) : 0);
        float MomentLink(Turning m) => (m.Report.Serial!=0 || m.Town>=0) && m.At.HasValue && play.CanVisit ? Length("Locate",Letters.Body,Type.Heavy)+2*Gap : 0;

        // The free band under the score. Whatever stands open beside it makes it narrower. Where the news would not fit
        // whole, it stands under the panel in its way.
        Rect MomentRoom(Turning m)
        {
            float need=Mathf.Max(MomentWords(m,Letters.Head),Length(m.Brief ?? m.Detail,Letters.Body,Type.Heavy)+MomentLink(m));
            float top=HeaderBottom, lowest=h*.5f;
            var widest=default(Rect);
            while (true)
            {
                float left=Edge, right=w-Edge, bottom=top+MomentSize*2.5f, next=float.PositiveInfinity;
                void Beside(Rect panel)
                {
                    bool header=panel.yMin<HeaderBottom && panel.xMin<w*.5f && panel.xMax>w*.5f;
                    if (panel==momentBox || panel.width<=0 || panel.yMax<=top || panel.yMin>=bottom || header) return;
                    if (panel.center.x<w*.5f) left=Mathf.Max(left,panel.xMax+Gap);
                    else right=Mathf.Min(right,panel.xMin-Gap);
                    next=Mathf.Min(next,panel.yMax);
                }
                foreach (var panel in fieldPanels) Beside(panel);
                if (!companyHidden && !ExpandedMap) Beside(OrdersOpen?orderBounds:Drawer);
                if (widest.width<right-left) widest=Rect.MinMaxRect(left,top,right,bottom);
                if (right-left>=need || next+Gap>lowest) return widest;
                top=next+Gap;
            }
        }

        // The place of the headline itself. Signs of the field keep out of it as they do of a panel.
        Rect momentBox;
        Rect MomentBox(Turning m)
        {
            var free=MomentRoom(m);
            float half=Mathf.Min(free.width,Mathf.Max(MomentWords(m,Letters.Title),Length(m.Detail,Letters.Body,Type.Heavy)+MomentLink(m)))*.5f;
            return new Rect(Mathf.Clamp(w*.5f,free.x+half,free.xMax-half)-half,free.y,2*half,free.height);
        }

        void DrawMoment(Turning m,float age)
        {
            float come=Mathf.Clamp01(age/MomentIn), go=Mathf.Clamp01((m.Lasts-age)/MomentOut);
            float settle=1-(1-come)*(1-come);
            var tone=m.Won?friendlyMark:enemyMark;
            MomentOnMap(m,age,tone);

            var free=momentBox=MomentBox(m);
            float room=free.width;
            if (room<=0) return;
            // A long name takes the smaller letters.
            var size=MomentWords(m,Letters.Title)<=room ? Letters.Title : Letters.Head;
            float letters=Tall(size), sign=Cell(Signs.Large), gap=letters*.36f;
            float whole=MomentWords(m,size), link=MomentLink(m);
            string note=m.Brief!=null && Length(m.Detail,Letters.Body,Type.Heavy)+link>room ? m.Brief : m.Detail;
            float detail=Mathf.Min(room,Length(note,Letters.Body,Type.Heavy)+link);
            var c=new Vector2(free.center.x,free.y+Gap+letters*1.25f);

            opacity=settle*go;
            Glow(c+Vector2.up*letters*.25f,whole*.5f+150,letters*2.1f,new Color32(7,14,19,235));
            float reach=whole*.5f*settle+60*settle;
            float line=c.y-letters*.95f;
            Shade(new Rect(c.x-reach,line,reach,Mathf.Max(2,Hairline)),Fade(tone,0),tone);
            Shade(new Rect(c.x,line,reach,Mathf.Max(2,Hairline)),tone,Fade(tone,0));

            float x=c.x-whole*.5f;
            if (m.Town>=0)
            {
                // The old holder's shape gives way to the new one under the flash.
                float turn=Mathf.Clamp01((age-MomentIn)/.22f);
                var at=new Vector2(x+sign*.5f,c.y);
                TownSign(m.Town,at,Signs.Large,turn<.5f?m.Before:Game.Towns[m.Town].Owner,play.ViewerAlliance);
                if (turn>0 && turn<1) Dot(at,sign*(1+turn),Fade(white,.7f*(1-turn)),true);
                x+=(sign+gap);
            }
            else if (m.Signed)
            {
                var at=new Vector2(x+sign*.5f,c.y);
                if (m.Unit!=null) UnitSign(m.Unit.Stats,at,Signs.Large,plain);
                else Sign(m.Sign,at,Signs.Large,enemyMark);
                var slash=new Vector2(.62f,-.5f)*sign*.62f*Mathf.Clamp01((age-MomentIn)/.12f);
                Stroke(at-slash,at+slash,6,ink);
                Stroke(at-slash,at+slash,3,enemyMark);
                x+=(sign+gap);
            }
            Said(m.Name,white);
            x+=gap;
            Said(m.Verdict,tone);
            float y=c.y+letters*.98f;
            Text(note,c.x-link*.5f+1,y+Hairline,Letters.Body,ink,Type.Heavy,Align.Center,max:room-link);
            Text(note,c.x-link*.5f,y,Letters.Body,white,Type.Heavy,Align.Center,max:room-link);
            if (link>0 && detail>=link)
            {
                var jump=new Rect(c.x+detail*.5f-link,y-16,link,32);
                bool hot=opacity>=LabelHitAlpha && (m.Town>=0 ? Hitbox(free,Action.OverheardTown,Join("Go to ",Game.Towns[m.Town].Name),m.Town) :
                    Hitbox(free,Action.VisitReport,m.Unit==null ? m.Detail : Join(m.Unit.Call," · ",m.Report.Cause?.Text ?? m.Detail),m.Report.Serial));
                Text("Locate",jump.center.x+1,y+Hairline,Letters.Body,ink,Type.Heavy,Align.Center);
                Text("Locate",jump.center.x,y,Letters.Body,hot?white:friendlyMark,Type.Heavy,Align.Center);
                Block(jump.x+Gap,y+Tall(Letters.Body)*.6f,link-2*Gap,Hairline,hot?white:friendlyMark);
            }
            opacity=1;

            void Said(string word,Color32 tint)
            {
                Text(word,x+2,c.y+3,size,Fade(ink,.8f),Type.Heavy,spacing:MomentSpacing);
                Text(word,x,c.y,size,tint,Type.Heavy,spacing:MomentSpacing);
                x+=Length(word,size,Type.Heavy,MomentSpacing);
            }
        }

        // The same news where it happened: a ring runs outwards for this long, over the ground and over the map.
        const float RingSeconds=1.1f;
        static float RingEase(float part) => 1-(1-part)*(1-part);

        void MomentOnMap(Turning m,float age,Color32 tone)
        {
            float part=age/RingSeconds;
            if (part>=1 || chart.width<=0 || m.At is not { } at) return;
            var p=MapPoint(at);
            if (chart.Contains(p)) Dot(p,14+44*RingEase(part),Fade(tone,1-part),true);
        }

        // Drawn before the panels, so that it runs beneath them.
        void MomentOnGround()
        {
            if (moments.Count==0 || moments[0] is not { Since: >=0, At: { } at } m) return;
            float part=(FilmTime.Now-m.Since)/RingSeconds;
            if (part>=1) return;
            var tone=m.Won?friendlyMark:enemyMark;
            const int sides=48;
            float radius=Mathf.Lerp(4,m.Town>=0?Town.SearchRadius:22,RingEase(part));
            System.Span<Vector2> ring=stackalloc Vector2[sides];
            for (int i=0;i<sides;i++)
            {
                float turn=i*2*Mathf.PI/sides;
                var spot=at+new Vector2(Mathf.Cos(turn),Mathf.Sin(turn))*radius;
                if (!Place(spot.World(Game.Map.Elevation(spot)+.4f),out ring[i])) return;
            }
            Stroke(ring,8*(1-part)+2,Fade(tone,.3f*(1-part)),true);
            Stroke(ring,Mathf.Max(2,3*(1-part)),Fade(tone,1-part),true);
        }

        // A soft dark ellipse behind letters that stand on the open field.
        void Glow(Vector2 center,float wide,float high,Color32 tint)
        {
            const int sides=32, rings=4;
            var reach=new Vector2(wide,high);
            float Ink(int ring) => Mathf.Pow(1-ring/(float)rings,1.6f);
            for (int ring=0;ring<rings;ring++)
            for (int i=0;i<sides;i++)
            {
                Vector2 At(int side,int step)
                {
                    float turn=side*2*Mathf.PI/sides;
                    return center+Vector2.Scale(new Vector2(Mathf.Cos(turn),Mathf.Sin(turn)),reach)*(step/(float)rings);
                }
                int k=vertexCount;
                Quad(At(i,ring),At(i+1,ring),At(i+1,ring+1),At(i,ring+1),Fade(tint,Ink(ring)),default);
                if (vertexCount==k) return;
                var edge=Fade(tint,Ink(ring+1));
                if (opacity<1) edge.a=(byte)(edge.a*opacity);
                tints[k+2]=tints[k+3]=edge;
            }
        }
    }
}
