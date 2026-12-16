using System;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;

namespace AurasFaciles;

/// <summary>Un marcador que ha aparecido sobre alguien.</summary>
public sealed record MarkerSeen(uint ActorId, uint MarkerId, DateTime Time, string Who);

/// <summary>Un tether activo entre dos personajes.</summary>
public sealed record TetherSeen(uint SourceId, uint TargetId, uint TetherId, string Source, string Target);

/// <summary>Un casteo de enemigo en curso.</summary>
public sealed record CastSeen(uint CasterId, uint ActionId, float Remaining, float Total, string Caster);

/// <summary>
/// Vigila lo que hacen los bosses: casteos, marcadores sobre la cabeza y tethers.
/// Solo lee información del juego; no actúa por ti.
/// </summary>
public sealed unsafe class Events : IDisposable
{
    // Mensaje del servidor que, entre otras cosas, pone los marcadores sobre la cabeza (categoría 34).
    // Misma firma que usa BossMod; si un parche la rompe, solo dejan de funcionar los marcadores.
    private const string ActorControlSignature = "E8 ?? ?? ?? ?? 0F B7 0B 83 E9 64";
    private const uint TargetIconCategory = 34;

    private delegate void ActorControlDelegate(uint actorId, uint category, uint p1, uint p2, uint p3, uint p4, uint p5, uint p6, uint p7, uint p8, ulong targetId, byte replaying);
    private readonly Hook<ActorControlDelegate>? hook;

    public string? HookError { get; }

    public readonly List<MarkerSeen> Markers = new();       // últimos marcadores (los más nuevos al final)
    public readonly List<TetherSeen> Tethers = new();       // tethers activos ahora
    public readonly List<CastSeen> Casts = new();           // casteos de enemigos ahora

    // Para el asistente: lo visto recientemente
    public readonly List<uint> RecentMarkers = new();
    public readonly List<uint> RecentTethers = new();
    public readonly List<uint> RecentCasts = new();

    public Events()
    {
        try
        {
            hook = Plugin.GameInterop.HookFromSignature<ActorControlDelegate>(ActorControlSignature, Detour);
            hook.Enable();
        }
        catch (Exception e)
        {
            HookError = e.Message;
            Plugin.Log.Warning(e, "[Auras] No se pudo vigilar los marcadores; el resto funciona");
        }
        Plugin.Framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        Plugin.Framework.Update -= OnUpdate;
        hook?.Dispose();
    }

    private void Detour(uint actorId, uint category, uint p1, uint p2, uint p3, uint p4, uint p5, uint p6, uint p7, uint p8, ulong targetId, byte replaying)
    {
        hook!.Original(actorId, category, p1, p2, p3, p4, p5, p6, p7, p8, targetId, replaying);
        try
        {
            if (category != TargetIconCategory) return;
            var who = Plugin.ObjectTable.SearchByEntityId(actorId)?.Name.TextValue ?? "";
            Markers.Add(new MarkerSeen(actorId, p1, DateTime.Now, who));
            if (Markers.Count > 64) Markers.RemoveAt(0);
            Remember(RecentMarkers, p1);
        }
        catch (Exception e)
        {
            Plugin.Log.Debug(e, "[Auras] Error leyendo un marcador");
        }
    }

    private void OnUpdate(IFramework framework)
    {
        try
        {
            Tethers.Clear();
            Casts.Clear();
            if (Plugin.ObjectTable.LocalPlayer == null) return;

            foreach (var obj in Plugin.ObjectTable)
            {
                if (obj is not ICharacter chr) continue;

                // Tethers
                var native = (Character*)chr.Address;
                if (native != null)
                {
                    foreach (var t in native->Vfx.Tethers)
                    {
                        if (t.Id == 0) continue;
                        var targetId = t.TargetId.ObjectId;
                        var target = Plugin.ObjectTable.SearchByEntityId(targetId);
                        Tethers.Add(new TetherSeen(chr.EntityId, targetId, t.Id, chr.Name.TextValue, target?.Name.TextValue ?? ""));
                        Remember(RecentTethers, t.Id);
                    }
                }

                // Casteos de enemigos
                if (obj is IBattleNpc npc && npc.BattleNpcKind == BattleNpcSubKind.Combatant && npc.IsCasting && npc.CastActionId != 0)
                {
                    Casts.Add(new CastSeen(npc.EntityId, npc.CastActionId, Math.Max(0, npc.TotalCastTime - npc.CurrentCastTime), npc.TotalCastTime, npc.Name.TextValue));
                    Remember(RecentCasts, npc.CastActionId);
                }
            }

            // Los marcadores viejos (más de 30 s) ya no interesan
            Markers.RemoveAll(m => (DateTime.Now - m.Time).TotalSeconds > 30);
        }
        catch (Exception e)
        {
            Plugin.Log.Debug(e, "[Auras] Error vigilando tethers y casteos");
        }
    }

    private static void Remember(List<uint> list, uint id)
    {
        if (list.Count > 0 && list[0] == id) return;
        list.Remove(id);
        list.Insert(0, id);
        if (list.Count > 40) list.RemoveAt(list.Count - 1);
    }

    /// <summary>¿Este personaje es "a quién afecta" según el alcance elegido?</summary>
    public static bool Matches(Scope scope, uint entityId)
    {
        var me = Plugin.ObjectTable.LocalPlayer;
        if (me == null) return false;
        switch (scope)
        {
            case Scope.Me:
                return entityId == me.EntityId;
            case Scope.Party:
                if (entityId == me.EntityId) return true;
                foreach (var p in Plugin.PartyList)
                    if (p.EntityId == entityId) return true;
                return false;
            case Scope.MyTarget:
                return Plugin.TargetManager.Target?.EntityId == entityId;
            default:
                return true;
        }
    }
}
