using UnityEngine;

namespace Siltline
{
    // All that is left outside the game's own assemblies. Unity calls what stands here Assembly-CSharp.dll, and
    // the updater in the Windows 1.4.0 release refuses a download without that file.
    static class Start
    {
        // Pressing Play from the original URP template scene also starts the match.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() => FieldGame.Boot();
    }
}
