# Instala la versión compilada de ProContaVF en la carpeta de producción (docs/plataforma/entrega.md).
# Uso: instalar.cmd [carpeta destino]   (por defecto C:\Docs\ProConta)
#  1. Compila la solución en Release x64 (compilar.cmd).
#  2. Si ProContaVF está abierto desde la carpeta destino (aquí o en otro puesto), deja el aviso de actualización y espera a que se cierre.
#  3. Guarda los ficheros del programa que va a sustituir en <destino>\versiones\<fecha hora>.
#  4. Copia el programa (con sus carpetas Conector y Agente) en <destino> y el ActualizadorEsquema en <destino>\herramientas\ActualizadorEsquema.
# Nunca toca las carpetas de datos (datos, datospruebas, documentos…): solo sustituye los ficheros que trae la versión nueva.
# El esquema de la BD no se actualiza aquí: al abrir la BD, ProContaVF ofrece «Actualizar ahora» con copia previa.
param([string]$Destino = 'C:\Docs\ProConta')
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $MyInvocation.MyCommand.Path

Write-Host "Compilando la solución en Release x64…"
& cmd /c "`"$raiz\compilar.cmd`""
if ($LASTEXITCODE -ne 0) { throw "La compilación ha fallado (código $LASTEXITCODE). Corrige el error y vuelve a ejecutar instalar.cmd; no se ha copiado nada." }

$programa = Join-Path $raiz 'src\ProConta.App\bin\Release\net10.0-windows'
$actualizador = Join-Path $raiz 'src\ProConta.Datos.Esquema.Consola\bin\Release\net10.0-windows'
if (-not (Test-Path (Join-Path $programa 'ProContaVF.exe'))) { throw "No encuentro ProContaVF.exe en $programa después de compilar." }
if (-not (Test-Path (Join-Path $programa 'Conector\ProContaConector.exe'))) { throw "No encuentro el conector de Claude en $programa\Conector después de compilar." }
if (-not (Test-Path (Join-Path $programa 'Agente\ProContaAgente.exe'))) { throw "No encuentro el agente de automatizaciones en $programa\Agente después de compilar." }

# El ActualizadorEsquema no atiende el aviso de actualización: si está abierto desde el destino, se para.
$actualizadores = Get-Process -Name ActualizadorEsquema -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith($Destino, [StringComparison]::OrdinalIgnoreCase) }
if ($actualizadores) {
    throw "El ActualizadorEsquema está abierto desde $Destino. Ciérralo y vuelve a ejecutar instalar.cmd; no se ha copiado nada."
}

# Cierre de los puestos (docs/plataforma/entrega/cierre-para-actualizar.md): deja el fichero de aviso junto al programa; cada
# ProContaVF abierto desde esta carpeta (también desde otro equipo por la carpeta compartida) lo ve en 10 s, avisa un minuto y se
# cierra. Se espera a que el ejecutable quede libre; el aviso se quita al terminar, se instale o no.
$exe = Join-Path $Destino 'ProContaVF.exe'
$aviso = Join-Path $Destino 'ProContaVF-actualizando.txt'
function Test-ProgramaEnUso {
    $locales = Get-Process -Name ProContaVF -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($Destino, [StringComparison]::OrdinalIgnoreCase) }
    if ($locales) { return $true }
    if (-not (Test-Path -LiteralPath $exe)) { return $false }
    try { $f = [IO.File]::Open($exe, 'Open', 'ReadWrite', 'None'); $f.Close(); return $false } catch { return $true }
}
function Get-EquiposEnBloqueo {
    $equipos = @()
    foreach ($bloqueo in Get-ChildItem -LiteralPath $Destino -Filter '*.laccdb' -Recurse -Depth 2 -ErrorAction SilentlyContinue) {
        try {
            $s = New-Object IO.FileStream($bloqueo.FullName, 'Open', 'Read', 'ReadWrite, Delete')
            $bytes = New-Object byte[] $s.Length; [void]$s.Read($bytes, 0, $bytes.Length); $s.Close()
            for ($i = 0; $i + 32 -le $bytes.Length; $i += 64) {
                $nombre = ([Text.Encoding]::ASCII.GetString($bytes, $i, 32) -split "`0")[0].Trim()
                if ($nombre -and $equipos -notcontains $nombre) { $equipos += $nombre }
            }
        } catch { }
    }
    return $equipos
}

# El aviso se deja siempre, también si nadie tiene abierto el programa, para que nadie entre mientras se copia.
New-Item -ItemType Directory -Force -Path $Destino | Out-Null
$inicio = (Get-Date).ToString('yyyy-MM-ddTHH:mm:ss', [Globalization.CultureInfo]::InvariantCulture)
$texto = "equipo=$env:COMPUTERNAME`r`nusuario=$env:USERNAME`r`ninicio=$inicio`r`nproceso=$PID`r`nmotivo=instalar una versión nueva`r`n"
[IO.File]::WriteAllText($aviso, $texto, (New-Object Text.UTF8Encoding($false)))
if (Test-ProgramaEnUso) {
    Write-Host "ProContaVF está abierto. He dejado el aviso de actualización: se cerrará en todos los puestos en como mucho 1 minuto y 10 segundos."
    $limite = (Get-Date).AddMinutes(2)
    while ((Test-ProgramaEnUso) -and (Get-Date) -lt $limite) { Start-Sleep -Seconds 2 }
    if (Test-ProgramaEnUso) {
        Remove-Item -LiteralPath $aviso -Force -ErrorAction SilentlyContinue
        $equipos = Get-EquiposEnBloqueo
        $quien = if ($equipos) { " Equipos anotados en el bloqueo de la BD (puede incluir alguno que ya salió): $($equipos -join ', ')." } else { '' }
        throw "ProContaVF sigue abierto desde $Destino después de 2 minutos.$quien Puede ser una versión anterior, que no atiende el aviso, o un diálogo de Windows abierto: ciérralo a mano en ese equipo y vuelve a ejecutar instalar.cmd; no se ha copiado nada."
    }
    Write-Host "ProContaVF ya está cerrado en todos los puestos."
}

# Agente de automatizaciones (plataforma/automatizaciones): no arranca mientras exista el aviso y, si estaba trabajando, lo deja en
# cuanto lo ve (antes de su siguiente acción). Se espera hasta 2 minutos a que termine; lo que no hizo, lo hace en el siguiente latido.
$agentes = { Get-Process -Name ProContaAgente -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($Destino, [StringComparison]::OrdinalIgnoreCase) } }
if (& $agentes) {
    Write-Host "El agente de automatizaciones está trabajando: espero a que termine (como mucho 2 minutos)…"
    $limite = (Get-Date).AddMinutes(2)
    while ((& $agentes) -and (Get-Date) -lt $limite) { Start-Sleep -Seconds 2 }
    if (& $agentes) {
        Remove-Item -LiteralPath $aviso -Force -ErrorAction SilentlyContinue
        throw "El agente de automatizaciones sigue trabajando desde $Destino después de 2 minutos. Mira en Configuración › Automatizaciones qué acción está haciendo y vuelve a ejecutar instalar.cmd cuando termine; no se ha copiado nada."
    }
}

# El conector lo tiene abierto Claude Desktop mientras está en marcha: si es así, se instala todo menos la carpeta Conector, que sigue
# con la versión anterior hasta la próxima instalación con Claude Desktop cerrado.
$conectorEnUso = [bool](Get-Process -Name ProContaConector -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith($Destino, [StringComparison]::OrdinalIgnoreCase) })
$excluir = if ($conectorEnUso) { @('Conector') } else { @() }
if ($conectorEnUso) { Write-Host "AVISO: Claude Desktop está usando el conector, así que la carpeta Conector no se actualiza. Para actualizarla, cierra Claude Desktop del todo y vuelve a ejecutar instalar.cmd." }

try {
    New-Item -ItemType Directory -Force -Path $Destino | Out-Null
    $sello = Get-Date -Format 'yyyyMMdd-HHmmss'
    $respaldo = Join-Path $Destino "versiones\$sello"

    # Respaldo: solo los ficheros y carpetas del destino que la versión nueva va a sustituir.
    $origenes = @(@{ Desde = $programa; Hacia = $Destino }, @{ Desde = $actualizador; Hacia = (Join-Path $Destino 'herramientas\ActualizadorEsquema') })
    $guardados = 0
    foreach ($o in $origenes) {
        foreach ($item in Get-ChildItem -LiteralPath $o.Desde) {
            if ($o.Hacia -eq $Destino -and $excluir -contains $item.Name) { continue }
            $existente = Join-Path $o.Hacia $item.Name
            if (Test-Path -LiteralPath $existente) {
                $relativo = $existente.Substring($Destino.TrimEnd('\').Length).TrimStart('\')
                $copia = Join-Path $respaldo $relativo
                New-Item -ItemType Directory -Force -Path (Split-Path -Parent $copia) | Out-Null
                Copy-Item -LiteralPath $existente -Destination $copia -Recurse -Force
                $guardados++
            }
        }
    }
    if ($guardados -gt 0) { Write-Host "Versión anterior guardada en $respaldo ($guardados elementos)." } else { Write-Host "No había versión anterior en $Destino." }

    foreach ($o in $origenes) {
        New-Item -ItemType Directory -Force -Path $o.Hacia | Out-Null
        foreach ($item in Get-ChildItem -LiteralPath $o.Desde) {
            if ($o.Hacia -eq $Destino -and $excluir -contains $item.Name) { continue }
            Copy-Item -LiteralPath $item.FullName -Destination $o.Hacia -Recurse -Force
        }
    }
} finally {
    # Quitar el aviso deja volver a entrar en todos los puestos (con la versión nueva si se ha copiado).
    Remove-Item -LiteralPath $aviso -Force -ErrorAction SilentlyContinue
}

$version = (Get-Item (Join-Path $Destino 'ProContaVF.exe')).VersionInfo.ProductVersion
Write-Host "Instalada la versión $version en $Destino."
Write-Host "Ábrela con: `"$Destino\ProContaVF.exe`" --bd `"<ruta de la BD>`""
