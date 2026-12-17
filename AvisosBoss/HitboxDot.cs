using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;

namespace AvisosBoss;

/// <summary>
/// Punto en los pies del personaje. Para saber si un AoE te da, el juego mira el centro de tu personaje (un punto), no
/// todo el modelo: con el punto ves exactamente qué cuenta. Si estás dentro de un AoE que se está casteando, cambia de color.
/// </summary>
public static class HitboxDot
{
    public static void Draw(Plugin plugin)
    {
        var cfg = plugin.Configuration;
        if (!cfg.HitboxDot || !cfg.Enabled) return;
        if (!Plugin.ClientState.IsLoggedIn || Plugin.GameGui.GameUiHidden) return;
        if (Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent] || Plugin.Condition[ConditionFlag.WatchingCutscene] || Plugin.Condition[ConditionFlag.WatchingCutscene78]) return;
        if (cfg.HitboxOnlyInCombat && !CastWatcher.InCombat) return;
        if (cfg.HitboxOnlyInDuty && !CastWatcher.InDuty) return;

        var me = Plugin.ObjectTable.LocalPlayer;
        if (me == null) return;
        if (!Plugin.GameGui.WorldToScreen(me.Position, out var screen, out var inView) || !inView) return;

        var draw = ImGui.GetBackgroundDrawList();
        var inside = cfg.HitboxDangerColor && plugin.Watcher.InsideAoE;
        var color = ImGui.GetColorU32(inside ? cfg.HitboxDangerColorValue : cfg.HitboxColor);
        var r = Math.Max(1f, cfg.HitboxSize);

        // Anillo orientativo del tamaño del modelo (0,5 m): no es lo que cuenta para los AoE, solo ayuda a verlo
        if (cfg.HitboxRing) DrawGroundCircle(draw, me.Position, 0.5f, ImGui.GetColorU32(cfg.HitboxColor with { W = cfg.HitboxColor.W * 0.6f }));

        if (cfg.HitboxOutline) draw.AddCircleFilled(screen, r + 1.5f, ImGui.GetColorU32(cfg.HitboxOutlineColor), 24);
        draw.AddCircleFilled(screen, r, color, 24);
    }

    private static void DrawGroundCircle(ImDrawListPtr draw, Vector3 center, float radius, uint color)
    {
        const int segments = 32;
        Vector2? prev = null;
        for (var i = 0; i <= segments; ++i)
        {
            var a = i * MathF.PI * 2 / segments;
            var p = center + new Vector3(MathF.Cos(a) * radius, 0, MathF.Sin(a) * radius);
            if (!Plugin.GameGui.WorldToScreen(p, out var s))
            {
                prev = null;
                continue;
            }
            if (prev != null) draw.AddLine(prev.Value, s, color, 2f);
            prev = s;
        }
    }
}
