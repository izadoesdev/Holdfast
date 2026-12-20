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

        void FieldDrawer(Rect body)
        {
            DrawerHeading(new Rect(body.x,body.y,body.width,44),"Field orders");
            var g=play.First;
            int count=0;
            foreach (var card in fieldCards) if (Game.OffersField(g,card.op)) count++;
            float pitch=Mathf.Min(55,(body.height-80)/Mathf.Max(1,(count+1)/2));
            float width=(body.width-6)*.5f;
            Text(g.Call,body.x+3,body.y+57,15,ice,Type.Heavy,max:width);
            Text("SUPPLIES",body.xMax-4,body.y+57,11,quiet,Type.Mono,Align.Right);
            int i=0;
            foreach (var card in fieldCards)
            {
                if (!Game.OffersField(g,card.op)) continue;
                var r=new Rect(body.x+i%2*(width+6),body.y+76+i/2*pitch,width,pitch-4);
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
