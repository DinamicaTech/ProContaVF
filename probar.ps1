# Compila y ejecuta las pruebas automáticas (docs/plataforma/entrega.md; regla «Pruebas» de docs/global-rules.md).
#   probar.cmd                    batería completa, también las pruebas que usan una copia de la BD Access
#   probar.cmd sinbd              solo las pruebas que no tocan Access
#   probar.cmd area Norma43       solo las pruebas de esas áreas (varias separadas por comas: area Compras,Terceros)
#   probar.cmd cambios            las áreas de lo que ha cambiado esta rama respecto a origin/main: las de los proyectos
#                                 cambiados y las de los proyectos de pruebas que los referencian directamente. Nunca pasa la
#                                 batería completa: si toca código compartido, pasa solo su área y avisa de que la completa
#                                 queda pendiente para cuando la pida el propietario.
#   probar.cmd cambios sinbd      lo mismo, sin las pruebas de Access
#   probar.cmd cambios lista      solo dice qué áreas pasaría, sin compilar ni probar
# Las áreas son el rasgo [Trait("Area", "...")] de cada clase de prueba: el nombre del proyecto de pruebas sin
# «ProConta.» ni «.Tests» (ni «.UI»), con Plataforma.Configuracion → Configuracion y UI.Base → UIBase.
param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Argumentos)

$ErrorActionPreference = 'Continue'   # con 'Stop', Windows PowerShell da por error lo que git escribe en stderr
Set-Location -LiteralPath $PSScriptRoot

# Proyectos compartidos (casi todo depende de ellos): un cambio en ellos pasa solo su propia área y deja pendiente la
# batería completa, que se pasa cuando la pide el propietario (regla «Pruebas» de global-rules).
$Compartidos = @{
    'ProConta.Nucleo' = 'Nucleo'; 'ProConta.Datos.Persistencia' = 'Datos'; 'ProConta.Datos.Esquema' = 'Datos'
    'ProConta.Pruebas.Access' = 'Datos'; 'ProConta.UI.Base' = 'UIBase'; 'ProConta.Mantenimiento' = 'UIBase'
    'ProConta.Mantenimiento.UI' = 'UIBase'; 'ProConta.Plataforma.Configuracion' = 'Configuracion'
}
$script:Pendiente = @()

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

# Devuelve las áreas que tocan los cambios de la rama (lista vacía si no hay pruebas que pasar) y anota en
# $script:Pendiente lo que pediría la batería completa.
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
        # la solución, los scripts de compilación) afecta a todo, así que deja pendiente la batería completa.
        if ($f -match '^(docs|diccionario|capturas-ui|Maquetas|sources|ModelosTributarios)/' -or $f -match '\.(md|txt|docx|xlsx|csv|png|jpg|html)$') { continue }
        $script:Pendiente += $f
    }
    Write-Host ('Proyectos cambiados: ' + (($cambiados.Keys | Sort-Object) -join ', '))
    $pruebas = $proyectos.Values | Where-Object { $_.Nombre -like '*.Tests' }
    $areas = foreach ($c in $cambiados.Keys) {
        if ($Compartidos.ContainsKey($c)) { $script:Pendiente += $c; $Compartidos[$c]; continue }
        if ($c -like '*.Tests') { Get-AreaDePrueba $c; continue }
        # Las pruebas del propio módulo y las de los proyectos de pruebas que lo referencian directamente.
        foreach ($t in $pruebas) {
            if ($t.Nombre -eq "$c.Tests" -or $t.Referencias -contains $c) { Get-AreaDePrueba $t.Nombre }
        }
    }
    $areas | Sort-Object -Unique
}

function Write-AvisoPendiente {
    if (-not $script:Pendiente) { return }
    Write-Host ''
    Write-Host ('AVISO: el cambio toca código compartido (' + (($script:Pendiente | Sort-Object -Unique) -join ', ') + '). ' +
        'No se pasa la batería completa: queda pendiente para cuando la pida el propietario. Dilo en el informe final.')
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
        $areas = @(Get-AreasCambiadas)
        if ($areas.Count -eq 0) { Write-Host 'No hay pruebas de área que pasar.'; Write-AvisoPendiente; exit 0 }
    }
    default { throw "No conozco «$($modo[0])». Usa: probar.cmd [sinbd] | area <Área>[,<Área>] [sinbd] | cambios [sinbd] [lista]" }
}

$filtros = @()
if ($null -ne $areas) { $filtros += '(' + (($areas | ForEach-Object { "Area=$_" }) -join '|') + ')' }
if ($sinBd) { $filtros += 'Categoria!=Access' }
if ($null -eq $areas) { Write-Host 'Pruebas: batería completa' } else { Write-Host ('Pruebas de las áreas: ' + ($areas -join ', ')) }
if ($soloLista) { Write-AvisoPendiente; exit 0 }

dotnet build ProContaVF.slnx -c Release -p:Platform=x64
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$argumentosTest = @('test', 'ProContaVF.slnx', '-c', 'Release', '-p:Platform=x64', '--no-build')
if ($filtros) { $argumentosTest += @('--filter', ($filtros -join '&')) }
& dotnet @argumentosTest
$codigo = $LASTEXITCODE
Write-AvisoPendiente
exit $codigo
