using System;
using System.Collections.Generic;
using System.Numerics;
using Lumina.Excel.Sheets;

namespace MedidorDano;

/// <summary>Colores e iconos de cada job.</summary>
public static class Jobs
{
    private static readonly Dictionary<string, uint> Hex = new()
    {
        ["PLD"] = 0xA8D2E6, ["GLA"] = 0xA8D2E6, ["WAR"] = 0xCF2621, ["MRD"] = 0xCF2621, ["DRK"] = 0xD126CC, ["GNB"] = 0x796D30,
        ["WHM"] = 0xFFF0DC, ["CNJ"] = 0xFFF0DC, ["SCH"] = 0x8657FF, ["AST"] = 0xFFE74A, ["SGE"] = 0x80A0F0,
        ["MNK"] = 0xD69C00, ["PGL"] = 0xD69C00, ["DRG"] = 0x4164CD, ["LNC"] = 0x4164CD, ["NIN"] = 0xAF1964, ["ROG"] = 0xAF1964,
        ["SAM"] = 0xE46D04, ["RPR"] = 0x965A90, ["VPR"] = 0x108210,
        ["BRD"] = 0x91BA5E, ["ARC"] = 0x91BA5E, ["MCH"] = 0x6EE1D6, ["DNC"] = 0xE2B0AF,
        ["BLM"] = 0xA579D6, ["THM"] = 0xA579D6, ["SMN"] = 0x2D9B78, ["ACN"] = 0x2D9B78, ["RDM"] = 0xE87B7B, ["PCT"] = 0xFC92E1, ["BLU"] = 0x2459FF,
    };

    private static Dictionary<string, ClassJob>? byAbbr;

    public static ClassJob? Get(string abbr)
    {
        if (byAbbr == null)
        {
            byAbbr = new(StringComparer.OrdinalIgnoreCase);
            foreach (var cj in Plugin.DataManager.GetExcelSheet<ClassJob>())
            {
                var a = cj.Abbreviation.ExtractText();
                if (a.Length > 0) byAbbr[a] = cj;
            }
        }
        return byAbbr.TryGetValue(abbr, out var r) ? r : null;
    }

    /// <summary>Rol: 1 tanque, 4 sanador, el resto DPS.</summary>
    public static byte Role(string abbr) => Get(abbr)?.Role ?? 0;

    public static Vector4 Color(string abbr, bool byJob)
    {
        if (byJob && Hex.TryGetValue(abbr.ToUpperInvariant(), out var h))
            return new Vector4(((h >> 16) & 0xFF) / 255f, ((h >> 8) & 0xFF) / 255f, (h & 0xFF) / 255f, 1f);
        return Role(abbr) switch
        {
            1 => new Vector4(0.33f, 0.47f, 0.9f, 1f),
            4 => new Vector4(0.32f, 0.7f, 0.35f, 1f),
            0 => new Vector4(0.6f, 0.6f, 0.6f, 1f),
            _ => new Vector4(0.78f, 0.3f, 0.3f, 1f),
        };
    }

    /// <summary>Icono del job (la serie 62100 + id del job).</summary>
    public static uint Icon(string abbr)
    {
        var cj = Get(abbr);
        return cj == null ? 0 : 62100u + cj.Value.RowId;
    }
}
