using System;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace ColeccionSync;

/// <summary>¿Tiene el personaje esto? Los tipos y los id son los mismos que usa la web.</summary>
public static class Collection
{
    public static bool Has(string type, uint id) => type switch
    {
        "mount" => Row<Mount>(id) is { } r && Plugin.UnlockState.IsMountUnlocked(r),
        "minion" => Row<Companion>(id) is { } r && Plugin.UnlockState.IsCompanionUnlocked(r),
        "orch" => Row<Orchestrion>(id) is { } r && Plugin.UnlockState.IsOrchestrionUnlocked(r),
        "emote" => Row<Emote>(id) is { } r && Plugin.UnlockState.IsEmoteUnlocked(r),
        "hair" => Plugin.UnlockState.IsUnlockLinkUnlocked(id),            // el id es el enlace de desbloqueo
        "barding" => Row<BuddyEquip>(id) is { } r && Plugin.UnlockState.IsBuddyEquipUnlocked(r),
        "fashion" => Row<Ornament>(id) is { } r && Plugin.UnlockState.IsOrnamentUnlocked(r),
        "face" => Row<GlassesStyle>(id) is { } r && Plugin.UnlockState.IsGlassesStyleUnlocked(r),
        "card" => Row<TripleTriadCard>(id) is { } r && Plugin.UnlockState.IsTripleTriadCardUnlocked(r),
        "frame" => Row<Item>(id) is { } r && Plugin.UnlockState.IsItemUnlocked(r), // el id es el del objeto (Framer's Kit)
        "blu" => Row<AozAction>(id) is { } r && Plugin.UnlockState.IsAozActionUnlocked(r),
        "ach" => Row<Achievement>(id) is { } r && Plugin.UnlockState.IsAchievementComplete(r),
        "tit" => Row<Title>(id) is { } r && Plugin.UnlockState.IsTitleUnlocked(r),
        "rel" => Plugin.Config.Relics && Carried(id),
        _ => false,
    };

    /// <summary>Encima: inventario, cofre de armas y lo equipado. No ve criados, alforjas ni el armario.</summary>
    private static unsafe bool Carried(uint item)
    {
        var inv = InventoryManager.Instance();
        return inv != null && (inv->GetInventoryItemCount(item) > 0 || inv->GetInventoryItemCount(item, true) > 0);
    }

    private static T? Row<T>(uint id) where T : struct, IExcelRow<T> => Plugin.DataManager.GetExcelSheet<T>().GetRowOrDefault(id);
}
