using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal enum BridgePart { Banks, Stakes, Girder, Joint, Split, Wreck, Charge }
        sealed class CrossingView
        {
            internal MeshRenderer Banks,Near,Far,Joint,Split,Wreck,Charge;
            internal (bool open,bool temporary,bool split,int fellAt,bool wired) State;
            internal bool Landed;
        }
        CrossingView[] crossings;

        MeshRenderer BridgePiece(BridgePart part,Vector3 at,Quaternion rotation)
        {
            if (!districtMeshes.TryGetValue((null,(int)part),out var mesh))
            {
                mesh=kit.BridgeMesh(part);
                districtMeshes.Add((null,(int)part),mesh);
            }
            var piece=AttachMesh(root,mesh,kit.Paint);
            piece.SetShaderUserValue(Scenery);
            piece.transform.SetPositionAndRotation(at,rotation);
            return piece;
        }

        void DrawBridge()
        {
            if (game.Map.Bridges.Count==0) return;
            crossings??=new CrossingView[game.Map.Bridges.Count];
            foreach (var span in game.Map.Bridges)
            {
                var view=crossings[span.Id];
                bool wired=span.Fuse>0 && (span.ArmedBy==game.Viewer || ShowsBlast(span.Charge));
                bool split=span.Open && !span.Temporary && span.Strength<=70;
                var state=(span.Open,span.Temporary,split,span.FellAt,wired);
                // Bearings are fixed. A visible charge can move, and the splice must finish falling.
                if (view!=null && !wired && view.State==state && (!span.Ruined || view.Landed)) continue;
                var a=span.A.World(span.Height(span.A));
                var b=span.B.World(span.Height(span.B));
                var center=(a+b)*.5f;
                var forward=Quaternion.LookRotation(b-a);
                bool road=span.Road;
                if (view==null)
                {
                    view=crossings[span.Id]=new CrossingView();
                    view.Banks=BridgePiece(road ? BridgePart.Banks : BridgePart.Stakes,center,forward);
                    if (road)
                    {
                        view.Near=BridgePiece(BridgePart.Girder,a,forward);
                        view.Far=BridgePiece(BridgePart.Girder,b,Quaternion.LookRotation(a-b));
                        view.Joint=BridgePiece(BridgePart.Joint,center,forward);
                    }
                }
                if (view.State.fellAt!=span.FellAt) view.Landed=false;
                view.State=state;
                Toggle(view.Banks,road || !span.Open);
                if (wired)
                {
                    view.Charge??=BridgePiece(BridgePart.Charge,span.Charge,forward);
                    view.Charge.transform.position=span.Charge-Vector3.up*.1f;
                }
                Toggle(view.Charge,wired);
                Toggle(view.Near,!span.Temporary);
                Toggle(view.Far,!span.Temporary);
                if (split && !view.Split) view.Split=BridgePiece(BridgePart.Split,center,forward);
                Toggle(view.Split,split);
                Toggle(view.Joint,span.Open && !span.Temporary && !split);
                Toggle(view.Wreck,span.Ruined);
                if (!span.Ruined) { view.Landed=false; continue; }
                if (view.Landed) continue;

                // The splice falls free. Each girder hangs on its own bearing until
                // its torn end reaches the bottom, then kicks up the channel dust.
                float seconds=(game.Ticks+tickFraction-span.FellAt)*Skirmish.Step;
                float depth=center.y-game.Map.Bed(span.Center)-.26f;
                float fall=Mathf.Min(depth,.5f*Shell.Gravity*seconds*seconds);
                if (!view.Wreck) view.Wreck=BridgePiece(BridgePart.Wreck,center,forward);
                view.Wreck.transform.SetPositionAndRotation(center-Vector3.up*fall,
                    forward*Quaternion.Euler(0,fall*4,fall*2));
                if (!span.Temporary)
                {
                    Tilt(view.Near,forward,seconds);
                    Tilt(view.Far,Quaternion.LookRotation(a-b),Mathf.Max(0,seconds-.1f));
                }
                if (fall<depth || seconds<.1f+Mathf.Sqrt(2*depth/Shell.Gravity)) continue;
                view.Landed=true;
                if (seconds>1.5f || !ShowsBlast(center+Vector3.up)) continue;
                var point=center-Vector3.up*depth;
                effects.SiteCommit(point,3.6f);
                Foley?.Offer(FoleyTone.Timber,point,1.5f,.7f);

                void Tilt(Renderer half,Quaternion bearing,float age)
                {
                    float drop=Mathf.Min(depth-.35f,.5f*Shell.Gravity*age*age);
                    float pitch=Mathf.Asin(drop/7.5f)*Mathf.Rad2Deg;
                    half.transform.rotation=bearing*Quaternion.Euler(pitch,0,drop*1.4f);
                }
            }
        }

        internal sealed partial class ConstructionKit
        {
            internal Mesh BridgeMesh(BridgePart part)
            {
                ResetParts();
                const float half=BridgeSpan.Width*.5f;
                if (part is BridgePart.Banks or BridgePart.Stakes)
                {
                    for (int end=-1;end<=1;end+=2)
                    {
                        if (part==BridgePart.Banks)
                        {
                            Block(0,Tile.Concrete,0,-1.58f,7.1f*end,7.1f,2.65f,1.25f);
                            Block(0,Tile.Pad,0,-.37f,7.65f*end,7.35f,.25f,1.85f);
                        }
                        for (int side=-1;side<=1;side+=2)
                        {
                            float x=side*3.62f,z=end*8.8f;
                            if (part==BridgePart.Banks)
                            {
                                Block(0,Tile.Concrete,x,-.51f,z,.43f,1.62f,2.7f);
                                Block(0,Tile.Hazard,x,.48f,z+end,.5f,.96f,.26f);
                            }
                            Block(0,Tile.Log,x,.12f,z+end*.7f,.16f,1.54f,.16f);
                            Block(0,Tile.Cream,x,.63f,z+end*.7f,.18f,.36f,.18f);
                            Block(0,Tile.Red,x,.65f,z+end*.7f,.19f,.14f,.19f);
                        }
                    }
                }
                else if (part is BridgePart.Girder or BridgePart.Joint or BridgePart.Split)
                {
                    bool joint=part!=BridgePart.Girder, split=part==BridgePart.Split;
                    float start=joint ? -1.5f : 0,length=joint ? 3 : 7.5f,mid=start+length*.5f;
                    int boards=joint ? 10 : 25;
                    for (int i=0;i<boards;i++)
                        Block(0,split && i is >=3 and <=6 ? Tile.Log : i%7==3 ? Tile.Wood : Tile.Plank,0,-.095f,start+(i+.5f)*.3f,
                            BridgeSpan.Width,.19f,.292f);
                    for (int side=-1;side<=1;side+=2)
                    {
                        float track=side*BridgeSpan.TrackOffset,x=side*(half-.13f);
                        Block(0,Tile.Wood,track,BridgeSpan.TrackLift*.5f,mid,
                            BridgeSpan.TrackWidth,BridgeSpan.TrackLift,length-.018f);
                        Block(0,Tile.Alloy,track,-.39f,mid,.28f,.4f,length);
                        Block(0,Tile.Steel,x,-.24f,mid,.35f,.36f,length);
                        Block(0,Tile.Alloy,x,.1f,mid,.24f,.2f,length);
                        if (split && side==1)
                        {
                            Beam(0,Tile.Steel,new Vector3(x,1.12f,start),new Vector3(x+.42f,.4f,.4f),.16f,.15f);
                            continue;
                        }
                        Block(0,Tile.Steel,x,1.12f,mid,.16f,.15f,length);
                        for (int i=0;i<boards/5;i++)
                        {
                            float z=start+1.5f*i;
                            Block(0,Tile.Steel,x,.58f,z+.06f,.16f,1.08f,.12f);
                            Block(0,Tile.Alloy,x,.18f,z+.06f,.27f,.3f,.29f);
                            Block(0,Tile.Steel,track,.045f,z+.12f,.075f,.1f,.075f);
                            float rise=(i&1)==0 ? 1.07f : .17f;
                            Beam(0,Tile.Alloy,new Vector3(x,rise,z+.06f),new Vector3(x,1.24f-rise,z+1.5f),.095f,.09f);
                        }
                    }
                }
                else if (part==BridgePart.Wreck)
                {
                    for (int i=0;i<15;i++)
                    {
                        float x=i%3-1,z=(i*7%17-8)*.18f;
                        Block(0,i%4==0 ? Tile.Alloy : Tile.Log,new Vector3(x,.08f*(i%4),z),
                            new Vector3(1.9f+.48f*(i%5),.19f,.26f),
                            Quaternion.Euler(i*39,i*71%51-25,i*19%17-8),Clad);
                    }
                }
                else
                {
                    Block(0,Tile.Canvas,0,.12f,0,.65f,.24f,.44f);
                    for (int side=-1;side<=1;side+=2)
                        Block(0,Tile.Web,.2f*side,.13f,0,.08f,.26f,.47f);
                    Block(0,Tile.Red,0,.285f,0,.19f,.095f,.16f);
                }
                return EndDistrict("Bridge "+part);
            }
        }
    }
}
