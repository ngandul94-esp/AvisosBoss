# Plugins de FFXIV en castellano

Este repositorio tiene dos plugins de Dalamud. Se instalan los dos desde la misma dirección:

```
https://raw.githubusercontent.com/ngandul94-esp/AvisosBoss/main/pluginmaster.json
```

(`/xlsettings` → **Experimental** → **Custom Plugin Repositories** → pega la dirección, pulsa **+**, marca la casilla y **Guardar**. Después, `/xlplugins`.)

| Plugin | Qué hace | Comando |
|---|---|---|
| **Avisos de Boss** | Avisa de lo que hace y lo que elige cada boss, y de la siguiente mecánica | `/avisos` |
| **Auras Fáciles** | Un «WeakAuras» sencillo: avisos de tus cooldowns, buffs y debuffs, sin solaparse | `/auras` |

---

# Auras Fáciles

Crea avisos de tus habilidades y efectos **sin escribir IDs**, con un asistente de 4 pasos:

1. **Qué vigilar**: una habilidad tuya, un buff o efecto sobre ti, un debuff en tu objetivo (tus DoTs), una habilidad que lanza un boss, un marcador sobre la cabeza o un tether.
2. **Elegir**: de una lista con iconos y buscador. Para buffs y debuffs te enseña **lo que tienes puesto ahora mismo** y lo que has visto hace poco, así que basta con usar la habilidad y pinchar.
3. **Cuándo**: «siempre con su cuenta atrás», «solo cuando esté lista», «cuando falte o se esté acabando (X s)»…
4. **Cómo se ve**: icono, barra o texto; color; en qué **grupo** va; y si suena algo al aparecer (sonido del juego `<se.1>`–`<se.16>` o voz).

**Tiempo en los iconos**: los iconos muestran los segundos que quedan (de recarga, de buff, de debuff o de casteo) y un sombreado como el de los iconos del juego: tipo reloj, de arriba a abajo o ninguno.

**Bosses**:
- *Habilidad de un enemigo*: se ve mientras la castea, con su tiempo. Se elige entre lo que se está lanzando ahora o lo visto hace poco.
- *Marcador sobre la cabeza*: sobre ti, sobre tu grupo o sobre cualquiera, durante los segundos que elijas.
- *Tether*: cuando te unan a ti, a alguien de tu grupo o a cualquiera.

Los marcadores y tethers no tienen nombre en los datos del juego: se eligen de los vistos hace poco y luego les pones el nombre que quieras («Stack», «Spread»…).

**Nada se solapa**: cada grupo es un bloque en pantalla y sus auras se colocan solas en fila, columna o cuadrícula, en el orden de la lista. Para moverlo, activa **Colocar en pantalla** y arrastra el grupo entero.

- Cada grupo puede verse solo en combate (por defecto), solo en contenido o siempre.
- Las auras se guardan por job (o para todos los jobs).
- **Compartir**: copia tus auras como un texto y pégalo a otra persona; ella lo importa con un botón.

| Comando | Qué hace |
|---|---|
| `/auras` | Abre la ventana |
| `/auras nueva` | Crea un aura nueva |
| `/auras colocar` | Activa o desactiva el modo de colocar en pantalla |

---

# Avisos de Boss

Plugin de Dalamud para FFXIV. Cuando un boss empieza a lanzar una habilidad, te dice **qué es** y, si la habilidad tiene varias versiones, **qué ha elegido**:

- `Frontal (media sala)` · `Donut alrededor del boss` · `Cono (90°)` · `Daño a toda la sala` · `Tankbuster` · `Juntarse` · `Torres`…
- `► Half Full: DERECHA` · `► Sublime (anchos): FUEGO / AGUA` · `► Phantom Rune: DONUT` · `► Wandering Shot: NORTE`

No dibuja zonas ni te dice dónde ponerte: solo avisa. Es **independiente**: no necesita BossMod (aunque puedes usar los dos a la vez).

- Unas **12.000 habilidades** descritas y **1.240 con elección** (izquierda/derecha, delante/detrás, dentro/fuera, cerca/lejos, puntos cardinales, giro, círculo/donut/cruz, elementos, luz/oscuridad, colores, grande/pequeño, pares/impares) en unos **1.300 combates**.
- Puedes cambiar el **texto, el color y el tamaño** de cualquier aviso, ocultarlo o añadir los tuyos, todo desde el juego.
- **Secuencias**: si una habilidad encadena golpes, el aviso lo dice (`► Leaping One Two Paw: DERECHA → IZQUIERDA → DERECHA`, `Daño a toda la sala ×7`, `Línea → luego empuje`).
- **Siguiente mecánica**: en unos 156 combates con línea de tiempo (extremes, savages, ultimates, alliance raids, criterion…) avisa de lo que hará el boss después: `Siguiente: Cruz · en 8 s`. Si el boss va a elegir entre varias opciones, las muestra: `Siguiente: ► Half Full: ¿DERECHA o IZQUIERDA?`.
- Opcional: mensaje del juego en el centro, chat o voz.

## Instalarlo

Ver arriba. En `/xlplugins` busca **Avisos de Boss** → **Instalar**, y escribe `/avisos` para abrir los ajustes. Las actualizaciones llegan solas desde Dalamud.

## Uso

| Comando | Qué hace |
|---|---|
| `/avisos` | Abre la ventana de ajustes |
| `/avisos prueba` | Muestra un aviso de prueba |
| `/avisos fijar` | Fija o desbloquea el marco de avisos. Desbloqueado se ve siempre para colocarlo; fijado, se ve según *Cuándo se ve el marco fijado* (por defecto, solo en combate) |

La ventana tiene tres pestañas:

- **Ajustes**: cuándo avisar (solo en contenido, casteo mínimo), qué tipos de aviso mostrar y en qué color (elección del boss, raidwide, tankbuster, juntarse/separarse, enrage, zonas de daño…), tamaño del texto, color y transparencia del fondo del marco, colores y tamaño de la barra de casteo, mensaje/chat/voz.
- **Avisos**: buscador de toda la base de datos (por combate, habilidad o texto). En cada habilidad puedes poner **tu texto**, **color**, **tamaño**, **ocultarla** o **probarla**.
- **Registro**: lo que han lanzado los enemigos hace un momento, con el aviso que ha salido. Desde aquí puedes cambiarlo o añadir un aviso a una habilidad que no tenga.

Tus cambios se guardan en `mis_avisos.json` (botón *Abrir carpeta de mis avisos*), para hacer copia o compartirlos.

## Publicar una versión (para el dueño del repositorio)

Todo lo hace GitHub; no hace falta instalar nada en tu ordenador.

1. **Settings → Actions → General → Workflow permissions**: marca **Read and write permissions** y guarda (solo la primera vez).
2. **Actions → Publicar versión → Run workflow**, elige el **plugin** y escribe la versión (`1.0.0` la primera vez; después `1.0.1`, `1.1.0`…; siempre mayor que la anterior) y pulsa **Run workflow**.
3. En unos minutos:
   - compila el plugin,
   - actualiza la base de datos con la última versión de BossMod (combates nuevos incluidos),
   - crea una *release* con `latest.zip`,
   - y actualiza `pluginmaster.json`. Dalamud ofrecerá la actualización a todos los que tengan el repositorio añadido.

Cada vez que subes cambios, el workflow **Compilar** comprueba que el plugin compila; si algo falla lo verás en la pestaña **Actions** con una ✗ roja.

**Cuándo publicar una versión nueva:**
- **Tras un parche del juego que cambie la API de Dalamud** (normalmente en las expansiones y algunos parches .x): Dalamud desactivará el plugin hasta que se publique una versión compilada con la API nueva. Si `Dalamud.NET.Sdk` cambia de versión, actualiza el número en `AvisosBoss/AvisosBoss.csproj` (primera línea) y publica.
- **Cuando salgan combates nuevos** en BossMod: publica una versión para que entren en la base de datos.

El repositorio tiene que ser **público** para que Dalamud pueda descargar el plugin.

## Cómo funciona

`tools/build_db.py`, `tools/build_variants.py` y `tools/build_timelines.py` leen el código de BossMod Reborn (los enums `AID` de cada combate, sus comentarios y las líneas de tiempo de los archivos `*States.cs`) y generan `AvisosBoss/Data/*.json`, que van dentro del plugin. En el juego, el plugin mira cada frame qué castean los enemigos cercanos y busca la habilidad en esa base de datos. Si activas *Describir también las habilidades que no están en la base de datos*, para el resto deduce la forma a partir de los datos del propio juego.

Limitación: las elecciones que no se ven en la habilidad que se castea (marcadores sobre la cabeza, tethers, cambios del suelo…) no se detectan.

## Licencia

BSD-3. Los datos de habilidades derivan de [BossMod](https://github.com/awgil/ffxiv_bossmod) y [BossMod Reborn](https://github.com/FFXIV-CombatReborn/BossmodReborn) (BSD-3, © Andrew Gilewsky), ver `NOTICE-BossModReborn.txt`.

Square Enix no permite herramientas de terceros: úsalo bajo tu responsabilidad y no lo menciones en el juego.
