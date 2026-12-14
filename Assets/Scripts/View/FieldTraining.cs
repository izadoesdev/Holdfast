using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Presentation only: trainees are not contacts, selectable groups or
        // contributors to visibility. Never inspect the other commander's queue.
        sealed class Training
        {
            public Transform Body;
            public Renderer[] Parts;
            public float[] FitAt;
            public (Transform body,Animation rig)[] Crew;
            public int Last=-1;

            public void Clear()
            {
                foreach (var actor in Crew) Remove(actor.body);
                if (Body) Remove(Body);

                static void Remove(Transform body)
                {
                    body.gameObject.SetActive(false);
                    Object.Destroy(body.gameObject);
                }
            }
        }

        readonly Dictionary<Production,Training> training=new();
        readonly List<Production> retired=new();

        void Train()
        {
            var queue=game.Company.Queue;
            foreach (var pair in training)
                if (!queue.Contains(pair.Key) || pair.Key.Source.Lost) retired.Add(pair.Key);
            foreach (var order in retired)
            {
                training[order].Clear();
                training.Remove(order);
            }
            retired.Clear();
            foreach (var order in queue)
            {
                if (order.Waiting || order.Source.Lost) continue;
                var stats=Profile.Roster[(int)order.Role];
                if (!training.TryGetValue(order,out var work))
                {
                    work=new Training { Crew=new (Transform,Animation)[stats.Human ? stats.Members : 1] };
                    training.Add(order,work);
                    string model=order.Role.ToString();
                    if (!stats.Human)
                    {
                        work.Body=Make(model,1,out work.Parts);
                        work.FitAt=new float[work.Parts.Length];
                        for (int i=0;i<work.Parts.Length;i++)
                        {
                            string name=work.Parts[i].name;
                            if (!EmptyChassisPart(name)) work.Parts[i].enabled=false;
                            work.FitAt[i]=name.Contains("_Wheel") || name.Contains("_Roll") ? .23f :
                                name.EndsWith("_Detail") ? .78f : name.Contains("_") ? .54f : 0;
                        }
                    }
                    for (int i=0;i<work.Crew.Length;i++)
                    {
                        var actor=Make(stats.Human ? model : "Engineer",1);
                        var rig=actor.GetComponentInChildren<Animation>();
                        work.Crew[i]=(actor,rig);
                        rig.playAutomatically=false;
                        rig.Stop();
                        rig.enabled=false;
                    }
                }
                if (work.Last==order.Left) continue;
                work.Last=order.Left;
                float elapsed=(order.DurationTicks-order.Left)*Skirmish.Step;
                var rotation=Quaternion.Euler(0,order.Source.Yaw,0);
                if (stats.Human)
                {
                    // The outer ranks leave each tent first so nobody walks
                    // through a stationary trainee to reach their mark.
                    for (int i=0;i<work.Crew.Length;i++)
                    {
                        var door=order.Door(i);
                        var mark=order.Start(i);
                        float distance=Vector2.Distance(door,mark);
                        float walked=Mathf.Clamp(elapsed*1.55f-(work.Crew.Length-1-i)*.72f,0,distance);
                        var actor=work.Crew[i];
                        actor.body.gameObject.SetActive(walked>0);
                        if (walked<=0) continue;
                        var point=Vector2.MoveTowards(door,mark,walked);
                        bool walking=walked<distance;
                        var facing=walking ? Quaternion.LookRotation((door-mark).World(0)) : rotation;
                        string take=walking ? "Walk" : order.Progress>.93f ? "Stand" :
                            (elapsed+i*.16f)%4<2 ? "Crouch" : i==0 ? "Signal" : "Stand";
                        Pose(actor,point,facing,take,elapsed+i*.13f);
                    }
                }
                else Assemble(order,work,rotation,elapsed);
            }
        }

        void Assemble(Production order,Training work,Quaternion rotation,float elapsed)
        {
            float progress=order.Progress;
            var door=order.Door(0);
            // Start a following chassis under the canopy, behind the vehicle
            // just released. Bring it to the lip for fitting, then roll clear.
            var bay=door-order.Front*Mathf.SmoothStep(3.4f,0,elapsed/4);
            var point=Vector2.Lerp(bay,order.Start(0),Mathf.SmoothStep(0,1,Mathf.InverseLerp(.86f,1,progress)));
            work.Body.SetPositionAndRotation(point.World(game.Map.Elevation(point)),rotation);
            for (int i=0;i<work.Parts.Length;i++) work.Parts[i].forceRenderingOff=progress<work.FitAt[i];
            var fitter=work.Crew[0];
            fitter.body.gameObject.SetActive(progress<.86f);
            if (progress<.86f)
            {
                var at=bay+Vector2.Perpendicular(order.Front)*2.2f+order.Front*(progress<.48f ? .65f : 2);
                Pose(fitter,at,rotation*Quaternion.Euler(0,90,0),progress<.48f ? "Work" : "Build",elapsed);
            }
        }

        void Pose((Transform body,Animation rig) actor,Vector2 point,Quaternion facing,string take,float seconds)
        {
            actor.body.SetPositionAndRotation(point.World(game.Map.Elevation(point)),facing);
            var state=actor.rig[take] ?? actor.rig["Stand"];
            state.enabled=true;
            state.weight=1;
            state.time=Mathf.Repeat(seconds,state.length);
            actor.rig.Sample();
            state.enabled=false;
        }
    }
}
