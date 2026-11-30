# Abre el Editor Kokemon (rivales, torneos, banners, competencias y subida a GitHub) sobre el repositorio de esta liga.
#
# El editor es parte del Rancho de Kokemones: se compila desde el codigo de la version que usa la liga (liga.json,
# "rancho": repo y version), que se baja de GitHub la primera vez. Con -RanchoLocal (o rancho-local.txt en la raiz
# de la liga) se usa una copia local del Rancho (para quien desarrolla un fork). Se compila en una carpeta corta de
# TEMP (las rutas largas rompen la compilacion en Windows). Necesita el .NET SDK 9 (dotnet) y git; para cerrar issues, GitHub CLI (gh).
#
# Al arrancar, actualiza la liga desde GitHub (git pull --ff-only): asi, en cualquier PC donde este clonada, el editor
# pasa solo a la version nueva cuando el Rancho o la liga cambian (liga.json y estas herramientas vienen en el repo).
# Si se bajo algo, se vuelve a ejecutar con la version nueva de este script. Sin git, sin red, con cambios sin subir o
# con archivos editados que la version nueva tambien cambia, no actualiza: sigue con lo que hay y lo avisa en texto
# (en la consola y arriba en la ventana del editor). -SinActualizar (o la variable EDITOR_KOKEMON_SIN_ACTUALIZAR) lo saltea.
param([string]$RanchoLocal = $env:RANCHO_LOCAL, [switch]$SinActualizar)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$raiz = Split-Path $PSScriptRoot
$liga = [IO.File]::ReadAllText((Join-Path $raiz 'liga.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json
function T([string]$es, [string]$en) { if ($liga.idioma -eq 'en') { $en } else { $es } }
function Salir($t) { Write-Host $t -ForegroundColor Red; Read-Host (T 'Enter para cerrar' 'Press Enter to close') | Out-Null; exit 1 }
# Avisos para mostrar arriba en la ventana del editor (la consola se cierra apenas se abre el editor). Pasan por
# variables de entorno: EDITOR_KOKEMON_AVISO (rojo) y EDITOR_KOKEMON_INFO (verde). Un editor viejo las ignora.
$script:avisos = @(@([string]$env:EDITOR_KOKEMON_AVISO -split "`n") | Where-Object { $_ })
$script:infos = @(@([string]$env:EDITOR_KOKEMON_INFO -split "`n") | Where-Object { $_ })
function Avisar([string]$t) { Write-Host $t -ForegroundColor Yellow; $script:avisos += $t }
function Informar([string]$t) { Write-Host $t -ForegroundColor Green; $script:infos += $t }

# ---- Actualizar la liga (git pull --ff-only) ----
# Devuelve $true si se bajaron cambios. Nunca corta el arranque: cualquier problema queda como aviso.
function Git-Liga { $ErrorActionPreference = 'Continue'; $s = ((& git -C $raiz @args 2>&1 | ForEach-Object { "$_" }) -join "`n").Trim(); [pscustomobject]@{ Ok = ($LASTEXITCODE -eq 0); Texto = $s } }
function Actualizar-Liga {
    if (-not (Test-Path (Join-Path $raiz '.git'))) { return $false } # se avisa mas abajo, con los exportados
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        Avisar (T 'No esta instalado git: la liga no se puede actualizar sola (se usa la version que ya tenes).' 'git is not installed: the league cannot update itself (using the version you already have).')
        return $false
    }
    # Que git nunca se quede esperando un usuario o una contrasena.
    $env:GIT_TERMINAL_PROMPT = '0'; $env:GCM_INTERACTIVE = 'never'
    $rama = Git-Liga symbolic-ref --short -q HEAD
    if (-not $rama.Ok) { Avisar (T 'La liga no esta en una rama (HEAD suelto): no se actualiza sola.' 'The league is not on a branch (detached HEAD): it does not update itself.'); return $false }
    $arriba = Git-Liga rev-parse --abbrev-ref --symbolic-full-name '@{u}'
    if (-not $arriba.Ok) { Avisar (T "La rama $($rama.Texto) de la liga no sigue a ninguna rama de GitHub: no se actualiza sola." "The league branch $($rama.Texto) does not track a GitHub branch: it does not update itself."); return $false }
    Write-Host (T 'Buscando actualizaciones de la liga...' 'Checking for league updates...')
    # Si la red esta lenta o caida, que no se cuelgue: corta a los 20 s sin datos.
    $f = Git-Liga -c http.lowSpeedLimit=1000 -c http.lowSpeedTime=20 fetch --quiet
    if (-not $f.Ok) {
        Avisar (T "No se pudo buscar actualizaciones de la liga (sin conexion?): se usa la version que ya tenes. $(@($f.Texto -split "`n")[0])" "Could not check for league updates (offline?): using the version you already have. $(@($f.Texto -split "`n")[0])")
        return $false
    }
    $atras = [int](Git-Liga rev-list --count 'HEAD..@{u}').Texto
    if ($atras -eq 0) { return $false }
    $adelante = [int](Git-Liga rev-list --count '@{u}..HEAD').Texto
    $antes = (Git-Liga rev-parse HEAD).Texto
    $versionAntes = $liga.rancho.version
    $m = Git-Liga merge --ff-only --quiet '@{u}'
    if (-not $m.Ok) {
        if ($adelante -gt 0) {
            Avisar (T "Hay una version nueva de la liga, pero tenes $adelante cambio(s) guardado(s) sin subir: subilos (pestana Subir) y la proxima vez que abras el editor se actualiza." "There is a new league version, but you have $adelante saved change(s) not uploaded: upload them (Upload tab) and it updates the next time you open the editor.")
        }
        else {
            Avisar (T 'Hay una version nueva de la liga, pero tenes archivos editados sin subir que la version nueva tambien cambia: subilos (pestana Subir) o descartalos y se actualiza la proxima vez.' 'There is a new league version, but you have edited files not uploaded that the new version also changes: upload them (Upload tab) or discard them and it updates next time.')
        }
        return $false
    }
    $despues = (Git-Liga rev-parse HEAD).Texto
    if ($despues -eq $antes) { return $false }
    $nueva = [IO.File]::ReadAllText((Join-Path $raiz 'liga.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json
    if ($nueva.rancho.version -ne $versionAntes) {
        Informar (T "Liga actualizada: editor del Rancho $versionAntes -> $($nueva.rancho.version)." "League updated: Rancho editor $versionAntes -> $($nueva.rancho.version).")
    }
    else { Informar (T "Liga actualizada ($atras cambio(s) nuevo(s) de GitHub)." "League updated ($atras new change(s) from GitHub).") }
    return $true
}
if (-not $SinActualizar -and -not $env:EDITOR_KOKEMON_SIN_ACTUALIZAR) {
    $actualizada = $false
    try { $actualizada = Actualizar-Liga }
    catch { Avisar (T "No se pudo actualizar la liga: $($_.Exception.Message)" "Could not update the league: $($_.Exception.Message)") }
    $env:EDITOR_KOKEMON_AVISO = $script:avisos -join "`n"
    $env:EDITOR_KOKEMON_INFO = $script:infos -join "`n"
    if ($actualizada) {
        # Puede haber cambiado este mismo script o liga.json: se vuelve a ejecutar la version nueva, sin actualizar
        # de nuevo (los avisos viajan en las variables de entorno).
        & $PSCommandPath -RanchoLocal $RanchoLocal -SinActualizar
        exit $LASTEXITCODE
    }
}

# ---- Codigo del editor ----
try { $fuente = & (Join-Path $PSScriptRoot 'rancho.ps1') -RanchoLocal $RanchoLocal }
catch { Salir (T "No se pudo bajar el codigo del Rancho $($liga.rancho.version) de $($liga.rancho.repo): $($_.Exception.Message)" "Could not download the Rancho $($liga.rancho.version) source from $($liga.rancho.repo): $($_.Exception.Message)") }
$local = $RanchoLocal -or (Test-Path (Join-Path $raiz 'rancho-local.txt')) # rancho-local.txt: ver rancho.ps1
$trabajo = if ($local) { Join-Path $env:TEMP 'EditorKokemon-local' } else { Join-Path $env:TEMP "EditorKokemon-$($liga.rancho.version)" }

# ---- Compilar (si falta o si el codigo es mas nuevo) ----
$codigo = Join-Path $fuente 'herramientas\EditorKokemon'
$exe = Join-Path $trabajo 'build\EditorKokemon.exe'
# El editor tambien compila archivos del mod Leagues (boveda, monstruos, exportacion), usa su lib\ e incrusta
# configuracion\especies.json (limites de edad).
$leagues = Join-Path $fuente 'mods\Leagues'
# Recursivo: el codigo tambien esta en subcarpetas (Torneo\); bin, obj y build no cuentan.
$ultimo = (@(Get-ChildItem $codigo -File -Recurse | Where-Object { $_.FullName -notmatch '\\(bin|obj|build)\\' }) + @(Get-ChildItem (Join-Path $leagues 'MRDX.Custom.Leagues') -Filter *.cs -File) + @(Get-Item (Join-Path $fuente 'configuracion\especies.json')) | Measure-Object LastWriteTime -Maximum).Maximum
if (-not (Test-Path $exe) -or (Get-Item $exe).LastWriteTime -lt $ultimo) {
    Write-Host (T 'Compilando el editor...' 'Building the editor...')
    $src = Join-Path $trabajo 'src'
    if (Test-Path $src) { Remove-Item $src -Recurse -Force }
    New-Item -ItemType Directory -Force (Join-Path $src 'herramientas\EditorKokemon'), (Join-Path $src 'instalador\archivos') | Out-Null
    Copy-Item (Join-Path $codigo '*') (Join-Path $src 'herramientas\EditorKokemon') -Recurse -Force -Exclude 'bin', 'obj', 'build'
    Copy-Item (Join-Path $fuente 'instalador\archivos\icono.ico') (Join-Path $src 'instalador\archivos') -Force
    New-Item -ItemType Directory -Force (Join-Path $src 'mods\Leagues\MRDX.Custom.Leagues'), (Join-Path $src 'mods\Leagues\lib'), (Join-Path $src 'configuracion') | Out-Null
    Copy-Item (Join-Path $leagues 'MRDX.Custom.Leagues\*.cs') (Join-Path $src 'mods\Leagues\MRDX.Custom.Leagues') -Force
    Copy-Item (Join-Path $leagues 'lib\*') (Join-Path $src 'mods\Leagues\lib') -Recurse -Force
    Copy-Item (Join-Path $fuente 'configuracion\especies.json') (Join-Path $src 'configuracion') -Force
    dotnet build (Join-Path $src 'herramientas\EditorKokemon\EditorKokemon.csproj') -c Release -v q -nologo -o (Join-Path $trabajo 'build')
    if ($LASTEXITCODE -ne 0) { Salir (T 'No se pudo compilar el editor (falta el .NET SDK 9?).' 'Could not build the editor (is the .NET SDK 9 missing?).') }
}

# ---- Exportados recibidos ----
# Los que suben los jugadores ("MR2 Subir exportados"): issues abiertos con la etiqueta "exportado" en el repositorio
# de la liga. Se bajan a recibidos\ ("#numero titulo.json"); los de issues ya cerrados se borran.
$recibidos = Join-Path $raiz 'recibidos'
if (-not (Test-Path (Join-Path $raiz '.git'))) {
    Avisar (T 'Esta carpeta no es un repositorio de git: la liga no se actualiza sola, no se bajan exportados recibidos y no se puede subir.' 'This folder is not a git repository: the league does not update itself, received exports are not downloaded and uploading is not possible.')
}
else { try {
    $url = (git -C $raiz remote get-url origin) 2>$null
    if ($url -match 'github\.com[:/]([^/]+/[^/]+?)(\.git)?$') {
        $repo = $Matches[1]
        $respuesta = Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/issues?labels=exportado&state=open&per_page=100" `
                -Headers @{ 'User-Agent' = 'rancho-de-kokemones-editor'; Accept = 'application/vnd.github+json' } -TimeoutSec 20
        # Windows PowerShell devuelve la lista como un solo objeto: pasarla por el pipeline la separa en issues.
        $issues = @($respuesta | ForEach-Object { $_ })
        New-Item -ItemType Directory -Force $recibidos | Out-Null
        $abiertos = @()
        foreach ($i in $issues) {
            $m = [regex]::Match([string]$i.body, '```json\s*(.*?)\s*```', 'Singleline')
            if (-not $m.Success) { continue }
            $titulo = ([string]$i.title -replace '^Exportado:\s*', '') -replace '[\\/:*?"<>|]', '_'
            $archivo = Join-Path $recibidos ("#{0} {1}.json" -f $i.number, $titulo)
            $abiertos += $archivo
            if (-not (Test-Path $archivo)) {
                [IO.File]::WriteAllText($archivo, $m.Groups[1].Value, (New-Object Text.UTF8Encoding $false))
                Write-Host (T "Recibido: $([IO.Path]::GetFileName($archivo))" "Received: $([IO.Path]::GetFileName($archivo))")
            }
        }
        Get-ChildItem $recibidos -Filter '#*.json' | Where-Object { $abiertos -notcontains $_.FullName } | Remove-Item -Force
    }
}
catch {
    Avisar (T "No se pudieron bajar los exportados recibidos: $($_.Exception.Message)" "Could not download the received exports: $($_.Exception.Message)")
} }

# El segundo argumento es el codigo del Rancho: el editor lo usa para armar la Kokedex de la liga.
$env:EDITOR_KOKEMON_AVISO = $script:avisos -join "`n"
$env:EDITOR_KOKEMON_INFO = $script:infos -join "`n"
Start-Process $exe -ArgumentList "`"$raiz`" `"$fuente`""
