; 아나 Windows 설치 파일 (Inno Setup 6) — 파일 하나로 설치 · 바로가기 '아나' · 우클릭 메뉴 · 실행
; CI: ISCC /DAppVersion=1.0.2 /DSourceDir=<publish 폴더> windows\installer\Ahna.iss
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\..\out\app"
#endif
; 서명된 앱 신분 패키지(identity\Ahna.msix)가 들어 있으면 공유 창 등록 단계를 보입니다.
#if FileExists(SourceDir + "\identity\Ahna.msix")
  #define IdentityPackage "True"
#else
  #define IdentityPackage "False"
#endif

[Setup]
AppId={{9C4D7E12-6A35-4B8F-B1E0-3F7A2C5D8E42}
AppName=아나
AppVerName=아나 {#AppVersion}
AppVersion={#AppVersion}
AppPublisher=Ahna
DefaultDirName={localappdata}\Programs\AhnaOpen
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputBaseFilename=Ahna-Setup
SetupIconFile=..\app.ico
UninstallDisplayIcon={app}\Ahna.exe
UninstallDisplayName=아나
Compression=lzma2/max
SolidCompression=yes
CloseApplications=force
RestartApplications=no
WizardStyle=modern

[Languages]
#if FileExists(CompilerPath + "Languages\Korean.isl")
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"
#else
Name: "english"; MessagesFile: "compiler:Default.isl"
#endif

[Tasks]
; 서명된 앱 신분 패키지가 있을 때만(정식 배포) 보입니다.
Name: "sharetarget"; Description: "Windows 공유 창에 아나 넣기 (다음에 뜨는 Windows 확인 창에서 [예]를 눌러 주세요)"; Check: HasIdentityPackage

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{userdesktop}\아나"; Filename: "{app}\Ahna.exe"; Parameters: "--open"; WorkingDir: "{app}"
Name: "{userprograms}\아나"; Filename: "{app}\Ahna.exe"; Parameters: "--open"; WorkingDir: "{app}"

[Registry]
; 앱이 만드는 항목 — 제거할 때 함께 지웁니다(설치 때 새로 만들지는 않음).
Root: HKCU; Subkey: "Software\Classes\*\shell\AhnaOpen"; Flags: uninsdeletekey dontcreatekey
Root: HKCU; Subkey: "Software\Classes\Directory\shell\AhnaOpen"; Flags: uninsdeletekey dontcreatekey
Root: HKCU; Subkey: "Software\Classes\CLSID\{{9C4D7E12-6A35-4B8F-B1E0-3F7A2C5D8E41}"; Flags: uninsdeletekey dontcreatekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "AhnaOpen"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\Ahna.exe"; Parameters: "--register-explorer"; Flags: runhidden waituntilterminated
; 공유 창: 아나 서명 인증서를 이 PC가 믿게(관리자 확인 한 번) → 앱 신분 등록(관리자 권한 필요 없음)
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command ""Import-Certificate -FilePath '{app}\identity\Ahna-Sign.cer' -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null"""; Verb: "runas"; Flags: shellexec runhidden waituntilterminated; Tasks: sharetarget; Check: NeedsTrust; StatusMsg: "Windows 공유 창에 아나를 넣는 중…"
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command ""Add-AppxPackage -Path '{app}\identity\Ahna.msix' -ExternalLocation '{app}' -ForceUpdateFromAnyVersion"""; Flags: runhidden waituntilterminated; Tasks: sharetarget
Filename: "{app}\Ahna.exe"; Parameters: "--open"; Description: "아나 실행"; Flags: nowait postinstall

[UninstallRun]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command ""Get-AppxPackage -Name AhnaOpen | Remove-AppxPackage"""; Flags: runhidden waituntilterminated; RunOnceId: "AhnaRemoveIdentity"

[Code]
// 앱 파일을 바꾸기 전에 예전 앱 신분 등록을 지웁니다. 등록이 남은 채로 Ahna.exe가 바뀌면
// Windows가 “복구가 필요한 앱”(코드 15612)으로 보고 실행을 막습니다. 설치가 끝나면 새로 등록합니다.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Exec('powershell.exe', '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command "Get-AppxPackage -Name AhnaOpen | Remove-AppxPackage"', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;

function HasIdentityPackage: Boolean;
begin
  Result := {#IdentityPackage};
end;

// 이미 아나 인증서를 믿는 PC면 관리자 확인 창을 다시 띄우지 않습니다.
function NeedsTrust: Boolean;
var
  Code: Integer;
  Cer: String;
begin
  Result := True;
  Cer := ExpandConstant('{app}\identity\Ahna-Sign.cer');
  if Exec('powershell.exe', '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command "$c = New-Object Security.Cryptography.X509Certificates.X509Certificate2(''' + Cer + '''); if (Test-Path (''Cert:\LocalMachine\TrustedPeople\'' + $c.Thumbprint)) { exit 0 } else { exit 1 }"', '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Result := Code <> 0;
end;

[InstallDelete]
; 예전 압축 파일 설치가 만든 영어 이름 바로가기
Type: files; Name: "{userdesktop}\Ahna.lnk"
Type: files; Name: "{userprograms}\Ahna.lnk"
