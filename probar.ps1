# Compila y ejecuta las pruebas automáticas (docs/plataforma/entrega.md; regla «Pruebas» de docs/global-rules.md).
#   probar.cmd                    batería completa, también las pruebas que usan una copia de la BD Access
#   probar.cmd sinbd              solo las pruebas que no tocan Access
#   probar.cmd area Norma43       solo las pruebas de esas áreas (varias separadas por comas: area Compras,Terceros)
#   probar.cmd cambios            las áreas afectadas por lo que ha cambiado esta rama respecto a origin/main
#                                 (la batería completa si toca código compartido)
#   probar.cmd cambios sinbd      lo mismo, sin las pruebas de Access
#   probar.cmd cambios lista      solo dice qué áreas pasaría, sin compilar ni probar
# Las áreas son el rasgo [Trait("Area", "...")] de cada clase de prueba: el nombre del proyecto de pruebas sin
# «ProConta.» ni «.Tests» (ni «.UI»), con Plataforma.Configuracion → Configuracion y UI.Base → UIBase.
param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Argumentos)

$ErrorActionPreference = 'Continue'   # con 'Stop', Windows PowerShell da por error lo que git escribe en stderr
Set-Location -LiteralPath $PSScriptRoot

# Proyectos compartidos: un cambio en ellos pasa la batería completa.
$Compartidos = @(
    'ProConta.Nucleo', 'ProConta.Datos.Persistencia', 'ProConta.Datos.Esquema', 'ProConta.UI.Base',
    'ProConta.Mantenimiento', 'ProConta.Mantenimiento.UI', 'ProConta.Plataforma.Configuracion', 'ProConta.Pruebas.Access')

function Get-AreaDePrueba([string]$Proyecto) {
    $n = $Proyecto.Substring('ProConta.'.Length, $Proyecto.Length - 'ProConta.'.Length - '.Tests'.Length)
    if ($n.EndsWith('.UI')) { $n = $n.Substring(0, $n.Length - 3) }
    switch ($n) { 'Plataforma.Configuracion' { 'Configuracion' } 'UI.Base' { 'UIBase' } default { $n } }
}

function Get-Proyectos {
    $proyectos = @{}
    foreach ($csproj in Get-ChildItem -Path src, tests -Filter *.csproj -Recurse | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' }) {
        $refs = Select-String -LiteralPath $csproj.FullName -Pattern 'ProjectReference Include="([^"]+)"' -AllMatches |
            ForEach-Object { $_.Matches } | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_.Groups[1].Value) }
        $carpeta = $csproj.DirectoryName.Substring($PSScriptRoot.Length + 1).Replace('\', '/') + '/'
        $proyectos[$csproj.BaseName] = [pscustomobject]@{ Nombre = $csproj.BaseName; Carpeta = $carpeta; Referencias = @($refs) }
    }
    $proyectos
}

function Get-Dependencias($Proyectos, [string]$Nombre) {
    $vistos = @{}
    $pendientes = New-Object System.Collections.Queue
    $pendientes.Enqueue($Nombre)
    while ($pendientes.Count -gt 0) {
        $p = $pendientes.Dequeue()
        if ($vistos.ContainsKey($p) -or -not $Proyectos.ContainsKey($p)) { continue }
        $vistos[$p] = $true
        foreach ($r in $Proyectos[$p].Referencias) { $pendientes.Enqueue($r) }
    }
    $vistos.Keys
}

# Devuelve las áreas afectadas (lista vacía si no hay nada que probar) o pone $script:Completa si toca la batería completa.
function Get-AreasCambiadas {
    $null = git fetch -q origin main 2>&1
    $base = git merge-base HEAD origin/main
    $ficheros = @(git diff --name-only $base) + @(git ls-files --others --exclude-standard) | Where-Object { $_ } | Sort-Object -Unique
    if (-not $ficheros) { Write-Host 'No hay cambios respecto a origin/main.'; return }

    $proyectos = Get-Proyectos
    $cambiados = @{}
    foreach ($f in $ficheros) {
        $duenio = $proyectos.Values | Where-Object { $f.StartsWith($_.Carpeta) } | Sort-Object { $_.Carpeta.Length } -Descending | Select-Object -First 1
        if ($duenio) { $cambiados[$duenio.Nombre] = $true; continue }
        # Fuera de los proyectos: la documentación y los ficheros de texto sueltos no se prueban; lo demás (Directory.Build.*,
        # la solución, los scripts de compilación) afecta a todo.
        if ($f -match '^(docs|diccionario|capturas-ui|Maquetas|sources|ModelosTributarios)/' -or $f -match '\.(md|txt|docx|xlsx|csv|png|jpg|html)$') { continue }
        Write-Host "Cambia $f, que afecta a toda la solución: batería completa."
        $script:Completa = $true; return
    }
    foreach ($c in $cambiados.Keys) {
        if ($Compartidos -contains $c) { Write-Host "Cambia $c, que es código compartido: batería completa."; $script:Completa = $true; return }
    }
    $areas = foreach ($t in $proyectos.Values | Where-Object { $_.Nombre -like '*.Tests' }) {
        $deps = Get-Dependencias $proyectos $t.Nombre
        if ($deps | Where-Object { $cambiados.ContainsKey($_) }) { Get-AreaDePrueba $t.Nombre }
    }
    Write-Host ('Proyectos cambiados: ' + (($cambiados.Keys | Sort-Object) -join ', '))
    $areas | Sort-Object -Unique
}

$sinBd = $Argumentos -contains 'sinbd'
$soloLista = $Argumentos -contains 'lista'
$modo = @($Argumentos | Where-Object { $_ -notin 'sinbd', 'lista' })
$areas = $null
switch ($modo[0]) {
    $null { }
    'area' {
        if ($modo.Count -lt 2) { throw 'Indica el área: probar.cmd area Norma43 (o varias separadas por comas).' }
        $areas = @($modo[1] -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    }
    'cambios' {
        $script:Completa = $false
        $areas = @(Get-AreasCambiadas)
        if ($script:Completa) { $areas = $null }
        elseif ($areas.Count -eq 0) { Write-Host 'El cambio no toca código: no hay pruebas que pasar.'; exit 0 }
    }
    default { throw "No conozco «$($modo[0])». Usa: probar.cmd [sinbd] | area <Área>[,<Área>] [sinbd] | cambios [sinbd] [lista]" }
}

$filtros = @()
if ($null -ne $areas) { $filtros += '(' + (($areas | ForEach-Object { "Area=$_" }) -join '|') + ')' }
if ($sinBd) { $filtros += 'Categoria!=Access' }
if ($null -eq $areas) { Write-Host 'Pruebas: batería completa' } else { Write-Host ('Pruebas de las áreas: ' + ($areas -join ', ')) }
if ($soloLista) { exit 0 }

dotnet build ProContaVF.slnx -c Release -p:Platform=x64
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$argumentosTest = @('test', 'ProContaVF.slnx', '-c', 'Release', '-p:Platform=x64', '--no-build')
if ($filtros) { $argumentosTest += @('--filter', ($filtros -join '&')) }
& dotnet @argumentosTest
exit $LASTEXITCODE
