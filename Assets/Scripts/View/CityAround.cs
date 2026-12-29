using System.IO;
using UnityEngine;

namespace Siltline
{
    // The real houses of the city past the edge of the battlefield, for the picture alone. Art/city_around.py writes them down.
    // Nobody can go there, nothing stops a shot there, and no rule knows of them. Those along the edge are planned like the
    // ones inside and have their yard walls. Of the others the survey keeps outline and storeys, which is all a lens can see.
    internal sealed class CityAround
    {
        internal readonly int First; // The number of the first one, after all those of the battlefield.
        internal readonly int Near;
        internal readonly HouseSurvey[] Houses;
        internal readonly YardSurvey[] Yards;
        readonly Vale plans;
        readonly Landscape.Country land;

        static readonly string[] kinds={ "home","shop","hall","mosque" };

        internal static CityAround Of(Battlefield map,in Landscape.Country land,int first)
        {
            var survey=Resources.Load<TextAsset>(Vale.SurveyPath(map.Layout.Id)+"Around");
            return survey ? new(new BinaryReader(new MemoryStream(survey.bytes)),land,first) : null;
        }

        CityAround(BinaryReader survey,in Landscape.Country land,int first)
        {
            (First,this.land)=(first,land);
            Houses=new HouseSurvey[survey.ReadInt32()];
            Near=survey.ReadInt32();
            Yards=new YardSurvey[survey.ReadInt32()];
            for (int i=0;i<Houses.Length;i++)
            {
                int floors=survey.ReadByte(), door=survey.ReadByte();
                Houses[i]=new HouseSurvey { floors=floors&15,kind=kinds[floors>>4],door=door,ring=Line(survey) };
            }
            for (int i=0;i<Yards.Length;i++)
            {
                float gate=survey.ReadInt32()*.01f;
                Yards[i]=new YardSurvey { gate=gate,house=survey.ReadInt32(),path=Line(survey) };
            }
            YardSurvey.Plot(Yards,Houses);
            plans=new Vale { houses=Houses[..Near],yards=Yards };
            plans.PlotHouses();
        }

        static float[] Line(BinaryReader survey)
        {
            var line=new float[2*survey.ReadByte()];
            int x=survey.ReadInt32(), y=survey.ReadInt32();
            for (int i=0;i<line.Length;i+=2)
            {
                if (i>0) (x,y)=(x+survey.ReadInt16(),y+survey.ReadInt16());
                (line[i],line[i+1])=(x*.01f,y*.01f);
            }
            return line;
        }

        internal Vector2 Middle(int i)
        {
            var ring=Houses[i].ring;
            var sum=Vector2.zero;
            for (int k=0;k<ring.Length;k+=2) sum+=new Vector2(ring[k],ring[k+1]);
            return sum/(ring.Length/2);
        }

        internal float Ground(Vector2 at) => land.Height(at);

        // One of those along the edge. Its stairs stand in the first place that has room: nobody will climb them.
        internal HousePlan Plan(int i) => new(plans.houses[i],i,at => plans.Vacant(at,i),0);
    }
}
