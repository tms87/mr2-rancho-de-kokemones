# Cómo editar una grabación de MR2 DX (formato, suma de control y huella)

Guía para un agente que tiene que leer o modificar grabaciones del juego (Monster Rancher 2 DX, versión US de Steam, `MF2.exe`). Todo lo que sigue sale del código del repo, y está probado salvo donde dice lo contrario. El código de referencia está en:

- `mods/RanchRules/MRDX.Custom.RanchRules/SaveManager.cs`: ranuras, redirección del guardado, copia anual y registro de la huella.
- `mods/RanchRules/MRDX.Custom.RanchRules/Competencias.cs`: cómo se arma una grabación nueva (congelador, entrenador, suma de control).
- `herramientas/EditorKokemon/Grabacion.cs`: lectura de monstruos (nombre, razas, stats, rango).

## 1. Reglas antes de tocar nada

- **Las grabaciones son del usuario.** Antes de escribir una, confirmalo con él. Nunca toques las de la liga Mercedes ni las de su partida real sin que lo pida explícitamente.
- **Respaldo primero.** Antes de modificar un archivo, copialo a otro lado (el mod usa `papelera\` con fecha y hora en el nombre). El instalador ya hace un respaldo único de `mfdx_en` en "Respaldo de grabaciones".
- **Con el juego cerrado o desde un mod, nunca a medias.** Si el juego está abierto y no es un mod el que escribe, el juego puede pisar el archivo al guardar.
- **Steam Cloud:** en la carpeta hay `steam_autocloud.vdf`. Steam puede volver a subir o bajar las grabaciones y deshacer un cambio hecho a mano.
- **Archivos del juego no van al repo.**

## 2. Dónde están

`%USERPROFILE%\Documents\KoeiTecmo\mfdx_en\`

| Archivo | Qué es |
|---|---|
| `bu00\BISLPS-01906NN` | Una ranura por archivo. NN = 00..14 y la ranura del juego es NN + 1. El archivo `14` (ranura 15) es el autoguardado. |
| `psdata001.bin` | Índice de partidas: guarda la **huella** de cada ranura. Está en `mfdx_en`, no en `bu00`. |

Cómo usa las ranuras el Rancho:
- La 15 es el autoguardado; con ironman, todo guardado manual se redirige ahí.
- De la 1 a la 7 están las copias anuales en ironman. Sin ironman van de la 8 a la 13.
- De la 8 a la 14 van las grabaciones de competencia, cuando existe `competenciaNN.json`.
- En modo debug todo se guarda en la 14 (archivo 13).

## 3. Formato del archivo de ranura

Tiene 16 KB (`0x4000` bytes) sin comprimir y es little-endian.

| Offset | Tamaño | Contenido |
|---|---|---|
| `0x0000`–`0x0043` | | Título de la grabación en Shift-JIS de ancho completo, por ejemplo `１０１８年１２月４週` seguido del nombre del entrenador. Los dígitos son `82 4F`..`82 58`; 年 = `94 4E`, 月 = `8C 8E` y 週 = `8F 54`. Los lugares libres se rellenan con `81 40` (espacio). |
| `0x020C` | 20 × `0x20C` | **Congelador:** 20 registros de `0x20C` bytes. Cada uno tiene 8 bytes de cabecera más el monstruo (`0x204`). Ojo: los primeros 4 bytes (`0x20C`..`0x20F`) son en realidad el final del ícono de la grabación, así que no los pises; copialos del original. |
| `0x2B06` | 26 | Nombre del entrenador, en la misma codificación que los nombres de monstruo (ver más abajo), con `0xFF` al final. El juego muestra 8 caracteres como máximo. |
| `0x3188` | `0x20C` | **Monstruo del rancho** (el activo), en el mismo formato de registro. |
| `0x3FFC` | 4 | **Suma de control** (int32). |

### Registro de monstruo

Son `0x20C` bytes: 8 de cabecera y después el monstruo. Los offsets que siguen son **desde el inicio del monstruo** (registro + 8) y coinciden con la memoria (`exe+0x37667C` para el activo, `exe+0x3768BC` para el congelador).

| Offset | Tipo | Campo |
|---|---|---|
| `0x00` | int32 | Raza principal (MonsterGenus 0..37) |
| `0x04` | int32 | Raza secundaria. 38 o más son las especiales "???". |
| `0x08`..`0x13` | 6 × uint16 | Stats |
| `0x168` | 24 bytes | Nombre |
| `0x18A` | byte | Rango, 0..5 = E D C B A S |

**Lugar vacío:** razas `0x2E`/`0x2E` y nombre que empieza con `0xFF`. Hay un registro vacío completo en `EmptyRecord`, dentro de `Competencias.cs`; usá ese en vez de llenar con ceros.

**Codificación de nombres** (monstruo y entrenador):
- Una letra son dos bytes: `B0` seguido del código. Las mayúsculas A..Z son `0x00`..`0x19` y las minúsculas a..z son `0x1A`..`0x33`.
- Un dígito es un solo byte, de `0xA2` a `0xAB`. Al leer también aparecen dígitos como `B0 57`..`B0 60`.
- `0xFF` marca el final.

La forma más segura de mover un monstruo es copiar su registro entero de `0x20C` bytes (el campo `crudo` en base64 de los JSON de la liga) en vez de armarlo campo por campo.

## 4. Suma de control (obligatoria)

Es la suma de todos los bytes **con signo** (`sbyte`), desde `0` hasta `0x3FFB`, y se guarda como int32 en `0x3FFC`. Si no coincide, el juego no carga la ranura. Se comprobó con 14 grabaciones reales.

```csharp
var sum = 0;
for (var i = 0; i < 0x3FFC; i++) sum += (sbyte)data[i];
BitConverter.GetBytes(sum).CopyTo(data, 0x3FFC);
```

Recalculala **siempre**, después del último cambio. En el repo ya existen `SaveManager.WriteChecksum` y `SaveManager.ChecksumOk`.

## 5. La huella (`psdata001.bin`)

Además de la suma de control, el juego guarda en `psdata001.bin` una huella de cada ranura. **No sabemos cómo se calcula** y no hace falta saberlo: siempre dejamos que la calcule el propio juego. Si el archivo de la ranura cambia y la huella no se actualiza, la ranura no es válida para el juego.

Esto tiene una consecuencia práctica: **una grabación editada desde afuera del juego solo tiene arreglada la suma de control.** Que el juego la acepte con la huella vieja nunca se probó; no lo supongas. La forma probada de hacerlo es desde un mod, con el juego abierto, en este orden:

1. Escribís el archivo de la ranura completo, con la suma de control ya corregida.
2. Llamás a la función del juego que **registra la huella** de esa ranura, que lee el archivo de disco: `H_RegisterSlot(self, índice 0..14)`, thiscall, y devuelve `al != 0` si salió bien.
3. Llamás a la que **escribe `psdata001.bin`**: `H_WriteSaveIndex(self)`, thiscall.

Las firmas (patrones de bytes) de las dos funciones y la de apertura de archivos (`H_SaveFileOpen`) están al principio de `SaveManager.cs`.

`self` es el objeto índice del juego. No hay una dirección fija: se captura en el hook de `RegisterSlot` la primera vez que el juego guarda (`_indexObject`).

**Momento:** solo **después del primer guardado de la sesión**, y unos segundos después de la última escritura del juego. Antes de eso, por ejemplo en la pantalla de título, el índice todavía no está cargado y reescribirlo lo deja casi vacío, así que ninguna ranura carga. Esto se comprobó el 21/11/2026.

Hay dos ejemplos completos de este flujo en el código: `MakeYearlyCopy`, que copia el autoguardado a otra ranura y la registra, y `BuildCompetitions`, que arma una ranura nueva y la registra.

## 6. Receta corta

**Leer:** abrí el archivo, revisá que mida `0x4000` y que `ChecksumOk` dé bien, y leé el monstruo en `0x3188` y el congelador en `0x20C + k*0x20C`, salteando los vacíos.

**Editar:**
1. Respaldá el archivo.
2. Cargalo en memoria y cambiá los registros o campos que necesites. No pises `0x20C`..`0x20F`.
3. Si cambiás el entrenador, actualizalo en `0x2B06` y también en el título, después de 週.
4. Recalculá la suma de control.
5. Escribí el archivo.
6. Desde un mod y con el juego ya guardado una vez en la sesión: registrá la huella de la ranura y reescribí `psdata001.bin`.
7. Probalo cargando la ranura en el juego. Si no carga, restaurá el respaldo, el de la ranura y también `psdata001.bin`.

**Si es una ranura que el Rancho maneja** (la 15 o de la 8 a la 14 con competencia): tené en cuenta que el mod puede volver a armarla o redirigir guardados a ella. Las competencias se regeneran cuando cambia su JSON o el archivo de la ranura; el estado está en `competencias.json`, en la carpeta del mod.
