# Compila WipFolders.exe y lo deja junto a wip-folders.html (en la carpeta de arriba).
# Uso: pwsh -File fuente\construir.ps1   (con WipFolders.exe cerrado)
$ErrorActionPreference = 'Stop'
$proyecto = Join-Path $PSScriptRoot 'WipFolders\WipFolders.csproj'
dotnet build $proyecto -c Release -v q
if ($LASTEXITCODE -ne 0) { throw 'La compilación falló.' }
$exe = Get-ChildItem (Join-Path $PSScriptRoot 'WipFolders\bin\Release') -Recurse -Filter WipFolders.exe | Select-Object -First 1
$destino = Join-Path (Split-Path $PSScriptRoot -Parent) 'WipFolders.exe'
Copy-Item $exe.FullName $destino -Force
"Listo: $destino"
