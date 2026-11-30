# Arma la Kokedex de una liga: la plantilla del Rancho con los datos de la liga en window.LIGA (nombre, configuracion
# de los mods, competencias de las ranuras 8 a 14, competencias de la liga y torneos nuevos). Lo usan sincronizar.ps1 (en cada instalacion) y
# herramientas\kokedex-desarrollo.ps1 (desde la carpeta de una liga). Devuelve los avisos (lo que no pudo leer).
param(
    [Parameter(Mandatory)][string]$Plantilla,
    [Parameter(Mandatory)][string]$Salida,
    [Parameter(Mandatory)]$Liga,             # liga.json leido
    $Rancho,                                 # { repo, version }
    [string]$RepoLiga,                       # owner/nombre del repositorio de la liga (si tiene)
    $Config = @{},                           # configuracion de cada mod, por id
    [string]$DirCompetencias,                # carpeta con competenciaNN.json
    [string]$DirBoveda,                      # boveda de la liga (los participantes {"boveda": id} se leen de ahi)
    [string]$ArchivoTorneos,                 # torneos.json de Calendario Kokemon
    [string]$TorneosBase = '',               # prefijo de las rutas de los banners, visto desde la Kokedex
    [string]$Especies                        # configuracion\especies.json del Rancho (limites de edad)
)
$ErrorActionPreference = 'Stop'
function Leer-Json($ruta) { [IO.File]::ReadAllText($ruta, [Text.Encoding]::UTF8) | ConvertFrom-Json }
$avisos = @()

# Nombre de un participante: el suyo o, si es una referencia a la boveda, el del monstruo de la boveda.
function Nombre-Participante($p) {
    if ($p.boveda -and $DirBoveda) {
        $archivo = Join-Path $DirBoveda "$($p.boveda).json"
        if (Test-Path $archivo) { return (Leer-Json $archivo).nombre }
        $script:avisos += "Kokedex: $($p.boveda) no esta en la boveda"
        return $p.boveda
    }
    return $p.nombre
}

$competencias = @()
if ($DirCompetencias) {
    foreach ($f in Get-ChildItem $DirCompetencias -Filter 'competencia*.json' -ErrorAction SilentlyContinue | Sort-Object Name) {
        try {
            $c = Leer-Json $f.FullName
            $competencias += [ordered]@{
                ranura = [int]($f.BaseName -replace '\D', ''); nombre = $c.nombre; grabacion = $(if ($c.grabacion) { $c.grabacion } else { 1 })
                rango = $c.rango; reglas = $c.reglas; participantes = @($c.participantes | ForEach-Object { Nombre-Participante $_ })
            }
        }
        catch { $avisos += "Kokedex: competencia ilegible $($f.Name)" }
    }
}

# Competencias de la liga (pestana Competencias): cada archivo de competencias\definiciones tal cual (ya trae los nombres).
$competenciasLiga = @()
if ($DirCompetencias -and (Test-Path (Join-Path $DirCompetencias 'definiciones'))) {
    foreach ($f in Get-ChildItem (Join-Path $DirCompetencias 'definiciones') -Filter '*.json' | Sort-Object Name) {
        try {
            $texto = [IO.File]::ReadAllText($f.FullName, [Text.Encoding]::UTF8)
            $texto | ConvertFrom-Json | Out-Null # que sea JSON valido
            $competenciasLiga += $texto
        }
        catch { $avisos += "Kokedex: competencia ilegible definiciones\$($f.Name)" }
    }
}

# Torneos nuevos (pestana Liga): torneos.json tal cual, sin las lineas de comentario.
$torneos = 'null'
if ($ArchivoTorneos -and (Test-Path $ArchivoTorneos)) {
    try {
        $texto = ([IO.File]::ReadAllLines($ArchivoTorneos, [Text.Encoding]::UTF8) | Where-Object { $_ -notmatch '^\s*//' }) -join "`n"
        $texto | ConvertFrom-Json | Out-Null # que sea JSON valido
        $torneos = $texto
    }
    catch { $avisos += 'Kokedex: torneos.json ilegible' }
}

$datos = [ordered]@{
    nombre = $Liga.nombre; idioma = $Liga.idioma; descripcion = $Liga.descripcion
    repo = $RepoLiga; rancho = $(if ($Rancho) { [ordered]@{ repo = $Rancho.repo; version = $Rancho.version } } else { $null })
    config = $Config; competencias = $competencias; torneosBase = $TorneosBase; torneos = '__TORNEOS__'
    competenciasLiga = '__COMPETENCIAS__'
}
$json = ([pscustomobject]$datos | ConvertTo-Json -Depth 8 -Compress).Replace('"__TORNEOS__"', $torneos).Replace('"__COMPETENCIAS__"', "[$($competenciasLiga -join ',')]") -replace '</', '<\/'
$html = [IO.File]::ReadAllText($Plantilla, [Text.Encoding]::UTF8)
$marca = 'window.LIGA = null;'
if (-not $html.Contains($marca)) { throw 'la plantilla de la Kokedex no tiene el lugar para los datos de la liga' }
$html = $html.Replace($marca, "window.LIGA = $json;")

# Vida y life type de cada sub-raza, para la tabla de limites de edad (sin el archivo, la tabla no aparece).
$marcaEspecies = 'window.ESPECIES = null;'
if ($Especies -and (Test-Path $Especies) -and $html.Contains($marcaEspecies)) {
    try {
        $lista = @((Leer-Json $Especies).especies)
        $jsonEspecies = (ConvertTo-Json -InputObject $lista -Depth 3 -Compress) -replace '</', '<\/'
        $html = $html.Replace($marcaEspecies, "window.ESPECIES = $jsonEspecies;")
    }
    catch { $avisos += 'Kokedex: especies.json ilegible' }
}
[IO.File]::WriteAllText($Salida, $html, (New-Object Text.UTF8Encoding $false))
return $avisos
