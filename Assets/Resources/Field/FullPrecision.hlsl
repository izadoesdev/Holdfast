// Unity can reuse a half temporary for a full-precision map or shadow UV.
// It keeps whole numbers in them as well: the counter of a loop over the fires read 2 back as 0, and the loop never ended
// until macOS took the chip away from the game (FieldChecks.WholeNumbers).
// Restore desktop precision before Core.hlsl. Leave native half overloads distinct.
#undef UNITY_UNIFIED_SHADER_PRECISION_MODEL
#undef half
#undef half2
#undef half3
#undef half4
#undef half2x2
#undef half3x3
#undef half4x4
