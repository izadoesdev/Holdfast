using UnityEngine;

namespace Siltline
{
    // What the picture is set to, by eye or from footage. The laws take these numbers (docs/FORMULAS.md), and nothing here
    // reaches the rules. Their values stand in Resources/Field/Tuning.json and nowhere else. A check player with -tune reads a
    // second file while it runs, and that one only names what it changes (Tuned.cs).
    [System.Serializable]
    internal sealed class Tuning
    {
        // The flash of a small round: for how many seconds, how many arc minutes across at least, and between how much and how
        // much of the size that its powder gives it. The largest one of an autocannon is a tongue of so many metres, longer
        // from the twin barrels of 23 mm, and the smallest one is this share of that. A suppressor leaves this share of a flash.
        public float FlashTime, LeastFlash, WeakFlash, StrongFlash, QuietFlash, TwinTongue, SingleTongue, ShortTongue;

        // Half the width of a tracer's glow in metres and in arc minutes, and the shutter of a film camera, 1/s. Then its colour, and
        // how bright it stays under the sun and how much brighter it is by night.
        public float TracerCore, TracerMinutes, Shutter, TracerDay, TracerNight, TracerBead;
        public float[] RedTracer, GreenTracer;

        // The powder smoke of one rifle round: its size over that of its powder, how thick, and the seconds in which it doubles its
        // area for the first time. Then the thickness of a tank gun's, and how much dust the blast of a gun lifts and for how long.
        public float WispSize, WispSmoke, WispSpreads, MuzzleSmoke, MuzzleDust, MuzzleDustHangs;
        public float[] PowderPale, PowderDeep;

        // What a round knocks out of the ground and out of walls, as the size of its spikes. A rifle's stands to the hip and a machine
        // gun's to the chest. A tank's dart throws up as much as a small shell. Then the cloud that they leave: metres across
        // at first at least and how much more at most, how thick, the seconds in which it doubles its area, and those after which a
        // third of its dust is left in the air.
        public float RifleSpurt, GunSpurt, DartSpurt, LeastVeil, MoreVeil, SpurtDust, SpurtSpreads, SpurtHangs, HazeDust;
        public float[] PlasterPale, PlasterDeep, BrickPale, BrickDeep, TimberPale, TimberDeep, ConcretePale, ConcreteDeep;

        // Burning fuel gives off black soot, hot oil and paint a grey-brown smoke, a rocket motor a white one. How much of the
        // flames shines through the foot of their smoke, and how thick a missile's trail is.
        public float PlumeGlow, MissileSmoke;
        public float[] SootPale, SootDeep, WreckPale, WreckDeep, OilPale, OilDeep, RocketPale, RocketDeep;

        // Glowing steel off armour, and hot splinters.
        public float[] Spark, Fragment;

        internal static readonly Tuning Now=JsonUtility.FromJson<Tuning>(Built);
        internal static string Built => Resources.Load<TextAsset>("Field/Tuning").text;

        internal static Color Paint(float[] rgb) => new(rgb[0],rgb[1],rgb[2]);
    }
}
