using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AvisosBoss;

/// <summary>Versión corta de un aviso: solo la palabra clave («CONO», «JUNTA», «REPARTE»...), para pantallas pequeñas.</summary>
public static class ShortText
{
    private static readonly (string Match, string Short)[] Rules =
    {
        ("daño a toda la sala", "TODA LA SALA"),
        ("círculos sobre jugadores", "REPARTE"),
        ("separarse", "REPARTE"),
        ("juntarse", "JUNTA"),
        ("círculos en el suelo", "CHARCOS"),
        ("tankbuster compartido", "TB COMPARTIDO"),
        ("tankbuster", "TANKBUSTER"),
        ("media sala", "MEDIA SALA"),
        ("donut", "DONUT"),
        ("carga", "CARGA"),
        ("línea", "LÍNEA"),
        ("cono", "CONO"),
        ("cruz", "CRUZ"),
        ("torre", "TORRES"),
        ("círculo alrededor del", "FUERA"),
        ("círculo", "CÍRCULO"),
        ("daño por proximidad", "LEJOS"),
        ("mirada", "MIRADA"),
        ("enrage", "ENRAGE"),
        ("ataque por detrás", "DETRÁS"),
        ("frontal", "FRONTAL"),
        ("derecha", "DERECHA"),
        ("izquierda", "IZQUIERDA"),
        ("empuje", "EMPUJE"),
        ("atracción", "ATRACCIÓN"),
    };

    private static readonly Regex Parens = new(@"\s*\([^)]*\)", RegexOptions.Compiled);
    private static readonly Regex Times = new(@"\s*(×\d+)\s*$", RegexOptions.Compiled);
    private static readonly Dictionary<string, string> Cache = new();

    public static string Of(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        if (Cache.TryGetValue(text, out var c)) return c;
        var r = Build(text);
        if (Cache.Count > 2000) Cache.Clear();
        Cache[text] = r;
        return r;
    }

    private static string Build(string text)
    {
        var t = text.Trim();
        // "► Elige: FUEGO" → "FUEGO"
        if (t.StartsWith("► ", StringComparison.Ordinal))
        {
            var i = t.IndexOf(": ", StringComparison.Ordinal);
            if (i > 0) return t[(i + 2)..].Trim().ToUpperInvariant();
        }
        if (t.Contains(" → ")) return string.Join(" → ", t.Split(" → ").Select(p => Of(p.Replace("luego ", ""))));
        if (t.Contains(" o ")) return string.Join(" o ", t.Split(" o ").Select(Of));
        if (t.Contains(" + ")) return string.Join(" + ", t.Split(" + ").Select(Of).Distinct());

        var times = "";
        var m = Times.Match(t);
        if (m.Success)
        {
            times = " " + m.Groups[1].Value;
            t = t[..m.Index];
        }
        var lower = t.ToLowerInvariant();
        foreach (var (match, shortText) in Rules)
            if (lower.Contains(match)) return shortText + times;
        // Sin regla (por ejemplo, tus propios textos): solo se quita lo que va entre paréntesis
        return Parens.Replace(t, "").Trim() + times;
    }
}
