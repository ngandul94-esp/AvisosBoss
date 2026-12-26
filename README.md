# Avisos de Boss

Plugin de Dalamud para FFXIV. Cuando un boss empieza a lanzar una habilidad, te dice **qué es** y, si la habilidad tiene varias versiones, **qué ha elegido**:

- `Frontal (media sala)` · `Donut alrededor del boss` · `Cono (90°)` · `Daño a toda la sala` · `Tankbuster` · `Juntarse` · `Torres`…
- `► Half Full: DERECHA` · `► Sublime (anchos): FUEGO / AGUA` · `► Phantom Rune: DONUT` · `► Wandering Shot: NORTE`

> También está **Medidor de Daño**: una ventana tipo Details en español con el daño, la curación y las muertes de la party o alianza (necesita IINACT). Ver [MedidorDano/README.md](MedidorDano/README.md). Se instala desde la misma dirección de repositorio.
>
> Y **Coleccionables a la web**: apunta en tu propia web de coleccionables lo que vas consiguiendo. Ver [ColeccionSync/README.md](ColeccionSync/README.md).

No dibuja zonas ni te dice dónde ponerte: solo avisa. Es **independiente**: no necesita BossMod (aunque puedes usar los dos a la vez).

- Unas **12.000 habilidades** descritas y **1.240 con elección** (izquierda/derecha, delante/detrás, dentro/fuera, cerca/lejos, puntos cardinales, giro, círculo/donut/cruz, elementos, luz/oscuridad, colores, grande/pequeño, pares/impares) en unos **1.300 combates**.
- Puedes cambiar el **texto, el color y el tamaño** de cualquier aviso, ocultarlo o añadir los tuyos, todo desde el juego.
- **Secuencias**: si una habilidad encadena golpes, el aviso lo dice (`► Leaping One Two Paw: DERECHA → IZQUIERDA → DERECHA`, `Daño a toda la sala ×7`, `Línea → luego empuje`).
- **Siguiente mecánica**: en unos 156 combates con línea de tiempo (extremes, savages, ultimates, alliance raids, criterion…) avisa de lo que hará el boss después: `Siguiente: Cruz · en 8 s`. Si el boss va a elegir entre varias opciones, las muestra: `Siguiente: ► Half Full: ¿DERECHA o IZQUIERDA?`.
- **Líneas de tiempo de cactbot**: en unas 300 zonas (mazmorras, pruebas y raids normales, savages antiguos...) donde BossMod no tiene línea de tiempo, se usan las de [cactbot](https://github.com/OverlayPlugin/cactbot). No hace falta tener cactbot instalado. Se puede desactivar en *Comportamiento → Siguiente mecánica*.
- **Barras de próximas habilidades**, como las de cactbot: un panel aparte con lo que hará el boss en los próximos segundos (por defecto 30 s, hasta 5 barras), cada una con su color, el texto en español y los segundos que faltan; la barra se llena hasta que la habilidad cae y se resalta en los últimos segundos. Se configura en *Aspecto → Barras de próximas habilidades*.
- **Punto en los pies**: un punto (tamaño y color a tu gusto, con borde) en el centro de tu personaje, que es lo que el juego mira para saber si un AoE te da. Cambia a rojo si estás dentro de un AoE que se está casteando. Opcional: anillo del tamaño del personaje, solo en combate o solo en contenido. En *Aspecto → Punto en los pies*.
- **Ayuda para resolver** (pestaña del mismo nombre, activada de serie): te dice qué hacer en algunas mecánicas según el debuff que llevas, por ejemplo «Ponte en el lado ROJO» en Angra Mainyu (Crystal Tower) cuando lanza Double Vision, «Ve a la zona ALTA / BAJA» en Alexander o «Ve al símbolo del SOL» en Gubal Library. Incluye unas 30 soluciones sacadas de BossMod y traducidas, más las hechas a mano; puedes apagar cada una y **crear las tuyas** («si tengo este debuff / este marcador sobre la cabeza / este tether, y opcionalmente mientras el boss castea esto, muéstrame este texto»), eligiendo de lo que llevas puesto o de lo último que ha pasado. Incluye también **contadores de gente dentro del círculo** (Angra Mainyu: Level 100 Flare necesita impares y Level 150 Death un número que no sea múltiplo de 3), que te dicen «dentro 5 · bien» o «¡que salga o entre uno!». Tus soluciones se copian al exportar y viajan con los **perfiles compartidos**.
  También hay soluciones según los **estados del boss o de tu objetivo** («El siguiente Spark pega 3 veces: ¡cambio de tanque!» en Nabriales, «Tu objetivo es invencible: ¡cambia de objetivo!» en Irminsul), con filtro por rol; en tus soluciones puedes elegir si el estado va sobre ti, sobre un enemigo o sobre tu objetivo, y para qué roles vale.
- **Plan de mitigación**: en la chuleta de cada combate con línea de tiempo de BossMod, eliges qué habilidad defensiva usar en cada raidwide y tankbuster (un plan por job; están todas las defensivas de cada job y de su rol). Unos segundos antes (5 por defecto) sale «¡Usa Reprisal!», y si la tienes en recarga, cuánto le queda.
- **Cambios de fase**: avisa cuando la vida del boss se acerca al % en el que cambia de fase («Cambio de fase al 65 % · queda 3 %») y cuando lo cruza. BossMod casi nunca guarda esos %, así que el plugin los aprende de tus intentos (cuando el boss se vuelve inatacable a mitad de pelea) y también puedes escribirlos tú en la chuleta. Se copian al exportar.
- **A quién apunta**: si el ataque va contra un jugador, el aviso lo dice: `Tankbuster · ¡SOBRE TI!` o `Juntarse · sobre Fulano`.
- **Marcadores sobre la cabeza y tethers** con nombre (`Juntarse`, `Separarse`, `Tankbuster`, `Orden 2`, `Tether: estíralo`…), sacados de BossMod: unos 2.100 marcadores y 900 tethers de cientos de combates.
- **Según tu rol**: los tankbusters pueden salir grandes si eres tanque y pequeños si no, o solo si eres tanque.
- **¡Te va a dar!**: si un enemigo castea un AoE (círculo, cono, línea, donut, cruz o carga) y estás dentro, suena una alarma (el sonido `<se.N>` que elijas, o la voz diciendo «¡Sal!») y sale «¡ESTÁS DENTRO DEL AoE!» en rojo con los segundos que quedan. La forma se calcula con los datos del juego, como hace BossMod.
- **Miradas (gaze)**: si un enemigo castea una mirada y lo estás mirando, alarma y «¡NO LO MIRES! Date la vuelta».
- **Recordatorio de mitigación** (desactivable): en los combates con línea de tiempo, avisa unos segundos antes de un raidwide o un tankbuster (a tanques y healers, solo a tanques o a todos).
- **Chuleta del combate**: una ventanita con lo especial del combate en el que estás (qué elige el boss, marcadores, secuencias...). Se abre sola al empezar un combate conocido, o con `/avisos chuleta`.
- **Mis notas**: en la chuleta (y en la pestaña *Combates*) puedes escribir tu estrategia para cada combate («voy al oeste en las torres», «mitigo en el segundo raidwide»). Salen arriba de la chuleta, la chuleta se abre sola en los combates con notas y se copian al exportar.
- **Resumen al acabar** el combate o el wipe: en qué AoE estabas dentro cuando cayeron y cuáles esquivaste, en una ventana o en el chat (`/avisos resumen`).
- **Perfiles**: guarda tus ajustes con un nombre y haz que cambien solos según el contenido (mundo abierto, mazmorras, trials, extremes, raids, savage, ultimates...).
- **Debuffs de bosses sobre ti** (Doom, vulnerabilidades…): como en el juego, el icono del estado con el tiempo dentro, a la derecha o debajo de los avisos (o, si lo prefieres, como un aviso más con texto y barra).
- **Línea de tiempo aprendida**: en los combates sin línea de tiempo de BossMod (mazmorras, trials normales…), el plugin graba cada pelea y la guarda a nombre del boss (no por zona: los grupos de enemigos normales no cuentan). Guarda hasta 6 intentos por boss y solo avisa de lo siguiente cuando al menos 2 intentos coinciden; si el boss ha hecho cosas distintas en ese punto, avisa «A o B». La lista de bosses aprendidos está en la pestaña *Combates*.
- **Desactivar por combate**: pestaña *Combates* o `/avisos combate` para apagar los avisos de un combate que ya te sabes.
- **Interruptor general**: `/avisos on` y `/avisos off`, o pulsa en **«Avisos: ON/OFF»** en la barra de arriba, junto al minimapa (clic derecho: abre los ajustes). Apagado no se ve el marco ni suena nada.
- **Icono de la habilidad** delante de cada aviso, el mismo que usa el juego (se puede quitar en *Aspecto*).
- **Informar de un problema**: botón arriba en los ajustes o `/avisos informe`. Copia al portapapeles lo que ha pasado en los últimos 2 minutos (casteos, avisos, alarmas, marcadores, tu posición) para pegarlo y que se pueda corregir. No se envía nada a ningún sitio salvo que tú lo pegues.
- **Exportar / importar** (pestaña del mismo nombre): lleva todas tus opciones a otro ordenador, por ejemplo del PC a la Steam Deck. Como archivo `.json` o como un código de texto para copiar y pegar. Incluye ajustes, colores, perfiles, combates desactivados, avisos personalizados y, si quieres, las líneas aprendidas.
- **Perfiles compartidos** (pestaña *Perfiles*): una lista de perfiles subidos al repositorio para que todos los puedan usar. Desde el juego se ve la lista y se importa el que quieras, con sus avisos personalizados (en esas habilidades sustituyen a los tuyos). Para añadir uno tuyo, pulsa «Copiar para compartir» y envía el código al dueño del repositorio, que lo sube con `python tools/add_profile.py "<código>"`.
- **Steam Deck**: el plugin detecta la Deck y allí usa sus propios ajustes, encima de los normales y de los perfiles: tamaño del texto, textos cortos y un máximo de avisos a la vez (por defecto 3, los que van a caer antes). Se configura en *Aspecto → Steam Deck*; también se puede forzar en el PC para probarlo.
- **Textos cortos**: opción para ver solo la palabra clave del aviso («CONO», «JUNTA», «REPARTE», «MEDIA SALA»...). Viene activada en la Deck.
- **Avisos que caen a la vez, juntos**: si dos o más mecánicas caen con menos de 1 s de diferencia (ajustable), salen en una sola línea («CONO + JUNTA»), cada parte con su color e icono. La barra es la de la mecánica que cae primero; las demás se ven por su nombre en la línea. Se quita en *Aspecto → Texto*.
- **Donde más mueres**: cuando caes, apunta la habilidad del boss que acababa de caer (la última en la que estabas dentro). Sale en el resumen del combate y en la chuleta. Es una estimación: el juego no dice al plugin qué te mató.
- Los nombres de las mecánicas con elección salen como en el juego.
- Opcional: mensaje del juego en el centro, chat o voz.

## Instalarlo (jugadores)

1. En el juego, escribe `/xlsettings` → **Experimental** → **Custom Plugin Repositories**.
2. Pega esta dirección y pulsa **+**, marca la casilla y **Guardar**:

   ```
   https://raw.githubusercontent.com/ngandul94-esp/AvisosBoss/main/pluginmaster.json
   ```

3. `/xlplugins` → busca **Avisos de Boss** → **Instalar**.
4. Escribe `/avisos` para abrir los ajustes.

Las actualizaciones llegan solas desde Dalamud, como cualquier otro plugin.

## Uso

| Comando | Qué hace |
|---|---|
| `/avisos` | Abre la ventana de ajustes |
| `/avisos on` / `/avisos off` | Enciende o apaga todos los avisos (también desde la barra de arriba, junto al minimapa) |
| `/avisos informe` | Copia al portapapeles un informe de lo que ha pasado en los últimos 2 minutos |
| `/avisos prueba` | Activa o desactiva el **modo prueba**: el marco se ve siempre (con un aviso de ejemplo) para colocarlo y probar colores. Fuera de este modo, el marco solo aparece cuando hay un aviso |
| `/avisos combate` | Activa o desactiva los avisos del combate en el que estás |
| `/avisos chuleta` | Abre o cierra la chuleta del combate |
| `/avisos resumen` | Abre el resumen del último combate |
| `/avisos fijar` | Fija o desbloquea el marco de avisos. Fijado no recibe clics y se ve según *Cuándo se ve el marco fijado* (por defecto, solo en combate) |

La ventana (`/avisos`) está organizada en pestañas:

- **Comportamiento**: cuándo avisar (solo en contenido, casteo mínimo), a quién apunta y según tu rol (tankbusters), marcadores y tethers, y la siguiente mecánica (incluida la línea de tiempo aprendida).
- **Aspecto**: el marco (modo prueba, fijarlo y cuándo se ve), el tamaño del texto, el fondo del marco y la barra de casteo (colores y tamaño).
- **Tipos y colores**: qué tipos de aviso ver (elección del boss, raidwide, tankbuster, juntarse/separarse, marcadores, tethers, debuffs, siguiente mecánica…) y en qué color.
- **Sonido y mensajes**: mensaje en el centro de la pantalla, chat y voz.
- **Personalizar avisos**: buscador de toda la base de datos. En cada habilidad puedes poner **tu texto**, **color**, **tamaño**, **ocultarla** o **probarla**.
- **Combates**: todos los combates que conoce el plugin, ordenados por expansión y tipo de contenido (mazmorras, trials, extremes, savage, ultimates, alianzas…) con su nombre real en el juego. Cada uno muestra lo que tiene de especial: si tiene línea de tiempo, en qué mecánicas elige el boss y entre qué opciones, habilidades que encadenan golpes, marcadores, tethers y estados. Desde aquí se activan o desactivan sus avisos, y un botón lleva a personalizarlos.
- **Perfiles**: guardar los ajustes con un nombre y elegir qué perfil se usa en cada tipo de contenido.
- **Registro**: lo que han lanzado los enemigos hace un momento, para cambiar o añadir avisos sobre la marcha.

Tus cambios se guardan en `mis_avisos.json` (botón *Abrir carpeta de mis avisos*), para hacer copia o compartirlos.

## Publicar una versión (para el dueño del repositorio)

Todo lo hace GitHub; no hace falta instalar nada en tu ordenador.

1. **Settings → Actions → General → Workflow permissions**: marca **Read and write permissions** y guarda (solo la primera vez).
2. **Actions → Publicar versión → Run workflow**, escribe la versión (`1.0.0` la primera vez; después `1.0.1`, `1.1.0`…; siempre mayor que la anterior) y pulsa **Run workflow**.
3. En unos minutos:
   - compila el plugin,
   - actualiza la base de datos con la última versión de BossMod (combates nuevos incluidos),
   - crea una *release* con `latest.zip`,
   - y actualiza `pluginmaster.json`. Dalamud ofrecerá la actualización a todos los que tengan el repositorio añadido.

Cada vez que subes cambios, el workflow **Compilar** comprueba que el plugin compila; si algo falla lo verás en la pestaña **Actions** con una ✗ roja.

**Actualización automática:** cada miércoles, GitHub descarga la última versión de BossMod, regenera la base de datos y, **solo si ha cambiado algo**, publica sola una versión nueva (subiendo el último número, por ejemplo 1.3.0 → 1.3.1). No tienes que hacer nada. GitHub desactiva las tareas programadas de los repositorios sin actividad durante 60 días; si pasa, se reactiva en *Actions → Publicar versión → Enable workflow*.

**Cuándo publicar una versión nueva:**
- **Tras un parche del juego que cambie la API de Dalamud** (normalmente en las expansiones y algunos parches .x): Dalamud desactivará el plugin hasta que se publique una versión compilada con la API nueva. Si `Dalamud.NET.Sdk` cambia de versión, actualiza el número en `AvisosBoss/AvisosBoss.csproj` (primera línea) y publica.
- **Cuando salgan combates nuevos** en BossMod: publica una versión para que entren en la base de datos.

El repositorio tiene que ser **público** para que Dalamud pueda descargar el plugin.

## Cómo funciona

`tools/build_db.py`, `tools/build_variants.py`, `tools/build_timelines.py` y `tools/build_extras.py` leen el código de BossMod Reborn (los enums `AID` de cada combate, sus comentarios y las líneas de tiempo de los archivos `*States.cs`) y generan `AvisosBoss/Data/*.json`, que van dentro del plugin. En el juego, el plugin mira cada frame qué castean los enemigos cercanos y busca la habilidad en esa base de datos. Si activas *Describir también las habilidades que no están en la base de datos*, para el resto deduce la forma a partir de los datos del propio juego.

Limitación: las elecciones que no se ven en la habilidad que se castea (marcadores sobre la cabeza, tethers, cambios del suelo…) no se detectan.

## Licencia

BSD-3. Los datos de habilidades derivan de [BossMod](https://github.com/awgil/ffxiv_bossmod) y [BossMod Reborn](https://github.com/FFXIV-CombatReborn/BossmodReborn) (BSD-3, © Andrew Gilewsky), ver `NOTICE-BossModReborn.txt`. Las líneas de tiempo adicionales derivan de [cactbot](https://github.com/OverlayPlugin/cactbot) (Apache 2.0), ver `NOTICE-cactbot.txt`.

Square Enix no permite herramientas de terceros: úsalo bajo tu responsabilidad y no lo menciones en el juego.
