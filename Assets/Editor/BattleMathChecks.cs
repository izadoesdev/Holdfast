using System;
using System.Collections.Generic;
using Mono.Cecil;

namespace Siltline.Editor
{
    // Use the compiled calls, including aliases, local functions and helpers in other files.
    internal static class BattleMathChecks
    {
        internal static void Check(string assembly)
        {
            using var module=ModuleDefinition.ReadModule(assembly);
            var seen=new HashSet<MethodDefinition>();
            if (module.GetType("Siltline.Skirmish")==null) throw new InvalidOperationException("Not the rules: "+assembly);
            foreach (var type in module.GetTypes())
                foreach (var method in type.Methods) Visit(method);

            void Visit(MethodDefinition method)
            {
                if (!method.HasBody || !seen.Add(method)) return;
                foreach (var instruction in method.Body.Instructions)
                {
                    if (instruction.Operand is not MethodReference call) continue;
                    if (call.GetElementMethod() is MethodDefinition local) { Visit(local); continue; }
                    bool forbidden=call.DeclaringType.FullName switch
                    {
                        "System.Math" or "System.MathF" or "UnityEngine.Mathf" => call.Name is not
                            ("Abs" or "Min" or "Max" or "Sign" or "Sqrt" or "Floor" or "Ceil" or "Ceiling" or "Round" or
                             "RoundToInt" or "FloorToInt" or "CeilToInt" or "Clamp" or "Clamp01" or "NextPowerOfTwo" or
                             "Lerp" or "LerpAngle" or "InverseLerp" or "SmoothStep" or "DeltaAngle" or "MoveTowards" or
                             "MoveTowardsAngle" or "Repeat" or "PingPong"),
                        "UnityEngine.Vector2" or "UnityEngine.Vector3" => call.Name is "Angle" or "SignedAngle" or
                            "AngleBetween" or "Slerp" or "SlerpUnclamped" or "RotateTowards",
                        "UnityEngine.Bounds" => call.Name is "SqrDistance" or "Contains" or "ClosestPoint",
                        "UnityEngine.Quaternion" => call.Name is not (".ctor" or "op_Multiply" or "get_identity"),
                        _ => false
                    };
                    if (forbidden) throw new InvalidOperationException($"{method.FullName} calls {call.FullName}. Use BattleMath.");
                }
            }
        }
    }
}
