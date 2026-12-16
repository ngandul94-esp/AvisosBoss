using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using LuminaAction = Lumina.Excel.Sheets.Action;

namespace AvisosBoss;

/// <summary>Qué hay que avisar para una habilidad, ya con tus cambios aplicados.</summary>
public sealed record Resolved(string Text, string? Group, string? Label, string Cat, Vector4 Color, float Scale);

/// <summary>Un aviso que se está mostrando ahora.</summary>
public sealed class ActiveCallout
{
    public ulong Caster;
    public uint ActionId;
    public Resolved Info = null!;
    public string ActionName = "";
    public float CastTime;
    public DateTime Start;
}

/// <summary>Un casteo enemigo visto (pestaña Registro).</summary>
public sealed record SeenCast(DateTime Time, string Caster, uint ActionId, string ActionName, float CastTime);

/// <summary>
/// Cada frame mira los enemigos cercanos. Cuando uno empieza a castear, busca la habilidad en la base de datos
/// (y en tus cambios) y la anuncia. Solo lee información del juego, no actúa por ti.
/// </summary>
public sealed class CastWatcher : IDisposable
{
    private const int MaxRecent = 300;

    private readonly Plugin plugin;
    private readonly HashSet<(ulong, uint)> announced = new();
    private readonly HashSet<(ulong, uint)> castingNow = new();
    private readonly Dictionary<string, DateTime> lastSpoken = new();

    public List<ActiveCallout> Active { get; } = new();
    public List<SeenCast> Recent { get; } = new();

    public CastWatcher(Plugin plugin)
    {
        this.plugin = plugin;
        Plugin.Framework.Update += OnUpdate;
    }

    public void Dispose() => Plugin.Framework.Update -= OnUpdate;

    private static bool InDuty =>
        Plugin.Condition[ConditionFlag.BoundByDuty] ||
        Plugin.Condition[ConditionFlag.BoundByDuty56] ||
        Plugin.Condition[ConditionFlag.BoundByDuty95];

    private void OnUpdate(IFramework framework)
    {
        try
        {
            var cfg = plugin.Configuration;
            var now = DateTime.Now;
            Active.RemoveAll(a => (now - a.Start).TotalSeconds > a.CastTime + cfg.LingerSeconds);
            plugin.Overrides.Update();

            if (!Plugin.ClientState.IsLoggedIn || (cfg.OnlyInDuty && !InDuty))
            {
                announced.Clear();
                return;
            }

            castingNow.Clear();
            foreach (var obj in Plugin.ObjectTable)
            {
                if (obj is not IBattleNpc npc || npc.BattleNpcKind != BattleNpcSubKind.Combatant) continue;
                if (!npc.IsCasting || npc.CastActionId == 0) continue;

                var key = (npc.GameObjectId, npc.CastActionId);
                castingNow.Add(key);
                if (announced.Add(key)) OnCastStarted(npc);
            }
            announced.IntersectWith(castingNow);
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "[Avisos] Error vigilando casteos");
        }
    }

    private void OnCastStarted(IBattleNpc npc)
    {
        var id = npc.CastActionId;
        var castTime = npc.TotalCastTime;
        var name = GetActionName(id);

        Recent.Insert(0, new SeenCast(DateTime.Now, npc.Name.TextValue, id, name, castTime));
        if (Recent.Count > MaxRecent) Recent.RemoveRange(MaxRecent, Recent.Count - MaxRecent);

        var info = Resolve(id);
        if (info == null) return;
        // Los avisos que has escrito tú salen siempre; el resto respeta el tiempo mínimo de casteo
        if (castTime < plugin.Configuration.MinCastTime && plugin.Overrides.Get(id)?.Text == null) return;

        Announce(info, npc.GameObjectId, id, name, castTime);
    }

    /// <summary>Busca qué avisar para una habilidad. Devuelve null si no hay nada (o está oculto/desactivado).</summary>
    public Resolved? Resolve(uint id, bool ignoreFilters = false)
    {
        var cfg = plugin.Configuration;
        var ov = plugin.Overrides.Get(id);
        if (ov?.Hide == true && !ignoreFilters) return null;

        string? text = null, group = null, label = null;
        string cat;

        if (Database.Variants.TryGetValue(id, out var v))
        {
            cat = "variant";
            group = v.Group;
            label = v.Label;
            text = ov?.Text ?? v.Value.ToUpperInvariant();
        }
        else if (Database.Shapes.TryGetValue(id, out var s))
        {
            cat = s.Cat;
            text = ov?.Text ?? s.Text;
        }
        else if (ov?.Text != null)
        {
            cat = "custom";
            text = ov.Text;
        }
        else if (cfg.UseGameDataFallback || ignoreFilters)
        {
            cat = "auto";
            text = GameShapes.Describe(id);
        }
        else
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(text)) return null;
        var style = cfg.Category(cat);
        if (!style.Enabled && !ignoreFilters && ov?.Text == null) return null;

        return new Resolved(text, group, label, cat, ov?.Color ?? style.Color, ov?.Scale ?? 1f);
    }

    public void Announce(Resolved info, ulong caster, uint actionId, string actionName, float castTime)
    {
        var cfg = plugin.Configuration;
        if (cfg.ShowOverlay)
        {
            Active.RemoveAll(a => a.Caster == caster && caster != 0);
            Active.Add(new ActiveCallout
            {
                Caster = caster,
                ActionId = actionId,
                Info = info,
                ActionName = actionName,
                CastTime = Math.Max(castTime, 0.5f),
                Start = DateTime.Now,
            });
        }

        var spoken = info.Label != null ? $"{info.Label}: {info.Text}" : info.Text;
        // Si varios enemigos lanzan lo mismo a la vez, solo se avisa una vez por chat, mensaje o voz
        var now = DateTime.Now;
        if (lastSpoken.TryGetValue(spoken, out var last) && (now - last).TotalSeconds < 1.5) return;
        lastSpoken[spoken] = now;

        if (cfg.ShowToast) Plugin.ToastGui.ShowQuest(spoken);
        if (cfg.EchoToChat) Plugin.ChatGui.Print($"[Aviso] {spoken}");
        if (cfg.UseTts) plugin.Speech.Speak(spoken, cfg.TtsRate, cfg.TtsVolume);
    }

    /// <summary>Muestra un aviso de prueba de una habilidad (o un texto suelto si id = 0).</summary>
    public void Test(uint id)
    {
        var info = id != 0 ? Resolve(id, ignoreFilters: true) : null;
        info ??= new Resolved("Frontal (media sala)", null, null, "aoe", plugin.Configuration.Category("aoe").Color, 1f);
        Announce(info, 0, id, id != 0 ? GetActionName(id) : "Prueba", 4f);
    }

    public static string GetActionName(uint actionId)
    {
        var row = Plugin.DataManager.GetExcelSheet<LuminaAction>().GetRowOrDefault(actionId);
        var name = row?.Name.ExtractText();
        return string.IsNullOrWhiteSpace(name) ? $"#{actionId}" : name;
    }
}
