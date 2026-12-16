using System;
using System.Collections.Generic;
using LuminaAction = Lumina.Excel.Sheets.Action;

namespace AvisosBoss;

/// <summary>
/// Para habilidades que no están en la base de datos: deduce la forma a partir de los datos del juego
/// (mismo criterio que usa BossMod: CastType, EffectRange, XAxisModifier y el "omen" del suelo).
/// </summary>
public static class GameShapes
{
    private static readonly Dictionary<uint, string?> Cache = new();

    public static string? Describe(uint actionId)
    {
        if (Cache.TryGetValue(actionId, out var cached)) return cached;
        string? text = null;
        try
        {
            var row = Plugin.DataManager.GetExcelSheet<LuminaAction>().GetRowOrDefault(actionId);
            if (row is { } a)
            {
                var range = a.EffectRange;
                var width = a.XAxisModifier;
                text = a.CastType switch
                {
                    2 or 5 => range >= 30 ? "Daño a toda la sala" : $"Círculo ({range} m)",
                    3 or 13 => Cone(ConeAngle(a)),
                    4 or 12 => width >= 40 ? "Media sala" : width >= 10 ? "Línea ancha" : "Línea",
                    8 => "Carga en línea",
                    10 => "Donut",
                    11 => "Cruz",
                    _ => null,
                };
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Debug(e, $"No se pudo describir la habilidad {actionId}");
        }
        Cache[actionId] = text;
        return text;
    }

    private static string Cone(int? angle) => angle switch
    {
        null => "Cono",
        >= 270 => "Cono gigante",
        >= 180 => "Frontal (media sala)",
        _ => $"Cono ({angle}°)",
    };

    // El dibujo del suelo se llama, por ejemplo, "gl_fan120_1bf": 120 grados
    private static int? ConeAngle(LuminaAction a)
    {
        var omen = a.Omen.ValueNullable;
        if (omen == null) return null;
        var path = omen.Value.Path.ExtractText();
        var pos = path.IndexOf("fan", StringComparison.Ordinal);
        if (pos < 0 || pos + 6 > path.Length) return null;
        return int.TryParse(path.AsSpan(pos + 3, 3), out var angle) ? angle : null;
    }
}
