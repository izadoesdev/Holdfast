using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // One faulty man may cost his own picture, never the screen. Unity ends a whole callback at the first
    // error, and one callback draws everything. So whatever a frame shows is drawn through here, one thing
    // at a time: what fails is left out, named once in the log, and the frame goes on with the next.
    // The battle goes on in the same way. Its step leaves out the squad or the part that fails (Skirmish.Fault) and names it here.
    static class Frame
    {
        // Every check counts a line with these words as a failure.
        internal const string LeftOut="Left out of the picture";
        static readonly HashSet<(object thing,Type error)> named=new();
#if SILTLINE_CHECKS
        // The check player makes a thing fail by its name, to see that nothing else is missing from the picture.
        internal static readonly HashSet<string> Broken=new();
#endif

        // Each match names its own faults.
        internal static void Forget() => named.Clear();

        internal static void Part<T>(T with,Action<T> draw)
        {
            try { draw(with); }
            catch (Exception error) { Report(draw,default,error); }
        }

        // The name says which one failed, and where. What failed is hidden, where it can be. Left as it stood in the
        // last frame, a man would be seen where he no longer is. Both are only asked for then.
        internal static void Each<T>(T with,int count,Action<T,int> draw,Func<T,int,(string what,Vector2 at)> name=null,
            Action<T,int> hide=null)
        {
            int i=0;
            while (i<count)
                try
                {
                    for (;i<count;i++)
                    {
#if SILTLINE_CHECKS
                        if (Broken.Count!=0 && name!=null && Broken.Contains(name(with,i).what)) throw new InvalidOperationException("Broken on purpose");
#endif
                        draw(with,i);
                    }
                }
                catch (Exception error)
                {
                    (string,Vector2) who=default;
                    // The same fault can cost it its name.
                    try { if (name!=null) who=name(with,i); } catch (Exception) { }
                    Report(draw,who,error);
                    try { hide?.Invoke(with,i); } catch (Exception second) { Report(hide,who,second); }
                    i++;
                }
        }

        internal static void Fault(Section squad,Delegate part,Exception error)
        {
            (string,Vector2) who=default;
            try { if (squad!=null) who=Of(squad); } catch (Exception) { }
            Report(part,who,error);
        }

        internal static (string,Vector2) Of(Group g) => ($"{g.Role} {g.Call} of side {g.Side}",g.Position);
        internal static (string,Vector2) Of(Group g,int member) => ($"{g.Role} {g.Call} {member+1} of side {g.Side}",g.Position);
        internal static (string,Vector2) Of(Section s) => ($"{s.Role} {s.Call} of side {s.Side}",s.Position);
        internal static (string,Vector2) Of(Structure b) => ($"{b.Model} {b.Id}",b.Center);
        internal static (string,Vector2) Of(Site site) => ($"{site.Type} of side {site.Side}",site.Position);
        internal static (string,Vector2) Of(Assignment work) => ($"{work.Type} {work.Ticket} of side {work.Side}",work.Start);
        internal static (string,Vector2) Of(Skirmish.FieldWork work) => ($"Field work of side {work.Side}",work.At);
        internal static (string,Vector2) Of(Shot shot) => ($"{shot.Weapon} fire of side {shot.Side}",shot.Muzzle.Ground());
        internal static (string,Vector2) Of(Shell round) => ($"{round.Source} round of side {round.Side}",round.Landing.Ground());
        internal static (string,Vector2) Of(Grenade round) => (round.Side==0 ? round.Cause.ToString() : $"Grenade of side {round.Side}",round.Landing.Ground());

        // Once for each thing and kind of error, or a fault in every frame would fill the log.
        static void Report(Delegate step,(string what,Vector2 at) who,Exception error)
        {
            if (!named.Add(((object)who.what ?? step,error.GetType()))) return;
            string name=who.what==null ? "" : $": {who.what} at {who.at.x:0},{who.at.y:0}";
            Debug.LogFormat(LogType.Error,LogOption.NoStacktrace,null,"{0}",$"{LeftOut}{name}. {error}");
        }
    }
}
