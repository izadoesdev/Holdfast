namespace Siltline
{
    // Who wins the fight for a place, from the strength both sides have there.
    internal static partial class Laws
    {
        // Lanchester's square law: a force is worth the square of its strength, and the chances stand to each other
        // like that. Two equal forces each hold more of the place in one case of three. In the third neither does.
        internal static float Odds(float ours,float theirs) =>
            ours<=0 ? 0 : ours*ours/(ours*ours+2*theirs*theirs);

        // Strength counts in men who stand there now, for the place as it will be five minutes on. Measured in 2,880
        // fights for towns drawn by lot: of the men still on their way three in ten tell, a vehicle with a gun is
        // worth three, and a town quarter or a yard in enemy hands means four.
        internal const float OnTheWay=.3f, GunVehicle=3, Quarter=4;

        // Those nobody knows of yet who turn up by then: two on either side, more for whoever is closer to his yard.
        // So many metres longer is their own way there than the other side's.
        internal static float Unseen(float longer) => 2*BattleMath.Exp(-longer/1000);
    }
}
