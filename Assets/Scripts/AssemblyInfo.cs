using System.Runtime.CompilerServices;

// The start, the scenarios and the editor's checks see the game. It sees none of them.
[assembly: InternalsVisibleTo("Assembly-CSharp")]
[assembly: InternalsVisibleTo("Siltline.Checks")]
[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]
