using System;
using System.Reflection;
using System.Text.Json;
using Lumina.Excel.Sheets;

namespace AvisosBoss;

/// <summary>
/// Perfiles: copias guardadas de los ajustes, que se pueden aplicar a mano o automáticamente al entrar
/// en un tipo de contenido (por ejemplo, mazmorras discretas y savage con todo).
/// </summary>
public static class Profiles
{
    public static readonly (string Id, string Label)[] ContentKinds =
    {
        ("world", "Mundo abierto"),
        ("dungeon", "Mazmorras"),
        ("trial", "Trials normales"),
        ("extreme", "Extremes"),
        ("raid", "Raids normales y alianzas"),
        ("savage", "Savage"),
        ("ultimate", "Ultimates"),
        ("other", "Otros contenidos"),
    };

    // Ajustes que NO forman parte de un perfil (son comunes a todos)
    private static readonly string[] NotInProfile = { "Version", "Profiles", "ProfileRules", "ActiveProfile", "DisabledEncounters", "DeckAdjust", "DeckMode", "DeckScale", "DeckShortTexts", "DeckMaxLines", "MySolutions", "DisabledSolutions", "MitigationPlan" };

    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    public static string Snapshot(Configuration cfg) => JsonSerializer.Serialize(cfg, Json);

    public static bool Apply(Configuration cfg, Profile p)
    {
        try
        {
            var src = JsonSerializer.Deserialize<Configuration>(p.Json, Json);
            if (src == null) return false;
            foreach (var prop in typeof(Configuration).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!prop.CanWrite || Array.IndexOf(NotInProfile, prop.Name) >= 0) continue;
                prop.SetValue(cfg, prop.GetValue(src));
            }
            cfg.ActiveProfile = p.Name;
            cfg.Save();
            return true;
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, $"[Avisos] No se pudo aplicar el perfil {p.Name}");
            return false;
        }
    }

    /// <summary>Tipo de contenido de la zona actual (para elegir perfil automáticamente).</summary>
    public static string CurrentKind()
    {
        try
        {
            var terr = Plugin.DataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(Plugin.ClientState.TerritoryType);
            var cfc = terr?.ContentFinderCondition.ValueNullable;
            if (cfc == null || cfc.Value.RowId == 0) return "world";
            var type = cfc.Value.ContentType.RowId;
            var highEnd = cfc.Value.HighEndDuty;
            return type switch
            {
                2 => "dungeon",
                4 => highEnd ? "extreme" : "trial",
                5 => highEnd ? "savage" : "raid",
                28 => "ultimate",
                _ => "other",
            };
        }
        catch
        {
            return "other";
        }
    }

    public static string KindLabel(string id)
    {
        foreach (var (k, label) in ContentKinds) if (k == id) return label;
        return id;
    }
}
