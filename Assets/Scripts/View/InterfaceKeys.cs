using UnityEngine;

namespace Siltline
{
    // One movement of the hand can press a button, close a page and give an
    // order. Only the most specific result plays at the end of that frame.
    internal enum KeySound
    {
        None, Press, Open, Close, Count, Mark, MapIn, MapOut, Select, Step, Recall, Bind,
        Joined, Ready, Left, Sent, Bought, Queued, Refused, Placed, Blocked, Begin, Won, Lost
    }

    internal sealed class InterfaceKeys
    {
        internal const int Takes=4;
        const float Level=.31623f; // −10 dB, paired with Art/sounds.py
        readonly AudioSource source;
        readonly Preferences prefs;
        readonly AudioClip[] clips=new AudioClip[((int)KeySound.Lost+1)*Takes];
        readonly FieldAudio.TakeOrder[] orders=new FieldAudio.TakeOrder[(int)KeySound.Lost+1];
        readonly System.Random dice=new(6102);
        Panel menu=Panel.Loading;
        Action drawer;
        int seats,ready,seconds;
        bool lobby;
        KeySound pending;
        double last=double.NegativeInfinity, nextTurn,nextSnap;

        internal InterfaceKeys(AudioSource source,Preferences prefs)
        {
            this.source=source;
            this.prefs=prefs;
            for (int i=1;i<orders.Length;i++)
            {
                orders[i]=new FieldAudio.TakeOrder(Takes);
                for (int j=0;j<Takes;j++)
                    clips[i*Takes+j]=Resources.Load<AudioClip>($"Field/Desk/{(KeySound)i}{j}");
            }
        }

        internal void Offer(KeySound key)
        {
            if (key>pending) pending=key;
        }

        internal void Press(Action action) => Offer(FieldGame.OrderRow.Of(action).Sound);

        internal static bool Detent(double now,ref double next)
        {
            if (now<next) return false;
            next=now+.115;
            return true;
        }

        internal void Snap(bool rotation)
        {
            ref double next=ref (rotation ? ref nextTurn : ref nextSnap);
            if (Detent(FilmTime.Double,ref next)) Offer(rotation ? KeySound.Press : KeySound.Step);
        }

        // Use acknowledged seats. Entering a populated lobby is not a string of joins.
        internal void Seats(int present,int prepared)
        {
            if (lobby)
            {
                if ((seats & ~present)!=0) Offer(KeySound.Left);
                else if ((present & ~seats)!=0) Offer(KeySound.Joined);
                else if ((prepared & ~ready)!=0) Offer(KeySound.Ready);
            }
            seats=present;
            ready=prepared;
            lobby=true;
        }

        internal void Flush(Panel page,Action panel,LanSession lan,BattleBus field=null)
        {
            if (page!=menu)
            {
                if (page==Panel.Loading) Offer(KeySound.Count);
                else if (menu!=Panel.Loading)
                    Offer(page is Panel.Field or Panel.Main ? KeySound.Close : KeySound.Open);
            }
            else if (page==Panel.Field && panel!=drawer)
            {
                if (panel==Action.Chart) Offer(KeySound.MapIn);
                else if (drawer==Action.Chart) Offer(KeySound.MapOut);
                else Offer(panel==Action.Ground ? KeySound.Close : KeySound.Open);
            }
            menu=page;
            drawer=panel;
            if (lan.Lobby)
            {
                int present=0,prepared=0;
                for (int i=0;i<lan.Seats.Count;i++)
                {
                    var seat=lan.Seats[i];
                    if (!seat.Connected) continue;
                    present|=1<<i;
                    if (seat.Ready && !seat.Host) prepared|=1<<i;
                }
                Seats(present,prepared);
            }
            else lobby=false;
            int left=page==Panel.Field && lan.VoteId>0 ? lan.VoteSeconds : 0;
            if (left!=seconds && left is >=1 and <=3) Offer(KeySound.Count);
            seconds=left;
            if (pending==KeySound.None) return;
            var (key,take,gain)=Choose(FilmTime.Double);
            if (gain<=0 || source.mute || Application.isBatchMode) return;
            source.PlayOneShot(clips[(int)key*Takes+take],gain);
            if (page==Panel.Field && key is KeySound.Sent or KeySound.Refused or KeySound.Bought or
                KeySound.Queued or KeySound.Placed or KeySound.Blocked or KeySound.Count)
                field?.Press(gain/Level,key==KeySound.Count);
        }

        internal (KeySound key,int take,float gain) Choose(double now)
        {
            var key=pending;
            pending=KeySound.None;
            if (key==KeySound.None) return default;
            float level=key switch
            {
                KeySound.Sent or KeySound.Bought or KeySound.Queued or KeySound.Placed=>prefs.Orders.Factor,
                KeySound.Refused or KeySound.Blocked=>prefs.Errors.Factor,
                KeySound.Count or KeySound.Begin or KeySound.Won or KeySound.Lost=>prefs.Results.Factor,
                _=>prefs.Selection.Factor
            };
            if (prefs.Mute.Enabled || level<=0) return (key,0,0);
            // The desk sits under the speech band even when the player turns down the net.
            if (prefs.Voices.Enabled) level=Mathf.Min(level,prefs.Voices.Factor);
            float gain=Level*level*Mathf.Lerp(.16f,1,Mathf.InverseLerp(.035f,.36f,(float)(now-last)));
            last=now;
            int take=orders[(int)key].Next(dice.Next(1<<24)/(float)(1<<24));
            return (key,take,gain);
        }
    }
}
