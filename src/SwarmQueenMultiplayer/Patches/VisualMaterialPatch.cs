using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using SwarmQueenMultiplayer.Core;
using UnityEngine;

namespace SwarmQueenMultiplayer.Patches
{
    // This build can strip the optional particle and blur shaders. Limit the
    // fallback to the two game call sites that construct a Material immediately.
    [HarmonyPatch]
    internal static class VisualMaterialPatch
    {
        private static readonly HashSet<string> Reported = new HashSet<string>();

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(ElectricSparkController), "InitializeMaterial", Type.EmptyTypes);
            yield return AccessTools.Method(typeof(JupiterMaskSet), "Start", Type.EmptyTypes);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var find = AccessTools.Method(typeof(Shader), nameof(Shader.Find), new[] { typeof(string) });
            var resolve = AccessTools.Method(typeof(VisualMaterialPatch), nameof(Resolve));
            foreach (var instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Call && Equals(instruction.operand, find))
                {
                    instruction.operand = resolve;
                }
                yield return instruction;
            }
        }

        private static Shader Resolve(string name)
        {
            var shader = Shader.Find(name);
            if (shader != null || !SessionContext.IsMatchActive)
            {
                return shader;
            }
            var fallback = name == "Custom/SimpleBlur" ? "UI/Default" : "Sprites/Default";
            if (Reported.Add(name))
            {
                MultiplayerPlugin.Log.LogInfo($"Missing shader {name}, using {fallback} for multiplayer.");
            }
            return Shader.Find(fallback);
        }
    }
}
