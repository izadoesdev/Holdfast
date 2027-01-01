using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        readonly List<List<(Vector3 at,bool covered)>> flights=new();
        readonly List<MovePlace> flightPlaces=new();
        readonly List<Rect> flightLabels=new();
        (Skirmish game,Battlefield.SurveyMask mask) flightSurvey;
        (Vector2 point,int selection,int when) flightAsked;
        int flightCount;
        FlightChoice landing;

        // Helicopters that would only fly there, told by the one that answers. It keeps the ordinary marks of a move.
        FlightChoice outlook;
        readonly List<(string text,Color32 tint)> flightNotes=new(3);

        void ReadLanding()
        {
            if (!play.TryFlight(out var choice)) return;
            if (choice.Act!=FlightAct.Move || choice.Refusal!=null) landing=choice;
            else if (play.Flying) outlook=choice;
        }

        // The sign of the button that gives the order.
        static string FlightSign(FlightAct act) => act switch
        {
            FlightAct.Pickup => FieldGame.OrderRow.Of(Action.Fly,(int)FlightStep.PickUp).Icon,
            FlightAct.SetDown or FlightAct.Ropes => FieldGame.OrderRow.Of(Action.Fly,(int)FlightStep.SetDown).Icon,
            FlightAct.Circle => FieldGame.OrderRow.Of(Action.Fly,(int)FlightStep.Circle).Icon,
            FlightAct.Land => FieldGame.OrderRow.Of(Action.Land).Icon,
            FlightAct.Return => FieldGame.OrderRow.Of(Action.Withdraw,1).Icon,
            FlightAct.Attack => FieldGame.OrderRow.Of(Action.ForceTarget).Icon,
            _ => "move"
        };

        string Lasting(float seconds) => seconds<120 ? TimeLabel.Seconds(Mathf.CeilToInt(seconds)) : Phrase("{0} min",(int)(seconds/60));

        // Fuel and the time it can stay are said only when they decide something.
        const float ShortStay=15*60, LowTank=.6f;

        // How long the way takes, and what could stop it.
        void ReadFlight(FlightChoice choice)
        {
            flightNotes.Clear();
            if (choice.Refusal!=null) return;
            ref readonly var ahead=ref choice.Forecast;
            // Nothing to say about the way when it is there already.
            string line=ahead.Seconds>=1 ? Lasting(ahead.Seconds) : null;
            void Add(string part) => line=line==null ? part : Join(line," · ",part);
            if (ahead.Fuel<LowTank) Add(Phrase("{0}% fuel",Mathf.RoundToInt(100*ahead.Fuel)));
            if (choice.Act is FlightAct.Move or FlightAct.Circle or FlightAct.Attack && ahead.Turns==null && ahead.Stay<ShortStay)
                Add(Join("Can stay ",Lasting(ahead.Stay)));
            if (line!=null) flightNotes.Add((line,paper));
            if (ahead.Waits!=null) flightNotes.Add((ahead.Waits,white));
            if (ahead.Turns!=null) flightNotes.Add((ahead.Turns,white));
            if (ahead.Threat is Sighting threat)
                flightNotes.Add((Join(threat.Stats.NameFor(Game.EquipmentFaction(threat.Key)),
                    ahead.Threats>1 ? Phrase(" and {0} more can hit it on the way",ahead.Threats-1) : " can hit it on the way"),enemyMark));
        }

        void FlightCursor(FlightChoice choice)
        {
            string text=choice.Act switch
            {
                FlightAct.Pickup => choice.Walks.Count>1 ? Phrase("Pick up {0} squads",choice.Walks.Count) : Join("Pick up ",choice.Squad.Call),
                FlightAct.SetDown => "Land and drop off",
                FlightAct.Ropes => "Down on ropes",
                FlightAct.Return => "Fly home",
                FlightAct.Circle => "Circle here",
                FlightAct.Attack => Join("Attack ",ContactName(choice.Enemy.Value)),
                FlightAct.Land => "Land",
                _ => null
            };
            if (choice.Shifted && choice.Act!=FlightAct.Circle) text=Join(text," · Nearest clear spot");
            if (choice.Later) text=Join("Queue · ",text ?? "Fly there");
            else if (text!=null && play.Prefs.Hints.Enabled && !play.Aiming)
                text=Join(play.Mode==Tool.Land || play.NextFlight!=FlightStep.None ? "Click · " : "Right-click · ",text);
            text=choice.Refusal ?? text;
            ReadFlight(choice);
            // The answer first, then what comes of it in small letters.
            var head=choice.Refusal!=null || choice.Shifted ? white : paper;
            if (text==null)
            {
                if (flightNotes.Count==0) return;
                (text,head)=flightNotes[0];
                flightNotes.RemoveAt(0);
            }
            float leading=Tall(Letters.Small)*1.4f, more=0;
            float width=Length(text,Letters.Body);
            foreach (var note in flightNotes)
            {
                more+=leading;
                width=Mathf.Max(width,Length(note.text,Letters.Small));
            }
            float bottom=!ExpandedMap && card.width>0 ? card.y : h;
            bool below=mouse.y<HeaderBottom+80+more || choice.Act==FlightAct.Ropes && mouse.y+80+more<bottom;
            var box=TagBox(text,mouse+Vector2.up*(below ? 52 : -52-more),Letters.Body,FieldArea);
            box.height+=more;
            float grown=Mathf.Min(FieldArea.width-12,Mathf.Ceil(width)+18);
            box.x=Mathf.Clamp(box.center.x-grown*.5f,FieldArea.x+6,FieldArea.xMax-6-grown);
            box.width=grown;
            // A compact window can push the hint onto the very spot it describes.
            if (choice.Refusal==null)
            {
                var spot=SupportScreen(choice.At,ExpandedMap);
                reserved.Add(new Rect(spot.x-12,spot.y-12,24,24));
            }
            if (!(choice.Squad is Group squad && CounterShown(squad.Id) && !OverChart(play.Pointer) && PickupHint(squad,ref box)) &&
                !Clear(box) && !FitTip(ref box,FieldArea,HeaderBottom,bottom) && !ExpandedMap && mouse.x<StoresPlate.x)
                box.x=Mathf.Min(box.x,StoresPlate.x-Gap-box.width); // Nowhere free: rather over the field than over the column.
            Plate(box,smoke,rim);
            float y=box.y+(box.height-more)*.5f;
            Text(text,box.center.x,y,Letters.Body,head,align:Align.Center,max:box.width-18);
            y=box.yMax-more-Tall(Letters.Small)*.2f;
            foreach (var (note,tint) in flightNotes)
            {
                Text(note,box.center.x,y+leading*.5f,Letters.Small,tint,align:Align.Center,max:box.width-18);
                y+=leading;
            }
        }

        // On the way: from where the first reported weapon reaches it, and where the crew would turn back.
        void FlightRisks(FlightChoice choice,bool map,Rect bounds)
        {
            ref readonly var ahead=ref choice.Forecast;
            bool mini=map && !ExpandedMap;
            if (!map && card.width>0) bounds.yMax=card.y-Edge;
            void Mark(Vector2 at,string sign,Color32 tint)
            {
                var spot=SupportScreen(at,map);
                if (!bounds.Contains(spot)) return;
                if (mini) { Dot(spot,7,ink); Dot(spot,5,tint,true); return; }
                Dot(spot,MarkSize,ink);
                Sign(sign,spot,Signs.Middle,tint);
            }
            if (ahead.Threat is Sighting threat)
            {
                ClippedLine(bounds,SupportScreen(threat.Position,map),SupportScreen(ahead.ThreatAt,map),enemyMark,mini ? 1 : 1.5f);
                // Its own sign stands there while it is in reach already.
                if ((ahead.ThreatAt-choice.Craft.Position).sqrMagnitude>choice.Craft.Vehicle.Airframe.Length*choice.Craft.Vehicle.Airframe.Length)
                    Mark(ahead.ThreatAt,threat.Stats.Sign,enemyMark);
            }
            if (ahead.Turns!=null) Mark(ahead.TurnsAt,FlightSign(FlightAct.Return),white);
        }

        // From where a later order starts.
        Vector2 LastStop(Group craft)
        {
            var stops=Game.Stops(craft);
            return stops.Count>0 ? stops[^1].At : craft.Pending || craft.EnRoute ? craft.Destination : craft.Position;
        }

        // What the selected helicopter still has to do, in this order. A click takes a stop out.
        void FlightStops(bool map,Rect bounds)
        {
            if (!play.Flying || play.Selection.Count!=1) return;
            var craft=play.First;
            var stops=Game.Stops(craft);
            if (stops.Count==0) return;
            bool mini=map && !ExpandedMap, open=!mini && play.Mode==Tool.Select && play.NextFlight==FlightStep.None && !play.Aiming;
            var from=craft.Pending || craft.EnRoute ? craft.Destination : craft.Position;
            foreach (var stop in stops)
            {
                GroundLine(bounds,map,from,stop.At,Fade(paper,.7f),mini ? 1 : 1.5f);
                from=stop.At;
            }
            float size=mini ? 6 : Mathf.Max(MarkSize,32/Scale);
            for (int i=0;i<stops.Count;i++)
            {
                var spot=SupportScreen(stops[i].At,map);
                if (!bounds.Contains(spot) || !map && !OnField(spot)) continue;
                if (mini) { Dot(spot,size,paper); continue; }
                var cell=new Rect(spot.x-size*.5f,spot.y-size*.5f,size,size);
                if (open) Hitbox(cell,Action.DropStop,"Take this stop out",i);
                bool hot=hover==(Action.DropStop,i);
                Dot(spot,size,hot ? white : ink);
                Sign(hot ? "close" : FlightSign(stops[i].Act),spot,Signs.Middle,hot ? ink : paper);
                reserved.Add(cell);
            }
        }

        // The same list on the panel, and the place to add to it.
        void FlightRow(Rect row,Group g)
        {
            var stops=SeveralSelected ? System.Array.Empty<FlightLeg>() : Game.Stops(g);
            bool adding=play.NextFlight==FlightStep.Next;
            float cell=Mathf.Max(row.height,Mathf.Max(32/Scale,Cell(Signs.Middle)+Gap)), word=Length(Upper("Then"),Letters.Small)+2*Gap;
            var plus=row;
            if (stops.Count>0)
            {
                plus.xMin=row.xMax-cell;
                Text(Upper("Then"),row.x+Gap,row.center.y,Letters.Small,plain);
                int places=Mathf.FloorToInt((plus.x-row.x-word)/cell);
                for (int i=0;i<Mathf.Min(places,stops.Count);i++)
                {
                    var at=new Rect(row.x+word+i*cell,row.y,cell,row.height);
                    if (i==places-1 && stops.Count>places) { Text(Phrase("+{0}",stops.Count-i),at.center.x,at.center.y,Letters.Small,plain,align:Align.Center); break; }
                    bool over=Hitbox(at,Action.DropStop,"Take this stop out",i), hot=over || hover==(Action.DropStop,i);
                    CommandState(at,hot,false);
                    Sign(hot ? "close" : FlightSign(stops[i].Act),at.center,Signs.Middle,hot ? white : paper);
                }
            }
            var next=FieldGame.OrderRow.Of(Action.Fly,(int)FlightStep.Next);
            bool lit=Hitbox(plus,Action.Fly,next.Help,(int)FlightStep.Next);
            CommandState(plus,lit,adding);
            var tint=lit || adding ? white : plain;
            string name=Upper(adding ? "Cancel" : next.Name);
            bool said=stops.Count==0;
            float sign=Cell(Signs.Middle), wide=said ? sign+Gap+Length(name,Letters.Small) : sign;
            Sign(next.Icon,new Vector2(plus.center.x-wide*.5f+sign*.5f,plus.center.y),Signs.Middle,tint);
            if (said) Text(name,plus.center.x-wide*.5f+sign+Gap,plus.center.y,Letters.Small,tint);
        }

        bool PickupHint(Group squad,ref Rect box)
        {
            ref var track=ref tracks[squad.Id];
            var sign=track.Compact ? track.Rect : CounterArea(squad,track.Rect,track.Picked);
            float x=sign.center.x, y=sign.y-Gap-box.height;
            if (y<HeaderBottom) return false;
            // Keep the squad under its hint. Slide sideways between neighbouring signs.
            float left=FieldArea.x+6,right=FieldArea.xMax-6;
            for (int i=fixedMarks;i<reserved.Count;i++)
            {
                var other=reserved[i];
                if (other.yMax<=y || other.y>=y+box.height) continue;
                if (other.center.x<x) left=Mathf.Max(left,other.xMax+Gap);
                else right=Mathf.Min(right,other.x-Gap);
            }
            if (right-left<box.width || left>x || right<x) return false;
            var above=new Rect(Mathf.Clamp(x-box.width*.5f,left,right-box.width),y,box.width,box.height);
            if (!Clear(above,panelsOnly:true)) return false;
            box=above;
            return true;
        }

        void LandingPreview(bool map,Rect bounds)
        {
            bool mini=map && !ExpandedMap;
            var tint=landing.Shifted ? white : friendlyMark;
            var center=SupportScreen(landing.At,map);
            if (!map)
            {
                bounds.yMin=HeaderBottom;
                if (card.width>0) bounds.yMax=card.y-Edge;
                PreviewFlights(bounds);
            }
            FlightRisks(landing,map,bounds);
            if (landing.Act==FlightAct.Attack) { if (bounds.Contains(center)) OrderMark(center,white,map); return; }
            // The landing search clears room for the tail too. The mark shows the rotor disc, or how wide it circles.
            SupportRing(bounds,map,landing.At,landing.Act==FlightAct.Circle ? Skirmish.Aviation.CircleRadius(landing.Craft.Vehicle) : landing.Craft.Vehicle.Airframe.Radius,
                tint,landing.Act==FlightAct.Ropes);
            // A clear site may be a whole street away, outside the current camera.
            var inside=Grow(bounds,mini ? -6 : -12);
            if (landing.Shifted && (landing.Act==FlightAct.Land ||
                !map && landing.Act==FlightAct.SetDown && !inside.Contains(center)))
            {
                var aim=SupportScreen(play.MissionPoint,map);
                bool visible=map ? SpanIn(inside,aim,center,out var start,out var end) :
                    DroneStem(inside,fieldPanels,aim,center,out start,out end);
                if (visible && (end-start).sqrMagnitude>36)
                {
                    var direction=(end-start).normalized;
                    Trace(start,end,tint,mini ? 1 : 1.5f);
                    ArrowHead(end,direction,tint,mini ? 4 : 9);
                    if (!map && (center-end).sqrMagnitude>1)
                    {
                        var mark=Nearest(Grow(inside,-6),end-direction*32);
                        reserved.Add(new Rect(mark.x-18,mark.y-18,36,36));
                        Dot(mark,36,ink);
                        Sign("land",mark,Signs.Middle,tint);
                    }
                }
            }
            if (inside.Contains(center))
            {
                Dot(center,9,ink);
                Dot(center,6,tint,true);
            }
            foreach (var (squad,from,to) in landing.Walks)
            {
                var end=SupportScreen(to,map);
                // Join the badge, not its leader line. A garrison walks from the door.
                var start=!map && landing.Act==FlightAct.Pickup && squad.Garrison<0 &&
                    CounterTracked(squad.Id) && tracks[squad.Id].PlateVisible
                    ? Nearest(tracks[squad.Id].Rect,end) : SupportScreen(from,map);
                var step=end-start;
                if (step.sqrMagnitude<4) continue;
                ClippedLine(bounds,start,end,paper,mini ? 1 : 2);
                if (inside.Contains(end))
                    ArrowHead(end,step.normalized,paper,Mathf.Min(mini ? 4 : 10,step.magnitude*.5f));
            }
        }

        // Where the selected helicopters would fly on a click, red where a reported weapon could hit them.
        void PreviewFlights(Rect bounds)
        {
            if (landing==null)
            {
                if (!ProposingMove || play.AimingDrop) return;
                // A mixed group has places only once the right press has fixed the point.
                int aircraft=0;
                foreach (var g in play.Selection) if (g.Stats.Helicopter) ++aircraft;
                if (aircraft==0 || aircraft<play.Selection.Count && !play.Aiming) return;
            }

            var later=landing ?? outlook;
            if (later is { Later:true } && Game.FlightBusy(later.Craft))
            {
                GroundLine(bounds,false,LastStop(later.Craft),later.At,friendlyMark,1.5f);
                if (landing==null) FlightRisks(later,false,bounds);
                return;
            }

            long started=Timings.Now;
            var point=landing?.Way ?? (play.Aiming ? play.AimPoint : play.HoveredStructure?.Door ?? play.WorldMouse);
            if (Game.Map.Size.Inside(point))
            {
                PlanFlights(point);
                // All shadows first, so that no leg darkens the end of the one before it.
                for (int i=0;i<flightCount;i++) FlightLine(flights[i],bounds,true);
                for (int i=0;i<flightCount;i++) FlightLine(flights[i],bounds,false);
            }
            if (landing==null && outlook!=null) FlightRisks(outlook,false,bounds);
            Timings.Lap(Timings.Part.Preview,started);
        }

        void PlanFlights(Vector2 point)
        {
            var selection=play.Selection;
            int chosen=landing!=null ? ~landing.Craft.Id : play.Aiming ? 1 : 0;
            foreach (var g in selection) chosen=System.HashCode.Combine(chosen,g.Id);
            // Reports and the aircraft move on by themselves. Ten times a second keeps up with both.
            var asked=(point,chosen,Game.Ticks/(Production.TicksPerSecond/10));
            if (flightSurvey.game==Game && flightAsked.Equals(asked)) return;
            if (flightSurvey.game!=Game) flightSurvey=(Game,new Battlefield.SurveyMask(Game.Map));
            flightAsked=asked;
            flightSurvey.mask.Refresh(Game.Armies,Game.Viewer);
            if (landing!=null)
            {
                if (flights.Count==0) flights.Add(new());
                flightCount=1;
                Game.Helicopters.FlightPath(landing.Craft,point,flightSurvey.mask,flights[0]);
                // Keep exposure from the surveyed flight height. Project its route onto the
                // same ground as the rotor and walking arrows so they meet at touchdown.
                var path=flights[0];
                for (int i=0;i<path.Count;i++)
                {
                    var (at,covered)=path[i];
                    path[i]=(SupportGround(at.Ground()),covered);
                }
                return;
            }
            IReadOnlyList<MovePlace> places=play.MovePreview;
            if (selection.Count>1 && !play.Aiming)
            {
                Game.MovePlaces(selection,point,default,flightPlaces);
                places=flightPlaces;
            }
            flightCount=0;
            for (int i=0;i<selection.Count;i++)
            {
                var g=selection[i];
                if (!g.Stats.Helicopter || !Game.CanOrder(g)) continue;
                var goal=point;
                if (selection.Count>1)
                {
                    if (i>=places.Count || places[i].Unit!=g || places[i].Refusal!=null) continue;
                    goal=places[i].Point;
                }
                if (flightCount==flights.Count) flights.Add(new());
                Game.Helicopters.FlightPath(g,goal,flightSurvey.mask,flights[flightCount++]);
            }
        }

        void FlightLine(List<(Vector3 at,bool covered)> path,Rect bounds,bool under)
        {
            for (int i=1;i<path.Count;i++)
            {
                bool covered=path[i-1].covered || path[i].covered;
                if (!Place(path[i-1].at,out var from) || !Place(path[i].at,out var to) ||
                    !SpanIn(bounds,from,to,out var a,out var b)) continue;
                float width=covered ? 3.5f : 1.5f;
                FlightStroke(a,b,under ? width+2.5f : width,under ? shadow : covered ? enemyMark : friendlyMark);
            }
        }

        // The cursor preview runs after the counters. Keep both ends of a leg crossing a label.
        void FlightStroke(Vector2 a,Vector2 b,float width,Color32 color,int first=0)
        {
            for (int i=first;i<flightLabels.Count;i++)
            {
                if (!SpanIn(flightLabels[i],a,b,out var enter,out var exit)) continue;
                if (a!=enter) FlightStroke(a,enter,width,color,i+1);
                if (exit==b) return;
                a=exit;
            }
            Stroke(a,b,width,color);
        }
    }
}
