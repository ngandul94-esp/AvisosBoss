using System;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game.Character;

namespace AvisosBoss;

/// <summary>Un tether activo entre dos personajes.</summary>
public readonly record struct TetherNow(uint SourceId, uint TargetId, uint TetherId, string Source, string Target);

/// <summary>
/// Marcadores sobre la cabeza (mensaje ActorControl del servidor, categoría 34) y tethers activos.
/// Solo lee: no actúa por ti.
/// </summary>
public sealed unsafe class Events : IDisposable
{
    // Misma firma que usa BossMod; si un parche la rompe, solo dejan de funcionar los marcadores.
    private const string ActorControlSignature = "E8 ?? ?? ?? ?? 0F B7 0B 83 E9 64";
    private const uint TargetIconCategory = 34;

    private delegate void ActorControlDelegate(uint actorId, uint category, uint p1, uint p2, uint p3, uint p4, uint p5, uint p6, uint p7, uint p8, ulong targetId, byte replaying);
    private readonly Hook<ActorControlDelegate>? hook;

    public string? HookError { get; }

    /// <summary>Se llama cuando aparece un marcador sobre alguien (id del personaje, id del marcador).</summary>
    public event Action<uint, uint>? MarkerAppeared;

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
            Plugin.Log.Warning(e, "[Avisos] No se pueden vigilar los marcadores; el resto funciona");
        }
    }

    public void Dispose() => hook?.Dispose();

    private void Detour(uint actorId, uint category, uint p1, uint p2, uint p3, uint p4, uint p5, uint p6, uint p7, uint p8, ulong targetId, byte replaying)
    {
        hook!.Original(actorId, category, p1, p2, p3, p4, p5, p6, p7, p8, targetId, replaying);
        if (category != TargetIconCategory) return;
        try
        {
            MarkerAppeared?.Invoke(actorId, p1);
        }
        catch (Exception e)
        {
            Plugin.Log.Debug(e, "[Avisos] Error con un marcador");
        }
    }

    /// <summary>Lee los tethers que hay ahora mismo entre personajes cercanos.</summary>
    public static void ReadTethers(List<TetherNow> into)
    {
        into.Clear();
        foreach (var obj in Plugin.ObjectTable)
        {
            if (obj is not ICharacter chr) continue;
            var native = (Character*)chr.Address;
            if (native == null) continue;
            foreach (var t in native->Vfx.Tethers)
            {
                if (t.Id == 0) continue;
                var targetId = t.TargetId.ObjectId;
                var target = Plugin.ObjectTable.SearchByEntityId(targetId);
                into.Add(new TetherNow(chr.EntityId, targetId, t.Id, chr.Name.TextValue, target?.Name.TextValue ?? ""));
            }
        }
    }

    /// <summary>¿Es este personaje yo, o alguien de mi grupo?</summary>
    public static bool IsMe(uint entityId) => Plugin.ObjectTable.LocalPlayer?.EntityId == entityId;

    public static bool IsPartyMember(uint entityId)
    {
        if (IsMe(entityId)) return true;
        foreach (var p in Plugin.PartyList)
            if (p.EntityId == entityId) return true;
        return false;
    }
}
