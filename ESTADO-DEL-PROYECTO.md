# Rancho de Kokemones: estado del proyecto

Reporte al 28/11/2026. Sirve como contexto inicial para un proyecto nuevo de Claude Code: qué es cada pieza, dónde está, en qué estado quedó, qué está pendiente y qué reglas de trabajo hay que respetar.

---

## 1. Qué es

Mods para **Monster Rancher 2** de *Monster Rancher 1 & 2 DX* (Steam), pensados para jugar en grupo. Cada grupo de amigos arma su propia **Liga Kokemon**, con sus rivales, torneos, competencias y reglas.

**Piezas:**
- **Rancho de Kokemones**, este repositorio (`tms87/mr2-rancho-de-kokemones`, público). Tiene:
  - Los 6 mods propios.
  - El instalador y el lanzador genéricos.
  - El Editor Kokemon.
  - La plantilla de la Kokedex.
  - La plantilla de liga, con su script de creación.
- **Liga Kokemon:** un repositorio por grupo. Fija qué versión del Rancho usa (de este repositorio o de un fork) y la configuración de los mods. También tiene sus datos: rivales, torneos nuevos, banners y competencias. Recibe como issues los exportados de sus jugadores.
- **Jugadores:** instalan con el instalador chico de su liga. Cada vez que abren el juego se ponen al día con la liga: datos, reglas, Kokedex y versión del Rancho.

**Idiomas:**
- **Conversación:** con el usuario se habla en español rioplatense.
- **Interfaz y documentos:** son bilingües, español e inglés, según el idioma de la liga.
- **Términos del juego:** en la Kokedex van siempre en inglés, también en el texto en español. Por ejemplo Shrine, Fear, Lifespan, Errantry y los nombres de los stats.

---

## 2. Ubicaciones

| Qué | Dónde |
|---|---|
| Repositorio del Rancho | `D:\Tomy\mr2-rancho-de-kokemones` |
| Liga real del usuario (con amigos) | `D:\Tomy\liga-kokemon-mercedes`, en GitHub `tms87/liga-kokemon-mercedes`. **No se toca** (ver §9) |
| Liga de pruebas | `D:\Tomy\liga-kokemon-prueba`, en GitHub `tms87/liga-kokemon-prueba` (pública, release `instalador-1`) |
| Juego | `D:\Juegos\Steam\steamapps\common\mfdx` (datos en `MF2\Resources\data`, por ejemplo `SDATA_MONSTER.csv`) |
| Reloaded-II de desarrollo | `C:\Users\Tomas\Desktop\Reloaded-II`. Ahí se prueban los mods compilados; More Monsters está en `Mods\MRDX.Game.MoreMonsters` |
| Instalación real del usuario | `%LOCALAPPDATA%\MR2-Rancho-de-Kokemones`, apunta a la liga Mercedes |
| Kokedex de desarrollo | `%LOCALAPPDATA%\MR2-Rancho-desarrollo\Kokedex.html` |
| Accesos directos de desarrollo | En el escritorio: "Editor Kokemon (desarrollo)" y "Kokedex (desarrollo)" (ver §6) |
| Planilla de edades (Google Sheets) | [MR2 – Modificador de edad por especie (modo VS)](https://docs.google.com/spreadsheets/d/1fBDk9g42un8ilQ9SoT21R5DSsHMp88szK9xvKFnvJvU/edit) (ver §8) |

---

## 3. Estructura del repositorio

```
mods/                 los 6 mods (C#, .NET 9, x86, Reloaded-II; contra lib/MRDX.Base.Mod.Interfaces.dll, MRDX Base Mod 1.2.2)
  AutoBattle/         MRDX.Custom.AutoBattle        "Batallas automáticas"
  CalendarioKokemon/  MRDX.Custom.CalendarioKokemon "Calendario Kokemon"
  DiscRandomizer/     MRDX.Custom.DiscRandomizer    "Discos aleatorios" / "Discos del santuario"
  ItemTolerance/      MRDX.Custom.ItemTolerance     "Items Kokemon"
  Leagues/            MRDX.Custom.Leagues           "Rivales Kokemon"
  RanchRules/         MRDX.Custom.RanchRules        "Reglas del rancho"
configuracion/
  opciones.json       catálogo de opciones de los mods para las ligas (clases liga / fija / libre, textos es/en)
  dependencias.json   mods de terceros que baja el instalador desde su origen (con hashes)
  datos-liga.json     a dónde va cada dato de la liga dentro de la instalación
  guia/               plantilla de la guía para Discord (guia.es.md, guia.en.md)
instalador/
  archivos/           instalar.ps1, jugar.ps1 (lanzador), sincronizar.ps1, aplicar-config.ps1, dependencias.ps1,
                      subir.ps1 (subir exportados), clave*.ps1, kokedex.ps1, Kokedex.html (plantilla), desinstalar.ps1
  exportador/         exportador manual de grabaciones (comparte código con Leagues)
instalador-liga/      instalador chico que se publica en cada liga (Setup.bat, instalar-liga.ps1)
herramientas/
  publicar.ps1        arma y publica una versión (ver §5)
  crear-liga.ps1      crea una liga (también "Crear liga.bat" en la raíz)
  kokedex-desarrollo.ps1  Kokedex desde una carpeta de liga, sin instalar
  EditorKokemon/      código del editor (WinForms; rivales, torneos, banners, competencias, subida a GitHub)
  Sonda/              mod de desarrollo con breakpoints por hardware (cambios del usuario sin commitear: no tocar)
plantilla-liga/       lo que se copia al crear una liga: liga.json, rivales/, torneos/, competencias/, herramientas/
                      (editor.ps1, guia.ps1, instalador.ps1, rancho.ps1), "Editor Kokemon.bat"
```

### Qué hace cada mod

| Mod | Qué hace |
|---|---|
| **Discos del santuario** (DiscRandomizer) | Cada disco da una raza al azar, fija por la semilla de la liga. Stats, crecimiento, vida y naturaleza varían en cada creación. Incluye las especies de More Monsters. |
| **Reglas del rancho** (RanchRules) | Ironman (todo se guarda en el autoguardado), copias anuales en las ranuras 1 a 7, competencias en las 8 a 14, límite de creaciones por año (Shrine), bloqueo de torneos de rango inferior y **modo debug**: todo lo que se guarda va a la ranura 14. |
| **Items Kokemon** (ItemTolerance) | Nuts Oil y Magic Banana pierden efecto si se usan seguidas y pueden acortar la vida. Hay items tóxicos, desintoxicantes y resta de vida al azar (peor con la vejez). Suma el baúl de disc chips del laboratorio y 3 comidas del mes nuevas (Squash, Chicken, Green Tea) con gustos por raza. |
| **Batallas automáticas** (AutoBattle) | En torneos y batallas el monstruo pelea solo, con su inteligencia, también en IMa-FIMBA. El modo VS no cambia. |
| **Rivales Kokemon** (Leagues) | Los rivales de los torneos de liga (E a S) salen sorteados cada semana de la lista de la liga: los originales más los de los jugadores. Exporta los monstruos para compartirlos. |
| **Calendario Kokemon** (CalendarioKokemon) | Calendario sorteado cada año con los torneos nuevos de la liga (`torneos.json`: nombre, premio, bonus, banner). |

### Configuración de las ligas

- **Opciones:** están en `configuracion/opciones.json`, con 3 clases:
  - **liga:** la elige cada liga en `liga.json`, dentro de `configuracion`.
  - **fija:** siempre vale lo que dice `valor`.
  - **libre:** se pone `defecto` solo si el jugador no la tiene configurada.
- **Aplicación:** `aplicar-config.ps1` escribe `User/Mods/*/Config.json`. El lanzador vuelve a aplicar la configuración en cada arranque.
- **Opciones especiales:**
  - **Ironman:** queda fijo. Sin él, las copias anuales usan las ranuras 8 a 13 y chocan con las competencias.
  - **`DebugMode` de RanchRules:** es fija y vale `false` en las versiones normales. En los pre-releases se fuerza a `true` (ver §5).
- **Mods apagables:** la lista de mods que se pueden apagar está vacía por ahora, por las dependencias entre mods.
- **Semillas:** cada liga sortea las suyas al crearse (discos, rivales y calendario).

### Kokedex

- **Plantilla:** `instalador/archivos/Kokedex.html` es un HTML único y bilingüe (atributos `lang` y `L({es,en})` en el JS).
- **Armado:** `kokedex.ps1` reemplaza `window.LIGA = null;` por los datos de la liga. Lo llama `sincronizar.ps1` en cada instalación y `kokedex-desarrollo.ps1` para probar.
- **Valores y condiciones:** salen de la configuración efectiva, con `data-c` y `data-si`.
- **Pestañas:**
  - **Guía:** el contenido de siempre.
  - **Liga:** resumen, campeones (los participantes de la Champions Cup), torneos de la liga por rango y competencias. Tiene banners centrados; 20 de los 34 torneos tienen banner propio.
- **Torneos plantilla:** la tabla `PLANTILLAS` del JS asigna a cada id de torneo original su rango, nombre, premios y bonus. Está copiada de `EditorKokemon/Datos.cs`.
- **Aviso de modo debug:** si el modo debug está activo, arriba de la Guía aparece un aviso de que todo se guarda en la ranura 14.

---

## 4. Ramas, versiones y ligas

| | Estado |
|---|---|
| `main` | `d0b667d`, igual a `origin/main`. Es lo publicado hasta **1.0.13 (Latest)**. |
| `develop` | La versión nueva (próxima 1.1.0). 7 commits encima de main, pusheada a `origin/develop`. Publicada como pre-release **1.1.0-dev.1** (etiqueta en `fc2b19c`; no es Latest). |
| `separacion-liga` | Rama vieja de la separación Rancho/Liga, ya mergeada a main en 1.0.0. |

**Últimas versiones publicadas:**
- **1.0.11:** las comidas nuevas ya no desaparecen del menú.
- **1.0.12:** batallas automáticas también en IMa-FIMBA.
- **1.0.13:** baúl de disc chips: la vuelta de semana después de un torneo ya no cuenta como mes nuevo.

**Commits en `develop`, del más nuevo al más viejo:**
```
fc2b19c Pre-releases siempre en modo debug
61efcd6 Liga de pruebas con develop: pre-releases y Rancho local
7676d84 Kokedex de desarrollo desde una carpeta de liga
667d591 Kokedex: banner de los torneos centrado en la tarjeta
8b94928 Kokedex: pestana Liga con campeones, torneos y competencias
b5b9338 Kokedex: terminos del juego en ingles tambien en espanol
6be1772 Reglas del rancho: modo debug, todo lo guardado va a la ranura 14
```

**Ligas:**
- **Mercedes:** usa el Rancho **1.0.13**. Tiene una copia sin commitear del arreglo de `editor.ps1`, que espera al próximo hotfix.
- **Prueba:**
  - Usa el Rancho **1.1.0-dev.1** (commit `749a078`, pusheado), así que juega en modo debug.
  - Tiene las herramientas nuevas de la plantilla, commiteadas. `rancho-local.txt` (que apunta a `D:\Tomy\mr2-rancho-de-kokemones`) queda solo en local, en el `.gitignore`.
  - Su `liga.json` tiene ShrinePerYear 7, como prueba.

---

## 5. Publicar y probar

**Publicar** (en el remoto `origin`, así funciona igual en un fork):
```powershell
powershell -ExecutionPolicy Bypass -File herramientas\publicar.ps1 -Version 1.0.14 -Publicar
```
- **Qué empaqueta:** solo lo **commiteado**. Hace `git archive` de HEAD y crea la etiqueta sobre ese commit con `--target`. El commit tiene que estar en origin, y los cambios sin commitear no entran (el script avisa).
- **Contenido:** compila los mods y el exportador, copia el instalador y la configuración y escribe `rancho.json` (repo y versión). Sale un zip de unos 5,5 MB.
- **Versión normal:** queda como Latest. Las ligas que la fijen en `rancho.version` la instalan en el próximo arranque de cada jugador.
- **Pre-release:** una versión con guion, por ejemplo `1.1.0-dev.1`.
  - Se publica con `--prerelease --latest=false`.
  - `crear-liga` no la ofrece, porque usa `releases/latest`. Solo la usa una liga que la fije; `jugar.ps1` la busca por `releases/tags/v<versión>`.
  - En el paquete, `DebugMode` queda en `true`: todo se guarda en la ranura 14 y no se puede apagar, porque el lanzador vuelve a aplicar las opciones fijas en cada arranque.
  - Si la liga vuelve a una versión normal, el modo debug se apaga solo.
- **Probar sin publicar:** `instalador-liga\instalar-liga.ps1 -LigaLocal <carpeta> -PaqueteLocal <zip>`, **siempre con `-Destino <carpeta de prueba>` y `-SinAccesos`** (ver §9).

**Probar el código local sin publicar:**
- **`rancho-local.txt` en la raíz de una liga:** está en el `.gitignore`. Con la ruta de una copia del Rancho, todas las herramientas de esa liga usan esa copia. El editor compila en `TEMP\EditorKokemon-local`.
- **Parámetro o variable:** `-RanchoLocal <carpeta>`, o la variable `RANCHO_LOCAL`, hace lo mismo en una sola llamada.
- **Kokedex:** `herramientas\kokedex-desarrollo.ps1 -Liga D:\Tomy\liga-kokemon-prueba` arma la Kokedex con la plantilla del repositorio tal como está y los datos de la liga, y la abre.
- **Mods:** se compilan con `dotnet build -c Release` en su carpeta y se copian al Reloaded-II de desarrollo.

---

## 6. Herramientas de desarrollo armadas

- **Acceso "Editor Kokemon (desarrollo)":** ejecuta `D:\Tomy\liga-kokemon-prueba\herramientas\editor.ps1 -RanchoLocal D:\Tomy\mr2-rancho-de-kokemones`.
- **Acceso "Kokedex (desarrollo)":** ejecuta `kokedex-desarrollo.ps1 -Liga D:\Tomy\liga-kokemon-prueba`, con la ventana oculta.
- **Servidor para el panel del navegador:** el panel de Claude no corre JS en archivos locales de fuera del proyecto, así que para probar la Kokedex ahí conviene servirla con un servidor estático chico (por ejemplo, con node en `127.0.0.1`).
- **Sonda:** `herramientas/Sonda`. Es un mod de desarrollo que pone breakpoints por hardware sobre el inventario y la capacidad del depósito. Se usó para el baúl de disc chips. **Tiene cambios del usuario sin commitear: no tocar.**

---

## 7. Pendientes

### Hecho el 28/11/2026
- **Pre-release 1.1.0-dev.1:** `develop` pusheada, versión publicada y fijada en la liga de pruebas. Verificado en GitHub: es pre-release, no es Latest (Latest sigue en 1.0.13) y el zip publicado trae DebugMode en true. Falta abrir el juego con una instalación de la liga de pruebas para ver que se actualiza y guarda en la ranura 14.

### Para el próximo hotfix: sin commitear a propósito
No se commitean solos ni se publica una versión solo para esto. Van con el próximo arreglo.
- **Arreglo de `plantilla-liga/herramientas/editor.ps1`:**
  - **El problema:** con 2 o más issues "exportado" abiertos, Windows PowerShell 5.1 envolvía la lista entera como un solo elemento, y el editor guardaba un archivo roto `#System.Object[] ...`.
  - **El arreglo:** guardar la respuesta en una variable y separarla con `@($respuesta | ForEach-Object { $_ })`.
  - **La copia en Mercedes:** también está sin commitear en `D:\Tomy\liga-kokemon-mercedes\herramientas\editor.ps1`. Hay que preguntar antes de commitearla o pushearla.
- **Rediseño del editor con la pestaña Bóveda:**
  - **Pestaña Bóveda:** muestra los archivos exportados a la izquierda y los monstruos del archivo elegido a la derecha, con el botón "Guardar en la bóveda".
  - **Dónde se guarda:** en `boveda\` dentro del repositorio de la liga. El editor la sube con el resto.
  - **Uso:** desde la bóveda, los monstruos pasan a la lista de rivales o a Competencias, donde "Bóveda" reemplaza a "Exportados".
  - **Pestaña Rivales:** queda solo con la lista.
  - **Archivos tocados:** `herramientas/EditorKokemon/` (`Ventana.cs`, `VentanaBoveda.cs` nuevo, `VentanaRecibidos.cs`, `VentanaCompetencias.cs`, `Repo.cs`) y la ayuda de la Bóveda en `Kokedex.html`. Compila sin errores.
- **Archivos mezclados:** `Kokedex.html` y `editor.ps1` tienen a la vez commits de develop y estos cambios sin commitear. Para commitear solo una parte, armar el blob desde HEAD más las líneas nuevas (`git hash-object -w` + `git update-index --cacheinfo`). `git apply --cached --unidiff-zero` con muchos fragmentos los ubicó mal una vez.

### Sin verificar
- **Juego:**
  - El arreglo del baúl de 1.0.13.
  - El modo debug de un pre-release, en una instalación de la liga de pruebas.
- **Kokedex:** la pestaña Liga en una instalación real.
- **Desarrollo:** los dos accesos directos de desarrollo todavía no se abrieron.
- **Exportados:** subir uno real a una liga de GitHub. Hace falta una clave de la cuenta del usuario.

### Limitaciones conocidas y documentadas
- **Calendario:** un torneo chico puede aparecer dos veces, porque los meses fuera de la ventana de 7 meses son del año anterior. El usuario decidió dejarlo así.
- **ImageSharp:** queda fijo en 3.1.12. Desde 3.2 pide una licencia paga para compilar.
- **Repositorio de la liga:** tiene que ser público, porque los jugadores lo leen sin credenciales.
- **raw.githubusercontent:** guarda en caché las ramas varios minutos. Por eso la sincronización baja de un commit fijo.

---

## 8. Planilla de edades para torneos (modo VS)

Es una convención entre jugadores, no un mod. Sirve para poner límites de edad por rango que no castiguen a las especies que viven poco.

**Planilla:** [Google Sheets](https://docs.google.com/spreadsheets/d/1fBDk9g42un8ilQ9SoT21R5DSsHMp88szK9xvKFnvJvU/edit), id `1fBDk9g42un8ilQ9SoT21R5DSsHMp88szK9xvKFnvJvU`.

**Pestañas:**
- **Modificadores** (versión 1), por especie:
  - **Datos:** vida de referencia de 350 semanas (en B4). La vida de cada especie es la mediana de todas sus variantes del juego base y de More Monsters.
  - **Fórmulas:**
    - Vida en años = semanas ÷ 48.
    - Modificador = `MROUND(vida/350; 0,05)`.
    - Edad máxima = edad custom × modificador.
  - **Columnas E a S:** dan el tope de cada rango como "Xa Ym". Salen de la hoja Rangos.
- **Modificadores v2 (subclases)**, la prueba:
  - **Contenido:** las 38 especies, cada una en negrita con su valor de la versión 1, y debajo sus **670 subclases** en cursiva.
  - **Etiquetas:** cada fila dice "Nombre (Especie / Subraza)", con notas **MM**, **MM bonus**, **JP** (versión japonesa de un especial) o **solo rival**. Los especiales llevan "???" como subraza.
  - **Vida de cada subclase:**
    - **Juego base:** `SDATA_MONSTER.csv`, primera aparición de cada par especie/subraza.
    - **More Monsters:** `MDATA_MONSTER.csv` y `MDATA_MONSTER_BONUS.csv`.
    - **Descartado:** Sueki Suezo, que tiene vida 1.
  - **Fórmulas:** las mismas de la versión 1.
- **Rangos:** edad máxima equivalente para modificador 1,00: **E 1a, D 1a 6m, C 2a 3m, B 3a, A 4a, S sin límite**. Además de la edad, para ser campeón hay que ganar el torneo oficial del rango.
- **Hoja 2:** notas del usuario con reglas de torneos.

**Nombres en inglés:**
- **Fuente:** una lista de fans en Pocket Tactics (enero de 2022). LegendCup devolvió 403.
- **Especiales:** se asignaron cruzando la lista con los nombres japoneses del juego.
- **Sin nombre en la lista:** Grand Bunker, Proto Messiah y las versiones JP (Denen, New Bottle, Tornado, Dangouzaka, Axe, Jimjorl) llevan la lectura del japonés.
- **Archivos de trabajo:** el scratchpad de la sesión tiene `subclases/` con `en.csv`, `especiales.txt`, `armar.js` y `vidas.json`. Puede borrarse con el tiempo: si hace falta rehacer la tabla, se regenera desde los CSV del juego y de More Monsters.

**Resultados del análisis:**
- **Diferencia entre subclase y especie:**

  | Diferencia de modificador | Subclases |
  |---|---|
  | Ninguna | 218 |
  | 0,05 | 252 |
  | 0,10 | 125 |
  | 0,15 o más | 75 |

  Los extremos suelen ser las subrazas Wracky, Mock y Plant (por ejemplo, Wracky puro 1,45 contra 1,25 de la especie). Monol va de 0,70 a 1,10 y Dragon, de 0,70 a 1,05.
- **Porcentaje de vida que cubre cada tope** (igual para todas las especies, salvo el redondeo):

  | Rango | % de la vida | Con 15 % de vida perdida en entrenamiento |
  |---|---|---|
  | E | 13,7 % | 16,1 % |
  | D | 20,6 % | 24,2 % |
  | C | 30,9 % | 36,3 % |
  | B | 41,1 % | 48,4 % |
  | A | 54,9 % | 64,6 % |

  El redondeo mueve estos valores entre 1 y 1,7 puntos según la subclase.
- **Topes que mantienen los porcentajes con −15 %:** E 10m, D 1a 3m, C 1a 11m, B 2a 7m, A 3a 5m.
- **Lifespan o life type:** recomendé el lifespan como base, porque fija cuándo empieza cada etapa en semanas reales. El life type (Normal, Precocious, LateBloom, Sustainable, Prodigy) iría como un ajuste que pesa sobre todo en los rangos bajos.
  - **Columna sin confirmar:** todavía no está confirmado en qué columna de `SDATA_MONSTER.csv` está el life type. La columna 7 tiene 4 valores y el juego define 5 tipos.
  - **Ajuste propuesto, sin aplicar:** en E y D, Precocious −0,10 y Late Bloom +0,10; en C y B la mitad; en A y S nada.
- **Vida perdida por entrenamiento:** en MR2 se pierde de a semanas. Si la pérdida fuera una cantidad parecida de semanas para todos, y no un porcentaje, las especies cortas perderían proporcionalmente más. En ese caso convendría calcular el modificador con la vida menos esa pérdida.

**Ideas propuestas, no hechas:**
- Una columna de life type con el ajuste por rango.
- Una celda de pérdida por entrenamiento (en % o en semanas) que recalcule todo.

---

## 9. Reglas de trabajo con el usuario

- **Liga Mercedes no se toca.** Es la liga real del usuario con sus amigos. No se le pone nada, ni siquiera archivos locales sin commitear, salvo que el usuario lo pida para Mercedes. Las pruebas van en una liga local o en `liga-kokemon-prueba`. Los cambios de versión en Mercedes se hacen solo cuando el usuario lo pide.
- **Pruebas del instalador:** siempre con `-Destino <carpeta de prueba>` y `-SinAccesos`. Sin `-Destino`, el setup propone la carpeta de la instalación registrada (la real del usuario) y la pisa. Esto ya pasó una vez.
- **Commits:** cada cambio terminado de la versión nueva se commitea en `develop` sin preguntar, solo con sus archivos o líneas. No se pushea ni se publica sin que el usuario lo pida. Nunca se incluyen los cambios del próximo hotfix ni los de la Sonda.
- **Grabaciones:** confirmar antes de tocar las del usuario.
- **Archivos del juego:** no commitearlos.
- **Claves:** nunca pegar claves ni tokens.
- **Kokedex:** la información nueva se integra en las tablas y secciones que ya existen. No se arma una grilla aparte para lo que agrega un mod.
- **Explicaciones del usuario:** lo que el usuario explica es contexto. No se copia tal cual, ni sus ejemplos, a la interfaz, la Kokedex, la guía o el README. Los textos se escriben con palabras propias y cortas.
- **Mantenimiento:** la carpeta de la versión nueva y las ligas siguen el plan de la separación Rancho/Liga. main solo recibe lo publicado.

---

## 10. Detalles técnicos que conviene saber

- **Windows PowerShell 5.1:**
  - **Comillas:** los argumentos con comillas dobles se rompen al pasarlos a programas nativos. Para mensajes de commit usar `git commit -F archivo`; para notas de release, un archivo (`--notes-file`).
  - **Codificación:** `Set-Content -Encoding utf8` agrega BOM. Los `.ps1` con caracteres no ASCII necesitan BOM UTF-8. Los JSON y HTML se escriben sin BOM, con `[IO.File]::WriteAllText` y `UTF8Encoding $false`.
  - **Listas de `Invoke-RestMethod`:** devuelve la lista como un solo objeto. Hay que separarla con el pipeline.
- **Dependencias:**
  - Los `.7z` de terceros necesitan `7zr.exe`, porque el `tar` de Windows no abre LZMA.
  - `mrdx_reloaded` no tiene licencia: por eso se baja de su origen y no se redistribuye.
- **Ranuras de grabación:**
  - **1 a 7:** copias anuales.
  - **8 a 14:** competencias.
  - **14:** también la usa el modo debug. La comparten todas las instalaciones de la PC: el Reloaded de desarrollo y un pre-release se pisan entre sí, pero no tocan las partidas de verdad.
- **Disc chips:** ids 42 a 57 y 146 a 167.
- **Lugares de rivales por rango:** S 1-8, A 9-16, B 17-26, C 27-36, D 37-44, E 45-50.
- **Códigos de especie:** del enum `MonsterGenus` de MRDX Base: 0 Pixie, 1 Dragon … 37 Naga. Las subrazas 38 y siguientes son los especiales "???".
