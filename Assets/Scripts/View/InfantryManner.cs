using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // The field clock also freezes this response on pause. A brief tuck
        // of the head leads the slower return of the shoulders and hips.
        internal static float Flinch(in Motion pose,Individual person)
        {
            if (pose.FlinchAge<=0 || pose.FlinchAge>1.08f || pose.Diving || pose.Throwing ||
                pose.Pose is Duty.Carrying or Duty.Assisting or Duty.Working) return 0;
            float t=pose.FlinchAge-.08f-.055f*person.Curiosity;
            return Stroke(t,0,.135f,.25f-.05f*person.Drive,.81f-.13f*person.Drive);
        }

        internal enum Habit : byte
        {
            None, Survey, Recheck, Hitch, SquareUp, Fidget, CheckBack, Recover, Signal
        }

        // A walker keeps travelling forward. Look over one shoulder, pause
        // there and release the head before the shoulders unwind. On arrival
        // the pivoting feet take over and the eyes move across a smaller arc.
        internal static void Watch(in Motion pose,Individual person,float turn,ref Vector3 torso,ref Vector3 head)
        {
            float weight=1-Mathf.InverseLerp(10,33,Mathf.Abs(turn));
            if (weight==0) return;
            float cycle=pose.WatchSeconds/(4.35f+.62f*person.Curiosity);
            float t=Mathf.Repeat(cycle,1);
            float side=(person.Key&1)==0 ? -1 : 1;
            if (pose.Pose==Duty.Moving)
            {
                if (Mathf.Repeat(cycle,2)>=1) side=-side;
                weight*=1-.38f*Mathf.InverseLerp(3.2f,5.7f,pose.Speed);
                float glance=Stroke(t,.09f,.18f,.38f,.49f)*weight;
                float follow=Stroke(t,.124f,.255f,.395f,.53f)*weight;
                torso.y=Mathf.Lerp(torso.y,side*42,follow);
                torso.x+=6*follow;
                head.y=Mathf.Lerp(head.y,side*65,glance);
                head.x+=7*glance;
            }
            else
            {
                float sweep=Stroke(t,.09f,.22f,.54f,.69f);
                head.y+=side*(6+24*sweep)*weight;
                torso.y+=side*(3+8*Stroke(t,.15f,.3f,.59f,.76f))*weight;
            }
        }

        static bool OnWatch(in Motion pose) => pose.Pose==Duty.Holding || pose.Exposed ||
            pose.Stance==Stance.Prone && pose.Vigil>=Vigil.Watching;

        // An interruption is local to the person who experienced it. No
        // orders, neighbours or unobserved events are consulted by the view.
        internal struct Manner
        {
            public Habit Current;
            public bool Hurrying { get; private set; }
            Habit previous;
            uint sequence;
            bool holding, prone;
            float wait, age, duration, side, emphasis, focus, moving, stopped;

            static Habit Signature(Disposition temper) => temper switch
            {
                Disposition.Careful=>Habit.Recheck,
                Disposition.Steady=>Habit.Hitch,
                Disposition.Resolute=>Habit.SquareUp,
                Disposition.Impulsive=>Habit.Fidget,
                Disposition.Kind=>Habit.CheckBack,
                _=>Habit.Survey
            };

            static Habit Choose(in Motion pose,Role role,float effort,float pick,bool halted)
            {
                if (pose.Stance==Stance.Prone) return pick<.25f ? Habit.Recheck : Habit.Survey;
                bool watch=OnWatch(pose);
                if (pose.Speed>.45f || watch)
                {
                    if (!watch && (pose.Pose==Duty.Returning || pose.Temper==Disposition.Kind)) return Habit.CheckBack;
                    return pose.Temper==Disposition.Careful ? Habit.Recheck : Habit.Survey;
                }
                if (effort>.55f && (halted || pick<effort*.72f)) return Habit.Recover;
                if (pose.Stance!=Stance.Stand || pose.Low || pose.Indoors || pose.Pose is Duty.Resting or Duty.Recovering)
                    return Habit.Survey;
                // A check in mid-march gets a personal response. On arrival
                // the job also matters: look down the line, listen, settle kit.
                if (halted && pose.Pose is Duty.Moving or Duty.Returning) return Signature(pose.Temper);
                if (!halted && pick<.18f && pose.Health==Condition.Fit && pose.Pose==Duty.Waiting) return Habit.Signal;
                if (pick<.49f)
                    return role switch
                    {
                        Role.Medic=>Habit.CheckBack,
                        Role.Sniper=>Habit.Survey,
                        Role.Guard=>Habit.Hitch,
                        _=>Signature(pose.Temper)
                    };
                return pick<.84f ? Signature(pose.Temper) : Habit.Survey;
            }

            public void Advance(in Motion pose,Individual person,BearingStyle style,float effort,bool free,float dt)
            {
                // On the elbows a short glance is possible even during an alert.
                // Start it only after the landing or flinch has settled.
                bool low=free && pose.Stance==Stance.Prone && pose.Speed<.22f && pose.FlinchAge>.76f;
                bool hold=pose.Pose==Duty.Holding;
                bool interrupted=!free || pose.Stance==Stance.Prone && !low || pose.Aiming || pose.Firing ||
                    pose.Throwing || pose.Diving || pose.Transferring || pose.Indoors || pose.SmokeSeconds>0 ||
                    pose.Pose is Duty.Carrying or Duty.Assisting or Duty.Working ||
                    !low && pose.Pose is Duty.Resting or Duty.Recovering;
                // SmokeSeconds belongs to a cigarette break. A withdrawal is
                // visible as a dash or a move under threat, even through smoke.
                bool hurry=!interrupted && !low && pose.Speed>.8f && !pose.QuietSteps &&
                    pose.Health is Condition.Fit or Condition.Exhausted &&
                    (pose.Pose is Duty.SeekingShelter or Duty.Returning || pose.Alert || pose.Ducked ||
                     pose.FlinchAge is >=0 and <1 || pose.Speed>3.4f || pose.Effort>.72f);
                bool changed=holding!=hold || low!=prone;
                bool paceChanged=hurry!=Hurrying;
                Hurrying=hurry;
                prone=low;
                holding=hold;
                // An action can change on a paused sample. Drop the old
                // gesture immediately, but never advance the idle clock.
                if (changed || interrupted || !hurry && (pose.Ducked || !prone && pose.Alert || pose.Pose==Duty.SeekingShelter))
                {
                    Current=Habit.None;
                    moving=stopped=0;
                    wait=prone ? .16f+.91f*MotionPhase(person.Key) : Mathf.Max(wait,.68f+.31f*person.Bias);
                    return;
                }
                if (paceChanged)
                {
                    // Keep the distance already travelled for the halt gesture.
                    Current=Habit.None;
                    wait=hurry ? .24f+2.3f*MotionPhase(person.Key) : .68f+.31f*person.Bias;
                }
                if (dt<=0) return;
                if (sequence==0)
                {
                    if (!prone && !hurry) wait=style.Interval*(.16f+.72f*MotionPhase(person.Key));
                    sequence=1;
                }

                if (pose.Speed>.8f) moving+=dt;
                stopped=pose.Speed<.4f ? stopped+dt : 0;
                bool halted=moving>.78f && stopped>.39f-.105f*style.Drive+.12f*person.Bias;
                if (halted || stopped>1) moving=0;
                if (Current!=Habit.None)
                {
                    age+=dt;
                    bool leaving=pose.Speed>.45f && Current is Habit.Hitch or Habit.SquareUp or Habit.Recover or Habit.Signal;
                    if (!halted && !leaving && age<duration) return;
                    Current=Habit.None;
                }
                bool relaxed=prone && !pose.Alert && !OnWatch(pose);
                wait-=relaxed ? .6f*dt : dt;
                if (!halted && wait>0) return;

                // Draw only at a decision, never once per frame or per loop
                // of the walk/idle clips. Keep the simulation RNG untouched.
                uint bits=PersonalKit.MixKey(unchecked((uint)person.Key+sequence++*0x9e3779b9u));
                Current=hurry ? Habit.CheckBack : Choose(pose,style.Job,effort,(bits&255)/256f,halted);
                if (!hurry && !halted && Current==previous && Current!=Habit.Survey) Current=Habit.Survey;
                previous=Current;
                side=side!=0 && (bits&256)!=0 ? -side : (bits&512)==0 ? -1 : 1;
                emphasis=.82f+((bits>>10)&63)*(.32f/63);
                float seconds=Current switch
                {
                    Habit.Fidget=>.91f, Habit.Recheck=>1.52f, Habit.Hitch=>1.28f,
                    Habit.Recover=>1.94f, Habit.SquareUp=>1.78f, _=>1.36f
                };
                duration=Current==Habit.Signal ? 1.32f : seconds*(.87f+((bits>>16)&255)*(.29f/255)-.1f*style.Drive);
                age=0;
                wait=style.Interval*(.54f+(bits>>24)*(.88f/255))*(prone ? .47f : holding ? .68f : 1);
                if (hurry)
                {
                    duration=.68f+.12f*person.Curiosity;
                    wait=2.5f+(bits>>24)*(2.5f/255);
                }
                else if (prone)
                {
                    // Sample focus once so a new alert can't redirect a look mid-turn.
                    focus=(relaxed ? 0 : .45f)+(bits&63)*(.55f/63);
                    duration+=Current==Habit.Recheck ? .42f : .3f*focus;
                }
            }

            // Eyes precede the shoulders. Chest is the parent of both arm
            // chains and their shared load; never move a glove independently.
            public Vector3 Express(BearingStyle style,float speed,float effort,ref Vector3 torso,ref Vector3 head)
            {
                if (Current is Habit.None or Habit.Signal) return Vector3.zero;
                if (prone)
                {
                    // Let a longer look hold still at the top. On a second
                    // look only the head turns back, keeping the elbow loaded.
                    float strength=emphasis*(1-speed);
                    float peek=strength*Stroke(age,0,.31f-.16f*focus,duration-.6f,duration-.16f);
                    if (Current==Habit.Recheck) peek*=1-.52f*Envelope(age-.39f,.17f,.39f);
                    float lean=strength*Stroke(age,.14f,.54f-.18f*focus,duration-.42f,duration);
                    head+=new Vector3(-4+11*focus,side*(14+11*focus+style.Sweep*.5f),side*(5-3*focus))*peek;
                    torso+=new Vector3(6+6*focus,side*(4+11*focus),-side*(3+6*focus))*lean;
                    return Vector3.zero;
                }
                float t=age/duration;
                float weight=emphasis*(1-(Hurrying ? 1 : .74f)*speed);
                float glance=weight*Stroke(t,0,.17f,.57f,1);
                float follow=weight*Stroke(t,.09f,.34f,.6f,.98f);
                switch (Current)
                {
                    case Habit.Hitch:
                        float tug=weight*(Stroke(t,.14f,.29f,.36f,.57f)-.58f*Stroke(t,.47f,.59f,.63f,.91f));
                        head+=new Vector3(-17,side*11,0)*glance;
                        torso+=new Vector3(-4,-side*6,-side*3)*follow;
                        return new Vector3(6,side*3,side*8)*tug;
                    case Habit.Recover:
                        float exhale=weight*Envelope(t,.32f,.92f);
                        torso.x-=(6+4*effort)*exhale;
                        head.x+=-13*glance+9*Envelope(t-.51f,.21f,.49f);
                        torso.z+=side*3*follow;
                        break;
                    case Habit.SquareUp:
                        torso.x+=5*follow;
                        torso.z*=1-.7f*follow;
                        head.x+=6*glance;
                        head.y+=side*style.Sweep*.49f*follow;
                        break;
                    case Habit.CheckBack:
                        if (Hurrying)
                        {
                            head.y+=side*58*glance;
                            head.x+=6*glance;
                            return new Vector3(0,side*22,side*4)*follow;
                        }
                        torso.y+=side*14*follow;
                        head.y+=side*(34+.45f*style.Sweep)*glance;
                        head.x-=(style.Job==Role.Medic ? 17 : 8)*glance+7*weight*Envelope(t-.27f,.14f,.43f);
                        break;
                    case Habit.Fidget:
                        float dart=weight*(Stroke(t,0,.14f,.21f,.42f)-.78f*Stroke(t,.33f,.51f,.68f,.98f));
                        head.y+=side*(14+style.Sweep)*dart;
                        torso.z+=side*5*dart;
                        torso.x-=6*follow;
                        break;
                    default:
                        if (Current==Habit.Recheck)
                        {
                            glance+=weight*(.49f*Envelope(t-.51f,.16f,.42f)-.52f*Envelope(t-.21f,.19f,.35f));
                            head.x-=9*follow;
                        }
                        head.x+=style.Lift*glance;
                        head.y+=side*style.Sweep*glance;
                        torso.y+=side*style.Sweep*.38f*follow;
                        break;
                }
                return Vector3.zero;
            }
        }
    }
}
