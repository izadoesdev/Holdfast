using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal sealed partial class ConstructionKit
        {
            // Bolted through-trusses carry the deck without permanent piers.
            // Local X runs from the launching bank to the far bearing.
            internal Build TemporaryDeck(Transform parent,float length,float halfWidth)
            {
                ResetParts();
                void Box(int step,Tile tile,float x,float y,float z,float w,float h,float d) =>
                    Block(step,tile,x,y,z,w,h,d,101);

                float bay=length/6, rail=halfWidth-.09f;
                for (int i=0;i<6;i++)
                {
                    float x=(i-2.5f)*bay, left=x-bay*.5f, right=x+bay*.5f;
                    int step=2+16*i;
                    Box(step,Tile.Steel,left+.09f,-.38f,0,.18f,.21f,2*halfWidth);
                    Box(step+1,Tile.Alloy,x,-.37f,0,.14f,.18f,2*rail);
                    for (int s=-1;s<=1;s+=2)
                    {
                        float edge=s*rail, track=s*BridgeSpan.TrackOffset;
                        Box(step,Tile.Alloy,x,-.18f,edge,bay-.01f,.47f,.17f);
                        Box(step+1,Tile.Alloy,x,-.2f,track,bay,.18f,.23f);
                        Box(step+2,Tile.Steel,left+.06f,.56f,edge,.12f,1.13f,.14f);
                        Beam(step+3,Tile.Steel,new(left+.08f,.05f,edge-.034f),new(right-.07f,1.06f,edge-.034f),.09f,.054f,101);
                        Beam(step+3,Tile.Steel,new(left+.08f,1.06f,edge+.034f),new(right-.07f,.05f,edge+.034f),.09f,.054f,101);
                        Box(step+4,Tile.Alloy,x,1.11f,edge,bay-.013f,.12f,.15f);
                        Box(step+5,Tile.Steel,left+.12f,1.1f,edge,.24f,.17f,.17f);
                        Box(step+14,Tile.Pad,x,BridgeSpan.TrackLift*.5f,track,bay-.012f,BridgeSpan.TrackLift,BridgeSpan.TrackWidth);
                    }
                    for (int j=0;j<9;j++)
                        Box(step+6+j, (i+j)%4==0 ? Tile.Wood : Tile.Plank,x+(j-4)*bay/9,-.06f,0,
                            bay/9-.009f,.12f,2*rail-.16f);
                }
                for (int s=-1;s<=1;s+=2)
                {
                    float end=s*(length*.5f-.08f);
                    int seat=s<0 ? 0 : 97;
                    Box(seat,Tile.Log,end,-.56f,0,.41f,.38f,2*halfWidth);
                    for (int edge=-1;edge<=1;edge+=2)
                    {
                        float z=edge*rail;
                        if (s>0) Box(seat,Tile.Steel,end,.56f,z,.14f,1.13f,.14f);
                        Box(seat+1,Tile.Hazard,end,.66f,z,.17f,.65f,.18f);
                        Box(seat+2,Tile.Cream,end,1.19f,z,.17f,.085f,.18f);
                    }
                }
                return new Build(this,parent,null,true);
            }
        }

        readonly Dictionary<BridgeSpan,(ConstructionKit.Build deck,BridgeWork job)> temporaryDecks=new();
        float lastDeckTick;

        void DrawTemporary()
        {
            float tick=game.Ticks+tickFraction;
            float dt=(tick-lastDeckTick)*Skirmish.Step;
            lastDeckTick=tick;
            var spans=game.Map.Bridges;
            for (int i=0;i<spans.Count;i++)
            {
                var span=spans[i];
                var job=span.Open ? null : game.TemporaryAt(span,game.Viewer);
                if (span.Open ? !span.Temporary : job is not { Built:>0 })
                {
                    if (temporaryDecks.Count!=0 && temporaryDecks.Remove(span,out var old))
                    {
                        old.deck.Panels.enabled=false;
                        Object.Destroy(old.deck.Panels.gameObject);
                        Object.Destroy(old.deck.Mesh);
                    }
                    continue;
                }
                temporaryDecks.TryGetValue(span,out var prior);
                var deck=prior.deck;
                if (deck==null || job!=null && prior.job!=job)
                {
                    var a=span.A.World(span.Height(span.A));
                    var b=span.B.World(span.Height(span.B));
                    var run=job?.Reverse==true ? a-b : b-a;
                    var across=Vector3.Cross(run,Vector3.up);
                    deck??=kit.TemporaryDeck(root,run.magnitude,span.HalfWidth);
                    deck.Panels.transform.SetPositionAndRotation((a+b)*.5f,Quaternion.LookRotation(across,Vector3.Cross(across,run)));
                    deck.Show(job?.Progress ?? 1);
                    temporaryDecks[span]=(deck,job);
                }
                else if (span.Open && prior.job!=null)
                {
                    deck.Show(1);
                    temporaryDecks[span]=(deck,null);
                    if (prior.job.Built==prior.job.Required)
                    {
                        var end=prior.job.FarBank;
                        Foley?.ConstructionComplete(end.World(span.Height(end)),Works.TankTraps);
                    }
                }
                else if (job!=null && deck.Show(job.Progress,dt) is Vector3 landed)
                    effects.CourseDust(deck.Panels.transform.TransformPoint(landed),Works.TankTraps);
            }
        }

        void ClearTemporary()
        {
            foreach (var item in temporaryDecks.Values) Object.Destroy(item.deck.Mesh);
            temporaryDecks.Clear();
        }
    }
}
