using System;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Siltline
{
    // LAN peers simulate the same orders. Keep intermediate floats at 32 bits
    // and evaluate transcendental functions here, independent of the host libm.
    internal static class BattleMath
    {
#if !ENABLE_IL2CPP
        // In the editor the machine it runs on decides, not the target it builds for.
#if UNITY_EDITOR_WIN || !UNITY_EDITOR && UNITY_STANDALONE_WIN
        const string Mono="mono-2.0-bdwgc.dll";
#elif UNITY_EDITOR_OSX || !UNITY_EDITOR && UNITY_STANDALONE_OSX
        const string Mono="libmonobdwgc-2.0.dylib";
#elif UNITY_EDITOR_LINUX || !UNITY_EDITOR && UNITY_STANDALONE_LINUX
        const string Mono="libmonobdwgc-2.0.so";
#else
        const string Mono="__Internal";
#endif
        [DllImport(Mono,CallingConvention=CallingConvention.Cdecl)]
        static extern void mono_jit_parse_options(int count,string[] options);

        // Unity starts Mono with -O=-float32. Set it before the JIT sees the rules.
        internal static void SinglePrecision() => mono_jit_parse_options(1,new[]{"--optimize=float32"});
#endif

        internal static string FloatMode { get; private set; }

        // 2^24+1 and 4097^2 both round down by one. An extended intermediate
        // or a fused multiply-subtract leaves one instead of zero.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool RoundsToFloat(float large,float factor) =>
            large+1-large==0 && factor*factor-16785408f==0;

#if UNITY_5_3_OR_NEWER
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void StartArithmetic()
        {
            FloatMode=null;
#if ENABLE_MONO && !UNITY_EDITOR
            try { SinglePrecision(); }
            catch (Exception error)
            {
                Debug.LogError($"LAN disabled. Could not enable Mono float32. {error}");
                return;
            }
#endif
            if (!RoundsToFloat(16777216,4097))
            {
                Debug.LogWarning("LAN disabled. The runtime failed the float32 arithmetic check.");
                return;
            }
#if ENABLE_IL2CPP
            FloatMode="IL2CPP float32";
#else
            FloatMode="Mono float32";
#endif
            Debug.Log($"Battle arithmetic verified at subsystem registration. {FloatMode}");
        }
#endif

        // Reduce to +/- pi/4. Split pi/2 so even the largest scan phase
        // (a 16-bit turn count times 2.4) keeps the low bits near a zero.
        static double Wave(double x,int quarter)
        {
            int n=(int)(x*(2/Math.PI)+(x<0 ? -.5 : .5));
            x=(x-n*1.5707963267341256)-n*6.077100506506192e-11;
            double z=x*x;
            int q=n+quarter;
            double value=(q&1)==0
                ? x*(1-z*(1d/6-z*(1d/120-z*(1d/5040-z*(1d/362880-z*(1d/39916800-z/6227020800d))))))
                : 1-z*(.5-z*(1d/24-z*(1d/720-z*(1d/40320-z*(1d/3628800-z/479001600d)))));
            return (q&2)==0 ? value : -value;
        }

        internal static float Sin(float x) => (float)Wave(x,0);
        internal static float Cos(float x) => (float)Wave(x,1);
        internal static float Tan(float x) => (float)(Wave(x,0)/Wave(x,1));

        // Reflect into the first octant, then expand around 0 or pi/4.
        static float Direction(double y,double x)
        {
            double a=Math.Abs(x), b=Math.Abs(y);
            if (b==0)
            {
                if (BitConverter.DoubleToInt64Bits(x)>=0) return (float)y;
                return BitConverter.DoubleToInt64Bits(y)<0 ? -Mathf.PI : Mathf.PI;
            }
            double t=b>a ? a/b : b/a;
            bool diagonal=t>.414213562373095;
            if (diagonal) t=(t-1)/(t+1);
            double z=t*t;
            double angle=t*(1-z*(1d/3-z*(1d/5-z*(1d/7-z*(1d/9-z*(1d/11-z*(1d/13-
                z*(1d/15-z*(1d/17-z*(1d/19-z*(1d/21-z/23)))))))))));
            if (diagonal) angle+=Math.PI/4;
            if (b>a) angle=Math.PI/2-angle;
            if (x<0) angle=Math.PI-angle;
            return (float)(y<0 ? -angle : angle);
        }

        internal static float Atan2(float y,float x) => Direction(y,x);
        internal static float Atan(float x) => Direction(x,1);
        internal static float Asin(float x) => Direction(x,Math.Sqrt(1-(double)x*x));
        internal static float Acos(float x) => Direction(Math.Sqrt(1-(double)x*x),x);

        internal static float Angle(Vector2 from,Vector2 to)
        {
            float square=from.sqrMagnitude*to.sqrMagnitude;
            if (square<1e-30f) return 0;
            return Acos(Mathf.Clamp(Vector2.Dot(from,to)/Mathf.Sqrt(square),-1,1))*Mathf.Rad2Deg;
        }

        internal static float SignedAngle(Vector2 from,Vector2 to) =>
            Angle(from,to)*Mathf.Sign(from.x*to.y-from.y*to.x);

        const double Ln2=.69314718055994530942;
        static double PowerOfTwo(int n) => BitConverter.Int64BitsToDouble((long)(n+1023)<<52);

        internal static float Exp(float x)
        {
            if (x<=-104) return 0;
            if (x>=89) return float.PositiveInfinity;
            int n=(int)(x/Ln2+(x<0 ? -.5 : .5));
            double t=x-n*Ln2, sum=1;
            for (int i=10;i>0;i--) sum=1+t*sum/i;
            return (float)(PowerOfTwo(n)*sum);
        }

        internal static float Log(float x)
        {
            if (x<=0) return x==0 ? float.NegativeInfinity : float.NaN;
            if (float.IsPositiveInfinity(x)) return x;
            int n=(int)(BitConverter.DoubleToInt64Bits(x)>>52)-1023;
            double m=x/PowerOfTwo(n);
            if (m>1.414213562373095) { m*=.5; ++n; }
            // log(m) = 2 atanh((m-1)/(m+1)), with |t| < .172.
            double t=(m-1)/(m+1), z=t*t;
            return (float)(n*Ln2+2*t*(1+z*(1d/3+z*(1d/5+z*(1d/7+z*(1d/9+z*(1d/11+z/13)))))));
        }

        // Nonnegative bases only. Division rounds differently from multiplying by the reciprocal.
        internal static float Pow(float x,float exponent) => Exp(exponent*Log(x));
        internal static float CubeRoot(float x) => Exp(Log(x)/3);

        // Keep the engine's native Bounds queries out of the rules.
        internal static bool Contains(Bounds box,Vector3 point)
        {
            var min=box.min;
            var max=box.max;
            return point.x>=min.x && point.x<=max.x && point.y>=min.y && point.y<=max.y &&
                point.z>=min.z && point.z<=max.z;
        }

        internal static float SqrDistance(Bounds box,Vector3 point) =>
            (point-Vector3.Min(Vector3.Max(point,box.min),box.max)).sqrMagnitude;

        internal static Quaternion Yaw(float degrees)
        {
            double half=degrees*(Math.PI/360);
            return new Quaternion(0,(float)Wave(half,0),0,(float)Wave(half,1));
        }

        internal static Quaternion FromToRotation(Vector3 from,Vector3 to)
        {
            from=from.normalized;
            to=to.normalized;
            var axis=Vector3.Cross(from,to);
            float w=1+Vector3.Dot(from,to);
            if (w<.001f) w=axis.sqrMagnitude/(2-w);
            if (w==0)
            {
                axis=Vector3.Cross(from,Mathf.Abs(from.x)<.9f ? Vector3.right : Vector3.up);
                w=0;
            }
            float scale=1/Mathf.Sqrt(axis.sqrMagnitude+w*w);
            return new Quaternion(axis.x*scale,axis.y*scale,axis.z*scale,w*scale);
        }

        internal static Quaternion LookRotation(Vector3 forward) => LookRotation(forward,Vector3.up);
        internal static Quaternion LookRotation(Vector3 forward,Vector3 up)
        {
            var f=forward.normalized;
            var r=Vector3.Cross(up,f).normalized;
            if (r==Vector3.zero) return FromToRotation(Vector3.forward,f);
            var u=Vector3.Cross(f,r);
            // Recover the largest component first so the divisor stays away from zero.
            float trace=r.x+u.y+f.z;
            if (trace>0)
            {
                float s=2*Mathf.Sqrt(1+trace);
                return new Quaternion((u.z-f.y)/s,(f.x-r.z)/s,(r.y-u.x)/s,s*.25f);
            }
            if (r.x>u.y && r.x>f.z)
            {
                float s=2*Mathf.Sqrt(1+r.x-u.y-f.z);
                return new Quaternion(s*.25f,(r.y+u.x)/s,(r.z+f.x)/s,(u.z-f.y)/s);
            }
            if (u.y>f.z)
            {
                float s=2*Mathf.Sqrt(1+u.y-r.x-f.z);
                return new Quaternion((r.y+u.x)/s,s*.25f,(u.z+f.y)/s,(f.x-r.z)/s);
            }
            float d=2*Mathf.Sqrt(1+f.z-r.x-u.y);
            return new Quaternion((r.z+f.x)/d,(u.z+f.y)/d,d*.25f,(r.y-u.x)/d);
        }
    }
}
