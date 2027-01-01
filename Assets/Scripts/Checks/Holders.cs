#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Siltline
{
    // Who still points at a battle that has been cleared away. The heap grows for as long as anybody does.
    public sealed partial class PlayerCheck
    {
        sealed class Same : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object a,object b) => ReferenceEquals(a,b);
            int IEqualityComparer<object>.GetHashCode(object item) => RuntimeHelpers.GetHashCode(item);
        }

        // The shortest way from the game or one of its static fields to the object, field by field.
        static string Holder(object wanted)
        {
            const BindingFlags own=BindingFlags.DeclaredOnly|BindingFlags.Public|BindingFlags.NonPublic;
            var fields=new Dictionary<Type,FieldInfo[]>();
            var bare=new Dictionary<Type,bool>();
            var seen=new HashSet<object>(new Same());
            var queue=new Queue<(object item,int from)>();
            var steps=new List<(string name,int from)>();
            // Nothing but numbers all the way down.
            bool Bare(Type type)
            {
                if (type.IsPrimitive || type.IsEnum || type.IsPointer || type==typeof(string) || type==typeof(decimal)) return true;
                if (!type.IsValueType) return false;
                if (!bare.TryGetValue(type,out bool answer)) bare[type]=answer=Fields(type).Length==0;
                return answer;
            }
            FieldInfo[] Fields(Type type)
            {
                if (fields.TryGetValue(type,out var list)) return list;
                var all=new List<FieldInfo>();
                for (var t=type;t!=null;t=t.BaseType) all.AddRange(t.GetFields(own|BindingFlags.Instance).Where(f=>f.FieldType!=type && !Bare(f.FieldType)));
                return fields[type]=all.ToArray();
            }
            bool Reach(object item,string name,int from)
            {
                if (item==null || item is string or Type or MemberInfo or WeakReference || Bare(item.GetType())) return false;
                if (!item.GetType().IsValueType && !seen.Add(item)) return false;
                steps.Add((name,from));
                queue.Enqueue((item,steps.Count-1));
                return ReferenceEquals(item,wanted);
            }
            string Way()
            {
                string way="";
                for (int i=steps.Count-1;i>=0;i=steps[i].from) way=steps[i].name+way;
                return way;
            }
            if (Reach(field,"FieldGame",-1)) return Way();
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!assembly.GetName().Name.StartsWith("Siltline",StringComparison.Ordinal)) continue;
                foreach (var type in assembly.GetTypes())
                {
                    if (type.ContainsGenericParameters) continue;
                    foreach (var f in type.GetFields(own|BindingFlags.Static))
                        if (!f.IsLiteral && Reach(f.GetValue(null),type.Name+"."+f.Name,-1)) return Way();
                }
            }
            while (queue.Count>0)
            {
                var (item,step)=queue.Dequeue();
                if (item is Array array)
                {
                    if (Bare(array.GetType().GetElementType())) continue;
                    foreach (var entry in array) if (Reach(entry,"[]",step)) return Way();
                    continue;
                }
                foreach (var f in Fields(item.GetType()))
                    if (Reach(f.GetValue(item),"."+f.Name,step)) return Way();
            }
            return "something outside the game's own fields";
        }

        // Follows a page that clears one battle away for the next. The collection comes in the second frame without a battle.
        static IEnumerator Cleared(string what,WeakReference battle,WeakReference view)
        {
            int without=0;
            while (field.Seeking || field.Menu==Panel.Loading)
            {
                if (field.Game==null && ++without==2)
                    foreach (var (name,old) in new[]{ ("battle",battle),("picture",view) })
                    {
                        if (old==null) continue;
                        string by=old.Target is { } left ? Holder(left) : null;
                        Debug.Log($"RETAINED {what} old {name}: {by ?? "gone"}");
                    }
                yield return null;
            }
            Require(without>=2 ? null : $"{what} did not clear the old battle away");
        }

        // A battle, its film twice from the report, the rematch, and the next map.
        static IEnumerator Showings(Action<string> sample)
        {
            field.KeepBattles(System.IO.Path.Combine(Application.temporaryCachePath,"MemoryBattle.silt"));
            field.Act(Action.Setup);
            field.Act(Action.ChangeMode,(int)BattleMode.Breakthrough);
            field.Act(Action.Deploy);
            while (field.Menu==Panel.Loading) yield return null;
            yield return Frames(90);
            sample("battle");
            while (game.Winner==0)
            {
                for (int i=0;i<200 && game.Winner==0;i++) game.Tick();
                yield return null;
            }
            while (field.Menu!=Panel.Report || field.Holding || field.HandsOff>0 || field.Film is not { Ready: true } || !field.FilmLaid) yield return null;
            yield return Frames(60);
            sample("report");
            for (int run=1;run<=2;run++)
            {
                // The film keeps the finished battle for its review. A replay it showed before has nobody left.
                var shown=run==1 ? null : new WeakReference(game);
                var picture=new WeakReference(field.View);
                field.Act(Action.WatchFilm);
                yield return Cleared($"film-{run}",shown,picture);
                Require(field.Filming ? null : "The film did not start");
                yield return Frames(30);
                sample($"film-{run}");
                while (field.Filming) yield return null;
                while (!field.FilmLaid) yield return null;
                yield return Frames(60);
                sample($"after-{run}");
            }
            var last=(new WeakReference(game),new WeakReference(field.View));
            field.Act(Action.Confirm);
            yield return Cleared("rematch",last.Item1,last.Item2);
            Require(field.Menu==Panel.Field && game.Ticks<10 ? null : "Expected a rematch");
            yield return Frames(90);
            sample("rematch");
            field.Act(Action.Menu);
            if (!hud.HasPanelControl(Action.Main,0)) field.Act(Action.Leave);
            last=(new WeakReference(game),new WeakReference(field.View));
            field.Act(Action.Main);
            yield return Cleared("title",last.Item1,last.Item2);
            while (field.CampWaits) yield return null;
            field.Act(Action.Setup);
            field.Act(Action.District,(int)(game.Map.Layout.Id==District.Foundry ? District.RedSalt : District.Foundry));
            yield return null;
            last=(new WeakReference(game),new WeakReference(field.View));
            field.Act(Action.Deploy);
            yield return Cleared("next map",last.Item1,last.Item2);
            yield return Frames(90);
            sample("next-map");
            Passed("Headless check passed: memory film");
        }
    }
}
#endif
