# Instala WIP Folders en las aplicaciones de este usuario (sin permisos de administrador):
#   - el programa, en %LOCALAPPDATA%\Programs\WipFolders
#   - acceso directo en el menu Inicio y entrada en Configuracion > Aplicaciones
#   - abre los .wip, con su icono (si el usuario no eligio antes otro programa para ellos)
#   - "Nuevo > Tareas (.wip)" en el Explorador
#   - "WIP Folders > Revisar, Leer, Responder..." en el menu de los archivos
# Uso:  pwsh -File fuente\instalar.ps1            instala o actualiza (antes, fuente\construir.ps1)
#       pwsh -File fuente\instalar.ps1 -Quitar    desinstala; no toca ningun .wip
# Solo ASCII: tambien lo ejecuta Windows PowerShell 5.1 al desinstalar.
param([switch]$Quitar)
$ErrorActionPreference = 'Stop'
$fija = Join-Path $env:LOCALAPPDATA 'Programs\WipFolders'
$exe = Join-Path $fija 'WipFolders.exe'
$icono = Join-Path $fija 'wip.ico'
$acceso = Join-Path ([Environment]::GetFolderPath('Programs')) 'WIP Folders.lnk'
$clases = 'HKCU:\Software\Classes'
$tipo = 'Tareas (.wip)'
$prog = 'WipFolders.wip'
$apl = "$clases\Applications\WipFolders.exe"
$desinst = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\WipFolders'

function Set-Clave([string]$clave, [hashtable]$valores) {
    if (-not (Test-Path $clave)) { New-Item $clave -Force | Out-Null }
    foreach ($n in $valores.Keys) {
        $v = $valores[$n]
        $t = if ($v -is [int]) { 'DWord' } else { 'String' }
        if ($n -eq '') { Set-Item $clave $v } else { New-ItemProperty $clave -Name $n -Value $v -PropertyType $t -Force | Out-Null }
    }
}
function Remove-Clave([string]$clave) { if (Test-Path $clave) { Remove-Item $clave -Recurse -Force } }
# Menu "WIP Folders" de todos los archivos. La clave es "*", que las rutas de PowerShell toman como comodin: va con .NET.
$menu = 'Software\Classes\*\shell\WipFolders'
# Idioma del menu (y del texto de la tarea): el elegido en WIP Folders o, si no, el de Windows. Idioma.cs lo cambia despues.
$ingles = (Get-UICulture).TwoLetterISOLanguageName -ne 'es'
try { $v = (Get-Content (Join-Path $env:LOCALAPPDATA 'WipFolders\preferencias.json') -Raw | ConvertFrom-Json).'wip-folders:idioma'; if ($v -eq 'en') { $ingles = $true } elseif ($v -eq 'es') { $ingles = $false } } catch { }
$acciones = if ($ingles) { [ordered]@{ '1revisar' = 'Review'; '2leer' = 'Read'; '3responder' = 'Reply'; '4firmar' = 'Sign'; '5otra' = '' } }
            else { [ordered]@{ '1revisar' = 'Revisar'; '2leer' = 'Leer'; '3responder' = 'Responder'; '4firmar' = 'Firmar'; '5otra' = '' } }
if ($ingles) { $tipo = 'Tasks (.wip)' }
$descripcion = if ($ingles) { 'Task lists in .wip files' } else { 'Listas de tareas en archivos .wip' }
function Set-Menu {
    Remove-Menu
    $k = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($menu)
    $k.SetValue('MUIVerb', 'WIP Folders'); $k.SetValue('Icon', $icono); $k.SetValue('SubCommands', '')
    $k.SetValue('MultiSelectModel', 'Single')
    $k.SetValue('AppliesTo', 'NOT System.FileExtension:=.wip')
    foreach ($n in $acciones.Keys) {
        $a = $acciones[$n]
        $s = $k.CreateSubKey("shell\$n")
        $s.SetValue('MUIVerb', $(if ($a) { $a } elseif ($ingles) { 'Other task...' } else { 'Otra tarea...' }))
        if (-not $a) { $s.SetValue('CommandFlags', 0x20, 'DWord') }     # linea separadora antes
        $s.CreateSubKey('command').SetValue('', "`"$exe`" --tarea `"$a`" `"%1`"")
        $s.Close()
    }
    $k.Close()
}
function Remove-Menu { [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($menu, $false) }

$abierto = Get-Process WipFolders -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
if ($abierto) {
    Write-Host 'WIP Folders esta abierto: cierralo y repite.'
    if ($Quitar) { Start-Sleep 5 }
    exit 1
}

if ($Quitar) {
    Remove-Clave "$clases\.wip\ShellNew"
    Remove-Menu
    Remove-Clave "$clases\$prog"
    Remove-Clave $apl
    Remove-Clave 'HKCU:\Software\WipFolders'
    Remove-ItemProperty 'HKCU:\Software\RegisteredApplications' -Name 'WIP Folders' -ErrorAction SilentlyContinue
    Remove-ItemProperty "$clases\.wip\OpenWithProgids" -Name $prog -ErrorAction SilentlyContinue
    if ((Test-Path "$clases\.wip") -and (Get-Item "$clases\.wip").GetValue('') -eq $prog) { Remove-Clave "$clases\.wip" }
    Remove-Clave $desinst
    if (Test-Path $acceso) { Remove-Item $acceso }
    # Lo que instala y sus datos internos (tema, ultima carpeta); los .wip no estan aqui.
    foreach ($d in $fija, (Join-Path $env:LOCALAPPDATA 'WipFolders')) { if (Test-Path $d) { Remove-Item $d -Recurse -Force } }
    'WIP Folders se desinstalo.'
} else {
    $origen = Join-Path (Split-Path $PSScriptRoot -Parent) 'WipFolders.exe'
    if (-not (Test-Path $origen)) { throw "No esta $origen (ejecuta antes fuente\construir.ps1)." }
    New-Item -ItemType Directory -Force $fija | Out-Null
    Copy-Item $origen $exe -Force
    Copy-Item (Join-Path $PSScriptRoot 'WipFolders\wip.ico') $icono -Force
    Copy-Item $PSCommandPath (Join-Path $fija 'instalar.ps1') -Force
    # La skill para asistentes de IA: solo se deja junto al programa; cada uno la copia adonde la lea el suyo.
    $skill = Join-Path $fija 'skill\wip-folders'
    New-Item -ItemType Directory -Force $skill | Out-Null
    Copy-Item (Join-Path (Split-Path $PSScriptRoot -Parent) 'skill\wip-folders\SKILL.md') $skill -Force

    $abrir = "`"$exe`" `"%1`""
    # El tipo de archivo de este programa y el programa en "Abrir con".
    Set-Clave "$clases\$prog" @{ '' = $tipo }
    Set-Clave "$clases\$prog\DefaultIcon" @{ '' = $icono }
    Set-Clave "$clases\$prog\shell\open\command" @{ '' = $abrir }
    Set-Clave $apl @{ FriendlyAppName = 'WIP Folders' }
    Set-Clave "$apl\DefaultIcon" @{ '' = $icono }
    Set-Clave "$apl\SupportedTypes" @{ '.wip' = '' }
    Set-Clave "$apl\shell\open\command" @{ '' = $abrir }
    Set-Clave "$clases\.wip\OpenWithProgids" @{ $prog = '' }
    # En Configuracion > Aplicaciones predeterminadas.
    Set-Clave 'HKCU:\Software\WipFolders\Capabilities' @{ ApplicationName = 'WIP Folders'; ApplicationDescription = $descripcion; ApplicationIcon = "$exe,0" }
    Set-Clave 'HKCU:\Software\WipFolders\Capabilities\FileAssociations' @{ '.wip' = $prog }
    Set-Clave 'HKCU:\Software\RegisteredApplications' @{ 'WIP Folders' = 'Software\WipFolders\Capabilities' }
    # "Nuevo > Tareas (.wip)": el nombre del menu sale del tipo predeterminado de la extension.
    $actual = (Get-Item "$clases\.wip").GetValue('')
    if (-not $actual) { $actual = $prog; Set-Item "$clases\.wip" $actual }
    if (-not (Test-Path "$clases\$actual")) { New-Item "$clases\$actual" -Force | Out-Null }
    if (-not (Get-Item "$clases\$actual").GetValue('')) { Set-Item "$clases\$actual" $tipo }
    Set-Clave "$clases\.wip\ShellNew" @{ Command = "`"$exe`" --nuevo `"%1`""; IconPath = $icono }
    # Clic derecho en un archivo > WIP Folders > Revisar, Leer...: agrega la tarea con su enlace (WipFolders.exe --tarea).
    Set-Menu
    # Menu Inicio.
    $l = (New-Object -ComObject WScript.Shell).CreateShortcut($acceso)
    $l.TargetPath = $exe; $l.WorkingDirectory = $fija; $l.IconLocation = "$exe,0"; $l.Description = $descripcion
    $l.Save()
    # Configuracion > Aplicaciones.
    Set-Clave $desinst @{
        DisplayName = 'WIP Folders'; DisplayVersion = (Get-Item $exe).VersionInfo.ProductVersion.Split('+')[0]; DisplayIcon = "$exe,0"
        InstallLocation = $fija; NoModify = 1; NoRepair = 1; EstimatedSize = [int]((Get-Item $exe).Length / 1KB)
        UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$fija\instalar.ps1`" -Quitar"
    }
    "Instalado en $fija"
}
# Avisa al Explorador de que cambiaron los tipos de archivo.
Add-Type -Namespace Win -Name Shell -MemberDefinition '[DllImport("shell32.dll")] public static extern void SHChangeNotify(int e, uint f, System.IntPtr a, System.IntPtr b);'
[Win.Shell]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)
