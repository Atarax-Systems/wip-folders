; Instalador de WIP Folders (Inno Setup 6): un solo .exe que se descarga y se abre con doble clic.
; No hace nada por su cuenta: deja en una carpeta temporal lo mismo que hay en el proyecto
; (WipFolders.exe, fuente\instalar.ps1, fuente\WipFolders\wip.ico y skill\wip-folders\SKILL.md) y ejecuta instalar.ps1, que copia el programa
; a %LOCALAPPDATA%\Programs\WipFolders, registra los .wip y los menus, y crea su propia entrada en
; Configuracion > Aplicaciones (por eso Inno no instala desinstalador).
; Compilar:  ISCC.exe fuente\instalador.iss   (antes, fuente\construir.ps1)  ->  instalador\WipFolders-Setup.exe (nombre fijo: el enlace releases/latest/download/WipFolders-Setup.exe del README apunta siempre a la ultima version)

#define Exe "..\WipFolders.exe"
#define Version GetVersionNumbersString(Exe)
#if Version == ""
  #error Falta WipFolders.exe: ejecuta antes fuente\construir.ps1
#endif
; 1.8.4.0 -> 1.8.4
#define Corta Copy(Version, 1, RPos(".", Version) - 1)
#define Ejemplos "WIP Folders - ejemplo"

[Setup]
AppId=WipFolders
AppName=WIP Folders
AppVersion={#Corta}
AppPublisher=Atarax Systems
VersionInfoVersion={#Version}
PrivilegesRequired=lowest
CreateAppDir=no
Uninstallable=no
DisableWelcomePage=no
DisableReadyPage=yes
SetupIconFile=WipFolders\WipFolders.ico
WizardStyle=modern
OutputDir=..\instalador
OutputBaseFilename=WipFolders-Setup
Compression=lzma2
SolidCompression=yes
CloseApplications=no
; Idioma segun Windows: espanol si Windows esta en espanol; si no, ingles. Solo pregunta si no hay coincidencia.
ShowLanguageDialog=auto

[Languages]
; El primero es el predeterminado cuando Windows no esta ni en ingles ni en espanol.
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[Messages]
en.WelcomeLabel2=This will install [name/ver] for your user only, without administrator rights.%n%nClose WIP Folders if it is open before continuing.%n%nWIP Folders is in English and Spanish: it follows your Windows language, and the ES / EN buttons switch it.
en.FinishedLabel=WIP Folders is installed. Open it from the Start menu or by double-clicking a .wip file.
es.WelcomeLabel2=Se instalará [name/ver] para este usuario, sin permisos de administrador.%n%nCierra WIP Folders si está abierto antes de continuar.
es.FinishedLabel=WIP Folders quedó instalado. Ábrelo desde el menú Inicio o con doble clic en un archivo .wip.

[CustomMessages]
en.TareaEjemplos=Copy the sample lists to Documents\{#Ejemplos} (recommended: they show tasks, tags, due dates and folder logos so you can get to know the program; in Spanish; not deleted on uninstall)
es.TareaEjemplos=Copiar las listas de ejemplo en Documentos\{#Ejemplos} (recomendado: muestran tareas, etiquetas, vencimientos y logos de carpeta para conocer el programa; no se borran al desinstalar)
en.AbrirEjemplos=Open the samples in WIP Folders
es.AbrirEjemplos=Abrir los ejemplos en WIP Folders
en.AbrirPrograma=Open WIP Folders
es.AbrirPrograma=Abrir WIP Folders
en.Abierto=WIP Folders is open. Close it and click Back and then Next, or run the installer again.
es.Abierto=WIP Folders está abierto. Ciérralo y pulsa Atrás y luego Siguiente, o vuelve a ejecutar el instalador.
en.Registrando=Registering .wip files and menus...
es.Registrando=Registrando los archivos .wip y los menús...
en.Fallo=Setup could not be completed (code %1). If WIP Folders is open, close it and run the installer again.
es.Fallo=No se pudo completar la instalación (código %1). Si WIP Folders está abierto, ciérralo y vuelve a ejecutar el instalador.

[Tasks]
Name: "ejemplos"; Description: "{cm:TareaEjemplos}"

[Files]
; La misma disposición que en el proyecto, porque instalar.ps1 busca el .exe en la carpeta de arriba.
Source: "{#Exe}"; DestDir: "{tmp}\wip"; Flags: deleteafterinstall
Source: "instalar.ps1"; DestDir: "{tmp}\wip\fuente"; Flags: deleteafterinstall
Source: "WipFolders\wip.ico"; DestDir: "{tmp}\wip\fuente\WipFolders"; Flags: deleteafterinstall
Source: "..\skill\wip-folders\SKILL.md"; DestDir: "{tmp}\wip\skill\wip-folders"; Flags: deleteafterinstall
; Los ejemplos del proyecto, sin tareas.wip (privado, fuera de git). Un archivo que ya existe no se pisa:
; si se reinstala, los cambios hechos en los ejemplos se conservan.
Source: "..\ejemplo_wip\*"; Excludes: "\tareas.wip"; DestDir: "{userdocs}\{#Ejemplos}"; Tasks: ejemplos; Flags: recursesubdirs createallsubdirs onlyifdoesntexist uninsneveruninstall

[Run]
; Con los ejemplos, se abre su carpeta al terminar; sin ellos, abrir el programa queda como opción.
Filename: "{localappdata}\Programs\WipFolders\WipFolders.exe"; Parameters: """{userdocs}\{#Ejemplos}"""; Description: "{cm:AbrirEjemplos}"; Tasks: ejemplos; Flags: postinstall nowait skipifsilent
Filename: "{localappdata}\Programs\WipFolders\WipFolders.exe"; Description: "{cm:AbrirPrograma}"; Tasks: not ejemplos; Flags: postinstall nowait skipifsilent unchecked

[Code]
function PowerShell(const Argumentos: String; var Codigo: Integer): Boolean;
begin
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -ExecutionPolicy Bypass ' + Argumentos, '', SW_HIDE, ewWaitUntilTerminated, Codigo);
end;

{ Antes de copiar nada: con el programa abierto no se puede reemplazar el .exe. }
function PrepareToInstall(var NecesitaReiniciar: Boolean): String;
var
  Codigo: Integer;
begin
  Result := '';
  if PowerShell('-Command "if (Get-Process WipFolders -ErrorAction SilentlyContinue) { exit 3 }"', Codigo) and (Codigo = 3) then
    Result := CustomMessage('Abierto');
end;

procedure CurStepChanged(Paso: TSetupStep);
var
  Codigo: Integer;
begin
  if Paso <> ssPostInstall then Exit;
  WizardForm.StatusLabel.Caption := CustomMessage('Registrando');
  if not PowerShell('-File "' + ExpandConstant('{tmp}\wip\fuente\instalar.ps1') + '"', Codigo) or (Codigo <> 0) then
    MsgBox(FmtMessage(CustomMessage('Fallo'), [IntToStr(Codigo)]), mbError, MB_OK);
end;
