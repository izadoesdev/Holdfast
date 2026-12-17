using UnityEngine;

namespace Siltline
{
    internal enum SnowMark { Boot, Wheel, Track, Body, Blood, Blast }

    // Legacy contact callers fall back to ordinary ground when a mark is declined.
    internal sealed class SnowSurface
    {
        internal bool Boot(Vector2 point,Vector2 forward,float scale) => false;
        internal bool Stamp(SnowMark kind,Vector2 at,Vector2 forward,float width,float length,
            float strength=1,float travel=0,float trackPitch=.26f) => false;
        internal void Flush() { }

        // Desert impacts use the same lobes for soot and displaced soil.
        internal static float BlastReach(Vector2 at,Vector2 axis,Vector2 ray)
        {
            float along=Vector2.Dot(axis,ray);
            var p=at*.73f+ray*1.51f;
            float lobe=Mathf.PerlinNoise(p.x,p.y)-.5f;
            return Mathf.Clamp(.83f+along*(.29f*along+.13f)+1.13f*lobe,.47f,1.5f);
        }
    }
}
