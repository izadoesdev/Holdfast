using UnityEditor;

namespace Siltline.Editor
{
    // The radio and the men's talk are fetched one sentence at a time while the battle runs. Without this Unity reads and
    // unpacks each of them on the main thread, and the picture waits. Both players ask whether a sentence is ready.
    // Asked here once, so a new recording can't miss it.
    public sealed class FieldSound : AssetPostprocessor
    {
        public override uint GetVersion() => 1;

        void OnPreprocessAudio()
        {
            if (assetPath.StartsWith("Assets/Resources/Field/Voices/") || assetPath.StartsWith("Assets/Resources/Field/Banter/"))
                ((AudioImporter)assetImporter).loadInBackground=true;
        }
    }
}
