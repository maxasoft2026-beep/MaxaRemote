; MaxaRemote installer (Inno Setup 6 or 7). Built by build.ps1:
;   ISCC.exe /DAppVersion=0.1.0 /DDistDir=..\dist\MaxaRemote /O..\dist installer\MaxaRemote.iss
; Installs the window, the service and the screen helper into Program Files, registers the Windows service
; "MaxaRemote" (automatic start, restart after a crash) and makes shortcuts. An upgrade keeps the paired computers.
; Quiet update (from the service): MaxaRemote-Setup.exe /VERYSILENT /SUPPRESSMSGBOXES /UPDATE=1 – keeps all settings.
; Access from other computers stays OFF until it is switched on in the program on this computer.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef DistDir
  #define DistDir "..\dist\MaxaRemote"
#endif

[Setup]
AppId={{78925882-4DF8-45C7-85D0-5364617A867E}
AppName=MaxaRemote
AppVersion={#AppVersion}
AppVerName=MaxaRemote {#AppVersion}
AppPublisher=MaxaSoft
AppPublisherURL=https://maxasoft.app/windows/maxaremote/
AppSupportURL=https://maxasoft.app/windows/maxaremote/
AppCopyright=© 2026 MaxaSoft
VersionInfoVersion={#AppVersion}
VersionInfoCompany=MaxaSoft
#ifdef Sign
; build.ps1 -Sign: the installer and the uninstaller are signed with Certum Open Source (tools\sign.ps1).
SignTool=mrsign
SignedUninstaller=yes
#endif
DefaultDirName={autopf}\MaxaRemote
DefaultGroupName=MaxaRemote
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputBaseFilename=MaxaRemote-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=yes
LanguageDetectionMethod=uilanguage
; The logo of MaxaSoft, at the top right.
WizardSmallImageFile=maxasoft-logo-128.png
CloseApplications=yes
SetupIconFile=maxaremote.ico
UninstallDisplayIcon={app}\MaxaRemote.exe
UninstallDisplayName=MaxaRemote

[Languages]
; The language of Windows is chosen by itself; English when it is not one of these. The language chosen here becomes the program's language.
; ("_" because Inno Setup allows no "-" in these names.)
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "bg"; MessagesFile: "compiler:Languages\Bulgarian.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "it"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "pt"; MessagesFile: "compiler:Languages\Portuguese.isl"
Name: "pt_BR"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"
Name: "pl"; MessagesFile: "compiler:Languages\Polish.isl"
Name: "cs"; MessagesFile: "compiler:Languages\Czech.isl"
Name: "hu"; MessagesFile: "compiler:Languages\Hungarian.isl"
Name: "ro"; MessagesFile: "lang\ro.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "el"; MessagesFile: "lang\el.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "sv"; MessagesFile: "compiler:Languages\Swedish.isl"
Name: "ja"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "ko"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "zh_CN"; MessagesFile: "lang\zh-CN.isl"
Name: "id"; MessagesFile: "lang\id.isl"

[CustomMessages]
en.NeedDotNet=MaxaRemote needs the Microsoft .NET 10 Desktop Runtime (x64), which is not installed on this computer.%n%nOpen the Microsoft download page now? Install „.NET Desktop Runtime 10“ (x64) and then run this setup again.
bg.NeedDotNet=MaxaRemote има нужда от Microsoft .NET 10 Desktop Runtime (x64), който не е инсталиран на този компютър.%n%nДа отворя ли страницата на Microsoft за изтегляне? Инсталирайте „.NET Desktop Runtime 10“ (x64) и пуснете тази инсталация отново.
de.NeedDotNet=MaxaRemote benötigt die Microsoft .NET 10 Desktop Runtime (x64), die auf diesem Computer nicht installiert ist.%n%nJetzt die Download-Seite von Microsoft öffnen? Installieren Sie „.NET Desktop Runtime 10“ (x64) und starten Sie dieses Setup danach erneut.
fr.NeedDotNet=MaxaRemote a besoin du Microsoft .NET 10 Desktop Runtime (x64), qui n’est pas installé sur cet ordinateur.%n%nOuvrir maintenant la page de téléchargement de Microsoft ? Installez « .NET Desktop Runtime 10 » (x64), puis relancez cette installation.
es.NeedDotNet=MaxaRemote necesita Microsoft .NET 10 Desktop Runtime (x64), que no está instalado en este equipo.%n%n¿Abrir ahora la página de descarga de Microsoft? Instale «.NET Desktop Runtime 10» (x64) y vuelva a ejecutar esta instalación.
it.NeedDotNet=MaxaRemote richiede Microsoft .NET 10 Desktop Runtime (x64), che non è installato su questo computer.%n%nAprire ora la pagina di download di Microsoft? Installa «.NET Desktop Runtime 10» (x64) e poi esegui di nuovo questa installazione.
pt.NeedDotNet=O MaxaRemote precisa do Microsoft .NET 10 Desktop Runtime (x64), que não está instalado neste computador.%n%nAbrir agora a página de transferência da Microsoft? Instale o “.NET Desktop Runtime 10” (x64) e execute novamente esta instalação.
pt_BR.NeedDotNet=O MaxaRemote precisa do Microsoft .NET 10 Desktop Runtime (x64), que não está instalado neste computador.%n%nAbrir agora a página de download da Microsoft? Instale o “.NET Desktop Runtime 10” (x64) e execute esta instalação novamente.
nl.NeedDotNet=MaxaRemote heeft de Microsoft .NET 10 Desktop Runtime (x64) nodig, die niet op deze computer is geïnstalleerd.%n%nDe downloadpagina van Microsoft nu openen? Installeer “.NET Desktop Runtime 10” (x64) en start deze installatie daarna opnieuw.
pl.NeedDotNet=MaxaRemote wymaga Microsoft .NET 10 Desktop Runtime (x64), który nie jest zainstalowany na tym komputerze.%n%nOtworzyć teraz stronę pobierania Microsoft? Zainstaluj „.NET Desktop Runtime 10” (x64), a potem uruchom ten instalator ponownie.
cs.NeedDotNet=MaxaRemote potřebuje Microsoft .NET 10 Desktop Runtime (x64), který na tomto počítači není nainstalován.%n%nOtevřít nyní stránku společnosti Microsoft ke stažení? Nainstalujte „.NET Desktop Runtime 10“ (x64) a spusťte tuto instalaci znovu.
hu.NeedDotNet=A MaxaRemote működéséhez szükséges a Microsoft .NET 10 Desktop Runtime (x64), amely nincs telepítve ezen a számítógépen.%n%nMegnyitja most a Microsoft letöltési oldalát? Telepítse a „.NET Desktop Runtime 10” (x64) csomagot, majd futtassa újra ezt a telepítőt.
ro.NeedDotNet=MaxaRemote are nevoie de Microsoft .NET 10 Desktop Runtime (x64), care nu este instalat pe acest calculator.%n%nDeschideți acum pagina de descărcare Microsoft? Instalați „.NET Desktop Runtime 10” (x64), apoi rulați din nou acest program de instalare.
ru.NeedDotNet=Для MaxaRemote нужна среда Microsoft .NET 10 Desktop Runtime (x64), которая не установлена на этом компьютере.%n%nОткрыть сейчас страницу загрузки Microsoft? Установите «.NET Desktop Runtime 10» (x64), затем снова запустите эту установку.
el.NeedDotNet=Το MaxaRemote χρειάζεται το Microsoft .NET 10 Desktop Runtime (x64), το οποίο δεν είναι εγκατεστημένο σε αυτόν τον υπολογιστή.%n%nΝα ανοίξει τώρα η σελίδα λήψης της Microsoft; Εγκαταστήστε το «.NET Desktop Runtime 10» (x64) και εκτελέστε ξανά αυτή την εγκατάσταση.
tr.NeedDotNet=MaxaRemote için bu bilgisayarda kurulu olmayan Microsoft .NET 10 Desktop Runtime (x64) gerekir.%n%nMicrosoft indirme sayfası şimdi açılsın mı? “.NET Desktop Runtime 10” (x64) sürümünü kurun, ardından bu kurulumu yeniden çalıştırın.
sv.NeedDotNet=MaxaRemote behöver Microsoft .NET 10 Desktop Runtime (x64), som inte är installerat på den här datorn.%n%nVill du öppna Microsofts hämtningssida nu? Installera ”.NET Desktop Runtime 10” (x64) och kör sedan det här installationsprogrammet igen.
ja.NeedDotNet=MaxaRemote には Microsoft .NET 10 Desktop Runtime (x64) が必要ですが、このコンピューターにはインストールされていません。%n%nMicrosoft のダウンロードページを今すぐ開きますか？「.NET Desktop Runtime 10」(x64) をインストールしてから、このセットアップをもう一度実行してください。
ko.NeedDotNet=MaxaRemote에는 Microsoft .NET 10 Desktop Runtime(x64)이 필요하지만 이 컴퓨터에 설치되어 있지 않습니다.%n%n지금 Microsoft 다운로드 페이지를 열까요? “.NET Desktop Runtime 10”(x64)을 설치한 다음 이 설치 프로그램을 다시 실행하세요.
zh_CN.NeedDotNet=MaxaRemote 需要 Microsoft .NET 10 Desktop Runtime (x64)，但此计算机上尚未安装。%n%n现在打开 Microsoft 下载页面吗？请安装“.NET Desktop Runtime 10”(x64)，然后重新运行此安装程序。
id.NeedDotNet=MaxaRemote memerlukan Microsoft .NET 10 Desktop Runtime (x64), yang belum terinstal di komputer ini.%n%nBuka halaman unduhan Microsoft sekarang? Instal “.NET Desktop Runtime 10” (x64), lalu jalankan penginstal ini lagi.
en.ServiceFailed=The MaxaRemote service could not be registered or started (code %1). Other computers cannot connect to this one until it does (connecting from here to others still works).
bg.ServiceFailed=Услугата MaxaRemote не можа да се регистрира или пусне (код %1). Други компютри няма да могат да се свързват с този, докато това не се оправи (връзките оттук към другите работят).
de.ServiceFailed=Der Dienst MaxaRemote konnte nicht registriert oder gestartet werden (Code %1). Andere Computer können sich erst dann mit diesem verbinden (Verbindungen von hier zu anderen funktionieren).
fr.ServiceFailed=Le service MaxaRemote n’a pas pu être enregistré ou démarré (code %1). Les autres ordinateurs ne pourront pas se connecter à celui-ci tant que ce n’est pas réglé (les connexions d’ici vers les autres fonctionnent).
es.ServiceFailed=No se ha podido registrar o iniciar el servicio MaxaRemote (código %1). Otros equipos no podrán conectarse a este hasta que se resuelva (las conexiones desde aquí a otros funcionan).
it.ServiceFailed=Non è stato possibile registrare o avviare il servizio MaxaRemote (codice %1). Gli altri computer non potranno connettersi a questo finché non si risolve (le connessioni da qui verso gli altri funzionano).
pt.ServiceFailed=Não foi possível registar ou iniciar o serviço MaxaRemote (código %1). Até isso ser resolvido, os outros computadores não se podem ligar a este (as ligações daqui para outros funcionam).
pt_BR.ServiceFailed=Não foi possível registrar ou iniciar o serviço MaxaRemote (código %1). Até isso ser resolvido, outros computadores não podem se conectar a este (as conexões daqui para outros funcionam).
nl.ServiceFailed=De MaxaRemote-service kon niet worden geregistreerd of gestart (code %1). Andere computers kunnen pas met deze verbinden als dit is opgelost (verbindingen van hier naar andere werken wel).
pl.ServiceFailed=Nie udało się zarejestrować lub uruchomić usługi MaxaRemote (kod %1). Do czasu rozwiązania problemu inne komputery nie mogą łączyć się z tym (połączenia stąd do innych działają).
cs.ServiceFailed=Službu MaxaRemote se nepodařilo zaregistrovat nebo spustit (kód %1). Dokud se to nevyřeší, jiné počítače se k tomuto nemohou připojit (připojení odsud k jiným funguje).
hu.ServiceFailed=A MaxaRemote szolgáltatást nem sikerült regisztrálni vagy elindítani (kód: %1). Amíg ez nem oldódik meg, más számítógépek nem tudnak ehhez csatlakozni (innen másokhoz igen).
ro.ServiceFailed=Serviciul MaxaRemote nu a putut fi înregistrat sau pornit (cod %1). Până la rezolvare, alte calculatoare nu se pot conecta la acesta (conexiunile de aici către altele funcționează).
ru.ServiceFailed=Не удалось зарегистрировать или запустить службу MaxaRemote (код %1). Пока это не исправлено, другие компьютеры не могут подключаться к этому (подключения отсюда к другим работают).
el.ServiceFailed=Δεν ήταν δυνατή η καταχώριση ή η εκκίνηση της υπηρεσίας MaxaRemote (κωδικός %1). Μέχρι να λυθεί αυτό, άλλοι υπολογιστές δεν μπορούν να συνδεθούν σε αυτόν (οι συνδέσεις από εδώ προς άλλους λειτουργούν).
tr.ServiceFailed=MaxaRemote hizmeti kaydedilemedi veya başlatılamadı (kod %1). Bu düzelene kadar diğer bilgisayarlar bu bilgisayara bağlanamaz (buradan diğerlerine bağlantılar çalışır).
sv.ServiceFailed=Tjänsten MaxaRemote kunde inte registreras eller startas (kod %1). Tills det är löst kan andra datorer inte ansluta till den här (anslutningar härifrån till andra fungerar).
ja.ServiceFailed=MaxaRemote サービスを登録または開始できませんでした (コード %1)。解決するまで、ほかのコンピューターはこのコンピューターに接続できません (ここからほかへの接続はできます)。
ko.ServiceFailed=MaxaRemote 서비스를 등록하거나 시작할 수 없습니다(코드 %1). 해결될 때까지 다른 컴퓨터가 이 컴퓨터에 연결할 수 없습니다(여기에서 다른 컴퓨터로의 연결은 작동합니다).
zh_CN.ServiceFailed=无法注册或启动 MaxaRemote 服务（代码 %1）。在解决之前，其他计算机无法连接到此计算机（从这里连接到其他计算机仍然可用）。
id.ServiceFailed=Layanan MaxaRemote tidak dapat didaftarkan atau dimulai (kode %1). Sampai masalah ini teratasi, komputer lain tidak dapat terhubung ke komputer ini (koneksi dari sini ke komputer lain tetap berfungsi).
en.StartApp=Open MaxaRemote
bg.StartApp=Отвори MaxaRemote
de.StartApp=MaxaRemote öffnen
fr.StartApp=Ouvrir MaxaRemote
es.StartApp=Abrir MaxaRemote
it.StartApp=Apri MaxaRemote
pt.StartApp=Abrir o MaxaRemote
pt_BR.StartApp=Abrir o MaxaRemote
nl.StartApp=MaxaRemote openen
pl.StartApp=Otwórz MaxaRemote
cs.StartApp=Otevřít MaxaRemote
hu.StartApp=MaxaRemote megnyitása
ro.StartApp=Deschide MaxaRemote
ru.StartApp=Открыть MaxaRemote
el.StartApp=Άνοιγμα του MaxaRemote
tr.StartApp=MaxaRemote’u aç
sv.StartApp=Öppna MaxaRemote
ja.StartApp=MaxaRemote を開く
ko.StartApp=MaxaRemote 열기
zh_CN.StartApp=打开 MaxaRemote
id.StartApp=Buka MaxaRemote
en.RemoveData=Remove the settings of MaxaRemote as well?%n%nThis deletes the certificate of this computer, the paired computers, the access setting and your list of computers. Choose „No“ to keep them for a later reinstall (then nothing has to be paired again).
bg.RemoveData=Да махна ли и настройките на MaxaRemote?%n%nТова изтрива сертификата на този компютър, сдвоените компютри, настройката за достъп и вашия списък с компютри. Изберете „Не“, за да ги запазите за следващо инсталиране (тогава нищо не трябва да се сдвоява отново).
de.RemoveData=Auch die Einstellungen von MaxaRemote entfernen?%n%nDadurch werden das Zertifikat dieses Computers, die gekoppelten Computer, die Zugriffseinstellung und Ihre Computerliste gelöscht. Wählen Sie „Nein“, um sie für eine spätere Neuinstallation zu behalten (dann muss nichts neu gekoppelt werden).
fr.RemoveData=Supprimer aussi les réglages de MaxaRemote ?%n%nCela efface le certificat de cet ordinateur, les ordinateurs associés, le réglage d’accès et votre liste d’ordinateurs. Choisissez « Non » pour les conserver en vue d’une réinstallation (rien ne sera alors à réassocier).
es.RemoveData=¿Quitar también la configuración de MaxaRemote?%n%nEsto borra el certificado de este equipo, los equipos emparejados, la configuración de acceso y su lista de equipos. Elija «No» para conservarlos para una reinstalación posterior (así no habrá que volver a emparejar nada).
it.RemoveData=Rimuovere anche le impostazioni di MaxaRemote?%n%nQuesto elimina il certificato di questo computer, i computer associati, l’impostazione di accesso e il tuo elenco di computer. Scegli «No» per conservarli per una reinstallazione futura (così non bisognerà associare di nuovo nulla).
pt.RemoveData=Remover também as definições do MaxaRemote?%n%nIsto elimina o certificado deste computador, os computadores emparelhados, a definição de acesso e a sua lista de computadores. Escolha “Não” para as manter para uma reinstalação posterior (assim não será preciso emparelhar nada de novo).
pt_BR.RemoveData=Remover também as configurações do MaxaRemote?%n%nIsso exclui o certificado deste computador, os computadores pareados, a configuração de acesso e a sua lista de computadores. Escolha “Não” para mantê-las para uma reinstalação posterior (assim nada precisará ser pareado de novo).
nl.RemoveData=Ook de instellingen van MaxaRemote verwijderen?%n%nHiermee worden het certificaat van deze computer, de gekoppelde computers, de toegangsinstelling en uw lijst met computers verwijderd. Kies “Nee” om ze te bewaren voor een latere installatie (dan hoeft niets opnieuw te worden gekoppeld).
pl.RemoveData=Usunąć także ustawienia MaxaRemote?%n%nSpowoduje to usunięcie certyfikatu tego komputera, sparowanych komputerów, ustawienia dostępu i listy komputerów. Wybierz „Nie”, aby zachować je na potrzeby późniejszej instalacji (wtedy niczego nie trzeba będzie parować ponownie).
cs.RemoveData=Odebrat i nastavení programu MaxaRemote?%n%nTím se smaže certifikát tohoto počítače, spárované počítače, nastavení přístupu a váš seznam počítačů. Volbou „Ne“ je zachováte pro pozdější instalaci (potom nebude nutné nic znovu párovat).
hu.RemoveData=Eltávolítja a MaxaRemote beállításait is?%n%nEz törli a számítógép tanúsítványát, a párosított számítógépeket, a hozzáférési beállítást és a számítógépek listáját. Válassza a „Nem” lehetőséget, ha meg szeretné tartani őket egy későbbi telepítéshez (így semmit sem kell újra párosítani).
ro.RemoveData=Eliminați și setările MaxaRemote?%n%nAceasta șterge certificatul acestui calculator, calculatoarele asociate, setarea de acces și lista dumneavoastră de calculatoare. Alegeți „Nu” pentru a le păstra pentru o reinstalare ulterioară (atunci nu mai trebuie asociat nimic din nou).
ru.RemoveData=Удалить также настройки MaxaRemote?%n%nБудут удалены сертификат этого компьютера, сопряжённые компьютеры, настройка доступа и ваш список компьютеров. Выберите «Нет», чтобы сохранить их для последующей установки (тогда ничего не придётся сопрягать заново).
el.RemoveData=Να καταργηθούν και οι ρυθμίσεις του MaxaRemote;%n%nΑυτό διαγράφει το πιστοποιητικό αυτού του υπολογιστή, τους συζευγμένους υπολογιστές, τη ρύθμιση πρόσβασης και τη λίστα των υπολογιστών σας. Επιλέξτε «Όχι» για να τα κρατήσετε για μελλοντική εγκατάσταση (τότε δεν θα χρειαστεί νέα σύζευξη).
tr.RemoveData=MaxaRemote ayarları da kaldırılsın mı?%n%nBu işlem bu bilgisayarın sertifikasını, eşleştirilmiş bilgisayarları, erişim ayarını ve bilgisayar listenizi siler. Daha sonra yeniden kurmak üzere saklamak için “Hayır”ı seçin (böylece hiçbir şeyi yeniden eşleştirmeniz gerekmez).
sv.RemoveData=Vill du även ta bort inställningarna för MaxaRemote?%n%nDetta tar bort den här datorns certifikat, de parkopplade datorerna, åtkomstinställningen och din lista med datorer. Välj ”Nej” för att behålla dem till en senare installation (då behöver inget parkopplas igen).
ja.RemoveData=MaxaRemote の設定も削除しますか？%n%nこのコンピューターの証明書、ペアリング済みのコンピューター、アクセスの設定、コンピューターの一覧が削除されます。後で再インストールするために残す場合は「いいえ」を選んでください (再度のペアリングは不要です)。
ko.RemoveData=MaxaRemote의 설정도 제거할까요?%n%n이 컴퓨터의 인증서, 등록된 컴퓨터, 액세스 설정, 컴퓨터 목록이 삭제됩니다. 나중에 다시 설치할 때를 위해 유지하려면 “아니요”를 선택하세요(그러면 다시 등록할 필요가 없습니다).
zh_CN.RemoveData=是否同时移除 MaxaRemote 的设置？%n%n这会删除此计算机的证书、已配对的计算机、访问设置和您的计算机列表。选择“否”可保留它们，以便以后重新安装（这样无需重新配对）。
id.RemoveData=Hapus juga pengaturan MaxaRemote?%n%nIni menghapus sertifikat komputer ini, komputer yang dipasangkan, pengaturan akses, dan daftar komputer Anda. Pilih “Tidak” untuk menyimpannya bagi instalasi berikutnya (sehingga tidak ada yang perlu dipasangkan lagi).

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[InstallDelete]
; Only the copy of the setup of this version stays (the way back of the next update).
Type: files; Name: "{commonappdata}\MaxaRemote\update\installed\MaxaRemote-Setup-*"

[Files]
Source: "{#DistDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
; A copy of this setup: the way back if a later update does not start (automatic rollback).
Source: "{srcexe}"; DestDir: "{commonappdata}\MaxaRemote\update\installed"; DestName: "MaxaRemote-Setup-{#AppVersion}.exe"; Flags: external ignoreversion

[Icons]
Name: "{autoprograms}\MaxaRemote"; Filename: "{app}\MaxaRemote.exe"
Name: "{autodesktop}\MaxaRemote"; Filename: "{app}\MaxaRemote.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\MaxaRemote.exe"; Description: "{cm:StartApp}"; Flags: postinstall nowait skipifsilent shellexec

[UninstallDelete]
; The copies of the setup are ours; the settings stay unless the user agrees (see CurUninstallStepChanged).
Type: filesandordirs; Name: "{commonappdata}\MaxaRemote\update"
Type: files; Name: "{commonappdata}\MaxaRemote\update.log"
Type: files; Name: "{commonappdata}\MaxaRemote\health-*.ok"

[Code]
const
  ServiceName = 'MaxaRemote';

function HasDesktopRuntime10: Boolean;
var
  FindRec: TFindRec;
begin
  Result := False;
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), FindRec) then
  try
    repeat
      if FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0 then Result := True;
    until Result or not FindNext(FindRec);
  finally
    FindClose(FindRec);
  end;
end;

function InitializeSetup: Boolean;
var
  Code: Integer;
begin
  Result := HasDesktopRuntime10;
  if not Result then
    if SuppressibleMsgBox(CustomMessage('NeedDotNet'), mbConfirmation, MB_YESNO, IDNO) = IDYES then
      ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/10.0', '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

function Sc(const Params: String): Integer;
begin
  if not Exec(ExpandConstant('{sys}\sc.exe'), Params, '', SW_HIDE, ewWaitUntilTerminated, Result) then
    Result := -1;
end;

// How many processes run from our folder (never a program with the same name from another place);
// Force ends them.
function Running(const Name: String; const Force: Boolean): Integer;
var
  Wmi, List, P: Variant;
  I: Integer;
begin
  Result := 0;
  try
    Wmi := CreateOleObject('WbemScripting.SWbemLocator');
    Wmi := Wmi.ConnectServer('.', 'root\cimv2');
    List := Wmi.ExecQuery('SELECT * FROM Win32_Process WHERE Name = ''' + Name + '''');
    for I := 0 to List.Count - 1 do
    begin
      P := List.ItemIndex(I);
      if not VarIsNull(P.ExecutablePath) then
        if CompareText(P.ExecutablePath, ExpandConstant('{app}\') + Name) = 0 then
        begin
          Result := Result + 1;
          if Force then P.Terminate();
        end;
    end;
  except
    Log('Running ' + Name + ': ' + GetExceptionMessage);
  end;
end;

// Waits up to Seconds; what still runs is ended.
procedure WaitOrEnd(const Name: String; const Seconds: Integer);
var
  I: Integer;
begin
  for I := 1 to Seconds * 2 do
  begin
    if Running(Name, False) = 0 then Exit;
    Sleep(500);
  end;
  if Running(Name, True) > 0 then Log(Name + ' ended by force');
  for I := 1 to 10 do
  begin
    if Running(Name, False) = 0 then Exit;
    Sleep(300);
  end;
end;

// The service first (it starts the screen helper), then the window: it is asked to close, by force only if it stays.
procedure CloseProgram;
var
  Code: Integer;
begin
  WaitOrEnd('MaxaRemote.Service.exe', 15);
  WaitOrEnd('MaxaRemote.Screen.exe', 2);
  if Running('MaxaRemote.exe', False) > 0 then
  begin
    Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM MaxaRemote.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
    WaitOrEnd('MaxaRemote.exe', 4);
  end;
end;

var
  ServiceStoppedBySetup: Boolean;

// Before files are copied: stop the service (an upgrade must replace its files)
// and a screen helper of a session that is still open (it would keep its file locked).
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if Sc('stop ' + ServiceName) = 0 then ServiceStoppedBySetup := True;
  // A MaxaRemote window open in another session (e.g. on the screen while setup runs over SSH or from
  // another user) keeps MaxaRemote.Core.dll locked, and Restart Manager cannot close it across sessions:
  // the upgrade would roll back. The window keeps nothing unsaved, so it is closed here.
  CloseProgram;
end;

// Whatever happened (failure, rollback, cancel): a service this setup stopped is started again.
procedure DeinitializeSetup;
var
  Code: Integer;
begin
  if ServiceStoppedBySetup then
  begin
    Code := Sc('start ' + ServiceName);
    Log('Service start after setup: ' + IntToStr(Code));
  end;
end;

// The program starts in the language chosen in the setup. Only on a first install:
// an existing settings.json (an upgrade) is never touched.
procedure WriteFirstSettings;
var
  Dir, FileName, Language: String;
begin
  Dir := ExpandConstant('{commonappdata}\MaxaRemote');
  FileName := Dir + '\settings.json';
  if FileExists(FileName) then Exit;
  ForceDirectories(Dir);
  Language := ActiveLanguage;
  StringChangeEx(Language, '_', '-', True);
  SaveStringToFile(FileName, '{ "Language": "' + Language + '" }', False);
end;

procedure RegisterService;
var
  BinPath: String;
  Code: Integer;
begin
  // The path is quoted inside the value, so a path with spaces cannot be misread.
  BinPath := 'binPath= "\"' + ExpandConstant('{app}') + '\MaxaRemote.Service.exe\""';
  Code := Sc('create ' + ServiceName + ' ' + BinPath + ' start= auto DisplayName= "MaxaRemote"');
  if Code = 1073 then // already exists (upgrade or test install): point it here
    Code := Sc('config ' + ServiceName + ' ' + BinPath + ' start= auto DisplayName= "MaxaRemote"');
  Sc('description ' + ServiceName + ' "MaxaSoft remote desktop: lets paired computers see and use this screen (off until switched on)."');
  Sc('failure ' + ServiceName + ' reset= 86400 actions= restart/60000/restart/60000/restart/300000');
  if Code = 0 then Code := Sc('start ' + ServiceName);
  if (Code <> 0) and (Code <> 1056) then // 1056 = already running
    SuppressibleMsgBox(FmtMessage(CustomMessage('ServiceFailed'), [IntToStr(Code)]), mbError, MB_OK, IDOK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    WriteFirstSettings;
    RegisterService;
  end;
end;

// After the program is removed: ask whether its settings go too (decision of 12.12.2026).
// "No" is the default, and a silent uninstall (/SILENT, /VERYSILENT) always keeps them.
// {localappdata} is the user who runs the uninstaller (the window's certificate and list).
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    Sc('stop ' + ServiceName);
    CloseProgram;
    Sc('delete ' + ServiceName);
    Exec(ExpandConstant('{sys}\netsh.exe'), 'advfirewall firewall delete rule name="MaxaRemote"', '', SW_HIDE, ewWaitUntilTerminated, Code);
  end;
  if (CurUninstallStep = usPostUninstall) and not UninstallSilent then
    if MsgBox(CustomMessage('RemoveData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    begin
      DelTree(ExpandConstant('{commonappdata}\MaxaRemote'), True, True, True);
      DelTree(ExpandConstant('{localappdata}\MaxaRemote'), True, True, True);
      Log('Settings removed at the user''s request');
    end;
end;
