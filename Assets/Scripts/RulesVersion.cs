using UnityEngine;
using System;
using System.Globalization;
#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
#endif

namespace Siltline
{
    // Two players compute every battle for themselves, so both need the same rules. This number says which ones a copy has:
    // it comes from the code of the rules and of the network, and from the data the rules read (RuleData).
    // The editor works it out, a build carries it along. Comments, spacing, pictures, sounds and checks don't change it.
    static class RulesVersion
    {
        const string Asset="Rules";
        static ushort? number;
        internal static ushort Number => number ??= Application.isEditor ? Compute() : Built();

        static ushort Built() => Resources.Load<TextAsset>(Asset) is { } text && text
            ? ushort.Parse(text.text,NumberStyles.HexNumber,CultureInfo.InvariantCulture)
            : throw new InvalidOperationException("This build doesn't say which rules it has");

#if !UNITY_EDITOR
        static ushort Compute() => throw new NotSupportedException();
#else
        // What crosses the network or lies in a saved battle.
        static readonly string[] network={ "LanLink.cs","LanSession.cs","BattleResume.cs","FriendInvite.cs","FriendTls.cs" };

        internal static ushort Compute()
        {
            using var sha=SHA256.Create();
            string Digest(string name,byte[] data) => name+" "+Convert.ToBase64String(sha.ComputeHash(data));
            string Text(string name,string text) => Digest(name,Encoding.UTF8.GetBytes(text));
            string scripts=Path.Combine(Application.dataPath,"Scripts");
            // A file may get another name or place, so code goes in without them.
            var parts=Directory.GetFiles(Path.Combine(scripts,"Simulation"),"*.cs",SearchOption.AllDirectories)
                .Concat(network.Select(file=>Path.Combine(scripts,file))).Select(file=>
                {
                    string code=Code(File.ReadAllText(file));
                    if (code.Contains("Resources.") && Path.GetFileName(file)!="RuleData.cs")
                        throw new InvalidOperationException(file+" loads data past RuleData, so the network version would miss it");
                    return Text("",code);
                }).ToList();
            foreach (var path in RuleData.Texts)
                parts.Add(Digest(path,RuleData.Text(path).GetData<byte>().ToArray()));
            foreach (var name in RuleData.Models)
                parts.Add(Text(name,RuleData.Model(name) is { } model && model ? string.Join("\n",Enumerable.Range(0,model.transform.childCount).Select(i=>
                {
                    var part=model.transform.GetChild(i);
                    var at=RuleData.Place(part)*10000;
                    return FormattableString.Invariant($"{part.name} {at.x:F0} {at.y:F0} {at.z:F0}");
                })) : ""));
            parts.Sort(StringComparer.Ordinal);
            var all=sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",parts)));
            return (ushort)(all[0]<<8|all[1]);
        }

        // Texts in the code stay as they are, comments and space between two signs go.
        static readonly Regex texts=new(@"(?<text>\$?@\$?""(?:[^""]|"""")*""|\$?""(?:\\.|[^""\\\n])*""|'(?:\\.[0-9a-fA-F]*|[^'\\])')|(?://[^\n]*|/\*.*?\*/|\s+)+",
            RegexOptions.Singleline);
        internal static string Code(string source)
        {
            static bool Word(char c) => char.IsLetterOrDigit(c) || c=='_';
            source=source.Trim('\uFEFF',' ','\n');
            return texts.Replace(source,gap =>
            {
                if (gap.Groups["text"].Success) return gap.Value;
                int end=gap.Index+gap.Length;
                if (gap.Index==0 || end==source.Length) return "";
                char before=source[gap.Index-1], after=source[end];
                return Word(before) && Word(after) || before==after && before is '+' or '-' ? " " : "";
            });
        }

        // Only for the length of a build. The editor itself never reads it.
        static readonly string file="Assets/Resources/"+Asset+".txt";
        internal static void Write()
        {
            string number=Compute().ToString("X4");
            File.WriteAllText(file,number);
            UnityEditor.AssetDatabase.ImportAsset(file);
            Debug.Log("Siltline network version "+number);
        }
        internal static void Remove() => UnityEditor.AssetDatabase.DeleteAsset(file);
#endif
    }
}
