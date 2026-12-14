using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Public flags, not sightings. A flag never exposes headcounts or who is
    // standing guard. Positive is the company, negative the resident force.
    public sealed class Town
    {
        public const int Radius=20, Seconds=15, Target=1200;
        public static readonly string Objective=$"Hold towns to score {Target} points.";

        // Village streets and commons in Art/ground.py, west to east. Both
        // districts use this watershed; resolve against the loaded street grid.
        internal static readonly (string name,Vector2 point)[] District =
        {
            ("Bellmarket",new Vector2(158,104)),
            ("Ferry",new Vector2(118,270)),
            ("Highridge",new Vector2(210,230)),
            ("Eastcourt",new Vector2(288,123)),
            ("Junction",new Vector2(354,225))
        };

        public readonly string Name;
        public readonly Vector2 Center;
        public int Owner { get; private set; }
        public bool Contested { get; private set; }
        public int Claim { get; private set; } // signed seconds of the current phase
        public float Progress => Mathf.Abs(Claim)/(float)Seconds;
        public int Scoring { get; private set; }

        internal Town(Battlefield map,int index)
        {
            var place=District[index];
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
                    p.Duty==Duty.Evacuated || p.Recovered || (p.Position-Center).sqrMagnitude>Radius*Radius) continue;
                if (p.Team.Side>0) blue=true; else red=true;
                if (blue && red) break;
            }
            Advance(blue,red);
        }

        internal void Advance(bool blue,bool red)
        {
            Contested=blue && red;
            Scoring=0;
            if (Contested) return;
            int side=blue ? 1 : red ? -1 : 0;
            if (side==0 || side==Owner)
            {
                // Abandoned attempts decay. An established flag stays up.
                Claim-=System.Math.Sign(Claim);
                Scoring=Owner;
                return;
            }
            Claim+=side;
            if (Mathf.Abs(Claim)<Seconds) return;
            Owner=Owner==0 ? side : 0;
            Claim=0; // first point comes after a full second of control
        }
    }

    public sealed partial class Skirmish
    {
        readonly Town[] towns=System.Array.Empty<Town>();
        public IReadOnlyList<Town> Towns => towns;
        public int CompanyScore { get; private set; }
        public int RivalScore { get; private set; }

        void ScoreTowns()
        {
            foreach (var town in towns)
            {
                int previous=town.Owner;
                bool contested=town.Contested;
                town.Sample(people);
                if (town.Scoring>0) ++CompanyScore;
                if (town.Scoring<0) ++RivalScore;
                if (town.Owner==previous && (contested || !town.Contested)) continue;
                string report=town.Name+(town.Contested ? " contested" : town.Owner==0 ? " neutralized" :
                    town.Owner>0 ? " held by company" : " held by residents");
                Headquarters.LogAt(Ticks,report,town.Contested || previous>0);
                ResidentDesk.LogAt(Ticks,report,town.Contested || previous<0);
            }
        }
    }
}
