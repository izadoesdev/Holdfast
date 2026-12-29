using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Siltline
{
    // The men of one army and everything each of them recorded. Art/voices.py
    // writes the list from Art/radio_script.tsv, so a line can be offered only
    // if somebody has said it.
    //
    // A line is one to three bursts, each performed in one breath with its own
    // direction, distance or place in it. Nothing is joined inside a burst.
    // Unit names are bursts of their own, since every team answers to one.
    internal sealed class VoiceBank
    {
        internal sealed class Line
        {
            public string State;
            public int Variant;
            // A stumble, a half sentence, a word to the man beside him.
            public bool Untidy;
            // He speaks for the men around him too.
            public bool We;
            // An assault or a drill for a whole squad. Teams of two or three
            // borrow a squad leader's voice, not these.
            public bool Squad;
            // Rolling, parking and calling to the driver, which nobody does in a helicopter.
            public bool Drives;
            // The hull has held. True as well when nothing came through.
            public bool Holds;
            public string[] Spoken, English;
            // What tells one wording from another on the net.
            public string Wording;
            public bool IsName(int burst) => Spoken[burst].StartsWith("{unit}",System.StringComparison.Ordinal);
        }

        // One man's recording of one breath.
        internal sealed class Take
        {
            public string Name;
            public float Seconds;
            public string Path;
            internal ResourceRequest Load() => Resources.LoadAsync<AudioClip>(Path);
        }

        readonly Dictionary<string,List<Line>> lines=new();
        readonly Dictionary<string,List<string>> posts=new();
        readonly Dictionary<string,Take> takes=new();
        // What a caption calls a place or a target.
        readonly Dictionary<string,string> words=new();
        static readonly List<Line> none=new();

        internal bool Ready => lines.Count>0 && posts.Count>0;
        internal IReadOnlyList<Line> this[string key] => lines.TryGetValue(key,out var found) ? found : none;

        const string InterimFolder="Field/Voices/Interim";
        internal readonly bool Interim;
        internal readonly string Lookout, OtherLookout;
        internal IEnumerable<Take> Recordings => takes.Values;

        internal static VoiceBank Load(Faction army)
        {
            string folder="Field/Voices/"+army;
            var list=Resources.Load<TextAsset>(folder+"/Lines");
            return list ? new VoiceBank(folder,list.text)
                : new VoiceBank(InterimFolder,Resources.Load<TextAsset>(InterimFolder+"/Lines")?.text);
        }

        internal VoiceBank(string folder,string list)
        {
            Interim=folder==InterimFolder;
            if (list==null) return;
            // An unnamed lookout, one complete warning without a claim about shells or bombs.
            int warning,alternate;
            (Lookout,warning,OtherLookout,alternate)=folder switch
            {
                "Field/Voices/Union" => ("Medic",3,"SquadA",1),
                "Field/Voices/Frontier" => ("SquadB",2,"SquadC",4),
                "Field/Voices/FreeTowns" => ("SquadC",5,"SquadA",3),
                "Field/Voices/China" => ("SquadB",2,null,-1),
                InterimFolder => ("Field0",0,null,-1),
                _ => (null,-1,null,-1)
            };
            foreach (var row in list.Split('\n'))
            {
                if (row.Length==0) continue;
                var cells=row.TrimEnd('\r').Split('\t');
                switch (cells[0])
                {
                    case "man" when cells.Length==3:
                        if (!posts.TryGetValue(cells[2],out var men)) posts.Add(cells[2],men=new List<string>());
                        men.Add(cells[1]);
                        break;
                    case "word" when cells.Length==3:
                        words.Add(cells[1],cells[2]);
                        break;
                    case "line" when cells.Length==7:
                        if (!lines.TryGetValue(cells[1],out var all)) lines.Add(cells[1],all=new List<Line>());
                        var line=new Line { Variant=int.Parse(cells[2]), State=cells[3], Wording=cells[1]+cells[2],
                            Untidy=cells[4].Contains("untidy"), We=cells[4].Contains("we"), Squad=cells[4].Contains("squad"), Drives=cells[4].Contains("drives"), Holds=cells[4].Contains("holds"),
                            Spoken=cells[5].Split(" | "), English=cells[6].Split(" | ") };
                        if (line.Spoken.Length!=line.English.Length) goto default;
                        all.Add(line);
                        if (cells[1]=="Incoming" && line.Variant==warning) lines["Overhead"]=new List<Line> { line };
                        if (cells[1]=="Incoming" && line.Variant==alternate) lines["OtherWarning"]=new List<Line> { line };
                        break;
                    case "clip" when cells.Length==3:
                        takes.Add(cells[1],new Take { Name=cells[1], Path=folder+"/"+cells[1],
                            Seconds=float.Parse(cells[2],System.Globalization.CultureInfo.InvariantCulture) });
                        break;
                    default: throw new InvalidDataException("Invalid voice list: "+row);
                }
            }
            // A survivor reports for himself. Cast him once, with a voice that can say he made it alone.
            if (posts.TryGetValue("Squad",out var squad) && lines.TryGetValue("Home",out var home))
            {
                var survivors=squad.FindAll(man=>home.Exists(line=>!line.We && Find(man,line,0,"")!=null));
                if (survivors.Count>0) posts["Survivor"]=survivors;
            }
        }

        // Teams of one kind share its men in turn, so a squad keeps its voice all match.
        internal string Man(string post,int serial)
        {
            if (!posts.TryGetValue(post,out var men) && !posts.TryGetValue("Squad",out men)) return null;
            return men[(serial+men.Count-1)%men.Count];
        }

        // What this man recorded of this burst with these words in it, or null.
        internal Take Find(string man,Line line,int burst,string value) =>
            takes.TryGetValue($"{man}/{line.Wording}_{burst}"+(value.Length==0 ? "" : "_"+value),out var take) ? take : null;

        internal string Caption(string word) => words.TryGetValue(word,out var caption) ? caption : word;

        // A qualifier changes the reading, not the slot used to find the clip or caption.
        static string Slot(string template,ref int start)
        {
            int end=template.IndexOf('}',start);
            int colon=template.IndexOf(':',start,end-start);
            var slot=template.Substring(start+1,(colon<0 ? end : colon)-start-1);
            start=end;
            return slot;
        }

        // The words of one burst for the caption. A name keeps its spelling on the map.
        internal static void Fill(StringBuilder to,string template,System.Func<string,string> value)
        {
            for (int i=0;i<template.Length;i++)
            {
                if (template[i]!='{') { to.Append(template[i]); continue; }
                string word=value(Slot(template,ref i));
                bool opens=to.Length==0 || to[^1]==' ' && to.Length>1 && to[^2] is '.' or '!' or '?';
                if (opens && word.Length>0 && char.IsLower(word[0])) to.Append(char.ToUpperInvariant(word[0])).Append(word,1,word.Length-1);
                else to.Append(word);
            }
        }

        // The words that fill a burst's gaps, in the order it says them.
        internal static string Value(string template,System.Func<string,string> value)
        {
            int start=template.IndexOf('{');
            if (start<0) return "";
            var name=new StringBuilder();
            while (start>=0)
            {
                string word=value(Slot(template,ref start));
                if (word==null) return null;
                // The same slot twice in one burst is said twice but named once.
                if (name.ToString().IndexOf(word,System.StringComparison.Ordinal)<0)
                {
                    if (name.Length>0) name.Append('_');
                    name.Append(word);
                }
                start=template.IndexOf('{',start+1);
            }
            return name.ToString();
        }
    }
}
