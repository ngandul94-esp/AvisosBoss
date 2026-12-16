using System;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace AurasFaciles;

/// <summary>Estado de un aura en este momento.</summary>
public struct AuraState
{
    public bool Visible;
    public bool Ready;        // habilidad lista / buff puesto
    public float Remaining;   // segundos que faltan (recarga o duración); 0 = nada que contar
    public float Total;       // duración total (para barras y el sombreado del icono)
    public int Stacks;        // acumulaciones del buff o cargas disponibles
    public int MaxCharges;
}

/// <summary>Lee del juego el estado de cada aura. Solo lee: no actúa por ti.</summary>
public static unsafe class Engine
{
    public static bool InCombat => Plugin.Condition[ConditionFlag.InCombat];

    public static bool InDuty =>
        Plugin.Condition[ConditionFlag.BoundByDuty] ||
        Plugin.Condition[ConditionFlag.BoundByDuty56] ||
        Plugin.Condition[ConditionFlag.BoundByDuty95];

    public static uint CurrentJob => Plugin.ObjectTable.LocalPlayer?.ClassJob.RowId ?? 0;

    // Para las duraciones totales de buffs (el juego solo da lo que queda): recordamos el máximo visto
    private static readonly Dictionary<(uint, uint), float> MaxSeen = new();

    public static AuraState Evaluate(Aura a, bool preview)
    {
        var s = a.Kind switch
        {
            AuraKind.Cooldown => Cooldown(a),
            AuraKind.BuffOnMe => StatusOn(a, Plugin.ObjectTable.LocalPlayer, false),
            AuraKind.DebuffOnTarget => StatusOn(a, Plugin.TargetManager.Target as IBattleChara, true),
            AuraKind.EnemyCast => EnemyCast(a),
            AuraKind.HeadMarker => Marker(a),
            _ => TetherState(a),
        };
        if (preview)
        {
            // En modo "colocar" se ven todas con valores de ejemplo
            s.Visible = true;
            if (s.Total <= 0) { s.Total = 30; s.Remaining = 12; }
        }
        return s;
    }

    private static AuraState Cooldown(Aura a)
    {
        var s = new AuraState();
        var am = ActionManager.Instance();
        if (am == null || a.ActionId == 0) return s;

        var id = am->GetAdjustedActionId(a.ActionId);
        var total = am->GetRecastTime(ActionType.Action, id);
        var elapsed = am->GetRecastTimeElapsed(ActionType.Action, id);
        var maxCharges = (int)ActionManager.GetMaxCharges(id, 0);
        var charges = (int)am->GetCurrentCharges(id);

        s.MaxCharges = maxCharges;
        if (maxCharges > 1)
        {
            var perCharge = total / maxCharges;
            s.Stacks = charges;
            s.Ready = charges > 0;
            if (charges < maxCharges && perCharge > 0)
            {
                s.Total = perCharge;
                s.Remaining = Math.Max(0, perCharge - elapsed % perCharge);
            }
        }
        else
        {
            var onCooldown = total > 0 && elapsed > 0 && elapsed < total;
            s.Ready = !onCooldown;
            if (onCooldown)
            {
                s.Total = total;
                s.Remaining = total - elapsed;
            }
        }

        s.Visible = a.When switch
        {
            ShowWhen.Ready => s.Ready,
            ShowWhen.OnCooldown => s.Remaining > 0,
            _ => true,
        };
        return s;
    }

    private static AuraState StatusOn(Aura a, IBattleChara? who, bool isTarget)
    {
        var s = new AuraState();
        var me = Plugin.ObjectTable.LocalPlayer;
        if (who == null || me == null)
        {
            // Sin objetivo no tiene sentido avisar de un debuff que falta
            s.Visible = false;
            return s;
        }

        var found = false;
        foreach (var st in who.StatusList)
        {
            if (st.StatusId != a.StatusId) continue;
            if (isTarget && a.OnlyMine && st.SourceId != me.EntityId) continue;
            found = true;
            s.Remaining = Math.Max(0, st.RemainingTime);
            s.Stacks = st.Param;
            var key = (a.StatusId, who.EntityId);
            if (!MaxSeen.TryGetValue(key, out var max) || s.Remaining > max) MaxSeen[key] = max = s.Remaining;
            s.Total = max;
            break;
        }

        s.Ready = found;
        s.Visible = a.When switch
        {
            ShowWhen.Active => found,
            ShowWhen.Missing => !found,
            ShowWhen.LessThan => !found || (s.Remaining > 0 && s.Remaining < a.Seconds),
            _ => true,
        };
        // Un objetivo que no es enemigo (o un NPC amistoso) no necesita avisos de "te falta el DoT"
        if (isTarget && !found && who is not IBattleNpc) s.Visible = false;
        return s;
    }

    private static AuraState EnemyCast(Aura a)
    {
        var s = new AuraState();
        foreach (var c in Plugin.Events.Casts)
        {
            if (c.ActionId != a.ActionId) continue;
            if (a.Scope == Scope.MyTarget && Plugin.TargetManager.Target?.EntityId != c.CasterId) continue;
            // Si varios enemigos lo lanzan, se muestra el que acaba antes
            if (!s.Visible || c.Remaining < s.Remaining)
            {
                s.Visible = true;
                s.Ready = true;
                s.Remaining = c.Remaining;
                s.Total = c.Total;
            }
        }
        return s;
    }

    private static AuraState Marker(Aura a)
    {
        var s = new AuraState();
        var now = DateTime.Now;
        foreach (var m in Plugin.Events.Markers)
        {
            if (m.MarkerId != a.MarkerId || !Events.Matches(a.Scope, m.ActorId)) continue;
            var left = a.Duration - (float)(now - m.Time).TotalSeconds;
            if (left <= 0) continue;
            s.Visible = true;
            s.Ready = true;
            s.Remaining = Math.Max(s.Remaining, left);
            s.Total = a.Duration;
            s.Stacks++;
        }
        if (s.Stacks <= 1) s.Stacks = 0; // el número solo si hay varios marcados
        return s;
    }

    private static AuraState TetherState(Aura a)
    {
        var s = new AuraState();
        foreach (var t in Plugin.Events.Tethers)
        {
            if (t.TetherId != a.TetherId) continue;
            if (!Events.Matches(a.Scope, t.SourceId) && !Events.Matches(a.Scope, t.TargetId)) continue;
            s.Visible = true;
            s.Ready = true;
            s.Stacks++;
        }
        if (s.Stacks <= 1) s.Stacks = 0;
        return s;
    }

    public static bool GroupVisible(AuraGroup g) => g.Visibility switch
    {
        GroupVisibility.InCombat => InCombat,
        GroupVisibility.InDuty => InDuty,
        _ => true,
    };
}
