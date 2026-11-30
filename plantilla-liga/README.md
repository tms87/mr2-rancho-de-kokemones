# {{NOMBRE}}

Liga Kokemon del **Rancho de Kokemones** (Monster Rancher 2 DX con mods). / Kokemon League of **Rancho de Kokemones** (Monster Rancher 2 DX with mods).

## 🇦🇷 Español

**Jugadores:** descargá el instalador de la liga de [la última versión](../../releases/latest), descomprimilo y ejecutá `Setup.bat`. La guía para jugadores está en [GUIA.md](GUIA.md) y la Kokedex se instala con el juego.

**Administrador:**
- `liga.json`: nombre, idioma, versión del Rancho que usa la liga (`rancho.repo` y `rancho.version`), links alternativos de las dependencias (`dependencias`) y la configuración de los mods (`configuracion`, ver `configuracion\opciones.json` del Rancho). Los jugadores reciben los cambios la próxima vez que abren el juego.
- `Editor Kokemon.bat`: bóveda de exportados (los tuyos y los recibidos), rivales, torneos, banners, competencias y subida a GitHub. Necesita .NET SDK 9, git y GitHub CLI (`gh`). Al abrirse actualiza la liga desde GitHub (`git pull --ff-only`), así en cualquier PC pasa solo a la versión nueva; si no puede (sin red, sin git, cambios sin subir) sigue con la que hay y lo avisa arriba en la ventana.
- `herramientas\guia.ps1`: vuelve a generar `GUIA.md` con la configuración actual.
- `herramientas\instalador.ps1`: vuelve a armar y publicar el instalador para los jugadores (`Setup-<liga>.zip`), por ejemplo cuando cambia el instalador del Rancho.
- Datos: `rivales\` (originales y de jugadores), `torneos\` (`torneos.json` e `imagenes\`), `competencias\` (grabaciones de las ranuras 8 a 14), `boveda\` (todos los monstruos de la liga, un archivo por monstruo: los rivales y las competencias solo guardan una referencia a ellos).
- Los jugadores suben exportados como issues con la etiqueta `exportado`, con la clave (token) que les pasás. **El repositorio tiene que ser público**: los jugadores lo leen sin credenciales.

## 🇬🇧 English

**Players:** download the league installer from [the latest release](../../releases/latest), unzip it and run `Setup.bat`. The players guide is in [GUIA.md](GUIA.md) and the Kokedex is installed with the game.

**Admin:**
- `liga.json`: name, language, Rancho version used by the league (`rancho.repo` and `rancho.version`), alternative dependency links (`dependencias`) and the mods settings (`configuracion`, see the Rancho's `configuracion\opciones.json`). Players get the changes the next time they open the game.
- `Editor Kokemon.bat`: vault of exports (yours and the received ones), rivals, tournaments, banners, competitions and uploading to GitHub. Needs .NET SDK 9, git and GitHub CLI (`gh`). When opened it updates the league from GitHub (`git pull --ff-only`), so on any PC it moves to the new version by itself; if it cannot (offline, no git, changes not uploaded) it keeps the current one and says so at the top of the window.
- `herramientas\guia.ps1`: regenerates `GUIA.md` with the current settings.
- `herramientas\instalador.ps1`: rebuilds and republishes the players installer (`Setup-<league>.zip`), for example when the Rancho installer changes.
- Data: `rivales\` (originals and players'), `torneos\` (`torneos.json` and `imagenes\`), `competencias\` (recordings for slots 8 to 14), `boveda\` (all the league's monsters, one file per monster: rivals and competitions only keep a reference to them).
- Players upload exports as issues labeled `exportado`, with the key (token) you give them. **The repository must be public**: players read it without credentials.
