using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        void HudPhone()
        {
            foreach (var line in Game.Own.Phones)
            {
                if (!line.Live(Game.Viewer)) continue;
                if (SpanIn(chart,MapPoint(line.A.At),MapPoint(Vector2.Lerp(line.A.At,line.B.At,line.Share)),out var a,out var b))
                    Trace(a,b,radioBlue,ExpandedMap ? 2 : 1);
            }
        }
    }

    public sealed partial class FieldView
    {
        readonly List<(Skirmish.PhoneLine line,Mesh mesh,MeshRenderer body,int cuts,CraterBed survey,int holes,int bridges)> phoneWires=new();

        void ClearPhone(int keep=0)
        {
            while (phoneWires.Count>keep)
            {
                var wire=phoneWires[^1];
                if (wire.body)
                {
                    wire.body.enabled=false;
                    Object.Destroy(wire.body.gameObject);
                }
                Object.Destroy(wire.mesh);
                phoneWires.RemoveAt(phoneWires.Count-1);
            }
        }

        void DrawPhone()
        {
            if (game.Own.Phones.Count==0 && phoneWires.Count==0) return;
            var map=game.Map;
            var survey=map.ViewedCraters;
            int holes=survey?.Holes.Count ?? 0;
            int i=0;
            foreach (var line in game.Own.Phones)
            {
                if (!line.Ready || !line.Live(game.Viewer)) continue;
                if (i==phoneWires.Count) phoneWires.Add(default);
                var (old,mesh,body,cuts,bed,seen,bridges)=phoneWires[i];
                bool unchanged=line==old && bed==survey && bridges==map.BridgeRevision;
                if (unchanged && cuts==map.Cuts.Count && seen==holes) { ++i; continue; }
                var a=line.Start;
                var b=line.End;
                if (!unchanged || !FieldMarks.RingGroundUnchanged(map,cuts,(a+b)*.5f,Vector2.Distance(a,b)*.5f,1) ||
                    HoleAlong(a,b,seen))
                {
                    mesh=Telephone(kit,map,a,b,mesh);
                    if (!body)
                    {
                        body=AttachMesh(root,mesh,WorksPaint);
                        body.SetShaderUserValue(Scenery|Long);
                    }
                }
                phoneWires[i++]=(line,mesh,body,map.Cuts.Count,survey,holes,map.BridgeRevision);
            }
            ClearPhone(i);

            bool HoleAlong(Vector2 a,Vector2 b,int first)
            {
                for (int n=first;n<holes;n++)
                {
                    var hole=survey.Holes[n];
                    if (Battlefield.DistanceToLine(hole.At,a,b)<=hole.Radius+1) return true;
                }
                return false;
            }
        }

        const float PhoneWidth=2*.088f*.0254f; // WD-1/TT, two insulated conductors, .088 inch each.
        const Tile PhoneRubber=(Tile)11; // Coal swatch on the VehicleWorks atlas.

        internal static Mesh Telephone(Blockwork kit,Battlefield map,Vector2 a,Vector2 b,Mesh mesh)
        {
            kit.Start();
            var along=(b-a).normalized;
            var across=Vector2.Perpendicular(along);
            Terminal(a,along);
            Terminal(b,-along);
            float span=Vector2.Distance(a,b);
            int steps=Mathf.CeilToInt(span*2);
            var previous=Ground(a);
            for (int i=1;i<=steps;i++)
            {
                var bend=Lay((i-.5f)/steps);
                var point=Lay(i/(float)steps);
                // The lip of a trench or shell hole turns within half a metre.
                if (Mathf.Abs(bend.y-(previous.y+point.y)*.5f)>.01f)
                {
                    kit.Beam(0,PhoneRubber,previous,bend,PhoneWidth,PhoneWidth);
                    previous=bend;
                }
                kit.Beam(0,PhoneRubber,previous,point,PhoneWidth,PhoneWidth);
                previous=point;
            }
            return Bake(kit,"Field telephone",mesh);

            Vector3 Lay(float t) => Ground(Vector2.Lerp(a,b,t)+
                across*(.09f*Mathf.Sin(t*Mathf.PI)*Mathf.Sin(t*span*1.3f)));

            Vector3 Ground(Vector2 p) => p.World((map.DeckAt(p) is {} deck ? deck.BoardHeight(p) :
                map.DugHeight(p,true)+map.BoardLift(p))+.022f);

            // The line rises off the boards to a handset strapped to a timber stake.
            void Terminal(Vector2 at,Vector2 direction)
            {
                var foot=Ground(at);
                var face=direction.World(0);
                var right=Vector3.Cross(Vector3.up,face);
                var turn=Quaternion.LookRotation(face);
                void Part(Tile tile,float y,float z,float w,float h,float d) =>
                    kit.Block(0,tile,foot+Vector3.up*y+face*z,new Vector3(w,h,d),turn);
                Part(Tile.Wood,.43f,0,.105f,1.24f,.1f);
                Part(Tile.Canvas,.68f,.13f,.34f,.23f,.18f);
                Part(Tile.Web,.65f,.09f,.35f,.04f,.29f);
                Part(Tile.Alloy,.8f,.13f,.35f,.03f,.19f);
                Part(PhoneRubber,.884f,.14f,.29f,.038f,.048f);
                for (int side=-1;side<=1;side+=2)
                {
                    var grip=foot+right*(side*.13f)+face*.14f;
                    kit.Beam(0,PhoneRubber,grip+Vector3.up*.817f,grip+Vector3.up*.9f,.078f,.078f);
                }
                kit.Beam(0,PhoneRubber,foot+face*.13f+Vector3.up*.58f,foot+face*.075f+Vector3.up*.11f,PhoneWidth,PhoneWidth);
                kit.Beam(0,PhoneRubber,foot+face*.075f+Vector3.up*.11f,foot,PhoneWidth,PhoneWidth);
            }
        }
    }
}
