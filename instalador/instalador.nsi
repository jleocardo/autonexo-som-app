; Instalador do Autonexo Som. Montado por compilar.sh, que passa VERSAO, DIST e SAIDA.
Unicode true
ManifestDPIAware true
SetCompressor /SOLID lzma
RequestExecutionLevel admin

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "WinVer.nsh"
!include "x64.nsh"

!define DESINSTALAR "Software\Microsoft\Windows\CurrentVersion\Uninstall\Autonexo Som"
!define APO "SOFTWARE\EqualizerAPO"
!define AUDIO "SOFTWARE\Microsoft\Windows\CurrentVersion\Audio"

Name "Autonexo Som"
OutFile "${SAIDA}"
InstallDir "$PROGRAMFILES64\Autonexo Som"
VIProductVersion "${VERSAO}.0"
VIAddVersionKey /LANG=1046 "ProductName" "Autonexo Som"
VIAddVersionKey /LANG=1046 "ProductVersion" "${VERSAO}"
VIAddVersionKey /LANG=1046 "CompanyName" "Autonexo"
VIAddVersionKey /LANG=1046 "FileDescription" "Instalador do Autonexo Som"
VIAddVersionKey /LANG=1046 "FileVersion" "${VERSAO}"
VIAddVersionKey /LANG=1046 "LegalCopyright" "Autonexo"

!define MUI_ICON "${DIST}\icone.ico"
!define MUI_UNICON "${DIST}\icone.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Instalar o Autonexo Som"
!define MUI_WELCOMEPAGE_TEXT "Deixa o som do computador mais alto e limpa o microfone.$\r$\n$\r$\nO som vai parar por alguns segundos durante a instalação. Se você estiver em uma chamada, termine antes de continuar.$\r$\n$\r$\nPara o motor de som funcionar, o instalador desliga a proteção do Windows que só aceita componentes de áudio assinados (DisableProtectedAudioDG). Desinstalar liga de novo."
!define MUI_FINISHPAGE_TITLE "Pronto"
!define MUI_FINISHPAGE_TEXT "$Resultado"
!define MUI_FINISHPAGE_NOREBOOTSUPPORT
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "Abrir o Autonexo Som"
!define MUI_FINISHPAGE_RUN_FUNCTION Abrir

Var Resultado
Var PastaDoApo      ; onde está o Equalizer APO em uso
Var ConfigDoApo
Var CodigoDoMotor

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "PortugueseBR"

Function .onInit
  ${IfNot} ${AtLeastWin10}
  ${OrIfNot} ${IsNativeAMD64}
    MessageBox MB_OK|MB_ICONSTOP "O Autonexo Som precisa do Windows 10 ou 11 de 64 bits." /SD IDOK
    Abort
  ${EndIf}
  SetRegView 64
FunctionEnd

Function un.onInit
  SetRegView 64
FunctionEnd

; O instalador roda como administrador; o app não pode herdar isso.
Function Abrir
  Exec '"$WINDIR\explorer.exe" "$INSTDIR\AutonexoSom.exe"'
FunctionEnd

; O app roda sem administrador e grava os ajustes nesta pasta. Os usuários só podem criar e trocar
; arquivos nela. O config.txt é só do administrador: com ele preso ali, a pasta nunca fica vazia
; e ninguém consegue transformá-la em atalho para o instalador mexer em outro lugar.
Function PrepararConfiguracao
  ReadRegStr $0 HKLM "${APO}" "ConfigProtegida"
  ${If} $0 == "1"
  ${AndIf} ${FileExists} "$ConfigDoApo\config.txt"
    Return
  ${EndIf}

  ; Até a 0.1.0 a pasta era aberta e pode ter sido trocada por um atalho. Sai do caminho sem ser
  ; lida (Rename e rd agem no próprio atalho) e o app grava os ajustes de novo quando abre.
  ${If} ${FileExists} "$ConfigDoApo"
    ClearErrors
    GetTempFileName $1 "$INSTDIR\motor"
    Delete "$1"
    Rename "$ConfigDoApo" "$1"
    ${If} ${Errors}
      MessageBox MB_OK|MB_ICONSTOP "Não deu para trocar a pasta de configuração. Reinicie o computador e instale de novo." /SD IDOK
      SetErrorLevel 3
      Abort
    ${EndIf}
    nsExec::Exec '"$SYSDIR\cmd.exe" /d /c rd /s /q "$1"'
    Pop $0
  ${EndIf}

  CreateDirectory "$ConfigDoApo"
  FileOpen $0 "$ConfigDoApo\config.txt" w
  FileWrite $0 "Include: autonexo-som.txt$\r$\n"
  FileClose $0
  FileOpen $0 "$ConfigDoApo\autonexo-som.txt" w
  FileClose $0
  nsExec::Exec '"$SYSDIR\icacls.exe" "$ConfigDoApo\config.txt" /inheritance:d'
  Pop $1
  nsExec::Exec '"$SYSDIR\icacls.exe" "$ConfigDoApo" /grant *S-1-5-32-545:(WD) *S-1-5-32-545:(OI)(IO)M'
  Pop $2
  ${If} $1 == 0
  ${AndIf} $2 == 0
    WriteRegStr HKLM "${APO}" "ConfigProtegida" "1"
  ${Else}
    StrCpy $Resultado "A pasta de configuração não pôde ser preparada. O app não vai mudar o som."
  ${EndIf}
FunctionEnd

; O audiodg.exe segura as DLLs abertas. Renomear libera o nome; o arquivo velho sai depois
; que o serviço de áudio reinicia.
!macro TirarDaFrente arquivo
  Delete "${arquivo}.velho"
  Rename "${arquivo}" "${arquivo}.velho"
!macroend

; Os programas do Windows são chamados pelo caminho completo: só pelo nome, o Windows procura
; primeiro na pasta do instalador (Downloads), e um programa falso rodaria como administrador.
Section "Instalar"
  nsExec::Exec '"$SYSDIR\taskkill.exe" /F /IM AutonexoSom.exe'
  Pop $0

  SetOutPath "$INSTDIR"
  File /r "${DIST}\app\*.*"
  SetOutPath "$INSTDIR\licencas"
  File /r "${DIST}\licencas\*.*"

  !insertmacro TirarDaFrente "$INSTDIR\motor\VSTPlugins\autonexo_som.dll"
  !insertmacro TirarDaFrente "$INSTDIR\motor\VSTPlugins\autonexo_voz.dll"
  SetOutPath "$INSTDIR\motor\VSTPlugins"
  File "${DIST}\motor\VSTPlugins\*.dll"
  SetOutPath "$INSTDIR\motor"
  File "${DIST}\motor\AutonexoMotor.exe"

  ; Quem já tem o Equalizer APO continua com o dele, e com os ajustes que fez nele.
  ReadRegStr $PastaDoApo HKLM "${APO}" "InstallPath"
  ReadRegStr $ConfigDoApo HKLM "${APO}" "ConfigPath"
  ${If} $PastaDoApo == ""
  ${OrIf} $PastaDoApo == "$INSTDIR\motor"
  ${OrIfNot} ${FileExists} "$PastaDoApo\EqualizerAPO.dll"
    StrCpy $PastaDoApo "$INSTDIR\motor"
    StrCpy $ConfigDoApo "$INSTDIR\motor\config"
    !insertmacro TirarDaFrente "$INSTDIR\motor\EqualizerAPO.dll"
    !insertmacro TirarDaFrente "$INSTDIR\motor\fftw3f.dll"
    !insertmacro TirarDaFrente "$INSTDIR\motor\sndfile.dll"
    !insertmacro TirarDaFrente "$INSTDIR\motor\msvcp140.dll"
    !insertmacro TirarDaFrente "$INSTDIR\motor\vcruntime140.dll"
    !insertmacro TirarDaFrente "$INSTDIR\motor\vcruntime140_1.dll"
    File "${DIST}\motor\*.dll"
    WriteRegStr HKLM "${APO}" "InstallPath" "$PastaDoApo"
    WriteRegStr HKLM "${APO}" "ConfigPath" "$ConfigDoApo"
    WriteRegStr HKLM "${APO}" "EnableTrace" "false"
    Call PrepararConfiguracao
    ${DisableX64FSRedirection}
    ExecWait '"$SYSDIR\regsvr32.exe" /s "$INSTDIR\motor\EqualizerAPO.dll"' $0
    ${EnableX64FSRedirection}
    ${If} $0 <> 0
      StrCpy $Resultado "O motor de som não pôde ser registrado (código $0). O app não vai mudar o som."
    ${EndIf}
  ${EndIf}

  ${IfNot} ${FileExists} "$ConfigDoApo\autonexo-som.txt"
    FileOpen $0 "$ConfigDoApo\autonexo-som.txt" w
    FileClose $0
  ${EndIf}
  nsExec::Exec '"$SYSDIR\findstr.exe" /C:"Include: autonexo-som.txt" "$ConfigDoApo\config.txt"'
  Pop $0
  ${If} $0 <> 0
    FileOpen $0 "$ConfigDoApo\config.txt" a
    FileSeek $0 0 END
    FileWrite $0 "$\r$\nInclude: autonexo-som.txt$\r$\n"
    FileClose $0
  ${EndIf}

  ; Liga os aparelhos de som e reinicia só o serviço de áudio.
  DetailPrint "Ligando os aparelhos de som…"
  SetOutPath "$INSTDIR\motor"
  nsExec::ExecToLog '"$INSTDIR\motor\AutonexoMotor.exe" instalar'
  Pop $CodigoDoMotor
  Delete "$INSTDIR\motor\*.velho"
  Delete "$INSTDIR\motor\VSTPlugins\*.velho"

  WriteUninstaller "$INSTDIR\Desinstalar.exe"
  SetOutPath "$INSTDIR"
  SetShellVarContext all
  CreateShortCut "$SMPROGRAMS\Autonexo Som.lnk" "$INSTDIR\AutonexoSom.exe"
  WriteRegStr HKLM "${DESINSTALAR}" "DisplayName" "Autonexo Som"
  WriteRegStr HKLM "${DESINSTALAR}" "DisplayVersion" "${VERSAO}"
  WriteRegStr HKLM "${DESINSTALAR}" "Publisher" "Autonexo"
  WriteRegStr HKLM "${DESINSTALAR}" "DisplayIcon" "$INSTDIR\AutonexoSom.exe"
  WriteRegStr HKLM "${DESINSTALAR}" "UninstallString" '"$INSTDIR\Desinstalar.exe"'
  WriteRegStr HKLM "${DESINSTALAR}" "QuietUninstallString" '"$INSTDIR\Desinstalar.exe" /S'
  WriteRegDWORD HKLM "${DESINSTALAR}" "NoModify" 1
  WriteRegDWORD HKLM "${DESINSTALAR}" "NoRepair" 1

  ${If} $Resultado == ""
    ${If} $CodigoDoMotor == 0
      StrCpy $Resultado "Instalado sem precisar reiniciar o computador.$\r$\n$\r$\nFeche e abra de novo os programas que estavam tocando som, como o navegador."
    ${ElseIf} $CodigoDoMotor == 3
      StrCpy $Resultado "Instalado, mas pelo menos um aparelho de som não respondeu. Se o som não mudar, reinicie o computador."
    ${Else}
      StrCpy $Resultado "O app foi instalado, mas o motor de som falhou ($CodigoDoMotor). Reinicie o computador e, se o som não mudar, instale de novo."
    ${EndIf}
  ${EndIf}
  ${If} $CodigoDoMotor <> 0
    SetErrorLevel 3
  ${EndIf}
SectionEnd

Section "Uninstall"
  nsExec::Exec '"$SYSDIR\taskkill.exe" /F /IM AutonexoSom.exe'
  Pop $0
  ReadRegStr $PastaDoApo HKLM "${APO}" "InstallPath"
  ReadRegStr $ConfigDoApo HKLM "${APO}" "ConfigPath"

  ${If} $PastaDoApo == "$INSTDIR\motor"
    SetOutPath "$INSTDIR\motor"
    nsExec::ExecToLog '"$INSTDIR\motor\AutonexoMotor.exe" remover'
    Pop $0
    ${If} $0 <> 0
      ; Apagar o motor com ele ainda ligado nos aparelhos deixaria o computador sem som.
      MessageBox MB_OK|MB_ICONSTOP "Não deu para desligar o motor de som (código $0). Reinicie o computador e desinstale de novo." /SD IDOK
      SetErrorLevel 3
      Abort
    ${EndIf}
    ${DisableX64FSRedirection}
    ExecWait '"$SYSDIR\regsvr32.exe" /u /s "$INSTDIR\motor\EqualizerAPO.dll"'
    ${EnableX64FSRedirection}
    DeleteRegValue HKLM "${AUDIO}" "DisableProtectedAudioDG"
    DeleteRegKey HKLM "${APO}"
  ${ElseIf} $ConfigDoApo != ""
    ; O Equalizer APO é da pessoa: sai só a nossa linha.
    nsExec::Exec `"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -Command "$$c = '$ConfigDoApo\config.txt'; $$t = [IO.File]::ReadAllText($$c); [IO.File]::WriteAllText($$c, ($$t -replace '\r\nInclude: autonexo-som\.txt\r\n', ''))"`
    Pop $0
    Delete "$ConfigDoApo\autonexo-som.txt"
  ${EndIf}

  SetOutPath "$TEMP"
  RMDir /r /REBOOTOK "$INSTDIR\motor"
  RMDir /r "$INSTDIR\licencas"
  Delete "$INSTDIR\AutonexoSom.exe"
  Delete "$INSTDIR\AutonexoSom.exe.config"
  Delete "$INSTDIR\NAudio.Core.dll"
  Delete "$INSTDIR\NAudio.Wasapi.dll"
  Delete "$INSTDIR\Desinstalar.exe"
  RMDir "$INSTDIR"
  SetShellVarContext all
  Delete "$SMPROGRAMS\Autonexo Som.lnk"
  SetShellVarContext current
  RMDir /r "$APPDATA\Autonexo Som"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Autonexo Som"
  DeleteRegKey HKLM "${DESINSTALAR}"
SectionEnd
