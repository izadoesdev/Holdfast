using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        internal (int delivery,DistrictAid offer,DistrictAid booked) DisplayedAid { get; private set; }
        internal DistrictAid AidSelection { get; private set; }=DistrictAid.Bus;

        internal void BrowseAid(int id)
        {
            if ((uint)id>=DistrictAid.All.Length || !DistrictAid.All[id].Available(Game.Map.Layout)) return;
            AidSelection=DistrictAid.All[id];
            SetVerticesDirty();
        }

        Dictionary<string,Rect> aidArt;
        internal static Dictionary<string,Rect> AidPortraits()
        {
            var slots=new Dictionary<string,Rect>();
            foreach (var line in Resources.Load<TextAsset>("Field/AidPortraits").text.TrimEnd().Split('\n'))
            {
                var entry=line.Split(' ');
                int i=int.Parse(entry[1]);
                slots.Add(entry[0],new Rect(2052+i%6*120,596+i/6*120,112,112));
            }
            return slots;
        }

        void AidPicture(string model,float x,float y,float size)
        {
            aidArt??=AidPortraits();
            Paint(new Rect(x,y,size,size),white,aidArt[model]);
        }

        void AidPanel(Rect r)
        {
            var f=Game.Own;
            var trip=f.Inbound;
            int delivery=trip.BookingDelivery;
            var booked=f.BookedAid;
            var previous=DisplayedAid;
            // Follow a replaced booking, but leave a different local preview alone.
            if (booked!=null && booked!=previous.booked && previous.delivery==delivery &&
                previous.offer==previous.booked && previous.offer==AidSelection)
                AidSelection=booked;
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
            int people=next ? f.NextRecruits-(f.NextAid?.Recruits ?? 0) : DeliverySchedule.Recruits;
            float seats=r.xMax-119, stores=r.xMax-39, line=y+33;
            void Totals(string name,DistrictAid load,Color32 color)
            {
                Text(name,x,line,16,color,Type.Heavy,max:width-160);
                Code(Number(people+(load?.Recruits ?? 0)),seats,line,color,16,Align.Center);
                Code(Number(DeliverySchedule.Stores+(load?.Stores ?? 0)),stores,line,color,16,Align.Center);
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

            Text("Changes from the standard load",x,y+11,15,quiet);
            y+=24;
            float row=Mathf.Min(86,(r.yMax-y-164)/2);
            var preview=offer;
            void Choice(string gain,string cost,DistrictAid item)
            {
                float mid=y+row/2;
                Text(gain,x,mid-11,16,white,Type.Heavy);
                Text(cost,x,mid+10,15,quiet);
                var cell=new Rect(x+110,y+2,width-110,row-4);
                bool selected=offer==item;
                bool hot=Hitbox(cell,Action.AidSelect,id:item.Id);
                if (hot) preview=item;
                ControlFace(cell,hot,selected);
                bool peopleLoad=item.Load==AidLoad.People;
                Text(Phrase("+{0}",peopleLoad?item.Recruits:item.Stores),cell.center.x,mid-11,19,
                    selected?ink:white,Type.Heavy,Align.Center);
                Text(Phrase("−{0}",peopleLoad?-item.Stores:-item.Recruits),cell.center.x,mid+10,16,
                    selected?ink:quiet,align:Align.Center);
                y+=row;
            }
            bool road=offer.Route==AidRoute.Road;
            Choice("More people","Fewer supplies",road ? DistrictAid.Bus : DistrictAid.Passenger);
            Choice("More supplies","Fewer people",road ? DistrictAid.Logger : DistrictAid.Freight);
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
                else StationButton(button,Phrase(booked==null ? "Book delivery {0}" : "Change delivery {0}",delivery),
                    Action.BookAid,0,amber);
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
            Text("Route",x,y+16,16,paper,Type.Heavy);
            float pitch=(width-title)/2;
            bool people=offer.Load==AidLoad.People;
            var road=people ? DistrictAid.Bus : DistrictAid.Logger;
            var rail=people ? DistrictAid.Passenger : DistrictAid.Freight;
            PanelTab(new Rect(x+title,y,pitch,34),"Road",Action.AidSelect,road.Id,offer==road);
            var tab=new Rect(x+title+pitch,y,pitch,34);
            if (rail.Available(Game.Map.Layout))
                PanelTab(tab,"Rail",Action.AidSelect,rail.Id,offer==rail);
            else
            {
                Hitbox(tab,Action.Block,"Rail service runs in Frostmill.");
                Text("Rail",tab.center.x,tab.center.y,15,Fade(quiet,.6f),Type.Heavy,Align.Center);
            }
            y+=40;
            float size=Mathf.Min(72,r.yMax-y);
            float cy=y+size/2;
            var face=new Rect(x,y,width,size);
            AidPicture(offer.Model,x,y,size);
            float left=x+size+4;
            bool hints=play.Prefs.Hints.Enabled;
            Text(offer.Name,left,hints?cy-10:cy,16,white,Type.Heavy,max:face.xMax-left);
            if (hints) Text("Hover for info",left,cy+10,14,quiet,max:face.xMax-left);
            if (!Hitbox(face,Action.Block) || !hints) return;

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
