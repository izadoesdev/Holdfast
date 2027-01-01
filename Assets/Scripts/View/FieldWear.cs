using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Loose powder brushes off, ground-in earth stays. Water darkens both
        // and leaves a separate clay stain as the sheen dries away.
        internal struct Coating
        {
            internal float Dust, Dirt, Mud, Damp;

            // Only cross into the renderer at a visible change of grade.
            // Bits 20..24 remain the panel exposure, 25..29 the snow on it (PaintWear).
            internal int Grade => Band(Dust) | Band(Dirt)<<5 | Band(Mud)<<10 | Band(Damp)<<15;
            static int Band(float amount) => (int)(amount*31+.5f);

            // Glazing reads the four grades and the panel's exposure from
            // Unity's per-renderer value, shared by the near and far skins.
            internal uint Layers(float exposure)
            {
                int grade=Grade;
                return grade==0 ? 0u : (uint)(grade | Band(exposure)<<20);
            }

            static float Add(float old,float dose,float limit=1) =>
                old+Mathf.Max(0,limit-old)*dose/(1+dose);

            internal bool Deposit(Battlefield map,Vector2 at,float seconds,bool contact,
                float metres,float pressure,bool digging)
            {
                bool transfer=contact && (metres!=0 || pressure!=0 || digging);
                if (!transfer && Damp==0 && Dust==0) return false;
                int before=Grade;
                Damp=Mathf.Max(0,Damp-seconds*.019f);
                Dust=Mathf.Max(0,Dust-seconds*.0008f);
                if (transfer && !map.Bridge(at))
                {
                    float cut=map.CutWeight(at);
                    // Duckboards keep feet clear of the soil, but not the
                    // person or bucket lifting spoil from the cut itself.
                    if (cut<=1.09f || digging)
                    {
                        bool road=map.OnRoad(at) && cut<.13f;
                        float rub=pressure*seconds;
                        float lift=digging ? seconds : 0;
                        float water=.043f*lift;
                        Damp=Add(Damp,water);
                        float loose=Mathf.Clamp01(cut*1.35f);
                        float earth=metres*(road ? .001f : .006f+.016f*loose)+.12f*rub+.21f*lift;
                        Dirt=Add(Dirt,earth,digging ? 1 : .58f+.31f*pressure);
                        Mud=Add(Mud,Damp*earth+.048f*lift);
                        float powder=metres*(road ? .025f : .006f)+.054f*lift;
                        Dust=Add(Dust,powder*(1-Damp))/(1+water+.14f*lift);
                    }
                }
                return Grade!=before;
            }

            internal static Coating Across(in Coating a,in Coating b) => new Coating {
                Dust=(a.Dust+b.Dust)*.5f, Dirt=(a.Dirt+b.Dirt)*.5f,
                Mud=(a.Mud+b.Mud)*.5f, Damp=(a.Damp+b.Damp)*.5f
            };

            // The transparent material has no swatch lookup. Approximate the
            // whole panel there, and keep the same gloss during infrared.
            internal Color Finish(bool tread,float strength,out float smoothness)
            {
                var tint=Color.Lerp(Color.white,tread ? new Color(1.46f,1.25f,1.04f) :
                    new Color(1.1f,1.035f,.9f),Dust);
                tint=Color.Lerp(tint,tread ? new Color(1.23f,1.03f,.82f) : new Color(.84f,.76f,.65f),Dirt);
                tint=Color.Lerp(tint,tread ? new Color(1.3f,.94f,.68f) : new Color(.78f,.65f,.52f),Mud);
                tint*=1-.24f*Damp;
                tint.a=1;
                smoothness=.2f+strength*(.32f*Damp-.075f*Dust-.038f*Dirt);
                return Color.Lerp(Color.white,tint,strength);
            }
        }

        // Owned by the view, never by a pose, clip or LOD. For a person the
        // first coating covers both skins; a vehicle samples both tyre paths.
        internal struct FieldWear
        {
            internal Coating First, Second, Bucket;
            internal float Snow; // Layers of flakes on whatever faces up, on a vehicle
            const float Overnight=4, Shaken=20; // layers; metres driven until a third is left, by eye
            internal uint Snowed => (uint)Mathf.RoundToInt(31*(1-Mathf.Exp(-Snow)));
            internal bool Bound, Dirty;
            // True only on the pass that brought this body into sight, with or without a rig.
            internal bool Fresh;
            internal int Key;
            internal Role Model;
            internal float BoomSide;
            int sampled, seen, wreck;
            Vector2 anchor, facing;
            float pickup;

            internal void Observe(Battlefield map,int key,Role role,in Motion pose,int tick,int pass,
                float track=0)
            {
                var profile=Profile.Roster[(int)role];
                bool human=profile.Human;
                int loss=!human && pose.Dead ? Mathf.Max(0,pose.DamageTick)+1 : 0;
                if (!Bound || Key!=key || Model!=role || tick<sampled || wreck!=0 && wreck!=loss)
                {
                    bool repaint=Bound || Dirty;
                    this=new FieldWear {
                        Bound=true, Dirty=repaint, Fresh=true, Key=key, Model=role, sampled=tick, seen=pass, wreck=loss,
                        anchor=pose.Position, facing=pose.Facing, BoomSide=this.BoomSide,
                        pickup=.78f+.44f*SampleKey(key,0x957819bdu,0x4fbf322du),
                        // What stands there as the battle begins has stood there all night.
                        Snow=map.Layout.Land.Snows && !human && loss==0 && tick<=Production.TicksPerSecond ? Overnight : 0
                    };
                    Dirty|=Snow>0;
                    return;
                }
                wreck=loss;
                bool gap=Fresh=seen!=pass-1;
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
                    bool fallen=pose.Diving || pose.BeingDragged || pose.Health is Condition.Unable or Condition.Dead;
                    bool still=pose.Speed<.22f;
                    bool work=still && !fallen && pose.Pose==Duty.Working;
                    bool dig=work && WorkTake(pose,MotionPhase(key))=="Dig";
                    bool knee=still && (pose.Stance==Stance.Crouch || pose.Health==Condition.Exhausted ||
                        pose.Pose is Duty.Resting or Duty.Recovering or Duty.Assisting or Duty.SeekingShelter);
                    bool down=fallen || pose.Stance==Stance.Prone;
                    float load=work ? .58f : down ? (still ? .44f : .88f) : knee ? .22f : 0;
                    Dirty|=First.Deposit(map,anchor,elapsed,ground,moved.magnitude*pickup,load*pickup,dig);
                    return;
                }

                if (track==0) track=VehicleLibrary.For(profile,Faction.Union).HalfTrack;
                var side=Vector2.Perpendicular(pose.Facing)*track;
                var turn=Vector2.Perpendicular(pose.Facing-facing)*track;
                if (map.Layout.Land.Snows)
                {
                    // It gathers and falls off out of sight too: where the vehicle stands tells how far it has come.
                    uint before=Snowed;
                    float shaken=moved.magnitude+turn.magnitude;
                    if (pose.FlightHeight>0) Snow=0;
                    else if (shaken>.05f) Snow*=Mathf.Exp(-shaken/Shaken);
                    else Snow=Mathf.Min(Overnight,Snow+elapsed*Vale.Haste(map.Layout.Land.Id,tick*Skirmish.Step)*Laws.Snowfall(map.Layout.Land.Visibility));
                    Dirty|=Snowed!=before;
                }
                facing=pose.Facing;
                Dirty|=First.Deposit(map,anchor-side,elapsed,ground,(moved-turn).magnitude*pickup,0,false);
                Dirty|=Second.Deposit(map,anchor+side,elapsed,ground,(moved+turn).magnitude*pickup,0,false);
                if (role==Role.Mole)
                {
                    bool working=ground && pose.Pose==Duty.Working;
                    var cut=pose.BucketOffset.GetValueOrDefault();
                    if (working && !pose.BucketOffset.HasValue)
                    {
                        // Use the middle of the pad pickup stroke, independent
                        // of whether a camera is animating the bucket.
                        cut=VehicleRig.PadRake(pose.RakeAxis,BoomSide,.5f,0);
                    }
                    if (working) Dirty|=Bucket.Deposit(map,anchor+cut,elapsed,true,0,1,true);
                    else Dirty|=Bucket.Deposit(map,anchor,elapsed,false,0,0,false);
                }
            }
        }

        internal int wearPass;
        // Remember both tyre paths until the vehicle first needs a rig.
        readonly Dictionary<int,(FieldWear wear,float track)> unriggedWear=new(256);
        readonly Dictionary<(int army,int truck),FieldWear> deliveryWear=new();

        void ContactWear(Figure f,in VisibleEnemy enemy)
        {
            if (f==null)
            {
                if (!unriggedWear.TryGetValue(enemy.Key,out var outside) || outside.wear.Model!=enemy.Stats.Family)
                {
                    var layout=Chassis(enemy.Stats.ModelFor(game.EquipmentFaction(enemy.Key)));
                    outside.track=layout.WheelTrack;
                    outside.wear.BoomSide=layout.BoomSide;
                }
                outside.wear.Observe(game.Map,enemy.Key,enemy.Stats.Family,enemy.Motion,game.Ticks,wearPass,outside.track);
                unriggedWear[enemy.Key]=outside;
                return;
            }
            if (!f.Wear.Bound && unriggedWear.Remove(enemy.Key,out var prior)) f.Wear=prior.wear;
            f.Wear.Observe(game.Map,enemy.Key,f.ModelRole,enemy.Motion,game.Ticks,wearPass,f.Vehicle?.Track ?? 0);
        }

        void FreightWear(Figure truck,in Motion pose,Force incoming)
        {
            // The inbound fleet shares one rig.
            int key=incoming.Inbound.Truck-1;
            if (truck.Wear.Bound && truck.Wear.Key!=key)
            {
                int army=MatchRules.IndexOf(incoming.Side);
                deliveryWear[(army,truck.Wear.Key)]=truck.Wear;
                truck.Wear=deliveryWear.GetValueOrDefault((army,key));
                truck.Wear.Dirty=true;
            }
            truck.Wear.Observe(game.Map,key,Role.Hauler,pose,game.Ticks,wearPass,truck.Vehicle.Track);
        }

        internal enum WearPart : byte { Cloth, Hull, Left, Right, Axle, Bucket, Cargo, Glass, Crew }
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
                else if (rig.LeftRun!=null && TreadJoint(joint.name))
                    parts[i]=joint.localPosition.x<0 ? WearPart.Left : WearPart.Right;
                else if (System.Array.IndexOf(rig.Hubs,joint)>=0) parts[i]=WearPart.Axle;
                else if (joint==rig.Bucket) parts[i]=WearPart.Bucket;
                else if (joint==rig.Cargo) parts[i]=WearPart.Cargo;
                else if (joint.name.EndsWith("_Glass",System.StringComparison.Ordinal)) parts[i]=WearPart.Glass;
                else parts[i]=WearPart.Hull;
            }
            panels.Add(model,parts);
            return parts;

            static bool TreadJoint(string name) => name.Contains("_Roll") || name.Contains("_Arm") ||
                name.Contains("_Drive") || name.Contains("_Idler") || name.Contains("_Belt") || name.Contains("_Pad");
        }

        internal static readonly int WearColor=Shader.PropertyToID("_BaseColor"), WearMap=Shader.PropertyToID("_BaseMap"),
            WearGloss=Shader.PropertyToID("_Smoothness"), WearNormal=Shader.PropertyToID("_BumpMap"),
            WearRelief=Shader.PropertyToID("_BumpScale"), WearFire=Shader.PropertyToID("_Unburnt"), WearChar=Shader.PropertyToID("_Charred"),
            WearSoot=Shader.PropertyToID("_Fouled"), WearWarm=Shader.PropertyToID("_Warm"), WearBlown=Shader.PropertyToID("_Blown"),
            PlateRepeats=Shader.PropertyToID("_ClearCoatMask"), PlateClean=Shader.PropertyToID("_ClearCoatSmoothness");

        // Faded has no pictures of its own. A house and the glass of a cab lend
        // it both of their maps for the duration of the material swap.
        static void FadeMaps(MaterialPropertyBlock block,Material original,bool thermal=false)
        {
            var atlas=thermal ? Texture2D.whiteTexture : original.GetTexture(WearMap);
            var normal=original.HasProperty(WearNormal) ? original.GetTexture(WearNormal) : null;
            block.SetTexture(WearMap,atlas ?? Texture2D.whiteTexture);
            block.SetTexture(WearNormal,normal ?? Texture2D.normalTexture);
            block.SetFloat(WearRelief,normal && original.HasProperty(WearRelief) ? original.GetFloat(WearRelief) : 1);
        }

        // The far side of a fading shape, and everything inside it, would show
        // through the front. Lay down its depth first, then blend what is nearest.
        // Fade copies reference the original army's atlases. They belong to the battle.
        readonly Dictionary<Material,Material> thinned=new(), veils=new();
        Material Veil => VeilOf(faded);
        internal Material VeilOf(Material thin)
        {
            if (veils.TryGetValue(thin,out var veil) && veil) return veil;
            veil=new Material(thin) { name=thin.name+" veil", renderQueue=thin.renderQueue-1 };
            veil.SetShaderPassEnabled("ShadowCaster",false);
            veil.SetFloat("_ZWrite",1);
            Blend(veil,BlendMode.Zero,BlendMode.One);
            veil.SetFloat("_SrcBlendAlpha",(float)BlendMode.Zero);
            return veils[thin]=veil;
        }

        static void Blend(Material paint,BlendMode source,BlendMode behind)
        {
            paint.SetFloat("_SrcBlend",(float)source);
            paint.SetFloat("_DstBlend",(float)behind);
            paint.SetFloat("_DstBlendAlpha",(float)behind);
        }

        // The paint of a man or a vehicle, but one can see through it. Under any other shader he would lose his dirt, his
        // soot and the light of the night in the moment he starts to go.
        internal Material Thin(Material paint)
        {
            if (thinned.TryGetValue(paint,out var thin) && thin) return thin;
            thin=new Material(paint) { name=paint.name+" thin", renderQueue=(int)RenderQueue.Transparent };
            thin.SetFloat("_Surface",1);
            thin.SetFloat("_ZWrite",0);
            thin.SetFloat("_Cutoff",.02f);
            // His shadow goes in grains. The paint of who stands there has no holes, so it doesn't ask for any. Leaving.mat
            // has these settings only so that the game is built with their shader.
            thin.EnableKeyword("_ALPHATEST_ON");
            thin.enableInstancing=false; // as Own
            Blend(thin,BlendMode.SrcAlpha,BlendMode.OneMinusSrcAlpha);
            VeilOf(thin);
            return thinned[paint]=thin;
        }

        // Every vehicle carries its own dirt, soot and snow, so no two are ever drawn as copies. Drawn as copies, parts with values
        // of their own got no light from the sky on a Mac: the shaded side of an Abrams was pure black.
        // What makes its sand paint look worn is the same for the whole model and stands in the paint, so a clean hull has no such values.
        readonly Dictionary<(Material,bool),Material> owned=new();
        Material Own(Material paint,VehicleModel model,bool hull)
        {
            bool worn=hull && scansLoaded && model.Paint.x>0;
            if (owned.TryGetValue((paint,worn),out var own) && own) return own;
            own=new Material(paint) { name=paint.name+(worn ? " worn" : " own"), enableInstancing=false };
            if (worn)
            {
                own.SetFloat(PlateRepeats,model.Paint.x);
                own.SetFloat(PlateClean,model.Paint.y);
            }
            return owned[(paint,worn)]=own;
        }

        bool SeeThrough(Material paint) => veils.ContainsKey(paint);

        readonly List<Material> skins=new(2);
        void Skin(Renderer part,Material paint)
        {
            skins.Clear();
            skins.Add(paint);
            if (paint==faded || SeeThrough(paint)) skins.Add(VeilOf(paint));
            part.SetSharedMaterials(skins);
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

        // Hatches, doors, guns and running gear shake off what falls on them.
        static bool Shelf(string part)
        {
            int cut=part.IndexOf('_');
            if (cut<0) return true;
            string joint=part[(cut+1)..];
            if (joint.EndsWith("_Detail",System.StringComparison.Ordinal)) joint=joint[..^7];
            if (joint.EndsWith("_LOD1",System.StringComparison.Ordinal)) joint=joint[..^5];
            return joint is "Detail" or "LOD1" or "Turret" or "Cab" or "Canopy";
        }

        void PaintWear(Figure f,float opacity)
        {
            ref var wear=ref f.Wear;
            var rig=f.Vehicle;
            var layout=f.Panels;
            var across=Coating.Across(wear.First,wear.Second);
            bool wreck=rig?.Wreck != null;
            // An engine that smokes blackens the deck around it, further out with every hit.
            float fouled=rig==null || f.Heat>0 ? 0 : (wreck ? 1 : .55f)*rig.Worn*rig.Hull.extents.z;
            uint snowed=rig==null || wreck || f.Heat>0 ? 0 : wear.Snowed;
            var previous=WearPart.Cloth;
            bool clearBlock=false;
            uint layers=0;
            for (int i=0;i<f.Renderers.Length;i++)
            {
                var r=f.Renderers[i];
                if (r is null) continue;
                var part=layout==null ? WearPart.Cloth : layout[i];
                // A handoff and a fading sighting can coincide. The empty
                // bed disables the stack and leaves its material ready for reuse.
                bool cargo=part==WearPart.Cargo;
                bool glass=part==WearPart.Glass;
                float alpha=cargo && rig.CargoBlend>0 ? opacity*Mathf.SmoothStep(0,1,rig.CargoBlend) : opacity;
                if (glass && !wreck && f.Heat==0) alpha*=.32f;
                bool newPart=i==0 || f.Renderers[i-1] is null || part!=previous;
                if (newPart)
                {
                    previous=part;
                    var coat=part switch {
                        WearPart.Cloth or WearPart.Left => wear.First, WearPart.Right => wear.Second,
                        WearPart.Bucket => wear.Bucket, WearPart.Cargo or WearPart.Glass or WearPart.Crew => default, _ => across
                    };
                    fade.Clear();
                    var paint=Color.white;
                    float strength=part==WearPart.Hull ? .38f : part==WearPart.Cloth ? .78f : 1;
                    layers=coat.Layers(strength);
                    if (layers!=0 && f.Heat>0)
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
                            WearPart.Cloth or WearPart.Crew=>2.4f, WearPart.Hull=>1.25f,
                            WearPart.Cargo or WearPart.Bucket=>.28f, _=>.58f });
                        fade.SetTexture(WearMap,Texture2D.whiteTexture);
                        fade.SetVector(WearColor,new Vector4(heat,heat,heat,alpha));
                    }
                    else if (!clearBlock) fade.SetColor(WearColor,paint);
                    // Heat hides the paint, and its scan with it. A wreck keeps its worn paint until it burns off.
                    if (f.Heat>0) fade.SetFloat(PlateRepeats,0);
                    if (wreck && rig.Burns)
                    {
                        // Soot spreads from where the fire stands in the hull and from the other hatch, and from the middle of a turret that is thrown off.
                        bool thrown=rig.Thrown && r.transform.IsChildOf(rig.Thrown);
                        Vector4 from=thrown ? Vector4.zero : r.transform.InverseTransformPoint(FieldEffects.Opening(rig));
                        // Closed steel gets hot all over. The boom and wings of an aircraft stand out of the fire, and their
                        // paint only burns as far away as its heat kindles things. Below zero, because this is no smear.
                        if (rig.Rotor!=null) from.w=-FieldEffects.Scorches(rig);
                        fade.SetVector(WearSoot,from);
                        fade.SetVector(WearBlown,thrown || !rig.Hatch ? from : r.transform.InverseTransformPoint(rig.Hatch.position));
                        fade.SetFloat(WearFire,rig.Unburnt);
                        fade.SetFloat(WearChar,f.Phase);
                        clearBlock=false;
                    }
                }
                if (fouled>0 && part==WearPart.Hull)
                {
                    Vector4 soot=r.transform.InverseTransformPoint(rig.Breach.position);
                    soot.w=fouled;
                    fade.SetVector(WearSoot,soot);
                    clearBlock=false;
                }
                if (wreck) layers|=1u<<31; // Scorch vertex colours in Glazing.
                uint cover=0;
                if (snowed!=0 && part==WearPart.Hull && Shelf(r.name))
                {
                    cover=snowed<<25;
                    // Its engine has been run, so the deck over it is bare.
                    Vector4 engine=r.transform.InverseTransformPoint(rig.Breach.position);
                    engine.w=rig.Hull.extents.x;
                    fade.SetVector(WearWarm,engine);
                }
                if (alpha<1)
                {
                    f.RememberMaterials();
                    var paint=glass ? faded : Thin(f.Original[i]);
                    if (r.sharedMaterial!=paint) Skin(r,paint);
                    if (glass && (newPart || !ReferenceEquals(f.Original[i-1],f.Original[i])))
                        FadeMaps(fade,f.Original[i],f.Heat>0 && !wreck);
                }
                else if ((cargo || glass || f.Opacity<1) && f.Original!=null && r.sharedMaterial!=f.Original[i]) Skin(r,f.Original[i]);
                if (r is SkinnedMeshRenderer skin) skin.SetShaderUserValue(layers|cover);
                else if (r is MeshRenderer mesh) mesh.SetShaderUserValue(layers|cover);
                r.SetPropertyBlock(clearBlock && cover==0 ? null : fade);
            }
            fade.Clear(); // also used by roofs
            wear.Dirty=false;
        }
    }
}
