# Coleccionables a la web

Plugin de Dalamud para FFXIV: cuando consigues una montura, un minion, una partitura, un logro..., lo marca solo en tu [web de coleccionables](../web-coleccionables/README.md) (la tuya, en Cloudflare). Funciona igual en PC y en Steam Deck.

**Solo lee datos del juego.** No hace nada por ti ni cambia nada, y solo envía a la dirección que tú conectes: qué coleccionables tienes, sin el nombre del personaje.

## Conectarlo
1. En tu web, pulsa **Conexión** → **Copiar enlace**. Ese enlace lleva tu clave: no lo compartas.
2. En el juego, escribe `/coleccion` y pulsa **Pegar enlace y conectar**.

La primera vez envía todo lo que tienes; después, cada cosa nueva a los pocos segundos.

## Qué lee
- Monturas, minions, partituras, emotes, peinados, bardas, accesorios, gafas, cartas, retratos y hechizos de Blue Mage.
- **Logros y títulos**: abre una vez la ventana de Logros y la lista de títulos para que el juego los cargue todos.
- **Reliquias**: solo las que llevas encima (inventario, cofre de armas o equipadas). No ve criados, alforjas ni armario, ni los pasos que ya hayas mejorado.

Solo añade, nunca quita: si desmarcas algo en la web, no lo vuelve a marcar (salvo que pulses *Volver a enviar todo*). Se conecta a un solo personaje, el primero que entre.

Comandos: `/coleccion`, `/coleccion ahora`.
