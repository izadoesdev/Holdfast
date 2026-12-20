using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldEffects
    {
        void DrawSmokeThrows(Camera camera,Skirmish game,float tick,Vector3 right,Vector3 up,float pixel,FieldView field)
        {
            foreach (var (_,round) in game.SmokeThrows)
            {
                if (game.Ticks<round.Release || !GrenadePoint(round,tick,out var point) || !InView(camera,point)) continue;
                bool tracked=field.RevealEnemies || !field.AirFeed && round.Side==game.Viewer;
                if (!tracked && (field.AirFeed ? !game.AirSeesPoint(point) : !game.SeenBlast(point,game.Viewer))) continue;

                // A white band distinguishes smoke from the gold frag marker at command zoom.
                float size=Mathf.Clamp(pixel*32,1,6);
                float spin=Mathf.Min(tick-round.Tick,Grenade.Flight)*.63f;
                var u=(right*Mathf.Cos(spin)+up*Mathf.Sin(spin))*(.048f*size);
                var v=(up*Mathf.Cos(spin)-right*Mathf.Sin(spin))*(.095f*size);
                var band=new Color(.91f,.96f,1);
                if (tracked && tick<round.Tick+Grenade.Flight)
                {
                    GrenadePoint(round,tick-Mathf.Min(2,.55f*size),out var tail);
                    Streak(tail,point,smokeForward,.024f*size,Color.clear,band);
                }
                Quad(point-u-v,point+u-v,point+u+v,point-u+v,new Color(.04f,.05f,.04f),new Color(.24f,.28f,.22f));
                v*=.42f;
                Quad(point-u-v,point+u-v,point+u+v,point-u+v,band,band);

                // The first jet bends into the wind as the canister settles.
                float age=(tick-round.Tick-Grenade.Flight)*Skirmish.Step;
                if (age<=0) continue;
                var rise=(Vector3.up+Wind*.35f)*age;
                Vapour(point,right*.04f,point+rise,right*(.04f+age*.45f),
                    new Color(.7f,.71f,.68f,.8f),new Color(.76f,.76f,.74f,0));
            }
        }
    }
}
