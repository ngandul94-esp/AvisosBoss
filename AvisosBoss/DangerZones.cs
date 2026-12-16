using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using LuminaAction = Lumina.Excel.Sheets.Action;

namespace AvisosBoss;

/// <summary>
/// ¿Me va a dar este AoE? Deduce la forma del ataque a partir de los datos del juego (igual que BossMod:
/// CastType, EffectRange, XAxisModifier y el dibujo del suelo) y comprueba si estás dentro.
/// Es una estimación: algunas mecánicas especiales no se pueden saber solo con esto.
/// </summary>
public static unsafe class DangerZones
{
    private enum Kind { None, Circle, Cone, Rect, Charge, Donut, Cross }

    private readonly record struct Shape(Kind Kind, float Range, float Width, float HalfAngle, float Inner, bool AddHitbox);

    private static readonly Dictionary<uint, Shape> Cache = new();
    private const float Margin = 0.5f;      // tu propio tamaño
    private const float RaidwideSize = 30f; // los círculos enormes son raidwides: no se esquivan

    /// <summary>true si estás dentro; false si estás fuera; null si no se puede saber (o no es esquivable).</summary>
    public static bool? Hits(IBattleNpc npc, Vector3 me)
    {
        var shape = ShapeOf(npc.CastActionId);
        if (shape.Kind == Kind.None) return null;

        var native = (BattleChara*)npc.Address;
        if (native == null) return null;
        var origin = native->CastInfo.TargetLocation;
        var rot = native->CastInfo.Rotation;
        var hitbox = shape.AddHitbox ? npc.HitboxRadius : 0f;

        var d = new Vector2(me.X - origin.X, me.Z - origin.Z);
        var dir = new Vector2(MathF.Sin(rot), MathF.Cos(rot));
        var right = new Vector2(dir.Y, -dir.X);
        var forward = Vector2.Dot(d, dir);
        var side = Vector2.Dot(d, right);
        var dist = d.Length();

        switch (shape.Kind)
        {
            case Kind.Circle:
                return dist <= shape.Range + hitbox + Margin;

            case Kind.Donut:
                return dist >= shape.Inner - Margin && dist <= shape.Range + Margin;

            case Kind.Cone:
            {
                if (dist > shape.Range + hitbox + Margin) return false;
                if (dist < Margin) return true;
                var angle = MathF.Acos(Math.Clamp(Vector2.Dot(d / dist, dir), -1f, 1f));
                return angle <= shape.HalfAngle + Margin / Math.Max(dist, 1f);
            }

            case Kind.Rect:
                return forward >= -Margin && forward <= shape.Range + hitbox + Margin && MathF.Abs(side) <= shape.Width / 2 + Margin;

            case Kind.Cross:
            {
                var len = shape.Range + Margin;
                var hw = shape.Width / 2 + Margin;
                return (MathF.Abs(forward) <= len && MathF.Abs(side) <= hw) || (MathF.Abs(side) <= len && MathF.Abs(forward) <= hw);
            }

            case Kind.Charge:
            {
                // Carga: un rectángulo desde el enemigo hasta el punto al que salta
                var start = new Vector2(npc.Position.X, npc.Position.Z);
                var end = new Vector2(origin.X, origin.Z);
                var seg = end - start;
                var len = seg.Length();
                if (len < 0.1f) return false;
                var u = seg / len;
                var p = new Vector2(me.X, me.Z) - start;
                var along = Vector2.Dot(p, u);
                var across = MathF.Abs(Vector2.Dot(p, new Vector2(u.Y, -u.X)));
                return along >= -Margin && along <= len + Margin && across <= shape.Width / 2 + Margin;
            }
        }
        return null;
    }

    /// <summary>
    /// ¿Estás mirando hacia el origen de una mirada (gaze)? El juego te alcanza si el enemigo está dentro
    /// de tu campo de visión (unos 45° a cada lado de hacia donde miras).
    /// </summary>
    public static bool IsLookingAt(IBattleNpc npc, IGameObject me)
    {
        var native = (BattleChara*)npc.Address;
        if (native == null) return false;
        var target = native->CastInfo.TargetLocation;
        // Si la mirada no tiene un punto propio, sale del enemigo
        var src = new Vector2(target.X, target.Z);
        if (src == Vector2.Zero) src = new Vector2(npc.Position.X, npc.Position.Z);
        var toSrc = src - new Vector2(me.Position.X, me.Position.Z);
        var dist = toSrc.Length();
        if (dist < 0.1f) return true;
        var row = Plugin.DataManager.GetExcelSheet<LuminaAction>().GetRowOrDefault(npc.CastActionId);
        var range = row?.EffectRange ?? 0;
        if (range > 0 && dist > range + npc.HitboxRadius + 1f) return false;
        var facing = new Vector2(MathF.Sin(me.Rotation), MathF.Cos(me.Rotation));
        var angle = MathF.Acos(Math.Clamp(Vector2.Dot(toSrc / dist, facing), -1f, 1f));
        return angle <= MathF.PI / 4;
    }

    private static Shape ShapeOf(uint actionId)
    {
        if (Cache.TryGetValue(actionId, out var cached)) return cached;
        var shape = new Shape(Kind.None, 0, 0, 0, 0, false);
        try
        {
            var row = Plugin.DataManager.GetExcelSheet<LuminaAction>().GetRowOrDefault(actionId);
            if (row is { } a)
            {
                float range = a.EffectRange;
                float width = a.XAxisModifier;
                var path = a.Omen.ValueNullable?.Path.ExtractText() ?? "";
                shape = a.CastType switch
                {
                    2 when range < RaidwideSize => new Shape(Kind.Circle, range, 0, 0, 0, false),
                    5 when range < RaidwideSize => new Shape(Kind.Circle, range, 0, 0, 0, true),
                    3 => new Shape(Kind.Cone, range, 0, ConeHalfAngle(path), 0, true),
                    13 => new Shape(Kind.Cone, range, 0, ConeHalfAngle(path), 0, false),
                    4 => new Shape(Kind.Rect, range, width, 0, 0, true),
                    12 => new Shape(Kind.Rect, range, width, 0, 0, false),
                    8 => new Shape(Kind.Charge, range, width, 0, 0, false),
                    10 => new Shape(Kind.Donut, range, 0, 0, DonutInner(path, range), false),
                    11 => new Shape(Kind.Cross, range, width, 0, 0, false),
                    _ => shape,
                };
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Debug(e, $"[Avisos] Sin forma para la habilidad {actionId}");
        }
        Cache[actionId] = shape;
        return shape;
    }

    // "gl_fan120_1bf" -> 120 grados (la mitad, en radianes)
    private static float ConeHalfAngle(string path)
    {
        var pos = path.IndexOf("fan", StringComparison.Ordinal);
        if (pos >= 0 && pos + 6 <= path.Length && int.TryParse(path.AsSpan(pos + 3, 3), out var deg))
            return deg * MathF.PI / 360f;
        return MathF.PI / 2; // sin dato: media sala
    }

    // El radio interior del donut viene en el nombre del dibujo del suelo (como lee BossMod)
    private static float DonutInner(string path, float outer)
    {
        foreach (var (key, offset) in new[] { ("sircle_", 9), ("sicle_", 8), ("circle", 8) })
        {
            var pos = path.IndexOf(key, StringComparison.Ordinal);
            if (pos >= 0 && pos + offset + 2 <= path.Length && int.TryParse(path.AsSpan(pos + offset, 2), out var inner) && inner > 0 && inner < outer)
                return inner;
        }
        return outer / 3f;
    }
}
