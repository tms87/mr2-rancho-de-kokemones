# Abre el Editor Kokemon (rivales, torneos, banners, competencias y subida a GitHub) sobre el repositorio de esta liga.
#
# El editor es parte del Rancho de Kokemones: se compila desde el codigo de la version que usa la liga (liga.json,
# "rancho": repo y version), que se baja de GitHub la primera vez. Con -RanchoLocal (o rancho-local.txt en la raiz
# de la liga) se usa una copia local del Rancho (para quien desarrolla un fork). Se compila en una carpeta corta de
# TEMP (las rutas largas rompen la compilacion en Windows). Necesita el .NET SDK 9 (dotnet) y git; para cerrar issues, GitHub CLI (gh).
param([string]$RanchoLocal = $env:RANCHO_LOCAL)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$raiz = Split-Path $PSScriptRoot
$liga = [IO.File]::ReadAllText((Join-Path $raiz 'liga.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json
function T([string]$es, [string]$en) { if ($liga.idioma -eq 'en') { $en } else { $es } }
function Salir($t) { Write-Host $t -ForegroundColor Red; Read-Host (T 'Enter para cerrar' 'Press Enter to close') | Out-Null; exit 1 }
# Cualquier error no previsto se muestra y espera Enter (sin esto la ventana se cierra sin decir nada).
trap { Salir "$($_.Exception.Message)" }

# ---- Codigo del editor ----
try { $fuente = & (Join-Path $PSScriptRoot 'rancho.ps1') -RanchoLocal $RanchoLocal }
catch { Salir (T "No se pudo bajar el codigo del Rancho $($liga.rancho.version) de $($liga.rancho.repo): $($_.Exception.Message)" "Could not download the Rancho $($liga.rancho.version) source from $($liga.rancho.repo): $($_.Exception.Message)") }
$local = $RanchoLocal -or (Test-Path (Join-Path $raiz 'rancho-local.txt')) # rancho-local.txt: ver rancho.ps1
$trabajo = if ($local) { Join-Path $env:TEMP 'EditorKokemon-local' } else { Join-Path $env:TEMP "EditorKokemon-$($liga.rancho.version)" }

# ---- Compilar (si falta o si el codigo es mas nuevo) ----
$codigo = Join-Path $fuente 'herramientas\EditorKokemon'
$exe = Join-Path $trabajo 'build\EditorKokemon.exe'
# El editor tambien compila archivos del mod Leagues (boveda, monstruos, exportacion), usa su lib\ e incrusta
# configuracion\especies.json (limites de edad). Cada pieza se copia solo si existe, para que compile tambien con
# versiones del Rancho anteriores (el .csproj de cada version pide solo lo que usa).
$leagues = Join-Path $fuente 'mods\Leagues'
$especies = Join-Path $fuente 'configuracion\especies.json'
$ultimo = (@(Get-ChildItem $codigo -File) + @(Get-ChildItem (Join-Path $leagues 'MRDX.Custom.Leagues') -Filter *.cs -File -ErrorAction SilentlyContinue) + @(Get-Item $especies -ErrorAction SilentlyContinue) | Measure-Object LastWriteTime -Maximum).Maximum
if (-not (Test-Path $exe) -or (Get-Item $exe).LastWriteTime -lt $ultimo) {
    if (Test-Path $exe) {
        try { [IO.File]::Open($exe, 'Open', 'ReadWrite', 'None').Close() }
        catch { Salir (T 'Hay un Editor Kokemon abierto con esta compilacion: cerralo y volve a abrir el editor.' 'An Editor Kokemon from this build is open: close it and open the editor again.') }
    }
    Write-Host (T 'Compilando el editor...' 'Building the editor...')
    $src = Join-Path $trabajo 'src'
    if (Test-Path $src) { Remove-Item $src -Recurse -Force }
    New-Item -ItemType Directory -Force (Join-Path $src 'herramientas\EditorKokemon'), (Join-Path $src 'instalador\archivos') | Out-Null
    Copy-Item (Join-Path $codigo '*') (Join-Path $src 'herramientas\EditorKokemon') -Recurse -Force -Exclude 'bin', 'obj', 'build'
    Copy-Item (Join-Path $fuente 'instalador\archivos\icono.ico') (Join-Path $src 'instalador\archivos') -Force
    New-Item -ItemType Directory -Force (Join-Path $src 'mods\Leagues\MRDX.Custom.Leagues'), (Join-Path $src 'mods\Leagues\lib'), (Join-Path $src 'configuracion') | Out-Null
    if (Test-Path (Join-Path $leagues 'MRDX.Custom.Leagues')) { Copy-Item (Join-Path $leagues 'MRDX.Custom.Leagues\*.cs') (Join-Path $src 'mods\Leagues\MRDX.Custom.Leagues') -Force }
    if (Test-Path (Join-Path $leagues 'lib')) { Copy-Item (Join-Path $leagues 'lib\*') (Join-Path $src 'mods\Leagues\lib') -Recurse -Force }
    if (Test-Path $especies) { Copy-Item $especies (Join-Path $src 'configuracion') -Force }
    dotnet build (Join-Path $src 'herramientas\EditorKokemon\EditorKokemon.csproj') -c Release -v q -nologo -o (Join-Path $trabajo 'build')
    if ($LASTEXITCODE -ne 0) { Salir (T 'No se pudo compilar el editor: revisa los errores de arriba (necesita el .NET SDK 9).' 'Could not build the editor: check the errors above (it needs the .NET SDK 9).') }
}

# ---- Exportados recibidos ----
# Los que suben los jugadores ("MR2 Subir exportados"): issues abiertos con la etiqueta "exportado" en el repositorio
# de la liga. Se bajan a recibidos\ ("#numero titulo.json"); los de issues ya cerrados se borran.
$recibidos = Join-Path $raiz 'recibidos'
if (-not (Test-Path (Join-Path $raiz '.git'))) {
    Write-Host (T 'Esta carpeta no es un repositorio de git: no se bajan exportados recibidos ni se puede subir.' 'This folder is not a git repository: received exports are not downloaded and uploading is not possible.') -ForegroundColor Yellow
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
    Write-Host (T "No se pudieron bajar los exportados recibidos: $($_.Exception.Message)" "Could not download the received exports: $($_.Exception.Message)") -ForegroundColor Yellow
} }

Start-Process $exe -ArgumentList "`"$raiz`""
