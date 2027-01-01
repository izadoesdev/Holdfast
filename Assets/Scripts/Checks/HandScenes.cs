#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Key=UnityEngine.InputSystem.Key;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        sealed partial class Film
        {
            // A take of a staged scene that several machines can share, as with match=: four figures, part, still, every, sound, and a hand with play=.
            IEnumerator Share(float seconds,Func<Vector2> subject,System.Action<int> each=null,Func<bool> done=null)
            {
                int count=Mathf.RoundToInt(seconds*30), every=ask.TryGetValue("every",out var gap) ? int.Parse(gap) : 1, drawn=0;
                var share=ask.TryGetValue("part",out var piece) ? piece.Split(',').Select(int.Parse).ToArray() : new[]{1,1};
                var chosen=ask.TryGetValue("still",out var marks) ? marks.Split(',').Select(t => Mathf.RoundToInt(Number(t)*30)).ToArray() : null;
                if (ask.ContainsKey("sound")) Listen(name);
                using var pace=new FilmPace();
                using var hand=ask.TryGetValue("play",out var script) ? new Hand(this,script,chosen==null ? share[0] : 0) : null;
                string said=null;
                for (int i=0;i<count && done?.Invoke()!=true;i++)
                {
                    each?.Invoke(i);
                    if (subject!=null) Aim(subject());
                    hand?.Move(i);
                    yield return null;
                    if (field.Voices.Caption!=said && (said=field.Voices.Caption)!=null) Debug.Log($"VIEW {name}: {i/30f:F2} s, {field.Voices.Speaker}: {said}");
                    if (i%every!=0 || (chosen==null ? i*share[1]/count!=share[0]-1 : !chosen.Contains(i))) continue;
                    yield return SavePosed($"{name}{i/every:0000}",picture,true);
                    drawn++;
                }
                Debug.Log($"VIEW {name}: {drawn} of {count} pictures");
            }

            // potshots=AFV,60,912,424   our vehicle stands at 912 424 and is sent into the town nearest to the place named, by the hand of play= or at once.
            //                 A pair of marksmen and a rifle squad of theirs sit in houses beside its way, a launcher team in a window further on.
            //                 Nobody is told what to do about it: the rules play the sixty seconds
            IEnumerator Potshots(string[] wish)
            {
                const int beat=Production.TicksPerSecond;
                var town=game.Towns.OrderBy(t => (t.Center-at).sqrMagnitude).First();
                var start=Clear(game.Map,new Vector2(Number(wish[2]),Number(wish[3])),q => game.Map.OnRoad(q) && game.Map.ClearPlot(q,3));
                var way=town.Center-start;
                var taken=new List<Structure>();
                Section Post(Role role,float along,float near,float wide)
                {
                    var road=Clear(game.Map,start+way*along,q => game.Map.OnRoad(q));
                    var house=game.Structures.Where(b => b.Holdable && !b.Collapsed && b.Side==0 && b.Service==null && !taken.Contains(b))
                        .Where(b => { float d=(b.Center-road).magnitude; return d>near && d<wide &&
                            game.Map.ClearView(road,2.2f,Vector2.MoveTowards(b.Center,road,b.Half.magnitude+1),1.6f); })
                        .OrderBy(b => Mathf.Abs((b.Center-road).magnitude-(near+wide)*.5f)).FirstOrDefault();
                    Require(house!=null ? null : $"{name}: no house looks at the road {along:P0} of the way in");
                    taken.Add(house);
                    var held=game.StageCheck(-1,role,house.Door);
                    game.ReplayHold(held,house);
                    Pass(90,() => held.People.All(p => p.AtPost));
                    Debug.Log($"VIEW {name}: their {role} in {house.Name} ({house.Model}) at {house.Center}, {(house.Center-road).magnitude:F0} m from the road at {road}, {held.People.Count(p => p.AtPost)} at their posts");
                    return held;
                }
                var theirs=new[]{ Post(Role.Sniper,.3f,30,75),Post(Role.Line,.5f,22,55),Post(Role.AntiArmor,.75f,30,70) };
                var role=Enum.Parse<Role>(wish[0]);
                var hull=Hull(role,start,way.normalized);
                game.Tick();
                yield return Ready(start);
                yield return FindFeet(() => start);
                if (!ask.ContainsKey("play")) Require(game.Move(game.Groups[hull.Team.Id],town.Center) ? null : name+" refused to drive");
                int first=game.Ticks, told=first;
                var look=start;
                string state=null;
                var known=new List<VisibleEnemy>();
                int Seen()
                {
                    game.VisibleEnemies(1,known);
                    return known.Count(e => theirs.Any(t => t.People.Any(p => p.Key==e.Key)));
                }
                yield return Share(Number(wish[1]),() => look,i =>
                {
                    // The view lags behind the vehicle as a player's does.
                    look=Vector2.Lerp(look,Trailing(hull),.06f);
                    foreach (var shot in game.AllShots.Where(q => q.Tick>told))
                        Debug.Log($"VIEW {name}: {i/30f:F1} s, side {shot.Side} {shot.Weapon} from {shot.Muzzle.Ground():F0}, {(shot.Muzzle.Ground()-hull.Position).magnitude:F0} m off, {shot.Strike}{(shot.Hit ? " hit" : "")}{(shot.ArmorDamage>0 ? $" {shot.ArmorDamage} points" : "")}, {Seen()} of them seen by us");
                    told=game.Ticks;
                    string now=$"{hull.Health}, {hull.Injuries} of {hull.Team.Durability}, {(hull.Velocity.sqrMagnitude<.04f ? "stands" : "drives")}, group says {field.First?.Call} {game.Groups[hull.Team.Id].UnderFire} from {game.Groups[hull.Team.Id].FireFrom}";
                    if (now!=state) Debug.Log($"VIEW {name}: {i/30f:F1} s, {(hull.Position-town.Center).magnitude:F0} m to go, {state=now}");
                });
            }

            // play=<file> beside match=: at the film's first picture the computer lets go of our army, and a hand at the mouse and the keys plays it
            // through the same input as a player. One step a line, "@12.5" in front waits for that second of the film, # is a remark:
            //   to <place> [seconds]       the pointer goes there. Without seconds it takes as long as a hand takes (Fitts' law)
            //   click, double, right       with the pointer where it is. shiftclick with that key held
            //   press, press right         down and held, release lets go. drag <place> [seconds] is to with the button held
            //   key Shift+F                one stroke. order FieldPick Smoke strokes the key this order has in the settings
            //   wheel -3 [seconds]         notches
            //   turn .25 -.05 [seconds]    at the wheel: the mouse goes that far, in widths of the picture. keep W D holds keys down until the next keep
            //   look 612 498 [60] [1.5]    the view glides there. look <squad> [60] [1.5] goes to a squad, follow <squad> 6 [60] stays with it
            //   hold LeftArrow .8          a key kept down that long
            //   wait 1.2                   say <words> puts a line under the film for whoever watches it, say alone takes it away
            // A place: ground 612 498, house 612 498, strip <squad>, unit <squad>, enemy [612 498], button <Action> [id or *], town 2, chart 612 498, picture .5 .5
            // A squad: #7 as its plate says, or words joined with +: fire, wounded, fit, foot, armour, a role, far, 612:498. The first that fits, nearest first.
            // The table <name>-hand<part>.tsv has the pointer, its buttons, the keys and the line for every picture; hand.py draws them into the film.
            sealed class Hand : IDisposable
            {
                readonly Film film;
                readonly IEnumerator steps;
                readonly System.IO.StreamWriter table;
                Vector2 spot;
                float wheel;
                Vector2 slide;
                Key[] kept=Array.Empty<Key>();
                bool left,right;
                Key[] held=Array.Empty<Key>();
                string stroke="", line="";
                int picture;
                readonly List<int> taken=new();

                internal Hand(Film film,string file,int part)
                {
                    this.film=film;
                    mouse.MakeCurrent();
                    // The player's own setting: the hand really holds the mouse.
                    field.Prefs.Hints.Choose(1);
                    // The computer has given its orders. What comes now is the player's.
                    ((Array)typeof(Skirmish).GetField("extraPlanners",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(game)).SetValue(null,0);
                    spot=new Vector2(lens.pixelWidth*.55f,lens.pixelHeight*.42f);
                    table=new System.IO.StreamWriter(System.IO.Path.Combine(Application.dataPath,$"../../{film.name}-hand{part}.tsv")) { AutoFlush=true };
                    table.WriteLine("picture\tx\ty\tleft\tright\tkeys\tline");
                    steps=Play(System.IO.File.ReadAllLines(file));
                }

                public void Dispose()
                {
                    table.Dispose();
                    SendKeys();
                    Point(spot);
                }

                // Before the frame of that picture: what the hand does in it.
                internal void Move(int i)
                {
                    picture=i;
                    wheel=0;
                    slide=default;
                    steps.MoveNext();
                    Point(spot,wheel,left,false,right,slide);
                    SendKeys(held.Concat(kept).ToArray());
                    string Cell(float v) => v.ToString("F1",System.Globalization.CultureInfo.InvariantCulture);
                    table.WriteLine(string.Join("\t",i,Cell(spot.x),Cell(lens.pixelHeight-spot.y),left ? 1 : 0,right ? 1 : 0,stroke,line));
                }

                void Note(string text) => Debug.Log($"VIEW {film.name}: {picture/30f:F2} s, tick {game.Ticks}, hand {text}; {field.Mode}, picked "+
                    $"{string.Join(",",field.Selection.Select(g => $"#{g.Number} {g.Role}"))}{(field.Message!=null ? ", says: "+field.Message : "")}");

                IEnumerator Play(string[] rows)
                {
                    foreach (var row in rows)
                    {
                        var word=row.Split('#')[0].Length==0 ? Array.Empty<string>() : row.Trim().Split(' ',StringSplitOptions.RemoveEmptyEntries);
                        if (word.Length==0 || word[0]=="#") continue;
                        if (word[0][0]=='@')
                        {
                            for (int due=Mathf.RoundToInt(Number(word[0])*30);picture<due;) yield return null;
                            word=word[1..];
                            if (word.Length==0) continue;
                        }
                        var act=Do(word);
                        while (act.MoveNext()) yield return null;
                        Note(string.Join(" ",word));
                    }
                    // The hand rests where it stopped.
                    while (true) yield return null;
                }

                IEnumerator Do(string[] word)
                {
                    switch (word[0])
                    {
                        case "wait": return Wait(Number(word[1]));
                        case "say": line=string.Join(" ",word[1..]); return Wait(0);
                        case "to": case "drag": return Go(word[1..]);
                        case "click": return Tap(1);
                        case "double": return Tap(2);
                        case "right": return Tap(1,secondary:true);
                        case "shiftclick": return Tap(1,modifier:Key.LeftShift);
                        case "press": (left,right)=word.Length>1 ? (left,true) : (true,right); return Wait(2/30f);
                        case "release": left=right=false; return Wait(2/30f);
                        case "key": return Stroke(word[1].Split('+').Select(Named).ToArray(),word[1].Replace("LeftArrow","Left").Replace("Digit","").Replace("+"," "));
                        case "hold": return Keep(Named(word[1]),Number(word[2]));
                        case "order":
                        {
                            var action=Enum.Parse<Action>(word[1]);
                            int id=word.Length<3 ? 0 : int.TryParse(word[2],out int given) ? given : (int)Enum.Parse<FieldOp>(word[2]);
                            var key=field.Prefs.Keys.Physical(action,id);
                            return field.Prefs.Keys.Shifted(action,id) ? Stroke(new[]{Key.LeftShift,key},"Shift "+key) : Stroke(new[]{key},key.ToString());
                        }
                        case "turn": return Slide(new Vector2(Number(word[1]),Number(word[2]))*lens.pixelWidth,word.Length>3 ? Number(word[3]) : .5f);
                        case "keep": kept=word[1..].Select(Named).ToArray(); return Wait(1/30f);
                        case "wheel": return Roll(Number(word[1]),word.Length>2 ? Number(word[2]) : .4f);
                        case "look": case "follow": return Turn(word);
                        default: throw new InvalidOperationException($"{film.name}: the hand knows no {word[0]}");
                    }
                }

                static Key Named(string key) => key switch
                {
                    "Shift" => Key.LeftShift, "Ctrl" => Key.LeftCtrl, "Alt" => Key.LeftAlt, "Esc" => Key.Escape,
                    _ => Enum.Parse<Key>(key.Length==1 && char.IsDigit(key[0]) ? "Digit"+key : key)
                };

                static IEnumerator Wait(float seconds)
                {
                    for (int n=Mathf.RoundToInt(seconds*30);n>0;n--) yield return null;
                }

                // Down for a tenth of a second, as a finger is.
                IEnumerator Tap(int times,bool secondary=false,Key modifier=Key.None)
                {
                    if (modifier!=Key.None)
                    {
                        (held,stroke)=(new[]{modifier},modifier.ToString().Replace("Left",""));
                        for (int i=0;i<3;i++) yield return null;
                    }
                    while (times-->0)
                    {
                        (left,right)=secondary ? (left,true) : (true,right);
                        for (int i=0;i<3;i++) yield return null;
                        (left,right)=secondary ? (left,false) : (false,right);
                        for (int i=0;i<3;i++) yield return null;
                    }
                    (held,stroke)=(Array.Empty<Key>(),"");
                }

                IEnumerator Stroke(Key[] chord,string label)
                {
                    stroke=label;
                    for (int n=1;n<=chord.Length;n++)
                    {
                        held=chord[..n];
                        for (int i=0;i<2;i++) yield return null;
                    }
                    yield return null;
                    held=Array.Empty<Key>();
                    yield return null;
                    stroke="";
                }

                IEnumerator Keep(Key key,float seconds)
                {
                    (held,stroke)=(new[]{key},key.ToString().Replace("Arrow",""));
                    for (int n=Mathf.RoundToInt(seconds*30);n>0;n--) yield return null;
                    (held,stroke)=(Array.Empty<Key>(),"");
                }

                IEnumerator Slide(Vector2 way,float seconds)
                {
                    int count=Mathf.Max(1,Mathf.RoundToInt(seconds*30));
                    for (int i=1;i<=count;i++)
                    {
                        slide=way*(Mathf.SmoothStep(0,1,i/(float)count)-Mathf.SmoothStep(0,1,(i-1)/(float)count));
                        yield return null;
                    }
                }

                IEnumerator Roll(float notches,float seconds)
                {
                    int count=Mathf.Max(1,Mathf.RoundToInt(seconds*30)), turned=0;
                    for (int i=1;i<=count;i++)
                    {
                        int due=Mathf.RoundToInt(Mathf.Abs(notches)*i/count);
                        wheel=(due-turned)*Mathf.Sign(notches);
                        turned=due;
                        yield return null;
                    }
                }

                // Smallest jerk, on a slight bow, and the last centimetres track a mark that moves.
                IEnumerator Go(string[] place)
                {
                    float? wish=null;
                    // Only what is left over behind the place is a time.
                    int size=place[0] switch { "ground" or "house" or "chart" or "picture" => 3, "enemy" => place.Length>=3 ? 3 : 1, "button" => place.Length>2 ? 3 : 2, _ => 2 };
                    if (place.Length>size) (wish,place)=(Number(place[size]),place[..size]);
                    var find=Place(place);
                    var from=spot;
                    float far=(find()-from).magnitude, mark=24*lens.pixelHeight/900f;
                    int count=Mathf.Max(4,Mathf.RoundToInt((wish ?? .12f+.14f*Mathf.Log(1+far/mark,2))*30));
                    for (int i=1;i<=count;i++)
                    {
                        float s=i/(float)count, e=s*s*s*(10+s*(-15+6*s));
                        var way=find()-from;
                        spot=from+way*e+new Vector2(-way.y,way.x)*(.045f*Mathf.Sin(Mathf.PI*e));
                        yield return null;
                    }
                }

                static Vector2 Seen(Vector3 world) => lens.WorldToScreenPoint(world);
                static Vector2 Ground(Vector2 p,float up=0) => Seen(p.World(game.Map.Elevation(p)+up));

                Func<Vector2> Place(string[] w)
                {
                    Vector2 At(int i) => new(Number(w[i]),Number(w[i+1]));
                    switch (w[0])
                    {
                        case "ground": { var p=At(1); return () => Ground(p); }
                        case "house":
                        {
                            var p=At(1);
                            var house=game.Structures.Where(b => b.Capacity>0 && !b.Collapsed).OrderBy(b => (b.Center-p).sqrMagnitude).First();
                            return () => Ground(house.Center,house.Eaves*.5f);
                        }
                        case "strip": { int id=Squad(w[1]).Id; return () => hud.ShortcutPoint(id); }
                        case "unit": { var g=Squad(w[1]); return () => Seen(field.View.Anchor(g)); }
                        case "enemy":
                        {
                            var near=w.Length>2 ? At(1) : rig.Focus;
                            Require(field.View.EnemyPoses.Count>0 ? null : $"{film.name}: no enemy in sight at {picture/30f:F1} s");
                            int key=field.View.EnemyPoses.Where(e => !e.Motion.Dead).OrderBy(e => (e.Motion.Position-near).sqrMagnitude).First().Key;
                            var last=spot;
                            return () => field.View.TargetBounds(key,out var body,out var box) ? last=Seen(body.TransformPoint(box.center)) : last;
                        }
                        case "button":
                        {
                            var action=Enum.Parse<Action>(w[1]);
                            if (w.Length<3 || w[2]!="*")
                            {
                                int id=w.Length<3 ? 0 : int.TryParse(w[2],out int given) ? given : (int)Enum.Parse<FieldOp>(w[2]);
                                return () => hud.ControlCenter(action,id);
                            }
                            int first=hud.hits.Find(h => h.action==action).id;
                            return () => hud.ControlCenter(action,first);
                        }
                        case "town": { int id=(int)Number(w[1]); return () => hud.ControlCenter(Action.TownLabel,id); }
                        case "chart": { var p=At(1); return () => hud.ChartPixel(p); }
                        case "picture": { var p=At(1); return () => new Vector2(p.x*lens.pixelWidth,(1-p.y)*lens.pixelHeight); }
                        default: throw new InvalidOperationException($"{film.name}: the hand knows no place called {w[0]}");
                    }
                }

                // As the player sees them: by what they reported.
                Group Squad(string who)
                {
                    var all=game.OwnGroups.Where(g => g.Ready && !g.Safe && g.LostAt<0 && g.Present>0).ToList();
                    if (who=="same") return all.First(g => g.Id==taken[^1]);
                    if (who=="other") return Take(all.Where(g => !taken.Contains(g.Id)).OrderBy(g => (g.Position-rig.Focus).sqrMagnitude).First());
                    if (who[0]=='#') return Take(all.First(g => g.Number==who[1..]));
                    var middle=rig.Focus;
                    bool far=false;
                    IEnumerable<Group> fit=all;
                    foreach (var word in who.Split('+'))
                        if (word=="far") far=true;
                        else if (word=="new") fit=fit.Where(g => !taken.Contains(g.Id));
                        else if (word.Contains(':')) { var p=word.Split(':').Select(Number).ToArray(); middle=new(p[0],p[1]); }
                        else fit=fit.Where((Func<Group,bool>)(word switch
                        {
                            "fire" => g => g.UnderFire || g.FireFrom!=0 || g.PinnedDown, "wounded" => g => g.Wounded>0 || g.Damaged,
                            "fit" => g => g.Wounded==0 && !g.Damaged && !g.UnderFire, "foot" => g => g.Stats.Human, "armour" => g => !g.Stats.Human,
                            _ => g => g.Role==Enum.Parse<Role>(word)
                        }));
                    var found=fit.OrderBy(g => (far ? -1 : 1)*(g.Position-middle).sqrMagnitude).FirstOrDefault();
                    if (found==null)
                    {
                        Debug.Log($"VIEW {film.name}: {picture/30f:F2} s, nobody is {who}. The nearest squad stands in for them");
                        found=all.OrderBy(g => (g.Position-middle).sqrMagnitude).First();
                    }
                    return Take(found);
                }

                Group Take(Group g) { taken.Add(g.Id); return g; }

                // The view moves as a player moves it, without a jump at either end.
                IEnumerator Turn(string[] w)
                {
                    bool place=float.TryParse(w[1],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out _);
                    var goal=place ? new Vector2(Number(w[1]),Number(w[2])) : default;
                    var squad=place ? null : Squad(w[1]);
                    int next=place ? 3 : 2;
                    float length=1.5f;
                    if (w[0]=="follow") length=Number(w[next++]);
                    var (from,wide)=(rig.Focus,rig.Span);
                    float span=w.Length>next ? Number(w[next++]) : wide;
                    if (w[0]=="look" && w.Length>next) length=Number(w[next]);
                    int count=Mathf.Max(1,Mathf.RoundToInt(length*30)), ease=w[0]=="follow" ? Mathf.Min(count,45) : count;
                    for (int i=1;i<=count;i++)
                    {
                        float t=Mathf.SmoothStep(0,1,Mathf.Min(1,i/(float)ease));
                        rig.Frame(Vector2.Lerp(from,squad?.Position ?? goal,t),wide*Mathf.Pow(span/wide,t));
                        yield return null;
                    }
                }
            }
        }
    }
}
#endif
