using System;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace AvisosBoss;

/// <summary>
/// Tu plan de mitigación: qué habilidad usar en cada daño fuerte (raidwide o tankbuster) de la línea de tiempo de un
/// combate. Se guarda por combate y por job; el plugin avisa unos segundos antes («¡Usa Reprisal!»).
/// </summary>
public static unsafe class MitigationPlan
{
    /// <summary>Habilidades defensivas de cada job (PvE), incluidas las de su rol. Números sacados de la tabla Action del juego.</summary>
    public static readonly Dictionary<string, uint[]> Actions = new()
    {
        ["PLD"] = new uint[] { 17, 36920, 3542, 25746, 3540, 7385, 30, 22, 7382, 27, 7531, 7535, 7548 },
        ["WAR"] = new uint[] { 44, 36923, 3551, 25751, 7388, 40, 43, 16464, 7531, 7535, 7548 },
        ["DRK"] = new uint[] { 3636, 36927, 3634, 7393, 25754, 16471, 3638, 7531, 7535, 7548 },
        ["GNB"] = new uint[] { 16148, 36935, 16140, 16161, 25758, 16160, 16151, 16152, 7531, 7535, 7548 },
        ["WHM"] = new uint[] { 16536, 7432, 25861, 25862, 7433, 37011, 3569 },
        ["SCH"] = new uint[] { 188, 25868, 16538, 3585, 37014, 16545, 25867 },
        ["AST"] = new uint[] { 3613, 16559, 25873, 25874, 16553, 37031 },
        ["SGE"] = new uint[] { 24298, 24310, 24311, 24303, 24305, 37035, 24300 },
        ["MNK"] = new uint[] { 65, 7394, 7549, 7548 },
        ["DRG"] = new uint[] { 7549, 7548 },
        ["NIN"] = new uint[] { 2241, 7549, 7548 },
        ["SAM"] = new uint[] { 7498, 36962, 7549, 7548 },
        ["RPR"] = new uint[] { 24404, 7549, 7548 },
        ["VPR"] = new uint[] { 7549, 7548 },
        ["BRD"] = new uint[] { 7405, 7408, 7548 },
        ["MCH"] = new uint[] { 16889, 2887, 7548 },
        ["DNC"] = new uint[] { 16012, 16014, 7548 },
        ["BLM"] = new uint[] { 157, 7560 },
        ["SMN"] = new uint[] { 25799, 7560 },
        ["RDM"] = new uint[] { 25857, 7560 },
        ["PCT"] = new uint[] { 34685, 34686, 7560 },
    };

    public static string Key(string timelineEncounter, int eventIndex, string job) => $"{timelineEncounter}|{eventIndex}|{job}";

    public static string CurrentJob => Plugin.ObjectTable.LocalPlayer?.ClassJob.ValueNullable?.Abbreviation.ExtractText() ?? "";

    /// <summary>Segundos de recarga que le quedan (0 si está lista).</summary>
    public static float Recast(uint actionId)
    {
        try
        {
            var am = ActionManager.Instance();
            if (am == null) return 0;
            var id = am->GetAdjustedActionId(actionId);
            if (!am->IsRecastTimerActive(ActionType.Action, id)) return 0;
            return Math.Max(0f, am->GetRecastTime(ActionType.Action, id) - am->GetRecastTimeElapsed(ActionType.Action, id));
        }
        catch
        {
            return 0;
        }
    }
}
