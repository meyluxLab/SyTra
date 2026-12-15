[Setup]
AppName=SyTra
AppVersion=1.0
AppPublisher=SyTra Personal
DefaultDirName={autopf}\SyTra
DefaultGroupName=SyTra
OutputDir=installer
OutputBaseFilename=SyTra-Setup-1.0
SetupIconFile=Assets\sytra.ico
UninstallDisplayIcon={app}\SyTra.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "startup"; Description: "Run SyTra automatically when Windows starts"; GroupDescription: "Startup:"

[Files]
Source: "publish-x64\SyTra.exe"; DestDir: "{app}"; Flags: ignoreversion; Check: Is64BitSelected
Source: "publish-x86\SyTra.exe"; DestDir: "{app}"; Flags: ignoreversion; Check: Is32BitSelected

[Icons]
Name: "{group}\SyTra"; Filename: "{app}\SyTra.exe"
Name: "{autodesktop}\SyTra"; Filename: "{app}\SyTra.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "SyTra"; ValueData: """{app}\SyTra.exe"""; Flags: uninsdeletevalue; Tasks: startup
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\image\shell\SyTra"; Flags: dontcreatekey uninsdeletekey

[Run]
Filename: "{app}\SyTra.exe"; Description: "Launch SyTra now"; Flags: nowait postinstall skipifsilent

[Code]
var
  ArchPage: TInputOptionWizardPage;

procedure InitializeWizard;
begin
  ArchPage := CreateInputOptionPage(
    wpSelectTasks,
    'Windows Architecture',
    'Choose the SyTra edition for your system.',
    'Your Windows architecture has been detected automatically:',
    True, False);

  ArchPage.Add('64-bit Windows (x64)');
  ArchPage.Add('32-bit Windows (x86)');

  if IsWin64 then
    ArchPage.SelectedValueIndex := 0
  else
  begin
    ArchPage.SelectedValueIndex := 1;
    // روی ویندوز ۳۲ بیتی گزینه ۶۴ بیتی غیرفعال می‌شود تا کاربر به اشتباه انتخاب نکند
    ArchPage.CheckListBox.ItemEnabled[0] := False;
  end;
end;

function Is64BitSelected: Boolean;
begin
  Result := ArchPage.SelectedValueIndex = 0;
end;

function Is32BitSelected: Boolean;
begin
  Result := ArchPage.SelectedValueIndex = 1;
end;