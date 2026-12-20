using UnityEngine;

namespace Siltline
{
    internal enum FieldOp
    {
        AP=(int)MineOrder.AP, AT=(int)MineOrder.AT, IED=(int)MineOrder.IED, Alarm=(int)MineOrder.Alarm,
        Decoy=(int)MineOrder.Decoy, Clear=(int)MineOrder.Clear, Trigger=(int)MineOrder.Trigger,
        Smoke, SuppressArea, Illuminate, Recon, Jam, Phone, Capture, Recover, Salvage, Repair, ClearWorks,
        Reinforce, Demolish, Bridge, Roadblock, Observation, Camouflage
    }

    public sealed partial class Skirmish
    {
        internal bool OffersField(Group g,FieldOp op) => g!=null && op switch
        {
            FieldOp.Smoke=>g.Stats.Human,
            FieldOp.SuppressArea=>CanSuppress(g),
            FieldOp.Illuminate=>g.Role==Role.Line,
            FieldOp.Recon=>g.Role==Role.Scout,
            FieldOp.Jam=>g.Role==Of(g.Side).LightTransport,
            FieldOp.Phone=>PhoneCrew(g),
            FieldOp.Capture=>g.Role is Role.Line or Role.Guard or Role.Engineer,
            FieldOp.Recover=>g.Role is Role.Hauler or Role.Mole,
            FieldOp.Salvage=>CanSalvage(g.Role),
            FieldOp.Repair or FieldOp.Reinforce=>g.Role is Role.Mole or Role.Engineer,
            FieldOp.ClearWorks=>g.Role is Role.Line or Role.Mole or Role.Engineer,
            FieldOp.Bridge=>CanBridge(g.Role),
            _=>(uint)op<=(uint)FieldOp.Camouflage && g.Role is Role.Line or Role.Engineer
        };

        internal int FieldTicket(Group g,FieldOp op,Vector2 point) =>
            (uint)op<=(uint)FieldOp.Trigger ? MineTicket(g,(MineOrder)op,point) : g.Issued;

        // Hover and the receiving simulation use the same rules. Never bind a delayed click to a replacement field.
        internal string FieldOrder(Group g,FieldOp op,Vector2 at,bool apply,int ticket=0)
        {
            if (!Orderable(g) || !Map.Size.Inside(at) || !OffersField(g,op) ||
                apply && ticket!=FieldTicket(g,op,at)) return BattleOrder.Stale;
            if (op!=FieldOp.Trigger && (WorkingMine(g) || WorkingEngineer(g) || WorkingEquipment(g) || Team(g).Bridging || Salvaging(g)))
                return "Already at work. Halt to interrupt.";
            if ((uint)op<=(uint)FieldOp.Trigger) return MineOrderAt(g,(MineOrder)op,at,apply,apply ? ticket : null);
            return op switch
            {
                FieldOp.Smoke=>SmokeOrder(g,at,apply),
                FieldOp.SuppressArea=>SuppressAreaOrder(g,at,apply),
                FieldOp.Illuminate=>IlluminateOrder(g,at,apply),
                FieldOp.Recon=>ReconOrder(g,at,apply),
                FieldOp.Jam=>JamOrder(g,at,apply),
                FieldOp.Phone=>PhoneOrder(g,at,apply),
                FieldOp.Capture=>CaptureOrder(g,at,apply),
                FieldOp.Recover=>RecoverOrder(g,at,apply),
                FieldOp.Salvage=>SalvageOrder(g,at,apply),
                FieldOp.Repair=>RepairOrder(g,at,apply),
                FieldOp.ClearWorks=>ClearWorksOrder(g,at,apply),
                FieldOp.Reinforce=>ReinforceOrder(g,at,apply),
                FieldOp.Demolish=>DemolishOrder(g,at,apply),
                FieldOp.Bridge=>BridgeOrder(g,at,apply),
                FieldOp.Roadblock=>RoadblockOrder(g,at,apply),
                FieldOp.Observation=>ObservationOrder(g,at,apply),
                FieldOp.Camouflage=>CamouflageOrder(g,at,apply),
                _=>BattleOrder.Stale
            };
        }
    }

    public sealed partial class FieldGame
    {
        Group fieldUnit;
        internal FieldOp FieldChoice { get; private set; }
        internal bool PlacingBridge => Mode==Tool.FieldPoint && FieldChoice==FieldOp.Bridge;
        internal bool PlacingRecon => Mode==Tool.FieldPoint && FieldChoice==FieldOp.Recon;
        internal bool CanFieldOrder => Selection.Count==1 && SelectedPerson<0 && Game.CanOrder(First) &&
            (First.Stats.Human || First.Role is Role.Hauler or Role.Mole || First.Role==Game.Own.LightTransport);

        internal const string WithdrawalSent="Fall back order sent";

        void InfantryOrder(bool withdraw)
        {
            bool enable=false;
            if (!withdraw)
                foreach (var unit in Selection)
                    if (Game.CanOrder(unit) && unit.Stats.Human && !Game.Stealthy(unit)) { enable=true; break; }
            int sent=0;
            string error=null;
            foreach (var unit in Selection)
            {
                if (!Game.CanOrder(unit) || !unit.Stats.Human) continue;
                var receipt=Order(new(withdraw ? Request.Withdraw : Request.Stealth,unit,flag:enable));
                if (receipt.Ok) sent++;
                else error=receipt.Error;
            }
            if (sent==0) { Result(error ?? "Select infantry on foot",null); return; }
            Cancel();
            string label=withdraw ? WithdrawalSent : enable ? "Stealth on" : "Stealth off";
            Result(null,error==null ? label : $"{label}  /  {sent} units  /  {error}");
        }

        void PlaceFieldOrder(Vector2 point)
        {
            if (!CanFieldOrder || First!=fieldUnit) { Cancel(); return; }
            var error=Game.FieldOrder(First,FieldChoice,point,false);
            if (error!=null) { Result(error,null); return; }
            var receipt=Order(new(Request.Field,First,(int)FieldChoice){Point=point,Ticket=Game.FieldTicket(First,FieldChoice,point)});
            if (receipt.Ok) { Cancel(); Mark(point); }
            Result(receipt.Error,FieldHud.FieldLabel(FieldChoice)+"  /  "+Game.Location(point));
        }
    }

    public sealed partial class FieldHud
    {
        static readonly (FieldOp op,string name,string help)[] fieldCards=
        {
            (FieldOp.Smoke,"Smoke","Throw the squad’s rescue grenade. Smoke blocks sight both ways."),
            (FieldOp.SuppressArea,"Suppress area","Fire at a position for 8 seconds. Uses ammunition. Hold fire to stop."),
            (FieldOp.Recon,"Observe","Stop and face the street to watch. Moving ends observation."),
            (FieldOp.Illuminate,"Flare","Light the ground for everyone at night. Cover still matters."),
            (FieldOp.Jam,"Jam","Park to disrupt hostile radios and patrol drones. Move to switch off."),
            (FieldOp.Phone,"Field phone","Stand beside a friendly terminal and choose another. Cable bypasses jamming."),
            (FieldOp.Capture,"Capture","Secure a visible abandoned vehicle. Pay for crew and a quarter of the vehicle cost on capture."),
            (FieldOp.Recover,"Tow vehicle","Winch a damaged friendly vehicle closer. Park both vehicles and unload first."),
            (FieldOp.Repair,"Repair","Repair a parked vehicle and treat wounded crew. Pay per hull point."),
            (FieldOp.Salvage,"Salvage","Work beside a visible wreck to reclaim supplies once."),
            (FieldOp.Reinforce,"Reinforce","Fortify a standing building and contain fires."),
            (FieldOp.ClearWorks,"Clear passage","Clear wire, steel, a barricade or rubble. Pay for the obstacle on completion."),
            (FieldOp.Bridge,"Build bridge","Choose a marked gap or ruined bridge. The crossing opens to all armies."),
            (FieldOp.Demolish,"Demolish","Stand near a bridge, select its deck and move clear before it falls."),
            (FieldOp.Observation,"Lookout","Post stationary infantry here to improve sight and reports."),
            (FieldOp.Camouflage,"Camouflage","Conceal nearby units from aircraft. Ground observers can still see them."),
            (FieldOp.Roadblock,"Roadblock","Block vehicles on this route. Infantry can still cross."),
            (FieldOp.Alarm,"Alarm","Get a warning when enemies cross the marked ground."),
            (FieldOp.AP,"Infantry mines","Stop infantry. Friendly troops avoid known hazards unless ordered directly inside."),
            (FieldOp.AT,"Vehicle mines","Damage and slow vehicles. Friendly vehicles are at risk too."),
            (FieldOp.IED,"IED","Place a charge. Use Trigger while connected to the command network."),
            (FieldOp.Decoy,"Decoy","Mark a false threat to delay a cautious opponent."),
            (FieldOp.Clear,"Clear field","Choose a known field to sweep. Engineers work faster."),
            (FieldOp.Trigger,"Trigger","Select a friendly IED. Everyone nearby is at risk after the warning.")
        };

        internal static string FieldLabel(FieldOp op)
        {
            foreach (var card in fieldCards) if (card.op==op) return card.name;
            return "Field orders";
        }

        static int FieldPrice(FieldOp op,Faction f) => op switch
        {
            FieldOp.Roadblock=>Skirmish.RoadblockCost(f),
            FieldOp.Observation=>Skirmish.ObservationCost(f),
            FieldOp.Camouflage=>Skirmish.CamouflageCost(f),
            FieldOp.Jam=>Skirmish.JamPrice,
            FieldOp.Illuminate=>Skirmish.LightCost,
            FieldOp.Phone=>Skirmish.PhonePrice,
            FieldOp.Reinforce=>Structure.Price,
            FieldOp.Demolish=>Skirmish.DemolitionCost,
            FieldOp.Bridge=>Skirmish.BridgeCost,
            FieldOp.Salvage=>-Skirmish.SalvageSupplies,
            _=>(uint)op<=(uint)FieldOp.Trigger ? Skirmish.MineCost(f,(MineOrder)op) : 0
        };

        static string FieldSection(FieldOp op) => op switch
        {
            FieldOp.Smoke or FieldOp.SuppressArea or FieldOp.Recon or FieldOp.Illuminate or FieldOp.Jam or FieldOp.Phone => "Support",
            FieldOp.Capture or FieldOp.Recover or FieldOp.Repair or FieldOp.Salvage or FieldOp.Reinforce or
                FieldOp.ClearWorks or FieldOp.Bridge or FieldOp.Demolish => "Field work",
            _ => "Defences"
        };

        const int QuickHeight=44;
        bool QuickOrders => play.CanFieldOrder && play.First.Stats.Human;
        internal static bool QuickOrder(FieldOp op) => op is FieldOp.Smoke or FieldOp.SuppressArea;

        void SquadActions(Rect row,Group g)
        {
            bool suppress=Game.OffersField(g,FieldOp.SuppressArea);
            int smoke=0;
            foreach (ref readonly var p in g.Reports)
                if (p.Kit.Carried==Special.Smoke && p.CanReport) smoke++;
            bool stealth=Game.Stealthy(g);
            float width=row.width/(suppress ? 5 : 4);
            Paint(row,commandBand);
            var cell=new Rect(row.x,row.y,width,row.height);
            foreach (var card in fieldCards)
            {
                if (!QuickOrder(card.op) || !Game.OffersField(g,card.op)) continue;
                bool grenade=card.op==FieldOp.Smoke;
                Button(grenade ? 54 : 55,grenade ? Phrase("Smoke · {0}",smoke) : card.name,Action.FieldPick,
                    grenade ? "Smoke grenades on last report. Throw within 24 m of the carrier." : card.help,
                    grenade && smoke==0 ? quiet : ice,
                    play.Mode==Tool.FieldPoint && play.FieldChoice==card.op,(int)card.op);
            }
            Button(56,stealth ? "Leave stealth" : "Stealth",Action.Stealth,
                "Shift+K   Move quietly and let enemies pass. Scouts and snipers hide best.",ice,stealth);
            Button(57,"Fall back",Action.Withdraw,
                "Shift+X   Run from recent contacts toward cover. With no report, head back to base.",focusGold,
                g.Purpose==MovePurpose.Withdraw && !g.Pending && g.EnRoute);
            Button(58,"Orders   K",Action.FieldOrders,"Field orders and supply costs   K",paper,OpenPanel==Action.FieldOrders);

            void Button(int icon,string name,Action action,string help,Color32 tint,bool active,int id=0)
            {
                bool hot=Hitbox(cell,action,help,id);
                if (cell.x>row.x) Block(cell.x,cell.y+10,Hairline,cell.height-20,fieldRule);
                if (active || hot) Paint(Grow(cell,-2),active ? ice : fieldHover);
                float x=cell.center.x-(26+Mathf.Min(Length(name,16,Type.Mono),cell.width-36))*.5f;
                Icon(icon,x,cell.center.y-10,20,active ? ink : tint);
                Text(name,x+26,cell.center.y,16,active ? ink : hot ? white : tint,Type.Mono,max:cell.width-36);
                cell.x+=width;
            }
        }

        void FieldDrawer(Rect body)
        {
            var g=play.First;
            // Keep K useful for specialists whose only point order is smoke.
            bool more=false;
            foreach (var card in fieldCards)
                if (!QuickOrder(card.op) && Game.OffersField(g,card.op)) { more=true; break; }
            bool Show(FieldOp op) => (!more || !QuickOrder(op)) && Game.OffersField(g,op);

            int count=0,rows=0,sections=0;
            string last=null;
            foreach (var card in fieldCards)
            {
                if (!Show(card.op)) continue;
                string section=FieldSection(card.op);
                if (last!=section) { last=section; sections++; count=0; }
                if (count++%2==0) rows++;
            }
            // Keep the map fixed. Short lists give the field back its unused rows.
            bool compact=body.height<440;
            float heading=compact ? 34 : 44, subtitle=compact ? 20 : 28;
            float pitch=Mathf.Min(42,(body.height-heading-8-sections*subtitle)/Mathf.Max(1,rows));
            body.height=heading+sections*subtitle+rows*pitch+8;
            PanelPlate(body,fieldTint);
            Block(body.x,body.y,body.width,heading,commandBand);
            Icon(Insignia(g),body.x+10,body.y+heading*.5f-11,22,ice);
            Text(g.Call,body.x+40,body.y+heading*.5f,18,white,Type.Heavy,max:136);
            Text("Field orders",body.xMax-49,body.y+heading*.5f,15,ice,Type.Mono,Align.Right);
            ToolIcon(new Rect(body.xMax-42,body.y,42,heading),15,Action.Back,"Return to the field   Esc");
            float width=(body.width-24)*.5f;
            int i=0;
            float top=body.y+heading;
            last=null;
            foreach (var card in fieldCards)
            {
                if (!Show(card.op)) continue;
                string section=FieldSection(card.op);
                if (last!=section)
                {
                    top+=(i+1)/2*pitch;
                    i=0;
                    last=section;
                    float y=top+subtitle*.55f;
                    int icon=section=="Support" ? 27 : section=="Field work" ? 46 : 42;
                    Icon(icon,body.x+10,y-8,16,calm);
                    Text(section,body.x+32,y,14,calm,Type.Mono);
                    Block(body.x+103,y,body.width-114,Hairline,fieldRule);
                    top+=subtitle;
                }
                int col=i%2;
                var r=new Rect(body.x+8+col*(width+8),top+i/2*pitch,width,pitch);
                int cost=FieldPrice(card.op,Game.Own.Faction);
                bool hot=Hitbox(r,Action.FieldPick,card.help,(int)card.op);
                if (hot) Paint(r,fieldHover);
                if (col==1) Block(r.x-4,r.y+4,Hairline,r.height-8,fieldRule);
                if (i>=2) Block(r.x+4,r.y,r.width-8,Hairline,Fade(fieldRule,.6f));
                Text(card.name,r.x+6,r.center.y,compact?15:16,hot?white:paper,Type.Mono,max:r.width-(cost==0?12:40));
                if (cost!=0) Text(cost<0 ? Join("+",Number(-cost)) : Number(cost),r.xMax-6,r.center.y,14,
                    cost<0?calm:cost>Game.Own.Supplies?accent:focusGold,Type.Mono,Align.Right);
                i++;
            }
        }
    }
}
