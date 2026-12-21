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
                if (SpanIn(chart,MapPoint(line.A.At),MapPoint(line.B.At),out var a,out var b))
                    Trace(a,b,radioBlue,ExpandedMap ? 2 : 1);
            }
        }
    }

    public sealed partial class FieldView
    {
        readonly List<(Skirmish.PhoneLine line,Mesh mesh,MeshRenderer body,int cuts,int bridges)> phoneWires=new();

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
            int i=0;
            foreach (var line in game.Own.Phones)
            {
                if (!line.Live(game.Viewer)) continue;
                if (i==phoneWires.Count) phoneWires.Add(default);
                var (old,mesh,body,cuts,bridges)=phoneWires[i];
                bool unchanged=line==old && bridges==map.BridgeRevision;
                if (unchanged && cuts==map.Cuts.Count) { ++i; continue; }
                var a=line.Start;
                var b=line.End;
                if (!unchanged || !FieldMarks.RingGroundUnchanged(map,cuts,(a+b)*.5f,Vector2.Distance(a,b)*.5f,1))
                {
                    mesh=kit.Telephone(map,a,b,mesh);
                    if (!body)
                    {
                        body=AttachMesh(root,mesh,Team(kit.Paint,1));
                        body.SetShaderUserValue(Scenery);
                    }
                    else body.sharedMaterial=Team(kit.Paint,1);
                }
                phoneWires[i++]=(line,mesh,body,map.Cuts.Count,map.BridgeRevision);
            }
            ClearPhone(i);
        }

        internal sealed partial class ConstructionKit
        {
            internal Mesh Telephone(Battlefield map,Vector2 a,Vector2 b,Mesh mesh)
            {
                const Tile rubber=(Tile)11; // Coal swatch on the VehicleWorks atlas.
                ResetParts();
                var along=(b-a).normalized;
                var across=Vector2.Perpendicular(along);
                Terminal(a,along);
                Terminal(b,-along);
                float span=Vector2.Distance(a,b);
                int steps=Mathf.CeilToInt(span*2);
                var previous=Ground(a);
                for (int i=1;i<=steps;i++)
                {
                    float t=i/(float)steps;
                    float slack=.09f*Mathf.Sin(t*Mathf.PI)*Mathf.Sin(t*span*1.3f);
                    var point=Ground(Vector2.Lerp(a,b,t)+across*slack);
                    Beam(0,rubber,previous,point,.027f,.034f);
                    previous=point;
                }
                return EndDistrict("Field telephone",mesh);

                Vector3 Ground(Vector2 p) => p.World((map.DeckAt(p) is {} deck ? deck.BoardHeight(p) :
                    map.DugHeight(p)+map.BoardLift(p))+.022f);

                // The line rises off the boards to a handset strapped to a timber stake.
                void Terminal(Vector2 at,Vector2 direction)
                {
                    var foot=Ground(at);
                    var face=direction.World(0);
                    var right=Vector3.Cross(Vector3.up,face);
                    var turn=Quaternion.LookRotation(face);
                    void Part(Tile tile,float y,float z,float w,float h,float d) =>
                        Block(0,tile,foot+Vector3.up*y+face*z,new Vector3(w,h,d),turn,Clad);
                    Part(Tile.Wood,.43f,0,.105f,1.24f,.1f);
                    Part(Tile.Team,.96f,0,.112f,.08f,.11f);
                    Part(Tile.Canvas,.68f,.13f,.34f,.23f,.18f);
                    Part(Tile.Web,.65f,.09f,.35f,.04f,.29f);
                    Part(Tile.Alloy,.8f,.13f,.35f,.03f,.19f);
                    Part(rubber,.884f,.14f,.29f,.038f,.048f);
                    for (int side=-1;side<=1;side+=2)
                    {
                        var grip=foot+right*(side*.13f)+face*.14f;
                        Beam(0,rubber,grip+Vector3.up*.817f,grip+Vector3.up*.9f,.078f,.078f);
                    }
                    Beam(0,rubber,foot+face*.13f+Vector3.up*.58f,foot+face*.075f+Vector3.up*.11f,.023f,.023f);
                    Beam(0,rubber,foot+face*.075f+Vector3.up*.11f,foot,.023f,.023f);
                }
            }
        }
    }
}
