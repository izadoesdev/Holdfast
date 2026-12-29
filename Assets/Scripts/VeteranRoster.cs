using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace Siltline
{
    // The file holds careers, never a Person or the experience used in combat.
    internal sealed class VeteranRoster
    {
        internal sealed class Veteran
        {
            public string Name, Call, RescuedAt, FellAt;
            public Condition Health;
            public Role Role;
            public int Seat, Rank, Battles, Kills, Saved, Vehicles, Wounds;

            internal int Joined;
            [JsonProperty] internal int PortraitKey { get; private set; }=-1;
            [JsonProperty, System.ComponentModel.DefaultValue(-1)] internal int Slot=-1;
            bool keepPortrait=true;
            // A standalone roster spans unrelated battles, so its keys are local to the latest report.
            [UnityEngine.Scripting.Preserve]
            public bool ShouldSerializePortraitKey() => keepPortrait && PortraitKey>=0;

            internal void FinishTour(int key,bool war)
            {
                keepPortrait=war;
                PortraitKey=key;
                bio=null;
            }

            string bio;
            internal string Bio
            {
                get
                {
                    if (bio!=null) return bio;
                    string text=$"{Profile.Grades[Rank].name} {Name} · {Call} · {Battles} battle"+(Battles==1 ? "" : "s");
                    if (Kills>0) text+=$" · {Kills} kill"+(Kills==1 ? "" : "s");
                    if (Vehicles>0) text+=$" · {Vehicles} vehicles destroyed";
                    if (Saved>0) text+=$" · {Saved} saved";
                    if (Wounds>0) text+=$" · Wounded {Wounds}×";
                    if (RescuedAt!=null) text+=" · Rescued at "+RescuedAt;
                    return bio=text;
                }
            }
        }

        internal sealed class Roll
        {
            public List<Veteran> Ready=new(), Memorial=new(), Missing=new();
            internal bool Valid => Check(Ready) && Check(Memorial) && Check(Missing);

            static bool Check(List<Veteran> list) => list!=null && list.TrueForAll(v=>v!=null &&
                !string.IsNullOrWhiteSpace(v.Name) && !string.IsNullOrWhiteSpace(v.Call) &&
                (uint)v.Rank<Profile.Grades.Length && Profile.Find(v.Role)!=null && v.Seat>=-1 &&
                v.Health is Condition.Fit or Condition.Injured or Condition.Unable &&
                v.Battles>=0 && v.Kills>=0 && v.Vehicles>=0 && v.Wounds>=0 && v.Saved>=0);
        }

        // This muster only, before unused reserves return and the oldest memorials leave the file.
        internal readonly Roll Served=new();
        readonly BattleLog log;
        readonly string path;
        readonly Dictionary<(int key,int seat),Veteran> stationed=new();
        readonly List<Veteran> reserve;
        int teams, transfers;
        readonly ShortWar.Squad[] returning;
        readonly HashSet<int> vacancies=new();
        internal readonly Roll FileRoll;
        internal string Summary { get; private set; }

        internal static VeteranRoster Open(Skirmish game)
        {
            if (game.Rules.Contest.Sandbox || game.Rules.AiMask!=(1<<game.Rules.TeamCount)-2 || SavedOptions.Check) return null;
            string path=SavedOptions.File(FileName(game.Own.Faction));
            return path==null ? null : new VeteranRoster(game,path);
        }

        internal static string FileName(Faction faction) => $"Veterans-{faction}.json";

        internal VeteranRoster(Skirmish game,string path,Roll roll=null,bool regroup=false,ShortWar.Squad[] returning=null)
        {
            this.path=path;
            this.returning=returning;
            log=game.BattleEvents;
            log.Rejoined=new();
            FileRoll=roll ?? Read(path);
            reserve=FileRoll.Ready.OrderByDescending(v=>v.RescuedAt!=null).ToList();
            if (regroup) foreach (var v in reserve) if (v.Health==Condition.Injured) v.Health=Condition.Fit;
            Muster(game);
        }

        static Roll Read(string path)
        {
            try
            {
                if (File.Exists(path) && JsonConvert.DeserializeObject<Roll>(File.ReadAllText(path)) is Roll roll &&
                    roll.Valid) return roll;
            }
            catch (JsonException) {}
            catch (IOException) {}
            catch (UnauthorizedAccessException) {}
            return new Roll();
        }

        internal void Clear()
        {
            if (path!=null) File.Delete(path);
            log.Identities.Clear();
            log.Rejoined=null;
            stationed.Clear();
            reserve.Clear();
            FileRoll.Ready.Clear();
            FileRoll.Memorial.Clear();
            FileRoll.Missing.Clear();
            Summary="Roster cleared";
        }

        internal bool BelongsTo(Skirmish game) => log==game?.BattleEvents;
        internal Veteran At(int key,int seat=-1) => stationed.TryGetValue((key,seat),out var veteran) ? veteran : null;
        internal string Biography(int key,int seat=-1) => At(key,seat) is { Battles:>0 } veteran ? veteran.Bio : null;

        // Muster in section order, independent of what the player hovered or how often the HUD drew.
        internal void Muster(Skirmish game)
        {
            if (log!=game.BattleEvents || Summary!=null) return;
            var army=game.Teams(game.Viewer);
            for (;teams<army.Count;teams++)
            {
                var team=army[teams];
                var former=returning!=null && teams<returning.Length ? returning[teams] : null;
                if (team.Stats==Profile.Crewman)
                {
                    var crew=team.Leader;
                    var original=At(crew.LeftHull.Key,crew.CrewSeat);
                    Post(crew.Key,-1,original ?? new Veteran { Name=crew.Name, Rank=PersonReport.Rank(crew.Experience) });
                    continue;
                }
                foreach (var p in team.People)
                {
                    if (team.Stats.Human)
                    {
                        // Continuing an older save can start after a replacement took this slot.
                        int key=p.Key;
                        if (game.PersonIndex(key)!=key)
                            foreach (var e in log)
                                if (e.Kind==BattleOutcome.Killed && e.Victim.Side==team.Side &&
                                    e.Victim.Unit==team.Id && e.Victim.Slot==p.Slot) { key=e.Victim.Key; break; }
                        if (former!=null && (former.Vacant & (1<<p.Slot))!=0) { vacancies.Add(key); continue; }
                        Seat(key,-1,p.Slot);
                    }
                    else for (int seat=0;seat<team.CrewSize;seat++) Seat(p.Key,seat);
                }

                void Seat(int key,int seat,int slot=-1)
                {
                    if (seat<=0 && log.Rejoined.TryGetValue(key,out int previous) && At(previous) is Veteran rescued)
                    {
                        Post(key,seat,rescued);
                        return;
                    }
                    bool Eligible(Veteran v) => v.Role==team.Role && v.Seat==seat && (path!=null ||
                        v.Health==Condition.Fit || v.Health==Condition.Injured && game.Ticks==0);
                    int i=reserve.FindIndex(v=>Eligible(v) && (former==null ? v.Call==team.Call :
                        v.Call==former.Call && v.Slot==slot));
                    if (i<0 && former==null) i=reserve.FindIndex(Eligible);
                    if (i<0) return;
                    Post(key,seat,reserve[i]);
                    reserve.RemoveAt(i);
                }
            }
            if (transfers==log.Rejoined.Count) return;
            transfers=log.Rejoined.Count;
            foreach (var (key,old) in log.Rejoined)
            {
                var (side,unit)=game.ContactUnit(key);
                if (side==game.Viewer && At(old) is Veteran veteran && At(key)==null && At(key,0)==null)
                    Post(key,army[unit].Stats.Human ? -1 : 0,veteran);
            }

            void Post(int key,int seat,Veteran v)
            {
                stationed[(key,seat)]=v;
                if (v.Battles==0) return;
                int slot=game.PersonIndex(key);
                v.Joined=slot<0 ? 0 : PersonReport.Rank(game.People[slot].Experience);
                if (returning==null && path==null && v.Health==Condition.Injured && seat<0 && slot>=0 && game.Ticks==0)
                {
                    var p=game.People[slot];
                    p.ApplyWound(false,-1,1,-1,default);
                    p.Team.LocalReports[p.Slot]=new PersonReport(p,0);
                    game.OwnDesk.Receive(new RollCall(p.Team,0),0,fromRadio:true);
                }
                if (seat<0) log.Identities[key]=(v.Name,v.Rank,v.Joined);
            }
        }

        internal static void Write(string path,string json)
        {
            string temp=path+".tmp";
            File.WriteAllText(temp,json);
            if (File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
        }

        internal bool Finish(Skirmish game)
        {
            if (game.Winner==0 || log!=game.BattleEvents || Summary!=null) return false;
            Muster(game);
            var army=game.Teams(game.Viewer);
            var outOfHull=army.Where(t=>t.Stats==Profile.Crewman).Select(t=>t.Leader)
                .ToDictionary(p=>(p.LeftHull.Key,p.CrewSeat));
            var moved=new HashSet<int>(log.Rejoined.Values);
            var deeds=log.Where(e=>e.Actor.Side==game.Viewer && BattleReport.Deed(game,e)).GroupBy(e=>e.Actor.Key)
                .ToDictionary(g=>g.Key,g=>new BattleReport.Record(g));
            var wounds=log.Where(e=>e.Victim.Side==game.Viewer && e.Kind==BattleOutcome.Wounded)
                .ToLookup(e=>(e.Victim.Key,e.Seat));
            var ready=FileRoll.Ready;
            ready.Clear();
            foreach (var team in army)
            {
                if (team.Stats==Profile.Crewman) continue;
                foreach (var lost in game.OwnGroups[team.Id].Fallen)
                    if (game.PersonIndex(lost.Key)<0) Record(team,lost.Key,lost.MusterName,lost.GradeIndex,true);
                foreach (var p in team.People)
                {
                    int rank=PersonReport.Rank(p.Experience);
                    if (team.Stats.Human) Record(team,p.Key,p.Name,rank,p.Health==Condition.Dead);
                    else for (int seat=0;seat<team.CrewSize;seat++)
                    {
                        if (outOfHull.TryGetValue((p.Key,seat),out var crew))
                            Record(crew.Team,crew.Key,crew.Name,PersonReport.Rank(crew.Experience),crew.Health==Condition.Dead,seat,p.Key);
                        else Record(team,p.Key,Section.Surname(game.Own.Faction,team.ScanStart+seat),rank,p.HullFinished,seat);
                    }
                }
            }
            ready.AddRange(reserve);
            int count=ready.Count;
            if (path!=null && FileRoll.Memorial.Count>12) FileRoll.Memorial.RemoveRange(0,FileRoll.Memorial.Count-12);
            try
            {
                // A war saves the roll with the vehicles in a single checkpoint.
                if (path!=null) Write(path,JsonConvert.SerializeObject(FileRoll,new JsonSerializerSettings { DefaultValueHandling=DefaultValueHandling.Ignore }));
                Summary=count==1 ? "1 veteran ready" : $"{count} veterans ready";
                if (FileRoll.Missing.Count>0) Summary+=$" · {FileRoll.Missing.Count} missing / POW";
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                Summary="Veteran roster could not be saved";
                return false;
            }

            void Record(Section team,int key,string name,int rank,bool killed,int seat=-1,int hull=-1)
            {
                if (vacancies.Contains(key)) return;
                var v=At(key,hull<0 ? seat : -1) ?? new Veteran { Name=name };
                v.Rank=v.Battles==0 ? rank : PersonReport.ServiceRank(v.Rank,v.Joined,rank);
                Credit(key,hull<0 ? seat : -1);
                if (hull>=0)
                {
                    Credit(hull,seat);
                    if (team.Safe && !team.Surrendered) v.RescuedAt=Vale.Title(game.Map.Layout.Id);
                    if (moved.Contains(key)) return;
                }
                v.Call=team.Call;
                v.Role=hull<0 ? team.Role : team.Leader.LeftHull.Team.Role;
                v.Seat=seat;
                if (path==null)
                {
                    int slot=seat<0 ? game.PersonIndex(key) : -1;
                    if (slot>=0) v.Slot=game.People[slot].Slot;
                    else if (seat<0 && team.Role==Role.Specialist)
                        foreach (var e in log) if (e.Kind==BattleOutcome.Killed && e.Victim.Key==key) { v.Slot=e.Victim.Slot; break; }
                    var health=slot>=0 ? game.People[slot].Health : Condition.Fit;
                    v.Health=health is Condition.Injured or Condition.Unable ? health : Condition.Fit;
                    if (killed) v.FellAt=Vale.Title(game.Map.Layout.Id);
                }
                v.FinishTour(seat<0 ? key : -1,path==null);
                (killed ? Served.Memorial : team.Surrendered ? Served.Missing : Served.Ready).Add(v);
                if (killed) FileRoll.Memorial.Add(v);
                else if (team.Surrendered) FileRoll.Missing.Add(v);
                else { ++v.Battles; ready.Add(v); }

                void Credit(int actor,int station)
                {
                    v.Wounds+=wounds[(actor,station)].Count();
                    if (!deeds.TryGetValue(actor,out var record)) return;
                    v.Kills+=record.Kills;
                    v.Saved+=record.Saved;
                    v.Vehicles+=record.Destroyed;
                }
            }
        }
    }
}
