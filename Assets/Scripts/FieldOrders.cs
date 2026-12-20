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
            string label=withdraw ? "Breaking contact" : enable ? "Stealth on" : "Stealth off";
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

        void FieldDrawer(Rect body)
        {
            DrawerHeading(new Rect(body.x,body.y,body.width,44),"Field orders");
            var g=play.First;
            int count=0,rows=0,sections=0;
            string last=null;
            foreach (var card in fieldCards)
            {
                if (!Game.OffersField(g,card.op)) continue;
                string section=FieldSection(card.op);
                if (last!=section) { last=section; sections++; count=0; }
                if (count++%2==0) rows++;
            }
            float quick=g.Stats.Human ? 40 : 0;
            float pitch=Mathf.Min(54,(body.height-70-quick-sections*28)/Mathf.Max(1,rows));
            float width=(body.width-6)*.5f;
            Icon(Insignia(g),body.x,body.y+45,22,ice);
            Text(g.Call,body.x+28,body.y+56,16,ice,Type.Heavy,max:width);
            Text(Join(Number((int)Game.Supplies)," supplies"),body.xMax-4,body.y+56,14,focusGold,Type.Mono,Align.Right);
            int i=0;
            float top=body.y+68;
            if (g.Stats.Human)
            {
                bool stealth=Game.Stealthy(g);
                StationButton(new Rect(body.x,top,width,36),stealth ? "Leave stealth" : "Stealth",Action.Stealth,0,stealth ? calm : paper,
                    "Shift+K   Move quietly and let enemies pass. Scouts and snipers hide best.");
                StationButton(new Rect(body.x+width+6,top,width,36),"Fall back",Action.Withdraw,0,focusGold,
                    "Shift+X   Run from recent contacts toward cover. With no report, head back to base.");
                top+=quick;
            }
            last=null;
            foreach (var card in fieldCards)
            {
                if (!Game.OffersField(g,card.op)) continue;
                string section=FieldSection(card.op);
                if (last!=section)
                {
                    top+=(i+1)/2*pitch;
                    i=0;
                    last=section;
                    Text(section,body.x+2,top+14,14,quiet,Type.Heavy);
                    Block(body.x+84,top+14,body.width-84,Hairline,fieldRule);
                    top+=28;
                }
                var r=new Rect(body.x+i%2*(width+6),top+i/2*pitch,width,pitch-4);
                int cost=FieldPrice(card.op,Game.Own.Faction);
                bool hot=Hitbox(r,Action.FieldPick,card.help,(int)card.op);
                ControlFace(r,hot);
                Text(card.name,r.x+8,r.center.y,14,hot?white:paper,Type.Heavy,max:r.width-(cost==0?16:44));
                if (cost!=0) Text(cost<0 ? Join("+",Number(-cost)) : Number(cost),r.xMax-7,r.center.y,13,
                    cost<0?calm:cost>Game.Own.Supplies?accent:focusGold,Type.Mono,Align.Right);
                i++;
            }
        }
    }
}
