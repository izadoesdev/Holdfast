using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    // The shape of a mesh as the graphics card holds it. A vehicle's shape is only read again when its wreck is prepared,
    // so no second copy of it waits in memory for that.
    internal sealed class MeshCopy
    {
        readonly Mesh mesh;
        readonly string name;
        readonly Bounds bounds;
        readonly int count;
        readonly bool wide;
        readonly SubMeshDescriptor[] parts;
        readonly byte[][] streams=new byte[4][]; // Unity has no more than four.
        readonly (int stream,int offset,int stride,VertexAttributeFormat format) place, texel, bone;
        byte[] faces;
        int waiting;
        bool failed;

        internal bool Done => waiting==0;
        internal MeshCopy Again() => new(mesh);

        internal MeshCopy(Mesh mesh)
        {
            (this.mesh,bounds)=(mesh,mesh.bounds);
            (name,count,wide)=(mesh.name,mesh.vertexCount,mesh.indexFormat==IndexFormat.UInt32);
            parts=new SubMeshDescriptor[mesh.subMeshCount];
            for (int i=0;i<parts.Length;i++)
            {
                parts[i]=mesh.GetSubMesh(i);
                parts[i].indexCount=(int)mesh.GetIndexCount(i); // Leaves out the lighter versions behind it.
            }
            place=Layout(VertexAttribute.Position);
            texel=Layout(VertexAttribute.TexCoord0);
            bone=Layout(VertexAttribute.BlendIndices);
            foreach (int stream in stackalloc[]{place.stream,texel.stream,bone.stream})
            {
                if (stream<0 || streams[stream]!=null) continue;
                streams[stream]=Array.Empty<byte>();
                Fetch(mesh.GetVertexBuffer(stream),data => streams[stream]=data);
            }
            Fetch(mesh.GetIndexBuffer(),data => faces=data);

            (int,int,int,VertexAttributeFormat) Layout(VertexAttribute what)
            {
                int stream=mesh.GetVertexAttributeStream(what);
                return stream<0 ? (-1,0,0,default) :
                    (stream,mesh.GetVertexAttributeOffset(what),mesh.GetVertexBufferStride(stream),mesh.GetVertexAttributeFormat(what));
            }
        }

        void Fetch(GraphicsBuffer from,Action<byte[]> keep)
        {
            waiting++;
            AsyncGPUReadback.Request(from,read =>
            {
                if (read.hasError) failed=true;
                else keep(read.GetData<byte>().ToArray());
                from.Dispose();
                waiting--;
            });
        }

        // Better no wreck than one of loose shards.
        internal bool Whole
        {
            get
            {
                if (!Done || failed) return false;
                const float Slack=.001f;
                Vector3 low=bounds.min-Vector3.one*Slack, high=bounds.max+Vector3.one*Slack;
                for (int i=0;i<count;i++)
                {
                    var p=MemoryMarshal.Read<Vector3>(At(place,i));
                    if (!(p.x>=low.x && p.y>=low.y && p.z>=low.z && p.x<=high.x && p.y<=high.y && p.z<=high.z)) return false;
                }
                return true;
            }
        }

        internal Vector3[] Vertices()
        {
            if (!Whole) throw new InvalidDataException("The graphics card gave no whole shape for "+name);
            var points=new Vector3[count];
            for (int i=0;i<count;i++) points[i]=MemoryMarshal.Read<Vector3>(At(place,i));
            return points;
        }

        internal Vector2[] UV()
        {
            if (texel.stream<0) return Array.Empty<Vector2>();
            var points=new Vector2[count];
            for (int i=0;i<count;i++)
            {
                var at=At(texel,i);
                if (texel.format==VertexAttributeFormat.Float32) { points[i]=MemoryMarshal.Read<Vector2>(at); continue; }
                var half=MemoryMarshal.Cast<byte,ushort>(at);
                points[i]=new(Mathf.HalfToFloat(half[0]),Mathf.HalfToFloat(half[1]));
            }
            return points;
        }

        // The first bone of each corner, the one that pulls hardest.
        internal int[] Bones()
        {
            var bones=new int[count];
            for (int i=0;i<count;i++)
            {
                var at=At(bone,i);
                bones[i]=bone.format switch
                {
                    VertexAttributeFormat.UInt8 or VertexAttributeFormat.SInt8 => at[0],
                    VertexAttributeFormat.UInt16 or VertexAttributeFormat.SInt16 => MemoryMarshal.Read<ushort>(at),
                    _ => MemoryMarshal.Read<int>(at)
                };
            }
            return bones;
        }

        internal int[] Triangles()
        {
            int total=0;
            foreach (var part in parts) total+=part.indexCount;
            var corners=new int[total];
            int into=0;
            foreach (var part in parts)
                for (int i=part.indexStart;i<part.indexStart+part.indexCount;i++)
                    corners[into++]=part.baseVertex+(wide ? MemoryMarshal.Cast<byte,int>(faces)[i] : MemoryMarshal.Cast<byte,ushort>(faces)[i]);
            return corners;
        }

        ReadOnlySpan<byte> At((int stream,int offset,int stride,VertexAttributeFormat format) field,int corner) =>
            streams[field.stream].AsSpan(corner*field.stride+field.offset);

        // Not every graphics driver hands a mesh back whole. So early in the first loading the card returns every shape of one
        // tank, which has every kind of data a wreck needs. Only if all of them are exact do vehicles give up their second copy.
        // Loading never waits for the answer. One that comes too late counts from the next battle on.
        static (MeshCopy copy,Vector3[] points,Vector2[] uv,int[] faces,BoneWeight[] bones)[] trial;
        static Task<int> verdict;
        static int asked, equal=-1, freed; // Below 0 there is no answer yet.
        static long bytes;
        static bool exact;
        internal static bool Exact => exact;

        internal static void Try(GameObject tank)
        {
#if !UNITY_WEBGL
            if (Application.isEditor || asked>0 || !SystemInfo.supportsAsyncGPUReadback) return;
            var shapes=new HashSet<Mesh>();
            foreach (var part in tank.GetComponentsInChildren<MeshFilter>(true))
                if (!Unread(part)) shapes.Add(part.sharedMesh);
            foreach (var belt in tank.GetComponentsInChildren<SkinnedMeshRenderer>(true)) shapes.Add(belt.sharedMesh);
            shapes.RemoveWhere(mesh => !mesh || !mesh.isReadable || !Known(mesh));
            asked=shapes.Count;
            if (asked==0) return;
            trial=new (MeshCopy,Vector3[],Vector2[],int[],BoneWeight[])[asked];
            int i=0;
            foreach (var mesh in shapes) trial[i++]=(new MeshCopy(mesh),mesh.vertices,mesh.uv,mesh.triangles,
                mesh.HasVertexAttribute(VertexAttribute.BlendIndices) ? mesh.boneWeights : null);
#endif
        }

        // True once, when the card has proved itself.
        internal static bool Judge()
        {
            if (trial==null) return false;
            if (verdict==null)
            {
                foreach (var (copy,_,_,_,_) in trial) if (!copy.Done) return false;
                var own=trial;
                verdict=Task.Run(() =>
                {
                    int same=0;
                    foreach (var (copy,points,uv,faces,bones) in own)
                        try
                        {
                            if (copy.Vertices().AsSpan().SequenceEqual(points) && copy.UV().AsSpan().SequenceEqual(uv) &&
                                copy.Triangles().AsSpan().SequenceEqual(faces) &&
                                (bones==null || copy.Bones().AsSpan().SequenceEqual(Array.ConvertAll(bones,weight => weight.boneIndex0)))) same++;
                        }
                        catch (Exception) { } // Whatever came back was no shape. It doesn't count.
                    return same;
                });
            }
            if (!verdict.IsCompleted) return false;
            equal=verdict.Result;
            (trial,verdict)=(null,null);
            return exact=equal==asked;
        }

        // One line for each field built, with what was given back since the last one.
        internal static void Report()
        {
            Debug.Log("Vehicle shapes: "+(
                asked==0 ? "this player can't fetch them back, so vehicles keep a second copy" :
                equal<0 ? "the graphics card hasn't answered yet, so vehicles keep a second copy in this battle" :
                $"{equal} of {asked} came back equal, "+(exact ? "vehicles keep no second copy" : "so vehicles keep a second copy"))+
                $"; {freed} given back, {bytes/1048576f:F1} MiB ({SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType})");
            (freed,bytes)=(0,0);
        }

        static bool Known(Mesh mesh) => mesh.GetVertexAttributeFormat(VertexAttribute.Position)==VertexAttributeFormat.Float32 &&
            (!mesh.HasVertexAttribute(VertexAttribute.TexCoord0) ||
                mesh.GetVertexAttributeFormat(VertexAttribute.TexCoord0) is VertexAttributeFormat.Float32 or VertexAttributeFormat.Float16);

        // The wreck decoder skips the distant tracks and nothing else reads them, so they can go in any case.
        static bool Unread(MeshFilter part) => part.name.EndsWith("_Running_LOD1",StringComparison.Ordinal);
        internal static void Release(MeshFilter part) => Release(part.sharedMesh,Unread(part));

        internal static void Release(Mesh mesh,bool unread=false)
        {
            if (Application.isEditor || !mesh || !mesh.isReadable || !unread && !(exact && Known(mesh))) return;
            for (int stream=0;stream<mesh.vertexBufferCount;stream++) bytes+=(long)mesh.vertexCount*mesh.GetVertexBufferStride(stream);
            for (int part=0;part<mesh.subMeshCount;part++) bytes+=mesh.GetIndexCount(part,-1)*(mesh.indexFormat==IndexFormat.UInt32 ? 4 : 2);
            freed++;
            mesh.UploadMeshData(true);
        }
    }
}
