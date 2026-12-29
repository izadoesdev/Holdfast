using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Siltline.Editor
{
    using OrderRow=FieldGame.OrderRow;

    public static class GuideCheck
    {
        // Standalone checks and builds read the same compiled rows. No second editor during a build.
        public static void Export()
        {
            var args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-guideOutput");
            if (at<0 || at+1>=args.Length) throw new ArgumentException("Missing -guideOutput path");
            Write(args[at+1]);
        }

        internal static void Run(string[] args)
        {
            int at=Array.IndexOf(args,"-guide");
            if (at<0) return;
            if (at+2>=args.Length) throw new ArgumentException("Missing -guide interpreter or script");
            string file=Path.GetTempFileName();
            try
            {
                Write(file);
                var start=new ProcessStartInfo(args[at+1],$"test_guide.py --compiled \"{file}\"")
                {
                    WorkingDirectory=Path.GetDirectoryName(args[at+2]),
                    UseShellExecute=false, RedirectStandardError=true
                };
                using var process=Process.Start(start);
                string report=process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode!=0) throw new InvalidOperationException("Guide check failed\n"+report);
            }
            finally { File.Delete(file); }
        }

        static void Write(string path)
        {
            using var output=new StreamWriter(path);
            foreach (var town in Vale.Load().towns)
                output.WriteLine(FormattableString.Invariant($"town\t{town.name}\t{town.x:R}\t{town.y:R}"));
            foreach (var row in OrderRow.Keys)
                output.WriteLine($"key\t{row.Action}\t{row.Key}\t{row.Fixed}");
            foreach (var action in new[]{Action.FitNearby,Action.SnapFree})
                output.WriteLine($"preview\t{OrderRow.Keys[OrderRow.Of(action).Slot].Key}");
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                var force=new Force(1,default,"Guide",0,faction);
                foreach (var unit in Profile.Orders)
                {
                    if (unit!=Profile.Runner && !force.Offers(unit)) continue;
                    string name=unit==Profile.FieldBus ? "FieldBus" : unit==Profile.Runner ? "Runner" : unit.CardPose;
                    output.WriteLine($"price\t{faction}\t{name}\t{unit.CostFor(faction)}");
                }
                output.WriteLine($"price\t{faction}\tFlight\t{force.Aircraft.Price}");
            }
            const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|
                BindingFlags.Instance|BindingFlags.DeclaredOnly;
            foreach (var assembly in new[]{typeof(Profile).Assembly,typeof(OrderRow).Assembly}.Distinct())
                foreach (var type in assembly.GetTypes())
                    if (type.Namespace=="Siltline" && !type.Name.StartsWith("<"))
                        output.WriteLine($"type\t{type.Name}\t"+string.Join("\t",type.GetMembers(flags).Select(m=>m.Name)));
        }
    }
}
