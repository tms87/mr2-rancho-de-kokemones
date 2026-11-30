# Kokedex de desarrollo: arma la Kokedex con la plantilla de este repositorio (tal como esta, sin publicar) y los datos
# de una carpeta de liga, y la abre en el navegador. Sirve para probar cambios de la Kokedex sin instalar nada.
#   -Liga   carpeta de la liga (la que tiene liga.json)
#   -Salida donde se escribe (por defecto, %LOCALAPPDATA%\MR2-Rancho-desarrollo\Kokedex.html)
#   -NoAbrir no la abre al terminar
# La configuracion de los mods es la de liga.json (lo que no fija la liga usa los valores por defecto de la Kokedex),
# y los banners se leen directo de la carpeta torneos\ de la liga.
param(
    [Parameter(Mandatory)][string]$Liga,
    [string]$Salida = (Join-Path $env:LOCALAPPDATA 'MR2-Rancho-desarrollo\Kokedex.html'),
    [switch]$NoAbrir
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$Liga = (Resolve-Path $Liga).Path
$datos = [IO.File]::ReadAllText((Join-Path $Liga 'liga.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json

$config = [ordered]@{}
if ($datos.configuracion) { foreach ($p in $datos.configuracion.PSObject.Properties) { $config[$p.Name] = $p.Value } }

$repoLiga = $null
# Sin git o fuera de un repositorio, sigue igual (con 'Stop', el error de git cortaria el script).
$url = try { git -C $Liga remote get-url origin 2>$null } catch { $null }
if ($url -match 'github\.com[:/]([^/]+/[^/]+?)(\.git)?$') { $repoLiga = $Matches[1] }
$rama = try { git -C $repo rev-parse --abbrev-ref HEAD 2>$null } catch { $null }
$rancho = [pscustomobject]@{ repo = $datos.rancho.repo; version = "desarrollo ($rama)" }

New-Item -ItemType Directory -Force (Split-Path $Salida) | Out-Null
$torneos = Join-Path $Liga 'torneos'
$avisos = & (Join-Path $repo 'instalador\archivos\kokedex.ps1') -Plantilla (Join-Path $repo 'instalador\archivos\Kokedex.html') `
    -Salida $Salida -Liga $datos -Rancho $rancho -RepoLiga $repoLiga -Config $config `
    -DirCompetencias (Join-Path $Liga 'competencias') -DirBoveda (Join-Path $Liga 'boveda') -ArchivoTorneos (Join-Path $torneos 'torneos.json') `
    -TorneosBase (([Uri]($torneos + '\')).AbsoluteUri) -Especies (Join-Path $repo 'configuracion\especies.json')
foreach ($a in $avisos) { Write-Host $a -ForegroundColor Yellow }
Write-Host "Kokedex de desarrollo: $Salida"
if (-not $NoAbrir) { Start-Process $Salida }
