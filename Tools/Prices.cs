// Compile with the simulation. Read the recorder's RESULT, MADE and KILL rows in any order.
// Print reviewable initializers for Profile.CostFor. Never rewrite the roster on a trial run.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Siltline;

static class Prices
{
    static readonly Faction[] Armies={Faction.Union,Faction.Frontier,Faction.China,Faction.FreeTowns};

    static void Main(string[] files)
    {
        var games=new HashSet<(string map,string seed,string pair)>();
        var sides=new HashSet<((string,string,string),Faction)>();
        var made=new HashSet<((string,string,string) game,Faction army,Role role)>();
        var count=new Dictionary<(Faction,Role),int>();
        var credit=new Dictionary<(Faction,Role),int>();
        var losses=new List<((string,string,string) game,Faction army,Role role,int value)>();
        var builds=new HashSet<string>();
        foreach (var line in files.SelectMany(File.ReadLines))
        {
            var f=line.Split('\t');
            if (f[0] is not ("RESULT" or "MADE" or "KILL")) throw new InvalidDataException("Expected RESULT, MADE or KILL");
            var game=(f[1],f[2],f[3]);
            if (f[0]=="RESULT")
            {
                if (!games.Add(game) || f[7] is not ("1" or "-1")) throw new InvalidDataException("Duplicate or open game "+game);
                if (f[1] is not ("F" or "R") || f[3].Length!=2 || f[3][0]==f[3][1] || f[3].Any(c=>!"URCT".Contains(c)))
                    throw new InvalidDataException("Unknown map or matchup "+game);
                foreach (char seat in f[3]) sides.Add((game,Armies["URCT".IndexOf(seat)]));
                foreach (var field in f) if (field.StartsWith("build ")) builds.Add(field.Split(':').Last());
            }
            else if (f[0]=="MADE")
            {
                var army=Enum.Parse<Faction>(f[4]);
                var role=Enum.Parse<Role>(f[5]);
                var profile=Profile.Find(role);
                int n=int.Parse(f[6]);
                if (n<=0 || profile.CostFor(army)!=int.Parse(f[7]) || (profile.Human ? profile.Members : 0)!=int.Parse(f[8]))
                    throw new InvalidDataException($"Wrong roster or count for {army} {role} in {game}");
                if (!made.Add((game,army,role))) throw new InvalidDataException("Duplicate delivery row "+game);
                count[(army,role)]=count.GetValueOrDefault((army,role))+n;
            }
            else if (f[8] is not ("own" or "?") && f[8]!=f[5] && f[9]!="")
            {
                var victim=Enum.Parse<Faction>(f[5]);
                var unit=Profile.Find(Enum.Parse<Role>(f[6]));
                int value=f[7] switch {
                    "man" when unit.Human=>unit.ReplacementCostFor(victim),
                    "hull" when !unit.Human=>unit.CostFor(victim),
                    _=>throw new InvalidDataException("Unexpected loss "+game)
                };
                losses.Add((game,Enum.Parse<Faction>(f[8]),Enum.Parse<Role>(f[9]),value));
            }
        }
        var groups=games.GroupBy(g=>(g.map,g.pair)).ToArray();
        if (builds.Count>1 || groups.Length!=2*Armies.Length*(Armies.Length-1) ||
            groups.Any(g=>g.Count()!=groups[0].Count()) || !sides.SetEquals(made.Select(m=>(m.game,m.army))))
            throw new InvalidDataException("Need one balanced build, both maps and seats, with both armies recorded");
        foreach (var loss in losses)
        {
            if (!made.Contains((loss.game,loss.army,loss.role))) throw new InvalidDataException("Missing attacker "+loss);
            var key=(loss.army,loss.role);
            credit[key]=credit.GetValueOrDefault(key)+loss.value;
        }
        Console.WriteLine($"{games.Count} games. US, Russia, China, Rebels. Each input is (price, fielded, credit).");
        foreach (var role in new[]{Role.Line,Role.Guard,Role.AntiArmor,Role.Sniper,Role.Specialist,
            Role.Mortar,Role.Drone,Role.AirDefense,Role.Tank,Role.IFV})
        {
            var row=Armies.Select(a=>(Profile.Find(role).CostFor(a),count.GetValueOrDefault((a,role)),
                credit.GetValueOrDefault((a,role)))).ToArray();
            string data=string.Join(",",row.Select(r=>r.ToString()));
            if (row.Any(r=>r.Item2==0 || r.Item3==0)) Console.WriteLine($"{role} keep, incomplete returns {data}");
            else Console.WriteLine($"{role} {Profile.Measured(row[0],row[1],row[2],row[3])} prices=Measured({data}),");
        }
    }
}
