# Medidor de Daño

Plugin de Dalamud para FFXIV: una ventana tipo **Details/Recount** dentro del juego y en español, con el daño, la curación, el daño recibido y las muertes de cada miembro de la party o la alianza.

**Necesita IINACT**, otro plugin de Dalamud que hace los cálculos igual que ACT, pero sin instalar ACT ni navegador. Este medidor se conecta a IINACT por dentro del juego y solo muestra los datos.

## Instalar IINACT
1. `/xlsettings` → pestaña **Experimental** → **Custom Plugin Repositories**.
2. Añade `https://raw.githubusercontent.com/marzent/IINACT/main/repo.json`, pulsa **+**, marca **Enabled** y guarda.
3. `/xlplugins` → busca **IINACT** → instalar. El medidor se conecta solo.

## Qué hace
- Barras por jugador con su color de job, icono, puesto, DPS (o HPS) y % del total. Tu barra se resalta y, si no estás entre los primeros, sales igualmente al final.
- Cuatro vistas: **Daño**, **Curación**, **Recibido** y **Muertes**.
- Al pasar por encima: daño total, críticos, directos, golpe más fuerte, curación, sobrecuración y daño recibido.
- Al pulsar una barra: **desglose por habilidad** (total, %, golpes, máximo, críticos y directos). Es aproximado: los DoT que el juego no atribuye a nadie los reparte IINACT y no salen en el desglose.
- **Historial** de los últimos combates (10 por defecto) para revisarlos después.
- Mascotas sumadas a su dueño, Limit Break opcional, opción para ocultar los nombres de los demás (capturas), ventana fijable y transparente, y ajustes propios en la **Steam Deck**.
- Comandos: `/medidor`, `/medidor ajustes`, `/medidor reiniciar`, `/medidor daño | curacion | recibido | muertes`.

Solo lo ves tú. Comentar o recriminar el DPS de otros jugadores va contra las normas del juego.
