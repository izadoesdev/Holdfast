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
            var all=DistrictAid.All;
            if (action==Action.AidRoute)
            {
                for (int i=0;i<all.Length;i++)
                    if ((int)all[i].Route==value && all[i].Available(Game.Map.Layout)) { aidIndex=i; break; }
            }
            else if (action==Action.AidNext)
            {
                var (first,count)=RouteRange();
                aidIndex=first+(aidIndex-first+count+value)%count;
            }
            else if ((uint)value<all.Length && all[value].Available(Game.Map.Layout)) aidIndex=value;
            SetVerticesDirty();
        }

        (int first,int count) RouteRange()
        {
            var all=DistrictAid.All;
            var route=AidSelection.Route;
            int first=aidIndex, end=aidIndex+1;
            while (first>0 && all[first-1].Route==route) first--;
            while (end<all.Length && all[end].Route==route) end++;
            return (first,end-first);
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
            float x=r.x, y=r.y+49, width=r.width;
            for (int i=0;i<routeNames.Length;i++)
            {
                var tab=new Rect(x+width*i/4,y,width/4,34);
                var route=(AidRoute)i;
                if (DistrictAid.Available(route,Game.Map.Layout))
                    PanelTab(tab,routeNames[i],Action.AidRoute,i,offer.Route==route);
                else
                {
                    Hitbox(tab,Action.Block,route==AidRoute.Rail ? "Rail service runs in Frostmill." : "This district has no river.");
                    Text(routeNames[i],tab.center.x,tab.center.y,15,steel,Type.Heavy,Align.Center);
                }
            }
            y+=42;
            var (start,count)=RouteRange();
            int offset=aidIndex-start;
            StationButton(new Rect(x,y,38,36),"<",Action.AidNext,-1,paper,"Previous vehicle");
            StationButton(new Rect(r.xMax-38,y,38,36),">",Action.AidNext,1,paper,"Next vehicle");
            Text(offer.Name,r.center.x,y+10,21,white,Type.Heavy,Align.Center,max:width-86);
            Code(Pair(offset+1,count),r.center.x,y+30,quiet,12,Align.Center);
            y+=40;
            // Keep the dispatch controls on screen even at the largest HUD setting.
            float hero=Mathf.Clamp(r.yMax-y-300,84,150);
            Paint(new Rect(x,y,width,hero),ink);
            AidPicture(offer.Model,x+2,y,hero);
            float stats=x+hero+7;
            bool next=delivery==trip.Deliveries+1;
            int people=(next ? f.NextRecruits-(f.NextAid?.Recruits ?? 0) : f.DeliveryRecruits)+offer.Recruits;
            string Delta(int value) => Phrase(value>0 ? "  (+{0})" : "  ({0})",value);
            Text(Join(Phrase("{0} supplies",f.DeliveryStores+offer.Stores),Delta(offer.Stores)),
                stats,y+hero*.3f,19,offer.Stores>0 ? calm : paper,Type.Heavy,max:r.xMax-stats);
            Text(Join(Phrase("{0} people",people),Delta(offer.Recruits)),
                stats,y+hero*.55f,19,offer.Recruits>0 ? calm : paper,Type.Heavy,max:r.xMax-stats);
            Text(Phrase("Delivery {0}",delivery),stats,y+hero*.8f,14,quiet);
            y+=hero+6;
            int pageStart=start+offset/5*5;
            float pitch=(width-64)/5;
            StationButton(new Rect(x,y,30,48),"<<",Action.AidNext,-5,quiet,"Back five vehicles");
            StationButton(new Rect(r.xMax-30,y,30,48),">>",Action.AidNext,5,quiet,"Forward five vehicles");
            for (int i=0;i<5 && pageStart+i<start+count;i++)
            {
                var item=DistrictAid.All[pageStart+i];
                var tile=new Rect(x+33+pitch*i,y,pitch-2,48);
                bool hot=Hitbox(tile,Action.AidSelect,item.Name,item.Id);
                Paint(tile,hot?raised:item==offer?slate:ink);
                AidPicture(item.Model,tile.x,tile.y,tile.width);
                if (item==offer || item==booked) Block(tile.x,tile.yMax-3,tile.width,3,item==offer?amber:calm);
            }
            y+=54;
            float row=Mathf.Clamp((r.yMax-y-118)/3,34,56);
            void Detail(string model,string label,string name)
            {
                AidPicture(model,x,y,row);
                Text(label,x+row+6,y+row*.5f,14,quiet);
                Text(name,r.xMax-3,y+row*.5f,16,paper,Type.Heavy,Align.Right,max:width-row-72);
                y+=row;
            }
            Detail(offer.Building,"From",offer.BuildingName);
            Detail(offer.Crew,"Crew",offer.CrewName);
            Detail(offer.Kit,"Kit",offer.KitName);
            y=r.yMax-111;
            Block(x,y,width,1,steel);
            bool locate=!next && play.View.AidPosition.HasValue;
            if (locate) StationButton(new Rect(r.xMax-72,y+6,72,36),"Locate",Action.LocateAid,0,paper,"Show the arriving vehicle");
            var (hold,clock)=DeliveryTiming;
            Text(Join(hold ?? Join("Due in ",clock),"   /   ",f.NextAid?.Name ?? "Standard load"),x,y+15,15,hold==null?paper:accent,Type.Heavy,max:locate?width-76:width);
            Text(Join(Phrase("{0} supplies",f.NextStores),Phrase("   /   {0} people",f.NextRecruits)),x,y+35,14,quiet);
            if (Game.Sites[0].Lost)
            {
                Text("Recapture the main FOB to resume deliveries.",x,y+75,16,quiet,max:width);
                return;
            }
            Text(booked?.Name ?? "No booking",x,y+59,15,booked==null?quiet:calm,Type.Heavy,max:width-122);
            Code(hold==null ? Join("Locks ",Minutes(trip.BookingSeconds)) : "Lock paused",
                r.xMax,y+59,amber,12,Align.Right);
            var button=new Rect(x,y+73,booked==null?width:width-99,38);
            if (booked==offer)
            {
                Paint(button,slate);
                Text(Phrase("Delivery {0} booked",delivery),button.center.x,button.center.y,16,calm,Type.Heavy,Align.Center);
            }
            else StationButton(button,Phrase(booked==null ? "Book delivery {0}" : "Change delivery {0}",delivery),Action.BookAid,0,amber,
                "This load replaces the usual split between people and supplies. It lasts one trip.");
            if (booked!=null) StationButton(new Rect(r.xMax-94,button.y,94,button.height),"Cancel",Action.BookAid,-1,paper,"Restore the standard load");
        }
    }
}
