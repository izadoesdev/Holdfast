using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Loose powder brushes off, ground-in earth stays. Water darkens both
        // and leaves a separate clay stain as the sheen dries away.
        internal struct Coating
        {
            internal float Dust, Dirt, Mud, Damp, Rain;

            // Only cross into the renderer at a visible change of grade.
            // Bits 20..24 remain the panel exposure, even for rain alone.
            internal int Grade => Band(Dust) | Band(Dirt)<<5 | Band(Mud)<<10 | Band(Damp)<<15 | Band(Rain)<<25;
            static int Band(float amount) => (int)(amount*31+.5f);

            // Glazing reads the five grades and the panel's exposure from
            // Unity's per-renderer value, shared by the near and far skins.
            internal uint Layers(float exposure)
            {
                int grade=Grade;
                return grade==0 ? 0u : (uint)(grade | Band(exposure)<<20);
            }

            static float Add(float old,float dose,float limit=1) =>
                old+Mathf.Max(0,limit-old)*dose/(1+dose);

            internal bool Sample(Battlefield map,Vector2 at,float seconds,bool contact,
                float metres,float pressure,bool digging,(FieldEffects source,float phase) weather)
            {
                var shower=contact && weather.source!=null ? weather.source.ContactWeather(at,weather.phase) : Color.clear;
                return Deposit(map,at,seconds,contact,metres,pressure,digging,shower);
            }

            internal bool Deposit(Battlefield map,Vector2 at,float seconds,bool contact,
                float metres,float pressure,bool digging,Color shower)
            {
                int before=Grade;
                // Rain reaches a stationary coat or a bridge deck without
                // lifting any soil. The film drains separately from wet clay.
                float rinse=seconds*shower.r;
                Rain=Add(Mathf.Max(0,Rain-.038f*(seconds-rinse)),.34f*rinse);
                Damp=Mathf.Max(0,Damp-seconds*.019f);
                Dust=Mathf.Max(0,Dust-seconds*.0008f)/(1+.09f*rinse);
                if (contact && !map.Bridge(at))
                {
                    float cut=map.CutWeight(at);
                    // Duckboards keep feet clear of the soil, but not the
                    // person or bucket lifting spoil from the cut itself.
                    if (cut<=1.09f || digging)
                    {
                        float bank=Mathf.Clamp01((2.08f-map.Shore(at))*.83f);
                        bool road=map.OnRoad(at) && cut<.13f;
                        // Wet gravel transfers less clay than open soil.
                        float wet=Mathf.Max(bank,shower.g*(road ? .06f : .24f));
                        float rub=pressure*seconds;
                        float lift=digging ? seconds : 0;
                        float water=wet*(.65f*metres+.74f*rub)+.072f*seconds*bank+.043f*lift;
                        Damp=Add(Damp,water);
                        float loose=Mathf.Clamp01(cut*1.35f);
                        float earth=metres*(road ? .001f : .006f+.016f*loose)+.12f*rub+.21f*lift;
                        Dirt=Add(Dirt,earth,digging ? 1 : .58f+.31f*pressure);
                        Mud=Add(Mud,wet*(.29f*metres+.38f*rub)+Damp*earth+.048f*lift);
                        float powder=(metres*(road ? .025f : .006f)+.054f*lift)*FieldEffects.LooseDust(shower);
                        Dust=Add(Dust,powder*(1-Damp))/(1+water+.14f*lift);
                    }
                }
                return Grade!=before;
            }

            internal static Coating Across(in Coating a,in Coating b) => new Coating {
                Dust=(a.Dust+b.Dust)*.5f, Dirt=(a.Dirt+b.Dirt)*.5f,
                Mud=(a.Mud+b.Mud)*.5f, Damp=(a.Damp+b.Damp)*.5f, Rain=(a.Rain+b.Rain)*.5f
            };

            // The transparent material has no swatch lookup. Approximate the
            // whole panel there, and keep the same gloss during infrared.
            internal Color Finish(bool tread,float strength,out float smoothness)
            {
                var tint=Color.Lerp(Color.white,tread ? new Color(1.46f,1.25f,1.04f) :
                    new Color(1.1f,1.035f,.9f),Dust);
                tint=Color.Lerp(tint,tread ? new Color(1.23f,1.03f,.82f) : new Color(.84f,.76f,.65f),Dirt);
                tint=Color.Lerp(tint,tread ? new Color(1.3f,.94f,.68f) : new Color(.78f,.65f,.52f),Mud);
                float wet=Mathf.Max(Damp,Rain*(tread ? .32f : .8f));
                tint*=1-.24f*wet;
                tint.a=1;
                smoothness=.2f+strength*(.32f*wet-.075f*Dust-.038f*Dirt);
                return Color.Lerp(Color.white,tint,strength);
            }
        }

        // Owned by the view, never by a pose, clip or LOD. For a person the
        // first coating covers both skins; a vehicle samples both tyre paths.
        internal struct FieldWear
        {
            internal Coating First, Second, Bucket;
            internal bool Bound, Dirty;
            internal int Key;
            internal Role Model;
            internal float BoomSide;
            int sampled, seen, wreck;
            Vector2 anchor, facing;
            float pickup;

            internal void Observe(Battlefield map,int key,Role role,in Motion pose,int tick,int pass,
                float track=0,(FieldEffects source,float phase) weather=default)
            {
                var profile=Profile.Roster[(int)role];
                bool human=profile.Human;
                int loss=!human && pose.Dead ? Mathf.Max(0,pose.DamageTick)+1 : 0;
                if (!Bound || Key!=key || Model!=role || tick<sampled || wreck!=0 && wreck!=loss)
                {
                    bool repaint=Bound || Dirty;
                    this=new FieldWear {
                        Bound=true, Dirty=repaint, Key=key, Model=role, sampled=tick, seen=pass, wreck=loss,
                        anchor=pose.Position, facing=pose.Facing, BoomSide=this.BoomSide,
                        pickup=.78f+.44f*SampleKey(key,0x957819bdu,0x4fbf322du)
                    };
                    return;
                }
                wreck=loss;
                bool gap=seen!=pass-1;
                seen=pass;
                // Stagger five samples per simulated second. A pause contributes
                // nothing; across a break in direct sight only drying is known.
                if (loss!=0 || !gap && (tick+key)/4==(sampled+key)/4) return;
                float elapsed=(tick-sampled)*Skirmish.Step;
                var moved=pose.Position-anchor;
                sampled=tick;
                anchor=pose.Position;
                float reach=(elapsed+Skirmish.Step)*(human ? 7 : 12);
                bool observed=!gap && elapsed<=.5f && moved.sqrMagnitude<=reach*reach;
                bool ground=observed && !pose.Indoors && !pose.Shouldered;
                if (human)
                {
                    // Terraces and open upper floors can catch rain without
                    // transferring any of the soil below the building.
                    if (observed && pose.Indoors && weather.source!=null &&
                        pose.Storey>=FieldEffects.RainCover(map.Structures[pose.Building]))
                    {
                        Dirty|=First.Deposit(map,anchor,elapsed,false,0,0,false,weather.source.WeatherAt(anchor,weather.phase));
                        return;
                    }
                    bool fallen=pose.Diving || pose.BeingDragged || pose.Health is Condition.Unable or Condition.Dead;
                    bool still=pose.Speed<.22f;
                    bool work=still && !fallen && pose.Pose==Duty.Working;
                    bool dig=work && WorkTake(role,pose,MotionPhase(key))=="Dig";
                    bool knee=still && (pose.Stance==Stance.Crouch || pose.Health==Condition.Exhausted ||
                        pose.Pose is Duty.Resting or Duty.Recovering or Duty.Assisting or Duty.SeekingShelter);
                    bool down=fallen || pose.Stance==Stance.Prone;
                    float load=work ? .58f : down ? (still ? .44f : .88f) : knee ? .22f : 0;
                    Dirty|=First.Sample(map,anchor,elapsed,ground,moved.magnitude*pickup,load*pickup,dig,weather);
                    return;
                }

                // Direct sight can precede the first camera visit and rig binding.
                if (track==0)
                {
                    track=AxleLayout.For(profile).HalfTrack;
                    if (track==0) track=VehicleRig.BeltGauge(profile.Model);
                }
                var side=Vector2.Perpendicular(pose.Facing)*track;
                var turn=Vector2.Perpendicular(pose.Facing-facing)*track;
                facing=pose.Facing;
                Dirty|=First.Sample(map,anchor-side,elapsed,ground,(moved-turn).magnitude*pickup,0,false,weather);
                Dirty|=Second.Sample(map,anchor+side,elapsed,ground,(moved+turn).magnitude*pickup,0,false,weather);
                if (role==Role.Mole)
                {
                    bool working=ground && pose.Pose==Duty.Working;
                    var cut=pose.BucketOffset.GetValueOrDefault();
                    if (working && !pose.BucketOffset.HasValue)
                    {
                        // Use the middle of the pad pickup stroke, independent
                        // of whether a camera is animating the bucket.
                        var rake=VehicleRig.PadRake(BoomSide,.5f,0);
                        cut=Vector2.Perpendicular(facing)*rake.x-facing*rake.z;
                    }
                    if (working) Dirty|=Bucket.Sample(map,anchor+cut,elapsed,true,0,1,true,weather);
                    else
                    {
                        var shower=ground && weather.source!=null ? weather.source.ContactWeather(anchor,weather.phase) : Color.clear;
                        Dirty|=Bucket.Deposit(map,anchor,elapsed,false,0,0,false,shower);
                    }
                }
            }
        }

        int wearPass;
        (FieldEffects source,float phase) wearWeather;
        // Directly visible, but not yet in the camera: no need to instantiate
        // a rig. Move its history to the normal sighting on first draw. Bound
        // the cache even if the camera never visits a succession of contacts.
        const int PendingCoats=256;
        readonly Dictionary<int,FieldWear> unriggedWear=new(PendingCoats);
        readonly Queue<int> firstSight=new(PendingCoats);
        readonly FieldWear[] deliveryWear=new FieldWear[4], rivalDeliveryWear=new FieldWear[4];

        void ContactWear(Figure f,in VisibleEnemy enemy)
        {
            if (f==null)
            {
                var layout=Chassis(enemy.Stats.ModelFor(game.Foe.Faction));
                if (!unriggedWear.TryGetValue(enemy.Key,out var outside))
                {
                    if (firstSight.Count==PendingCoats) unriggedWear.Remove(firstSight.Dequeue());
                    firstSight.Enqueue(enemy.Key);
                    outside.BoomSide=layout.BoomSide;
                }
                outside.Observe(game.Map,enemy.Key,enemy.Stats.Family,enemy.Motion,game.Ticks,wearPass,layout.WheelTrack,wearWeather);
                unriggedWear[enemy.Key]=outside;
                return;
            }
            if (!f.Wear.Bound && unriggedWear.TryGetValue(enemy.Key,out var prior))
            {
                f.Wear=prior;
                unriggedWear.Remove(enemy.Key);
            }
            f.Wear.Observe(game.Map,enemy.Key,f.ModelRole,enemy.Motion,game.Ticks,wearPass,f.Vehicle?.Track ?? 0,wearWeather);
        }

        void FreightWear(Figure truck,in Motion pose,Force incoming)
        {
            // The inbound schedule shares one rig across the four fleet
            // numbers. Forward runs each have a rig, reused after a loss.
            int key=incoming!=null ? incoming.Inbound.Truck-1 : (int)(truck.Phase*1024);
            if (incoming!=null && truck.Wear.Bound && truck.Wear.Key!=key)
            {
                var fleet=incoming.Side>0 ? deliveryWear : rivalDeliveryWear;
                fleet[truck.Wear.Key]=truck.Wear;
                truck.Wear=fleet[key];
                truck.Wear.Dirty=true;
            }
            truck.Wear.Observe(game.Map,key,Role.Hauler,pose,game.Ticks,wearPass,truck.Vehicle.Track,wearWeather);
        }

        enum WearPart : byte { Cloth, Hull, Left, Right, Axle, Bucket, Cargo }
        readonly Dictionary<string,WearPart[]> panels=new();

        // Make() collects the renderers in prefab order before parenting the
        // moving joints. Resolve that order just once per model, for both teams.
        WearPart[] Panels(string model,Figure f)
        {
            if (f.ModelRole==Role.Mole) f.Wear.BoomSide=Chassis(model).BoomSide;
            if (panels.TryGetValue(model,out var cached)) return cached;
            var rig=f.Vehicle;
            var parts=new WearPart[f.Renderers.Length];
            for (int i=0;i<parts.Length;i++)
            {
                var joint=f.Renderers[i].transform;
                int wheel=System.Array.IndexOf(rig.Wheels,joint);
                if (wheel>=0) parts[i]=rig.Axles[wheel].x<0 ? WearPart.Left : WearPart.Right;
                else if (rig.LeftRun!=null && (joint.name.Contains("_Roll") || joint.name.Contains("_Arm") ||
                    joint.name.Contains("_Drive") || joint.name.Contains("_Idler") || joint.name.Contains("_Belt") ||
                    joint.name.Contains("_Pad"))) parts[i]=joint.localPosition.x<0 ? WearPart.Left : WearPart.Right;
                else if (joint==rig.LeftBelt) parts[i]=WearPart.Left;
                else if (joint==rig.RightBelt) parts[i]=WearPart.Right;
                else if (System.Array.IndexOf(rig.Hubs,joint)>=0) parts[i]=WearPart.Axle;
                else if (joint==rig.Bucket) parts[i]=WearPart.Bucket;
                else if (joint==rig.Cargo) parts[i]=WearPart.Cargo;
                else parts[i]=WearPart.Hull;
            }
            panels.Add(model,parts);
            return parts;
        }

        static readonly int WearColor=Shader.PropertyToID("_BaseColor"), WearMap=Shader.PropertyToID("_BaseMap"),
            WearGloss=Shader.PropertyToID("_Smoothness"), WearNormal=Shader.PropertyToID("_BumpMap"),
            WearRelief=Shader.PropertyToID("_BumpScale");

        // Faded has the kit's normal atlas by default. A different skin
        // needs both of its maps for the duration of the material swap.
        static void FadeMaps(MaterialPropertyBlock block,Material original,bool thermal=false)
        {
            var atlas=thermal ? Texture2D.whiteTexture : original.GetTexture(WearMap);
            var normal=original.HasProperty(WearNormal) ? original.GetTexture(WearNormal) : null;
            block.SetTexture(WearMap,atlas ?? Texture2D.whiteTexture);
            block.SetTexture(WearNormal,normal ?? Texture2D.normalTexture);
            block.SetFloat(WearRelief,normal && original.HasProperty(WearRelief) ? original.GetFloat(WearRelief) : 1);
        }

        float thermalGain;
        void SetHeat(Figure f,in Motion pose)
        {
            float heat=pose.Dead ? 0 : thermalGain;
            if (thermalGain>0 && pose.Dead && f.Vehicle!=null && pose.DamageTick>=0)
            {
                // Use the original loss clock, even when the wreck was first
                // seen much later. Quantise so a resting rig rarely repaints.
                float age=(game.Ticks-pose.DamageTick)*Skirmish.Step;
                float cooling=1-Mathf.SmoothStep(0,1,age/FieldEffects.SmokeSeconds);
                heat=thermalGain*Mathf.Round(cooling*24)/24;
            }
            if (f.Heat==heat) return;
            f.Heat=heat;
            f.Wear.Dirty=true;
        }

        void PaintWear(Figure f,float opacity)
        {
            ref var wear=ref f.Wear;
            var rig=f.Vehicle;
            var layout=f.Panels;
            var across=Coating.Across(wear.First,wear.Second);
            var damage=rig?.Tint ?? Color.white;
            bool wreck=rig is { WreckTick: >=0 };
            var previous=WearPart.Cloth;
            bool clearBlock=false;
            uint layers=0;
            for (int i=0;i<f.Renderers.Length;i++)
            {
                var part=layout==null ? WearPart.Cloth : layout[i];
                // A handoff and a fading sighting can coincide. The empty
                // bed disables the stack and leaves its material ready for reuse.
                bool cargo=part==WearPart.Cargo;
                float alpha=cargo && rig.CargoBlend>0 ? opacity*Mathf.SmoothStep(0,1,rig.CargoBlend) : opacity;
                if (i==0 || part!=previous)
                {
                    previous=part;
                    var coat=part switch {
                        WearPart.Cloth or WearPart.Left => wear.First, WearPart.Right => wear.Second,
                        WearPart.Bucket => wear.Bucket, WearPart.Cargo => default, _ => across
                    };
                    fade.Clear();
                    var paint=damage;
                    float strength=part==WearPart.Hull ? .38f : part==WearPart.Cloth ? .78f : 1;
                    layers=wreck ? 0u : coat.Layers(strength);
                    if (layers!=0 && (alpha<1 || f.Heat>0))
                    {
                        layers=0;
                        bool tread=part is WearPart.Left or WearPart.Right or WearPart.Axle;
                        paint*=coat.Finish(tread,strength,out float gloss);
                        fade.SetFloat(WearGloss,gloss);
                    }
                    clearBlock=alpha>=1 && paint==Color.white && f.Heat==0;
                    paint.a=alpha;
                    if (f.Heat>0 && wreck)
                    {
                        // Leave the charred atlas in place. The hull glows
                        // more strongly than the running gear and cargo.
                        float glow=f.Heat*(part==WearPart.Hull ? 3.6f : .65f);
                        var metal=paint.linear;
                        fade.SetVector(WearColor,new Vector4(metal.r+glow,metal.g+glow,metal.b+glow,alpha));
                    }
                    else if (f.Heat>0)
                    {
                        // Keep geometry, normal maps, shadows and depth. Cool
                        // running gear and cargo stay distinct from the hull.
                        float heat=f.Heat*(part switch {
                            WearPart.Cloth=>2.4f, WearPart.Hull=>1.25f,
                            WearPart.Cargo or WearPart.Bucket=>.28f, _=>.58f });
                        fade.SetTexture(WearMap,Texture2D.whiteTexture);
                        fade.SetVector(WearColor,new Vector4(heat,heat,heat,alpha));
                    }
                    else if (!clearBlock) fade.SetColor(WearColor,paint);
                }
                var r=f.Renderers[i];
                bool wasFaded=cargo ? r.sharedMaterial==faded : f.Opacity<1;
                if (alpha<1)
                {
                    f.Original??=System.Array.ConvertAll(f.Renderers,partRenderer=>partRenderer.sharedMaterial);
                    if (!wasFaded) r.sharedMaterial=faded;
                    FadeMaps(fade,f.Original[i],f.Heat>0 && !wreck);
                }
                else
                {
                    if (wasFaded) r.sharedMaterial=f.Original[i];
                    if (r is SkinnedMeshRenderer skin) skin.SetShaderUserValue(layers);
                    else if (r is MeshRenderer mesh) mesh.SetShaderUserValue(layers);
                }
                r.SetPropertyBlock(clearBlock ? null : fade);
            }
            fade.Clear(); // also used by roofs
            wear.Dirty=false;
        }
    }
}
