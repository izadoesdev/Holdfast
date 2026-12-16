using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        int aidIndex;
        internal (int delivery,DistrictAid offer,DistrictAid booked) DisplayedAid { get; private set; }
        internal DistrictAid AidSelection => DistrictAid.All[aidIndex];

        // A manifest stays local while browsing. Only a confirmed booking goes to both desks.
        internal void BrowseAid(Action action,int value)
        {
            var offer=AidSelection;
            if (action==Action.AidRoute)
            {
                var item=ServiceFor(offer,(AidRoute)value);
                if (item!=null && item.Available(Game.Map.Layout)) aidIndex=item.Id;
            }
            else if (action==Action.AidNext)
            {
                var vehicles=offer.RouteVariants;
                int offset=(offer.VehicleIndex+value)%vehicles.Length;
                if (offset<0) offset+=vehicles.Length;
                aidIndex=vehicles[offset].Id;
            }
            else if ((uint)value<DistrictAid.All.Length && DistrictAid.All[value].Available(Game.Map.Layout)) aidIndex=value;
            Debug.Assert(action==Action.AidSelect || AidSelection.Recruits==offer.Recruits && AidSelection.Stores==offer.Stores,
                "Changing the vehicle changed the delivery load");
            SetVerticesDirty();
        }

        DistrictAid ServiceFor(DistrictAid load,AidRoute route)
        {
            var selected=AidSelection;
            if (selected.Variants==load.Variants && selected.Route==route) return selected;
            var booked=Game.Own.BookedAid;
            if (booked?.Variants==load.Variants && booked.Route==route) return booked;
            foreach (var item in load.Variants)
                if (item.Route==route) return item;
            return null;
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
            var offer=AidSelection;
            var f=Game.Own;
            var trip=f.Inbound;
            int delivery=trip.BookingDelivery;
            var booked=f.BookedAid;
            DisplayedAid=(delivery,offer,booked);
            DrawerHeading(new Rect(r.x,r.y,r.width,46),"Mutual aid");
            float x=r.x, y=r.y+48, width=r.width;
            var (hold,clock)=DeliveryTiming;
            bool next=delivery==trip.Deliveries+1;
            bool locate=!next && play.View.AidPosition.HasValue;
            float room=locate?width-76:width;
            Text(Join(Phrase("Delivery {0}  ·  ",trip.Deliveries+1),hold ?? Join("Due in ",clock)),
                x,y+12,18,hold==null?white:accent,Type.Heavy,max:room);
            string service=next && booked!=null ? Join("Booked · ",booked.Name) : f.NextAid?.Name ?? "Standard load";
            Text(Join(OrderCost(f.NextStores,f.NextRecruits),"  ·  ",service),
                x,y+35,15,paper,max:room);
            if (locate) StationButton(new Rect(r.xMax-70,y+4,70,40),"Locate",Action.LocateAid,0,paper,"Show the arriving vehicle");
            y+=50;
            Block(x,y,width,1,steel);
            Text(next?"Choose a load":Phrase("Load for delivery {0}",delivery),x,y+21,18,white,Type.Heavy,max:width-126);
            Code(hold==null ? Join("Locks in ",Minutes(trip.BookingSeconds)) : "Lock paused",
                r.xMax,y+21,amber,13,Align.Right);
            y+=38;

            // The first truck and town volunteers belong only to the next arrival.
            int people=next ? f.NextRecruits-(f.NextAid?.Recruits ?? 0) : f.DeliveryRecruits;
            string Total(DistrictAid load) => OrderCost(f.DeliveryStores+(load?.Stores ?? 0),people+(load?.Recruits ?? 0));
            // Reserve space for the booking and vehicle controls even at the largest HUD scale.
            float row=Mathf.Min(110,(r.yMax-y-112-140)/2);
            void Choices(string label,DistrictAid[] loads)
            {
                Text(label,x,y+11,15,paper,Type.Heavy);
                float pitch=(width+4)/loads.Length;
                float left=x;
                foreach (var load in loads)
                {
                    var item=ServiceFor(load,offer.Route);
                    var cell=new Rect(left,y+24,pitch-4,row-28);
                    left+=pitch;
                    Debug.Assert(item!=null,"Missing district service for this load and route");
                    if (item==null) continue;
                    bool selected=offer==item;
                    bool hot=Hitbox(cell,Action.AidSelect,id:item.Id);
                    if (hot) Text(Total(item),r.xMax,y+11,14,quiet,align:Align.Right);
                    ControlFace(cell,hot,selected);
                    bool recruits=item.Recruits>0;
                    Text(Phrase("+{0}",recruits?item.Recruits:item.Stores),cell.center.x,cell.center.y-9,19,
                        selected?ink:white,Type.Heavy,Align.Center);
                    string cost=recruits ? Phrase("−{0} supplies",-item.Stores) :
                        item.Recruits==-1 ? "−1 person" : Phrase("−{0} people",-item.Recruits);
                    Text(cost,cell.center.x,cell.center.y+10,14,selected?ink:quiet,align:Align.Center,max:cell.width-4);
                }
                y+=row;
            }
            Choices("More people",DistrictAid.MorePeople);
            Choices("More supplies",DistrictAid.MoreSupplies);

            // When the booking is already shown at the top, compare against the standard load.
            var comparison=next ? null : booked;
            Text(comparison==null?"Standard":Join("Booked · ",comparison.Name),x,y+14,14,comparison==null?quiet:calm,max:width-154);
            Text(Total(comparison),r.xMax,y+14,14,paper,align:Align.Right,max:150);
            Text("Selected",x,y+39,17,white,Type.Heavy);
            Text(Total(offer),r.xMax,y+39,17,white,Type.Heavy,Align.Right,max:width-86);
            y+=57;
            var button=new Rect(x,y,width-98,40);
            if (Game.Sites[0].Lost)
                Text("Recapture the main FOB to resume deliveries.",x,button.center.y,16,quiet,max:width);
            else
            {
                if (booked==offer)
                {
                    Paint(button,slate);
                    Text(Phrase("Delivery {0} booked",delivery),button.center.x,button.center.y,16,calm,Type.Heavy,Align.Center);
                }
                else StationButton(button,Phrase(booked==null ? "Book delivery {0}" : "Change delivery {0}",delivery),Action.BookAid,0,amber,
                    booked?.Variants==offer.Variants ? "Change only the vehicle for this delivery." :
                    "Change the split between people and supplies for one trip.");
                var cancel=new Rect(button.xMax+4,y,94,button.height);
                if (booked!=null) StationButton(cancel,"Cancel",Action.BookAid,-1,paper,Join("Restore ",Total(null)));
                else Text("One trip",cancel.center.x,cancel.center.y,15,quiet,align:Align.Center);
            }

            AidVehicle(Rect.MinMaxRect(x,button.yMax+14,r.xMax,r.yMax),offer);
        }

        void AidVehicle(Rect r,DistrictAid offer)
        {
            float x=r.x, y=r.y, width=r.width;
            Block(x,y,width,1,steel);
            Text("Vehicle",x,y+20,16,paper,Type.Heavy);
            Text("Same load and timing",r.xMax,y+20,14,quiet,align:Align.Right);
            y+=38;
            float pitch=width/routeNames.Length;
            for (int i=0;i<routeNames.Length;i++)
            {
                var tab=new Rect(x+pitch*i,y,pitch,34);
                var route=(AidRoute)i;
                if (DistrictAid.Available(route,Game.Map.Layout))
                    PanelTab(tab,routeNames[i],Action.AidRoute,i,offer.Route==route);
                else
                {
                    Hitbox(tab,Action.Block,route==AidRoute.Rail ? "Rail service runs in Frostmill." : "This district has no river.");
                    Text(routeNames[i],tab.center.x,tab.center.y,15,steel,Type.Heavy,Align.Center);
                }
            }
            y+=40;
            int count=offer.RouteVariants.Length;
            float size=Mathf.Min(88,r.yMax-y);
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
            if (play.Prefs.Hints.Enabled) details=Join(details,count>1?"  ·  ":null,"Hover for details");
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
