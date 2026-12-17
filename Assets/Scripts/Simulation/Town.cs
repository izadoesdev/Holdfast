using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Public flags, not sightings. A flag never exposes headcounts or who is
    // standing guard. Positive is the company, negative the resident force.
    public sealed class Town
    {
        public const int Radius=20, Seconds=20, Grace=45;
        public const int Short=2400, Medium=3600, Standard=4500, Long=5400;

        // Home, flank, shared ridge, flank, home. TownChecks measures the
        // paired walking routes on each map, including detours around obstacles.
        static readonly (string name,Vector2 point)[] Alder =
        {
            ("Ferry",new Vector2(114,266)),
            ("Bellmarket",new Vector2(158,102)),
            ("Crossroads",new Vector2(322,252)),
            ("Granary",new Vector2(482,394)),
            ("East Mill",new Vector2(514,230))
        };
        static readonly (string name,Vector2 point)[] Frostmill =
        {
            ("Station",new Vector2(156,162)),
            ("Quarry",new Vector2(448,88)),
            ("Ridge Pass",new Vector2(312,246)),
            ("Narrows",new Vector2(193.5f,381.5f)),
            ("Ironworks",new Vector2(479,339))
        };
        static readonly (string name,Vector2 point)[] DryHollow =
        {
            ("Hayfield",new(162,172)), ("South Bluff",new(362,89)), ("The Saddle",new(318,256)),
            ("North Bluff",new(280,419)), ("Windbreak",new(478,340))
        };
        static readonly (string name,Vector2 point)[] WhiteBasin =
        {
            ("High Shelf",new(225,330)), ("West Spur",new(108,156)), ("Ice Pan",new(320,256)),
            ("East Spur",new(530,356)), ("Low Shelf",new(415,182))
        };

        static readonly (string name,Vector2 point)[] RedSalt =
        {
            ("West Wells",new(284,266)), ("Quarry",new(395,794)), ("Salt Market",new(640,512)),
            ("Kilns",new(885,230)), ("East Gate",new(996,758))
        };

        internal static (string name,Vector2 point)[] District(Vale layout) => layout.Id switch
        {
            Siltline.District.DryHollow=>DryHollow,
            Siltline.District.WhiteBasin=>WhiteBasin,
            Siltline.District.RedSalt=>RedSalt,
            Siltline.District.Frostmill=>Frostmill,
            _=>Alder
        };

        public readonly string Name;
        public readonly Vector2 Center;
        public int Owner { get; private set; }
        public bool Contested { get; private set; }
        public int Claim { get; private set; } // signed seconds of the current phase
        internal int Claimant => System.Math.Sign(Claim);
        public float Progress => Mathf.Abs(Claim)/(float)Seconds;
        public int Scoring { get; private set; }
        public int VacantSeconds { get; private set; }
        // A lone challenger pauses the vacancy clock while taking control.
        internal bool Empty => VacantSeconds>0 && Scoring!=0;
        internal bool SecureFor(int side) => Owner==side && !Contested && Claim==0 && VacantSeconds==0;
        internal bool Contains(Vector2 point) => (point-Center).sqrMagnitude<=Radius*Radius;
        int previousClaim;
        internal bool Receding => Mathf.Abs(Claim)<Mathf.Abs(previousClaim);
        internal int PhaseLeft => Receding ? Mathf.Abs(Claim) : Seconds-Mathf.Abs(Claim);

        // Scoring is the last point paid. The next point includes a newly
        // captured flag, and excludes the last second before an empty flag lapses.
        internal int Income => VacantSeconds>=Grace ? 0 : Scoring!=0 ? Scoring :
            !Contested && Claim==0 ? Owner : 0;

        // Project only public income. Recalculate at each empty flag's expiry
        // rather than assuming it will keep paying or predicting troop arrivals.
        internal static (int blue,int red,int winner,int seconds) Forecast(
            IReadOnlyList<Town> flags,int goal,int company,int rival)
        {
            int Until(int score,int rate) => rate==0 ? int.MaxValue : Mathf.Max(1,(goal-score+rate-1)/rate);
            int blue=0,red=0,elapsed=0;
            while (true)
            {
                int a=0,b=0,span=int.MaxValue;
                for (int i=0;i<flags.Count;i++)
                {
                    var flag=flags[i];
                    int side=flag.Income;
                    if (side==0) continue;
                    if (flag.VacantSeconds>0)
                    {
                        int left=Grace-flag.VacantSeconds-elapsed;
                        if (left<=0) continue;
                        span=Mathf.Min(span,left);
                    }
                    if (side>0) ++a; else ++b;
                }
                if (elapsed==0) { blue=a; red=b; }
                if (a+b==0) return (blue,red,0,0);
                int finish=Mathf.Min(Until(company,a),Until(rival,b));
                if (finish<=span)
                {
                    // Both sides collect for the whole second. At a tie the
                    // first lead wins, possibly after an empty flag expires.
                    int lead=company+a*finish-(rival+b*finish);
                    if (lead!=0) return (blue,red,System.Math.Sign(lead),elapsed+finish);
                    if (a!=b && finish<span) return (blue,red,System.Math.Sign(a-b),elapsed+finish+1);
                    if (span==int.MaxValue) return (blue,red,0,elapsed+finish);
                }
                company+=a*span;
                rival+=b*span;
                elapsed+=span;
            }
        }

        // A parked district office can cover for the volunteers who leave.
        internal bool Called { get; private set; }
        internal bool CanRing => !Called && SecureFor(1);

        internal void CallVolunteers(bool keep)
        {
            Called=true;
            if (keep) return;
            previousHolder=Owner;
            Owner=Scoring=0;
            contestAt=-1;
        }

        internal bool Abandoned { get; private set; }

        internal Town(Battlefield map,int index)
        {
            var place=District(map.Layout)[index];
            Name=place.name;
            if (!map.Routes.NearestReachable(map.Yard,place.point,Travel.Foot,out Center,6) ||
                !map.Routes.Reachable(map.Opposite,Center,Travel.Foot))
                throw new System.InvalidOperationException("No shared town approach at "+Name);
        }

        // One presence vote per side, even if a whole squad is inside a house.
        internal void Sample(List<Person> people)
        {
            bool blue=false,red=false;
            foreach (var p in people)
            {
                if (!p.Mobile || !p.Team.Stats.Human || p.Team.Isolated || p.Team.Party>=0 ||
                    p.Duty==Duty.Evacuated || p.Recovered || !Contains(p.Position)) continue;
                if (p.Team.Side>0) blue=true; else red=true;
                if (blue && red) break;
            }
            Advance(blue,red);
        }

        int previousHolder, contestAt=-1;

        // Use only public changes. Brief interruptions need no second radio call.
        internal string Report(int tick,(int Owner,bool Contested,int Scoring) previous)
        {
            if (Contested)
            {
                if (previous.Contested) return null;
                contestAt=tick;
                return Name+" contested";
            }
            if (Owner!=previous.Owner)
            {
                contestAt=-1;
                if (Owner==0)
                {
                    previousHolder=previous.Owner;
                    return Name+(Abandoned ? " left unoccupied" : " neutralized");
                }
                if (previousHolder==Owner)
                    return (Owner>0 ? "Company reclaimed " : "Residents reclaimed ")+Name;
                return Name+(Owner>0 ? " held by company" : " held by residents");
            }
            // Warn on the first challenge, even just after capture, and again
            // if scoring resumed before the earlier claim fully receded.
            if (Owner!=0 && Scoring==0 && (previousClaim==0 || previous.Scoring!=0))
                return Name+(Owner>0 ? " / Company losing control" : " / Residents losing control");
            if (contestAt<0 || Scoring==0) return null;
            int duration=tick-contestAt;
            contestAt=-1;
            if (duration<Town.Seconds*Production.TicksPerSecond/2) return null;
            return (Owner>0 ? "Company held " : "Residents held ")+Name+" / scoring again";
        }

        internal void Advance(bool blue,bool red)
        {
            previousClaim=Claim;
            Abandoned=false;
            Contested=blue && red;
            Scoring=0;
            // Only the flag's own side can renew it. A brief challenge pauses
            // scoring without buying the absent defenders another grace period.
            if (Owner>0 ? blue : red) VacantSeconds=0;
            if (Contested) return;
            int side=blue ? 1 : red ? -1 : 0;
            if (side==0 || side==Owner)
            {
                // Allow a handover between squads, but no permanent income
                // from flags a single scout visited on its way across the map.
                Claim-=Claimant;
                if (Owner!=0 && side==0 && ++VacantSeconds>Grace)
                {
                    Abandoned=true;
                    Owner=0;
                    Claim=0;
                    VacantSeconds=0;
                    return;
                }
                Scoring=Owner;
                return;
            }
            Claim+=side;
            if (Mathf.Abs(Claim)<Seconds) return;
            Owner=Owner==0 ? side : 0;
            VacantSeconds=0;
            Claim=0; // first point comes after a full second of control
        }
    }

    public sealed partial class Skirmish
    {
        readonly Town[] towns=System.Array.Empty<Town>();
        public IReadOnlyList<Town> Towns => towns;
        public int CompanyScore { get; private set; }
        public int RivalScore { get; private set; }
        internal int OwnScore => Viewer>0 ? CompanyScore : RivalScore;
        internal int FoeScore => Viewer>0 ? RivalScore : CompanyScore;

        internal bool BusAt(Town town)
        {
            foreach (var vehicle in vehicles)
                if (vehicle.Team.Side==town.Owner && vehicle.BusDeployed && town.Contains(vehicle.Position)) return true;
            return false;
        }

        internal string RingBell(int index,bool requireBus=false,int side=1)
        {
            var force=Of(side);
            if (Winner!=0 || !force.FreeTowns || (uint)index>=towns.Length || !towns[index].CanRing)
                return "No volunteers available";
            var town=towns[index];
            bool keep=BusAt(town);
            // A delayed co-op order must never surrender a flag the player chose to keep.
            if (requireBus && !keep) return "Command bus has left the flag";
            town.CallVolunteers(keep);
            int count=DeliverySchedule.FirstRecruits;
            force.VolunteersDue+=count;
            string result=keep ? "held by the district office" : "released";
            Desk(side).LogAt(Ticks,$"{town.Name} {result} / {count} volunteers on the next delivery",position:town.Center);
            if (!keep) Desk(-side).LogAt(Ticks,town.Name+" neutralized",position:town.Center);
            return null;
        }

        void ScoreTowns()
        {
            foreach (var town in towns)
            {
                var previous=(town.Owner,town.Contested,town.Scoring);
                town.Sample(people);
                if (town.Scoring>0) ++CompanyScore;
                if (town.Scoring<0) ++RivalScore;
                string report=town.Report(Ticks,previous);
                if (report==null) continue;
                Headquarters.LogAt(Ticks,report,town.Contested || previous.Owner>0 && town.Scoring==0,town.Center);
                ResidentDesk.LogAt(Ticks,report,town.Contested || previous.Owner<0 && town.Scoring==0,town.Center);
            }
            // Both planners see the same score projection as the player.
            int winner=Town.Forecast(towns,Rules.TownTarget,CompanyScore,RivalScore).winner;
            resident.ForecastWinner=winner;
            if (companyAI!=null) companyAI.ForecastWinner=winner;
        }
    }
}
