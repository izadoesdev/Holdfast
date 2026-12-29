#ifndef SILTLINE_TEARS
#define SILTLINE_TEARS

TEXTURE2D_FLOAT(_RoofHoles); // One hole or hit each: its middle and how far the soot goes (FieldView.ShareSoot).

// Keep the scale of blisters and dust independent of UV islands. Fade unresolved detail.
float Soot(float2 p)
{
    float2 cell=floor(p), t=frac(p);
    t=t*t*(3-2*t);
    float4 h=frac(dot(cell,float2(.1031,.11369))+float4(0,.1031,.11369,.21679));
    h=frac(h*(h+33.33)*(h+h));
    float value=lerp(lerp(h.x,h.y,t.x),lerp(h.z,h.w,t.x),t.y);
    return (value-.5)*saturate(1-max(fwidth(p.x),fwidth(p.y)));
}

float4 Hit(uint i) { return LOAD_TEXTURE2D_LOD(_RoofHoles,int2(i&255u,i>>8),0); }

// The canvas of a camp or an outpost is open where something hit it, and so are its boards and sheets if that was above the
// floor (FieldView.Burst). Half the width of a roof's hole (.72 m) where the soot goes 1.35 m, and a hit that would not open a
// roof opens no tent. It rips further along the weave than across it.
// Every pass that draws a camp has to ask this. Depth is drawn first, and what it keeps the colour pass has to paint.
// Gives -1 for the inside of a wall that one sees through a hole, and 1 for everything else.
half Tear(float2 uv, float3 at, float kept, bool front)
{
    uint paint=unity_RendererUserValue;
    // Scenery, SootedWork and Tears, and not the top bit.
    [branch] if ((paint&0xd0100000u)==0x50100000u)
    {
        float2 weave=at.xz+at.y*float2(.31,-.27);
        float ragged=.55*Soot(weave*float2(5.3,1.9))+.5*Soot(weave.yx*float2(7.1,2.3)+3.7)+.22*Soot(weave*17);
        float2 grid=float2(uv.x,1-uv.y)*8;
        uint id=uint(grid.y)*8+uint(grid.x);
        // An aid station's cloth is white. Elsewhere that paint is on boxes and tanks.
        bool cloth=id==2 || id==4 || id==41 || id==42 || (paint&0x200000u)!=0u && (id==37 || id==38);
        // Planks, roof sheets and the ribbed walls of a hut.
        bool sheet=id==16 || id==36 || id==39;
        uint first=paint&0xffffu, count=(paint>>16)&15u;
        float edge=10, boards=10;
        for (uint i=0;i<count;i++)
        {
            float4 hit=Hit(first+i);
            if (abs(hit.w)<1.349) continue;
            float off=distance(at,hit.xyz)/(.533*abs(hit.w))+ragged;
            edge=min(edge,off);
            if (hit.w>0) boards=min(boards,off);
        }
        clip(cloth ? edge-kept : sheet ? boards-kept : 1);
        if (!front) return -1;
    }
    return 1;
}
#endif
