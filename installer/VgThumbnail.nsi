Unicode true
ManifestDPIAware true
RequestExecutionLevel admin
SetCompressor /SOLID zlib
!include "MUI2.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"
!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\VgThumbnailMachine"
!define TITLE "VgThumbnail · JCD 立体缩略图 (x64 系统版)"
Name "${TITLE}"
OutFile "..\dist\VgThumbnail-Setup.exe"
InstallDir "$PROGRAMFILES64\VgThumbnail"
BrandingText "VgThumbnail  1.4.0    /    Windows x64"
VIProductVersion "1.4.0.0"
VIAddVersionKey "ProductName" "VgThumbnail"
VIAddVersionKey "ProductVersion" "1.4.0"
VIAddVersionKey "FileDescription" "VgThumbnail JCD 立体缩略图安装程序"
VIAddVersionKey "FileVersion" "1.4.0.0"
VIAddVersionKey "LegalCopyright" "VgThumbnail contributors"
!define MUI_ICON "..\target\app.ico"
!define MUI_UNICON "..\target\app.ico"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "..\target\header.bmp"
!define MUI_HEADERIMAGE_UNBITMAP "..\target\header.bmp"
!define MUI_WELCOMEPAGE_TITLE "安装 JCD 立体缩略图"
!define MUI_WELCOMEPAGE_TEXT "将为此电脑的所有用户安装 VgThumbnail。需要管理员权限。$\r$\n$\r$\n程序将安装到 $PROGRAMFILES64\VgThumbnail，保留原来的 JCD 双击打开方式。$\r$\n$\r$\n安装完成后会扫描本机固定磁盘，按新版算法重新生成当前账户已有的 JCD 缩略图。不修改原文件。"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "JCD 立体缩略图已安装"
!define MUI_FINISHPAGE_TEXT "在资源管理器中选择「大图标」或「超大图标」并按 F5。$\r$\n$\r$\n如果仍无图，请在日常使用的账户中打开「开始 → VgThumbnail (x64) → 检测与修复」。如有旧版注册，请按提示清理。"
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

Function .onInit
    SetRegView 64
    SetShellVarContext all
    UserInfo::GetAccountType
    Pop $0
    StrCmp $0 "Admin" adminok
    MessageBox MB_OK|MB_ICONSTOP "安装需要管理员权限，请使用管理员凭据。" /SD IDOK
    SetErrorLevel 5
    Abort
adminok:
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
    SetShellVarContext all
    ; Never take the executable location from /D, user preferences or a registry value.
    StrCpy $INSTDIR "$PROGRAMFILES64\VgThumbnail"
    System::Call 'kernel32::GetFileAttributesW(w "$INSTDIR")i.r3'
    IntCmp $3 -1 pathok
    IntOp $3 $3 & 0x400
    IntCmp $3 0 pathok occupied occupied
pathok:
    ReadRegStr $0 HKLM "${ARP}" "InstallLocation"
    StrCmp $0 "" fresh
    StrCmp $0 "$INSTDIR" stage
    MessageBox MB_OK|MB_ICONSTOP "系统安装目录不匹配，请先卸载已安装的系统版。" /SD IDOK
    SetErrorLevel 3
    Abort
fresh:
    IfFileExists "$INSTDIR\VgThumbnail.exe" occupied
    IfFileExists "$INSTDIR\VgThumbnail-LICENSE.txt" occupied
    IfFileExists "$INSTDIR\VgThumbnail-notices.txt" occupied
    IfFileExists "$INSTDIR\Uninstall.exe" occupied stage
occupied:
    MessageBox MB_OK|MB_ICONSTOP "系统安装目录包含同名文件或链接。已保留原有文件，请检查安装目录。" /SD IDOK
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
    DetailPrint "正在为所有用户注册 JCD 缩略图…"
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
    MessageBox MB_OK|MB_ICONSTOP "安装失败。请检查管理员权限、安装目录和系统的 .jcd 缩略图关联。" /SD IDOK
    SetErrorLevel 4
    Abort
locked:
    MessageBox MB_OK|MB_ICONSTOP "请关闭 VgThumbnail 管理窗口后重新安装。" /SD IDOK
    SetErrorLevel 5
    Abort
registered:
    Delete "$INSTDIR\VgThumbnail.previous"
    ; Shell activation belongs to the interactive user's context, never the admin installer.
    CreateShortcut "$SMPROGRAMS\VgThumbnail (x64).lnk" "$INSTDIR\VgThumbnail.exe"
    WriteRegStr HKLM "${ARP}" "DisplayName" "${TITLE}"
    WriteRegStr HKLM "${ARP}" "DisplayIcon" "$INSTDIR\VgThumbnail.exe,0"
    WriteRegStr HKLM "${ARP}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKLM "${ARP}" "Publisher" "VgThumbnail"
    WriteRegStr HKLM "${ARP}" "DisplayVersion" "1.4.0"
    WriteRegStr HKLM "${ARP}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegStr HKLM "${ARP}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
    WriteRegDWORD HKLM "${ARP}" "NoModify" 1
    WriteRegDWORD HKLM "${ARP}" "NoRepair" 1
    DetailPrint "正在安排重新生成已有的 JCD 缩略图…"
    IfSilent refreshQuiet
    ExecWait '"$INSTDIR\VgThumbnail.exe" --post-install' $2
    Goto refreshResult
refreshQuiet:
    ExecWait '"$INSTDIR\VgThumbnail.exe" --post-install-quiet' $2
refreshResult:
    StrCmp $2 0 doneInstalling
    MessageBox MB_OK|MB_ICONINFORMATION "安装完成。请在日常使用的账户中打开 VgThumbnail (x64) 以重建已有的 JCD 缩略图。" /SD IDOK
doneInstalling:
SectionEnd

Section "Uninstall"
    SetRegView 64
    SetShellVarContext all
    ReadRegStr $0 HKLM "${ARP}" "InstallLocation"
    StrCmp "$INSTDIR" "$PROGRAMFILES64\VgThumbnail" 0 unfailed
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
    Delete "$SMPROGRAMS\VgThumbnail (x64).lnk"
    DeleteRegKey HKLM "${ARP}"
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
