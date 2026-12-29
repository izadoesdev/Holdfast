// The company net outside Unity: recordings in, what the commander hears out.
// Art/voices.py listens to every take through it before keeping one. Compile
// it with Assets/Scripts/View/RadioSet.cs, the same file the game plays through.
//
// The only argument is a list with one recording a line, tabs between: sound in
// (16 kHz mono floats), sound out (48 kHz mono floats), army, mount, signal in
// decibels, flutter, noise around the man, seed.
using System;
using System.Globalization;
using System.IO;
using Siltline;

static class OnAir
{
    const int Rate=48000, Block=800;

    static void Main(string[] arguments)
    {
        foreach (string line in File.ReadLines(arguments[0]))
        {
            string[] job=line.Split('\t');
            float Number(int i) => float.Parse(job[i],CultureInfo.InvariantCulture);
            var army=Enum.Parse<Faction>(job[2]);
            var bytes=File.ReadAllBytes(job[0]);
            var speech=new float[bytes.Length/4];
            Buffer.BlockCopy(bytes,0,speech,0,speech.Length*4);
            var station=new RadioSet.Station(speech,speech.Length,army,Enum.Parse<RadioSet.Mount>(job[3]),Number(4),Number(5),Number(6),uint.Parse(job[7]));
            var set=new RadioSet(army);
            set.Key(station);
            var heard=new float[(int)((station.Seconds+.5f)*Rate)/Block*Block];
            var block=new float[Block];
            for (int at=0;at<heard.Length;at+=Block)
            {
                Array.Clear(block,0,Block);
                set.Mix(block,1,Rate,1,null);
                block.CopyTo(heard,at);
            }
            bytes=new byte[heard.Length*4];
            Buffer.BlockCopy(heard,0,bytes,0,bytes.Length);
            File.WriteAllBytes(job[1],bytes);
        }
    }
}

namespace Siltline { enum Faction { Union, Frontier, FreeTowns, China } }

namespace UnityEngine
{
    static class Mathf
    {
        public const float PI=MathF.PI;
        public static float Abs(float x) => MathF.Abs(x);
        public static float Atan2(float y,float x) => MathF.Atan2(y,x);
        public static float Clamp(float x,float low,float high) => x<low ? low : x>high ? high : x;
        public static int Clamp(int x,int low,int high) => x<low ? low : x>high ? high : x;
        public static float Cos(float x) => MathF.Cos(x);
        public static float Exp(float x) => MathF.Exp(x);
        public static float Max(float a,float b) => MathF.Max(a,b);
        public static float Min(float a,float b) => MathF.Min(a,b);
        public static float Pow(float x,float power) => MathF.Pow(x,power);
        public static float Sin(float x) => MathF.Sin(x);
        public static float Sqrt(float x) => MathF.Sqrt(x);
    }
}
