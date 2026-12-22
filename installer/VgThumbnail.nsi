Unicode true
ManifestDPIAware true
RequestExecutionLevel user
SetCompressor /SOLID zlib
!include "MUI2.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"
!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\VgThumbnail"
!define TITLE "VgThumbnail · JCD 立体缩略图"
Name "${TITLE}"
OutFile "..\dist\VgThumbnail-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\VgThumbnail"
InstallDirRegKey HKCU "${ARP}" "InstallLocation"
BrandingText "VgThumbnail  0.1.1    /    Windows x64"
VIProductVersion "0.1.1.0"
VIAddVersionKey "ProductName" "VgThumbnail"
VIAddVersionKey "ProductVersion" "0.1.1"
VIAddVersionKey "FileDescription" "VgThumbnail JCD 立体缩略图安装程序"
VIAddVersionKey "FileVersion" "0.1.1.0"
VIAddVersionKey "LegalCopyright" "VgThumbnail contributors"
!define MUI_ICON "..\target\app.ico"
!define MUI_UNICON "..\target\app.ico"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "..\target\header.bmp"
!define MUI_HEADERIMAGE_UNBITMAP "..\target\header.bmp"
!define MUI_PAGE_HEADER_TEXT "安装 JCD 立体缩略图"
!define MUI_PAGE_HEADER_SUBTEXT "在 Windows 资源管理器中直接预览首饰模型"
!define MUI_DIRECTORYPAGE_TEXT_TOP "将为当前用户启用 .jcd 立体缩略图，并在开始菜单添加管理工具。保留原来的双击打开方式。请选择独立安装目录，安装后请勿移动。"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "JCD 立体缩略图已安装"
!define MUI_FINISHPAGE_TEXT "打开存放 JCD 文件的文件夹，选择「查看」中的「大图标」或「超大图标」。$\r$\n$\r$\n首次生成时请稍候。若没有缩略图，请打开管理工具，点击「检测与修复」。"
!define MUI_FINISHPAGE_RUN "$INSTDIR\VgThumbnail.exe"
!define MUI_FINISHPAGE_RUN_TEXT "打开缩略图管理工具"
!define MUI_FINISHPAGE_RUN_NOTCHECKED
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

Function .onInit
    SetRegView 64
    SetShellVarContext current
    ${IfNot} ${RunningX64}
        MessageBox MB_OK|MB_ICONSTOP "此安装包需要 64 位 Windows。" /SD IDOK
        SetErrorLevel 2
        Abort
    ${EndIf}
    ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
    ${If} $0 < 394802
        MessageBox MB_OK|MB_ICONSTOP "请安装 .NET Framework 4.6.2 或更高版本。" /SD IDOK
        SetErrorLevel 2
        Abort
    ${EndIf}
FunctionEnd

Section "JCD"
    SetRegView 64
    SetShellVarContext current
    ReadRegStr $0 HKCU "${ARP}" "InstallLocation"
    StrCmp $0 "" fresh
    StrCmp $0 "$INSTDIR" stage
    MessageBox MB_OK|MB_ICONSTOP "请使用原安装目录，或先卸载已安装的版本。" /SD IDOK
    SetErrorLevel 3
    Abort
fresh:
    IfFileExists "$INSTDIR\VgThumbnail.exe" occupied
    IfFileExists "$INSTDIR\VgThumbnail-LICENSE.txt" occupied
    IfFileExists "$INSTDIR\VgThumbnail-notices.txt" occupied
    IfFileExists "$INSTDIR\Uninstall.exe" occupied stage
occupied:
    MessageBox MB_OK|MB_ICONSTOP "此目录已包含同名文件，请改用独立的空目录。" /SD IDOK
    SetErrorLevel 3
    Abort
stage:
    SetOutPath "$INSTDIR"
    IfFileExists "$INSTDIR\VgThumbnail.previous" occupied
    IfFileExists "$INSTDIR\VgThumbnail.exe" 0 copy
    ClearErrors
    Rename "$INSTDIR\VgThumbnail.exe" "$INSTDIR\VgThumbnail.previous"
    IfErrors locked
copy:
    ClearErrors
    File "..\target\VgThumbnail.exe"
    IfErrors failed
    File /oname=VgThumbnail-LICENSE.txt "..\LICENSE"
    IfErrors failed
    File /oname=VgThumbnail-notices.txt "..\THIRD-PARTY-NOTICES.txt"
    IfErrors failed
    WriteUninstaller "$INSTDIR\Uninstall.exe"
    IfErrors failed
    DetailPrint "正在注册当前用户的 JCD 缩略图…"
    ExecWait '"$INSTDIR\VgThumbnail.exe" --install' $1
    IfErrors failed
    StrCmp $1 0 registered failed
failed:
    Delete "$INSTDIR\VgThumbnail.exe"
    IfFileExists "$INSTDIR\VgThumbnail.previous" rollback
    Delete "$INSTDIR\Uninstall.exe"
    Delete "$INSTDIR\VgThumbnail-LICENSE.txt"
    Delete "$INSTDIR\VgThumbnail-notices.txt"
    Goto stop
rollback:
    Rename "$INSTDIR\VgThumbnail.previous" "$INSTDIR\VgThumbnail.exe"
stop:
    MessageBox MB_OK|MB_ICONSTOP "安装失败。请检查目录写入权限和当前用户的 .jcd 缩略图关联。" /SD IDOK
    SetErrorLevel 4
    Abort
locked:
    MessageBox MB_OK|MB_ICONSTOP "请关闭 VgThumbnail 管理窗口后重新安装。" /SD IDOK
    SetErrorLevel 5
    Abort
registered:
    Delete "$INSTDIR\VgThumbnail.previous"
    DetailPrint "正在使用示例模型检测 Windows 缩略图…"
    ClearErrors
    ExecWait '"$INSTDIR\VgThumbnail.exe" --diagnose' $2
    IfErrors checkfailed
    StrCmp $2 0 checkdone
checkfailed:
    DetailPrint "安装已完成，缩略图检测未通过。请打开管理工具的“检测与修复”。"
    MessageBox MB_OK|MB_ICONEXCLAMATION "安装已完成，但当前账户的缩略图检测未通过。请在管理工具中点击“检测与修复”。" /SD IDOK
checkdone:
    CreateShortcut "$SMPROGRAMS\VgThumbnail.lnk" "$INSTDIR\VgThumbnail.exe"
    WriteRegStr HKCU "${ARP}" "DisplayName" "${TITLE}"
    WriteRegStr HKCU "${ARP}" "DisplayIcon" "$INSTDIR\VgThumbnail.exe,0"
    WriteRegStr HKCU "${ARP}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${ARP}" "Publisher" "VgThumbnail"
    WriteRegStr HKCU "${ARP}" "DisplayVersion" "0.1.1"
    WriteRegStr HKCU "${ARP}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegStr HKCU "${ARP}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
    WriteRegDWORD HKCU "${ARP}" "NoModify" 1
    WriteRegDWORD HKCU "${ARP}" "NoRepair" 1
SectionEnd

Section "Uninstall"
    SetRegView 64
    SetShellVarContext current
    ReadRegStr $0 HKCU "${ARP}" "InstallLocation"
    StrCmp "$INSTDIR" "$0" 0 unfailed
    ClearErrors
    ExecWait '"$INSTDIR\VgThumbnail.exe" --uninstall' $1
    IfErrors unfailed
    StrCmp $1 0 0 unfailed
    ClearErrors
    Delete "$INSTDIR\VgThumbnail.exe"
    IfErrors unfailed
    Delete "$INSTDIR\VgThumbnail-LICENSE.txt"
    Delete "$INSTDIR\VgThumbnail-notices.txt"
    Delete "$SMPROGRAMS\VgThumbnail.lnk"
    DeleteRegKey HKCU "${ARP}"
    Delete "$INSTDIR\Uninstall.exe"
    RMDir "$INSTDIR\runtime"
    RMDir "$INSTDIR"
    Goto done
unfailed:
    MessageBox MB_OK|MB_ICONSTOP "卸载未完成，请关闭管理窗口并确认安装目录完整。" /SD IDOK
    SetErrorLevel 6
    Abort
done:
SectionEnd
