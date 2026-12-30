using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using Mapify.Editor;
using Mapify.Map;

namespace Mapify.Patches;

[HarmonyPatch(typeof(RailTrack))]
class RailTrack_Patches
{
    [HarmonyTranspiler, HarmonyPatch(nameof(RailTrack.ConnectToClosestBranch))]
    static IEnumerable<CodeInstruction> ConnectToClosestBranch_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        return ConnectX_Transpile(instructions);
    }

    [HarmonyTranspiler, HarmonyPatch(nameof(RailTrack.ConnectInToClosestJunction))]
    static IEnumerable<CodeInstruction> ConnectInToClosestJunction_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        return ConnectX_Transpile(instructions);
    }

    [HarmonyTranspiler, HarmonyPatch(nameof(RailTrack.ConnectOutToClosestJunction))]
    static IEnumerable<CodeInstruction> ConnectOutToClosestJunction_Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        return ConnectX_Transpile(instructions);
    }

    /// <summary>
    /// Changes the range of the RailTrack#ConnectX methods to our snap range
    /// </summary>
    static IEnumerable<CodeInstruction> ConnectX_Transpile(IEnumerable<CodeInstruction> instructions)
    {
        CodeInstruction[] codes = instructions.ToArray();
        foreach (CodeInstruction code in codes)
        {
            if (code.opcode == OpCodes.Ldc_R4 && (float)code.operand - 5f < 0.001)
            {
                code.operand = Track.SNAP_RANGE;
            }
        }

        return codes;
    }

    /// <summary>
    ///     Fixes a NullReferenceException when the provided branch is null.
    ///     This can happen when RailTrack#ConnectToClosestBranch fails to find a branch.
    /// </summary>
    [HarmonyPrefix, HarmonyPatch(nameof(RailTrack.MovePointToBranchEnd))]
    static bool MovePointToBranchEnd_Prefix(Junction.Branch branch)
    {
        return branch != null;
    }

    /// <summary>
    /// This function throws a NullReferenceException on custom maps. It doesn't look critical so let's just skip it for now.
    /// </summary>
    [HarmonyPrefix, HarmonyPatch(nameof(RailTrack.WarnIfConnectionsAreDisjoint))]
    static bool WarnIfConnectionsAreDisjoint_Prefix()
    {
        return Maps.IsDefaultMap;
    }
}
