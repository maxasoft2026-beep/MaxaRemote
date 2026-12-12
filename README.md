# MaxaRemote

Remote desktop for Windows by Maxa Soft: see and use the screen of another computer (like AnyDesk), only between
computers paired with a one-time code, only in the local network or over a VPN, over TLS.

Made on 12.12.2026 from the remote desktop of MaxaBackup 0.4.0 as a program of its own. MaxaBackup keeps its own
copy of the module; the two programs do not depend on each other and can run on the same computer
(MaxaBackup: port 47811, MaxaRemote: port 47812).

## Parts
- `MaxaRemote.exe` (WPF) – the list of paired computers, „Connect“, „Add computer…“, „Access to this computer…“.
- `MaxaRemote.Service.exe` – Windows service „MaxaRemote“ (SYSTEM): pairing, TLS listener, starts the screen helper.
- `MaxaRemote.Screen.exe` – started by the service in the session on the screen: pictures, mouse, keys,
  shared clipboard, red bar „Remote connection from …“ with „Disconnect“.
- `MaxaRemote.Core` – pairing, certificates, protocol (shared by all three); tests in `tests\`.

## Security
- Access is OFF after installing; it is switched on only on the computer itself („Access to this computer…“).
- Pairing: 12-character code, valid 3 days, once, closed after 5 wrong tries; the code never travels over the network
  (HMAC proofs of both certificates). Each side then accepts only the other's certificate.
- Only private, VPN and link-local addresses (also in the Windows firewall rule „MaxaRemote“).
- Data in `C:\ProgramData\MaxaRemote` (administrators and SYSTEM only), the viewer's own certificate and list in
  `%LOCALAPPDATA%\MaxaRemote`.

## Build
`powershell -ExecutionPolicy Bypass -File build.ps1` – tests, `dist\MaxaRemote\` and `dist\MaxaRemote-Setup-<version>.exe`
(.NET 10 SDK; Inno Setup 6 or 7 for the installer). Not code-signed: Certum Open Source only for public code.

Trying the service without installing: `MaxaRemote.Service.exe --test-data C:\Temp\MRTest`
(own data folder and pipe, only 127.0.0.1, no firewall change).
