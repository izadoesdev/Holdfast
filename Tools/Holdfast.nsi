; Portable installer. The game's updater owns all subsequent replacements.
Unicode true
Name "Holdfast"
Caption "Holdfast ${VERSION}"
OutFile "Holdfast-Windows.exe"
BrandingText "Holdfast ${VERSION}"
RequestExecutionLevel user
ManifestDPIAware true
SetCompressor /SOLID lzma
SetCompressorDictSize 32
CRCCheck force
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "Holdfast"
VIAddVersionKey "FileDescription" "Holdfast for Windows"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "© Holdfast"

!include "MUI2.nsh"
!define MUI_ICON "Holdfast.ico"
!define MUI_DIRECTORYPAGE_TEXT_TOP "Choose a new folder for Holdfast. To update an existing copy, open Updates in the game."
InstallDir "$EXEDIR\Holdfast"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TEXT "Open Holdfast.exe in the folder you chose. Keep the other files beside it."
!define MUI_FINISHPAGE_RUN "$INSTDIR\Holdfast.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Play Holdfast"
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_LANGUAGE "English"

Function .onVerifyInstDir
    IfFileExists "$INSTDIR\*.*" 0 +2
    Abort
FunctionEnd

Section
    IfFileExists "$INSTDIR\*.*" 0 +2
    Abort "Choose a new folder to keep your existing files safe."
    SetOverwrite off
    SetOutPath "$INSTDIR"
    File /r "Holdfast\*"
SectionEnd
