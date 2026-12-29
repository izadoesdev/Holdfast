// Unity can reuse a half temporary for a full-precision map or shadow UV.
// Restore desktop precision before Core.hlsl. Leave native half overloads distinct.
#undef UNITY_UNIFIED_SHADER_PRECISION_MODEL
#undef half
#undef half2
#undef half3
#undef half4
#undef half2x2
#undef half3x3
#undef half4x4
