# MaxaRemote

**English** · [Български](#български)

Free, open-source remote desktop for Windows. See and use the screen of another of your computers in a window, with your own mouse and keyboard – in the office or over a VPN. Only between computers you have paired, over an encrypted connection, with no server in between and no account.

- **Download, help and checksums:** https://maxasoft.app/en/windows/maxaremote/
- **License:** MIT · **Publisher:** MaxaSoft · signed with a Certum Open Source Code Signing certificate

## Features

- **Live screen** – only the parts of the screen that changed are sent (JPEG tiles), so it stays quick on slower links.
- **Mouse and keyboard**, with a **Ctrl+Alt+Del** button. Works on the lock screen, the sign-in screen and UAC prompts.
- **Shared clipboard** for text, both ways.
- **Files both ways** – “Send files…” or drag and drop to the other Desktop; “Get files…” to your Downloads.
- **Several monitors** – choose which monitor of the other computer you see, or all of them; **full screen** with Ctrl+Alt+Enter.
- **Wake up** a computer that is off (Wake-on-LAN, in the local network).
- **Connection log** – who connected and when, and every wrong pairing code.
- **Quiet automatic updates** – checked at start and every 15 minutes, installed while not in use; only a file signed by MaxaSoft, with automatic return to the previous version if the new one does not start. A clear message when the two computers have versions that do not work together, with **Update now**.
- **Always visible** – while someone is connected, a red bar at the top of the other screen says who, with a **Disconnect** button.
- English, Bulgarian, German, French, Spanish and Italian; the language chosen in the installer becomes the program's language.

## Security

- **Off by default.** After installing nobody can connect; access is switched on only at the computer itself.
- **Pairing with a one-time code of 6 digits** (valid 3 days, closed after 5 wrong tries) and **J-PAKE** (RFC 8236, BouncyCastle), a password-authenticated key exchange made for short codes: the code never travels over the network, cannot be guessed offline from what does, and the exchange is bound to the TLS certificates of both sides. Then each side accepts only the other's certificate.
- **TLS 1.2/1.3** with a certificate on each side. No third-party server, no cloud, no telemetry.
- **Only your network** – connections only from private, VPN and link-local addresses (also in the Windows firewall rule “MaxaRemote”, port 47812).
- Settings in `C:\ProgramData\MaxaRemote` (administrators and SYSTEM only, secrets protected with DPAPI); the viewer's own certificate and list in `%LOCALAPPDATA%\MaxaRemote`.

## How to use

1. Install MaxaRemote on both computers.
2. On the computer you want to reach: **Access to this computer… → Show pairing code**.
3. On your computer: **Add computer…**, type its address and the code, **Pair**.
4. Double-click the computer in the list (or **Connect**).

The full guide is in the program (**Help**) and on the [website](https://maxasoft.app/en/windows/maxaremote/).

## How it is built

- `MaxaRemote.exe` (WPF) – the list of paired computers, “Connect”, “Add computer…”, “Access to this computer…”, Help.
- `MaxaRemote.Service.exe` – Windows service “MaxaRemote” (LocalSystem): pairing, TLS listener, Ctrl+Alt+Del, connection log, quiet updates (`https://maxasoft.app/versions.json`); starts the screen helper.
- `MaxaRemote.Screen.exe` – started by the service in the session on the screen: pictures, monitors, mouse, keys, clipboard, files, the red bar. It follows the input desktop, so it also works on the lock screen and UAC.
- `MaxaRemote.Core` – pairing, certificates and the protocol; tests in `tests\`.

Build: `powershell -ExecutionPolicy Bypass -File build.ps1 [-Sign]` – tests, `dist\MaxaRemote\` and `dist\MaxaRemote-Setup-<version>.exe` (.NET 10 SDK; Inno Setup 6 or 7). `-Sign` signs with the Certum certificate (needs SimplySign Desktop).
Trying the service without installing: `MaxaRemote.Service.exe --test-data C:\Temp\MRTest` (own data folder and pipe, only 127.0.0.1, no firewall change).

## Support

MaxaRemote is free. If it is useful to you, you can [buy me a coffee via PayPal](https://maxasoft.app/en/windows/maxaremote/#donate).

---

## Български

Безплатна програма с отворен код за отдалечен работен плот на Windows. Виждате и ползвате екрана на друг ваш компютър в прозорец, със своята мишка и клавиатура – в офиса или през VPN. Само между компютри, които сте сдвоили, по криптирана връзка, без сървър по средата и без регистрация.

- **Изтегляне, упътване и контролни суми:** https://maxasoft.app/windows/maxaremote/
- **Лиценз:** MIT · **Издател:** MaxaSoft · подписана със сертификат Certum Open Source Code Signing

## Възможности

- **Екран на живо** – изпраща се само променената част от екрана, затова и по по-бавна връзка картината е бърза.
- **Мишка и клавиатура**, с бутон **Ctrl+Alt+Del**. Работи и на заключения екран, на екрана за вход и при въпросите на UAC.
- **Общ буфер** за текст – в двете посоки.
- **Файлове в двете посоки** – „Изпрати файлове…“ или влачене към другия работен плот; „Вземи файлове…“ към вашите „Изтегляния“.
- **Няколко монитора** – изберете кой монитор на другия компютър да виждате, или всички; **цял екран** с Ctrl+Alt+Enter.
- **Събуждане** на изключен компютър (Wake-on-LAN, в локалната мрежа).
- **Дневник на връзките** – кой и кога се е свързвал, и всеки грешен код за сдвояване.
- **Тихо автоматично обновяване** – проверка при пускане и на всеки 15 минути, инсталиране, докато не се ползва; само файл, подписан от MaxaSoft, с автоматично връщане към предишната версия, ако новата не тръгне. Ясно съобщение, когато двата компютъра са с версии, които не работят заедно, с **Обнови сега**.
- **Винаги се вижда** – докато някой е свързан, горе на другия екран има червена лента кой е, с бутон **Прекъсни**.
- Английски, български, немски, френски, испански и италиански; езикът, избран в инсталатора, става езикът на програмата.

## Сигурност

- **Изключено по подразбиране.** След инсталиране никой не може да се свърже; достъпът се включва само на самия компютър.
- **Сдвояване с еднократен код от 6 цифри** (важи 3 дни, спира след 5 грешни опита) и **J-PAKE** (RFC 8236, BouncyCastle) – обмен на ключ, направен за кратки кодове: кодът не минава по мрежата, не може да се налучка извън мрежата от това, което минава, и обменът е вързан със сертификатите на двете страни. После всяка страна приема само сертификата на другата.
- **TLS 1.2/1.3** със сертификат от двете страни. Без чужд сървър, без облак, без телеметрия.
- **Само вашата мрежа** – връзки само от частни, VPN и локални адреси (и в правилото „MaxaRemote“ на защитната стена на Windows, порт 47812).

## Как се работи

1. Инсталирайте MaxaRemote на двата компютъра.
2. На компютъра, до който искате да стигнете: **Достъп до този компютър… → Покажи код за сдвояване**.
3. На своя компютър: **Добави компютър…**, въведете адреса му и кода, **Сдвои**.
4. Щракнете два пъти върху компютъра в списъка (или **Свържи**).

Пълното упътване е в програмата (**Упътване**) и на [сайта](https://maxasoft.app/windows/maxaremote/).

## Подкрепа

MaxaRemote е безплатна. Ако ви е полезна, можете да [почерпите едно кафе чрез PayPal](https://maxasoft.app/windows/maxaremote/#donate).
