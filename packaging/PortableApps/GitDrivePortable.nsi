Unicode true
!include "FileFunc.nsh"
Name "GitDrive Portable"
OutFile "..\..\GitDrivePortable.exe"
Icon "..\..\App\AppInfo\appicon.ico"
RequestExecutionLevel user
SilentInstall silent
AutoCloseWindow true
VIProductVersion "@VERSION@.0"
VIAddVersionKey "ProductName" "GitDrive Portable"
VIAddVersionKey "FileDescription" "GitDrive Portable launcher"
VIAddVersionKey "LegalCopyright" "GitDrive contributors, GPL-3.0"
VIAddVersionKey "FileVersion" "@VERSION@"
Section
  SetOutPath "$EXEDIR\App\GitDrive"
  ${GetParameters} $0
  ClearErrors
  ExecWait '"$EXEDIR\App\GitDrive\GitDrive.Desktop.exe" $0' $1
  IfErrors failed
  SetErrorLevel $1
  Quit
  failed:
  SetErrorLevel 1
  MessageBox MB_ICONSTOP "GitDrive could not start. Reinstall the complete GitDrive Portable package."
SectionEnd
