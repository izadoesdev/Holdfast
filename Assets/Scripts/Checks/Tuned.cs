#if !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEngine;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        // -tune <file>, with one film in -views: the film is made ready and stops before its first picture until the file says something new.
        // Then it is taken with those numbers and made ready again, from the same start. {} is the game as it is, and
        // {"FlashTime":0.07} changes that one number of Resources/Field/Tuning.json. Tools/tune.py puts the pictures together.
        // -tune-share 1,4: this player draws the first of every four pictures, and three more draw the others.
        static class Tuned
        {
            static readonly string path=Value("-tune");
            static string last;
            static readonly int[] share=(Value("-tune-share") ?? "1,1").Split(',').Select(int.Parse).ToArray();
            static int take,picture;
            static bool ready=true;

            internal static bool On => path!=null;

            // The whole player stands still in here, so neither the battle nor the clock of the film moves on.
            internal static void Await()
            {
                if (!On || !ready) return;
                ready=false;
                picture=0;
                Debug.Log($"TUNE {++take} ready");
                while (!Read()) Thread.Sleep(50);
                Debug.Log($"TUNE {take} begins");
            }

            // True if another player draws this picture.
            internal static bool Another() => On && picture++%share[1]!=share[0]-1;

            // True if the film is to be taken again.
            internal static bool Again()
            {
                if (!On) return false;
                Require(ready ? "This film has no first picture to wait before, so -tune can't take it" : null);
                FinishPictures();
                Debug.Log($"TUNE {take} drawn");
                return ready=true;
            }

            static bool Read()
            {
                if (!File.Exists(path)) return false;
                string text=File.ReadAllText(path);
                if (text==last) return false;
                last=text;
                try
                {
                    foreach (Match name in Regex.Matches(text,"\"(\\w+)\"\\s*:"))
                        if (typeof(Tuning).GetField(name.Groups[1].Value)==null) throw new ArgumentException("there is no number called "+name.Groups[1].Value);
                    JsonUtility.FromJsonOverwrite(Tuning.Built,Tuning.Now);
                    JsonUtility.FromJsonOverwrite(text,Tuning.Now);
                    foreach (var colour in typeof(Tuning).GetFields().Where(f => f.FieldType==typeof(float[])))
                        if (((float[])colour.GetValue(Tuning.Now)).Length!=3) throw new ArgumentException(colour.Name+" needs red, green and blue");
                    return true;
                }
                catch (ArgumentException error)
                {
                    Debug.Log("TUNE refused: "+error.Message);
                    return false;
                }
            }
        }
    }
}
#endif
