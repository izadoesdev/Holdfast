using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        int aidIndex;
        internal (int delivery,DistrictAid offer,DistrictAid booked) DisplayedAid { get; private set; }
        internal DistrictAid AidSelection => DistrictAid.All[aidIndex];

        // Each desk remembers its own vehicle for each load and route. Browsing never books it.
        readonly Dictionary<(AidLoad,AidRoute),DistrictAid> aidChoices=new();

        DistrictAid ServiceFor(AidLoad load,AidRoute route)
        {
            if (AidSelection.Load==load && AidSelection.Route==route) return AidSelection;
            aidChoices.TryGetValue((load,route),out var remembered);
            return load.Resolve(route,Game.Map.Layout,remembered,Game.Own.BookedAid);
        }

        internal void BrowseAid(Action action,int value)
        {
            var offer=AidSelection;
            var item=action switch
            {
                Action.AidRoute => ServiceFor(offer.Load,(AidRoute)value),
                Action.AidNext => offer.Step(value),
                Action.AidSelect when (uint)value<DistrictAid.All.Length => DistrictAid.All[value],
                _ => null
            };
            if (item==null || !item.Available(Game.Map.Layout)) return;
            aidChoices[(offer.Load,offer.Route)]=offer;
            aidIndex=item.Id;
            SetVerticesDirty();
        }

        static readonly string[] routeNames={"Road","Air","River","Rail"};
        string[] aidArt;
        void AidPicture(string model,float x,float y,float size)
        {
            aidArt??=Resources.Load<TextAsset>("Field/AidPortraits").text.TrimEnd().Split('\n');
            int i=System.Array.BinarySearch(aidArt,model,System.StringComparer.Ordinal);
            if (i>=0) Paint(new Rect(x,y,size,size),white,new Rect(2052+i%6*120,596+i/6*120,112,112));
        }

        void AidPanel(Rect r)
        {
            var f=Game.Own;
            var trip=f.Inbound;
            int delivery=trip.BookingDelivery;
            var booked=f.BookedAid;
            var previous=DisplayedAid;
            if (previous.delivery==0) aidChoices.Clear();
            // Follow a replaced booking, but leave a different local preview alone.
            if (booked!=null && booked!=previous.booked && previous.delivery==delivery &&
                previous.offer==previous.booked && previous.offer==AidSelection)
                aidIndex=booked.Id;
            var offer=AidSelection;
            bool next=delivery==trip.Deliveries+1;
            bool lost=Game.Sites[0].Lost;
            DisplayedAid=(delivery,lost ? null : offer,booked);

            DrawerHeading(new Rect(r.x,r.y,r.width,46),"Mutual aid");
            float x=r.x, y=r.y+48, width=r.width;
            var (hold,clock)=DeliveryTiming;
            bool locate=!next && play.View.AidPosition.HasValue;
            float room=locate ? width-76 : width;
            Text(Join(Phrase("Delivery {0}  ·  ",trip.Deliveries+1),lost ? "Main base lost" : hold ?? Join("Due in ",clock)),
                x,y+12,17,hold==null?white:accent,Type.Heavy,max:room);
            string current=!next ? Join(Phrase("People  {0}",f.NextRecruits),Phrase("     Supplies  {0}",f.NextStores)) :
                booked==null ? "Standard load unless you book" : Join("Booked · ",booked.Name);
            Text(current,x,y+35,16,paper,max:room);
            if (locate) StationButton(new Rect(r.xMax-70,y+4,70,40),"Locate",Action.LocateAid,0,paper,f.NextAid?.Name);
            y+=50;
            Block(x,y,width,1,steel);
            Text(next?"Choose a load":Phrase("Delivery {0}",delivery),x,y+21,18,white,Type.Heavy,max:width-151);
            Text(hold==null ? Join("Book within ",Minutes(trip.BookingSeconds)) : "Departure paused",
                r.xMax,y+21,16,amber,Type.Heavy,Align.Right);
            y+=40;

            // First delivery staffing and town volunteers apply only to the next arrival.
            int people=next ? f.NextRecruits-(f.NextAid?.Recruits ?? 0) : f.DeliveryRecruits;
            float seats=r.xMax-119, stores=r.xMax-39, line=y+33;
            void Totals(string name,DistrictAid load,Color32 color)
            {
                Text(name,x,line,16,color,Type.Heavy,max:width-160);
                Code(Number(people+(load?.Recruits ?? 0)),seats,line,color,16,Align.Center);
                Code(Number(f.DeliveryStores+(load?.Stores ?? 0)),stores,line,color,16,Align.Center);
                line+=26;
            }
            Text("People",seats,y+10,15,quiet,align:Align.Center);
            Text("Supplies",stores,y+10,15,quiet,align:Align.Center);
            Totals("Standard",null,paper);
            if (booked!=null)
            {
                if (booked!=offer)
                    TextLink(new Rect(x+70,line-13,72,26),"Show",Action.AidSelect,booked.Id,ice,booked.Name);
                Totals("Booked",booked,calm);
            }
            y+=100;

            // Each pair is one target. The signed amounts always refer to the standard load.
            Text("Changes from the standard load",x,y+11,15,quiet);
            y+=24;
            float row=Mathf.Min(86,(r.yMax-y-164)/2);
            var preview=offer;
            void Choices(string gain,string cost,AidLoad[] loads)
            {
                float mid=y+row/2;
                Text(gain,x,mid-11,16,white,Type.Heavy);
                Text(cost,x,mid+10,15,quiet);
                float left=x+110, pitch=(r.xMax-left+4)/loads.Length;
                foreach (var load in loads)
                {
                    var item=ServiceFor(load,offer.Route);
                    var cell=new Rect(left,y+2,pitch-4,row-4);
                    left+=pitch;
                    Debug.Assert(item!=null,"Missing district service for this load and route");
                    if (item==null) continue;
                    bool selected=offer==item;
                    bool hot=Hitbox(cell,Action.AidSelect,id:item.Id);
                    if (hot) preview=item;
                    ControlFace(cell,hot,selected);
                    Text(Phrase("+{0}",load.Benefit),cell.center.x,mid-11,19,
                        selected?ink:white,Type.Heavy,Align.Center);
                    Text(Phrase("−{0}",load.Cost),cell.center.x,mid+10,16,
                        selected?ink:quiet,align:Align.Center);
                }
                y+=row;
            }
            Choices("More people","Fewer supplies",DistrictAid.MorePeople);
            Choices("More supplies","Fewer people",DistrictAid.MoreSupplies);
            if (preview.Load!=booked?.Load)
                Totals(preview==offer?"If booked":"Preview",preview,preview==offer?amber:white);
            else if (preview!=booked)
                Text(Join("Same load as ",booked.Name),x,line,15,amber,max:width);

            y+=8;
            var button=new Rect(x,y,width-98,40);
            if (lost)
                Text("Retake your main base to resume deliveries.",x,button.center.y,15,accent,max:width);
            else
            {
                if (booked==offer)
                {
                    Paint(button,slate);
                    Text(Phrase("Delivery {0} booked",delivery),button.center.x,button.center.y,16,calm,Type.Heavy,Align.Center);
                }
                else StationButton(button,Phrase(booked==null ? "Book delivery {0}" :
                    booked.Load==offer.Load ? "Delivery {0} · Swap vehicle" : "Change delivery {0}",delivery),Action.BookAid,0,amber);
                var cancel=new Rect(button.xMax+4,y,94,button.height);
                if (booked!=null) StationButton(cancel,"Cancel aid",Action.BookAid,-1,paper);
                else Text("One trip",cancel.center.x,cancel.center.y,15,quiet,align:Align.Center);
            }
            AidVehicle(Rect.MinMaxRect(x,button.yMax+10,r.xMax,r.yMax),offer);
        }

        void AidVehicle(Rect r,DistrictAid offer)
        {
            float x=r.x, y=r.y, width=r.width;
            Block(x,y,width,1,steel);
            const int title=74;
            y+=6;
            Text("Vehicle",x,y+16,16,paper,Type.Heavy);
            float pitch=(width-title)/routeNames.Length;
            for (int i=0;i<routeNames.Length;i++)
            {
                var tab=new Rect(x+title+pitch*i,y,pitch,34);
                var route=(AidRoute)i;
                if (ServiceFor(offer.Load,route)!=null)
                    PanelTab(tab,routeNames[i],Action.AidRoute,i,offer.Route==route);
                else
                {
                    Hitbox(tab,Action.Block,route==AidRoute.Rail ? "Rail service runs in Frostmill." : "This district has no river.");
                    Text(routeNames[i],tab.center.x,tab.center.y,15,Fade(quiet,.6f),Type.Heavy,Align.Center);
                }
            }
            y+=40;
            int count=offer.VehicleCount;
            float size=Mathf.Min(72,r.yMax-y);
            float cy=y+size/2;
            if (count>1)
            {
                StationButton(new Rect(x,cy-20,38,40),"<",Action.AidNext,-1,paper,"Previous vehicle");
                StationButton(new Rect(r.xMax-38,cy-20,38,40),">",Action.AidNext,1,paper,"Next vehicle");
            }
            var face=new Rect(x+42,y,width-84,size);
            AidPicture(offer.Model,face.x,y,size);
            float left=face.x+size+4;
            Text(offer.Name,left,cy-10,16,white,Type.Heavy,max:face.xMax-left);
            string details=count>1 ? Pair(offer.VehicleIndex+1,count) : null;
            if (play.Prefs.Hints.Enabled) details=Join(details,count>1?"  ·  ":null,"Hover for info");
            Text(details,left,cy+10,14,quiet,max:face.xMax-left);
            if (!Hitbox(face,Action.Block) || !play.Prefs.Hints.Enabled) return;

            var box=new Rect(w-DockWidth-324,DrawerTop+12,312,180);
            PanelPlate(box,ink,false);
            float top=box.y+6;
            void Detail(string model,string label,string name)
            {
                AidPicture(model,box.x+6,top,56);
                Text(label,box.x+68,top+28,14,quiet);
                Text(name,box.xMax-12,top+28,16,paper,Type.Heavy,Align.Right,max:box.width-128);
                top+=56;
            }
            Detail(offer.Building,"From",offer.BuildingName);
            Detail(offer.Crew,"Crew",offer.CrewName);
            Detail(offer.Kit,"Kit",offer.KitName);
        }
    }
}
