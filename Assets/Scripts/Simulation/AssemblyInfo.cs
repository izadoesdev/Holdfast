using System.Runtime.CompilerServices;

// The rules can't see the game, the picture or the checks. Those see the rules.
[assembly: InternalsVisibleTo("Siltline.Game")]
[assembly: InternalsVisibleTo("Siltline.Checks")]
[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]
