#!/usr/bin/env bash
# Regenera la lista de coleccionables con los datos del parche actual.
# Uso: actualizar.sh [--forzar]   (sin ella, no hace nada si las fuentes no han cambiado)
set -euo pipefail
AQUI="$(cd "$(dirname "$0")" && pwd)"; PUB="$AQUI/../public"
T="${TRABAJO:-$(mktemp -d)}"; mkdir -p "$T/fuentes" "$T/gen/site"
JUEGO=https://github.com/xivapi/ffxiv-datamining.git
LUMINA=https://github.com/Critical-Impact/LuminaSupplemental.git
TEAMCRAFT=https://github.com/ffxiv-teamcraft/ffxiv-teamcraft.git
COLLECT=https://github.com/mattantonelli/ffxiv-collect.git

huella="$(git ls-remote "$JUEGO" HEAD | cut -f1) $(git ls-remote "$LUMINA" HEAD | cut -f1)"
if [ "${1:-}" != "--forzar" ] && [ "$huella" = "$(cat "$AQUI/huella.txt" 2>/dev/null || true)" ]; then
  echo "Las fuentes no han cambiado."; exit 0
fi

bajar() { # carpeta, repositorio, archivos...
  local d="$T/fuentes/$1" u="$2"; shift 2
  [ -d "$d" ] && return
  git clone -q --depth 1 --filter=blob:none --no-checkout "$u" "$d"
  git -C "$d" sparse-checkout set --no-cone "$@"
  git -C "$d" checkout -q
}
# Solo se leen datos (csv, json, yml): no se ejecuta nada de estos repositorios
bajar juego "$JUEGO" /csv/en/Achievement.csv /csv/en/AchievementCategory.csv /csv/en/AchievementKind.csv /csv/en/Action.csv /csv/en/AozAction.csv /csv/en/AozActionTransient.csv /csv/en/BannerBg.csv /csv/en/BannerCondition.csv /csv/en/BannerDecoration.csv /csv/en/BannerFrame.csv /csv/en/BeastTribe.csv /csv/en/BuddyEquip.csv /csv/en/CharaCardBase.csv /csv/en/CharaCardDecoration.csv /csv/en/CharaCardHeader.csv /csv/en/CharaMakeCustomize.csv /csv/en/ChocoboRaceItem.csv /csv/en/ClassJob.csv /csv/en/CollectablesShopRewardScrip.csv /csv/en/Companion.csv /csv/en/CompanionTransient.csv /csv/en/ContentFinderCondition.csv /csv/en/ContentRoulette.csv /csv/en/ContentType.csv /csv/en/ContentUICategory.csv /csv/en/CustomTalk.csv /csv/en/DeepDungeon.csv /csv/en/DisposalShopItem.csv /csv/en/DynamicEvent.csv /csv/en/ENpcBase.csv /csv/en/ENpcResident.csv /csv/en/EObjName.csv /csv/en/Emote.csv /csv/en/EmoteCategory.csv /csv/en/EventItem.csv /csv/en/ExVersion.csv /csv/en/FCCShop.csv /csv/en/Fate.csv /csv/en/FateShop.csv /csv/en/FateTokenType.csv /csv/en/FccShop.csv /csv/en/Festival.csv /csv/en/GCScripShopItem.csv /csv/en/GilShop.csv /csv/en/GilShopItem.csv /csv/en/Glasses.csv /csv/en/GlassesStyle.csv /csv/en/GuildOrder.csv /csv/en/HairMakeType.csv /csv/en/InclusionShop.csv /csv/en/InclusionShopCategory.csv /csv/en/InclusionShopSeries.csv /csv/en/InstanceContent.csv /csv/en/InstanceContentCSBonus.csv /csv/en/Item.csv /csv/en/ItemAction.csv /csv/en/ItemSearchCategory.csv /csv/en/ItemUICategory.csv /csv/en/JournalCategory.csv /csv/en/JournalGenre.csv /csv/en/Level.csv /csv/en/MJIItemPouch.csv /csv/en/Map.csv /csv/en/MirageStoreSetItem.csv /csv/en/Mount.csv /csv/en/MountTransient.csv /csv/en/Orchestrion.csv /csv/en/OrchestrionCategory.csv /csv/en/OrchestrionUiparam.csv /csv/en/Ornament.csv /csv/en/PatchMark.csv /csv/en/PlaceName.csv /csv/en/PreHandler.csv /csv/en/PvPSeries.csv /csv/en/Quest.csv /csv/en/Recipe.csv /csv/en/SatisfactionNpc.csv /csv/en/SpecialShop.csv /csv/en/Stain.csv /csv/en/TerritoryType.csv /csv/en/Title.csv /csv/en/Tomestones.csv /csv/en/TomestonesItem.csv /csv/en/TopicSelect.csv /csv/en/TreasureHuntRank.csv /csv/en/TripleTriad.csv /csv/en/TripleTriadCard.csv /csv/en/TripleTriadCardResident.csv /csv/en/TripleTriadCardType.csv /csv/en/Weather.csv
bajar lumina "$LUMINA" /src/LuminaSupplemental.Excel/Generated/
bajar teamcraft "$TEAMCRAFT" /libs/data/src/lib/extracts/extracts.json /libs/data/src/lib/json/achievements.json /libs/data/src/lib/json/fates.json /libs/data/src/lib/json/instances.json /libs/data/src/lib/json/item-patch.json /libs/data/src/lib/json/items.json /libs/data/src/lib/json/maps.json /libs/data/src/lib/json/mobs.json /libs/data/src/lib/json/mounts.json /libs/data/src/lib/json/npcs.json /libs/data/src/lib/json/patch-names.json /libs/data/src/lib/json/places.json /libs/data/src/lib/json/quests.json /libs/data/src/lib/json/shops.json
bajar collect "$COLLECT" /config/achievements.yml

# El parche sale del mensaje del último cambio («7.58h1 (#124)»); si no, del último conocido en ItemPatch
PARCHE="$(git -C "$T/fuentes/juego" log -1 --format=%s | grep -oE '^[0-9]+\.[0-9]+' || true)"
[ -n "$PARCHE" ] || PARCHE="$(tail -n +2 "$T/fuentes/lumina/src/LuminaSupplemental.Excel/Generated/ItemPatch.csv" | cut -d, -f3 | tr -d '\r"' | sort -V | tail -1)"
echo "Parche $PARCHE"

export FUENTES="$T/fuentes" PYTHONPATH="$AQUI" PYTHONHASHSEED=0 PYTHONDONTWRITEBYTECODE=1
cd "$T/gen"
for paso in origenes monedas coleccion logros profesiones partituras; do
  echo "· $paso"; python3 "$AQUI/$paso.py" > "$paso.log"
done
python3 "$AQUI/fusionar.py" "$T/gen/site" "$PUB" "$PARCHE"
echo "$huella" > "$AQUI/huella.txt"
