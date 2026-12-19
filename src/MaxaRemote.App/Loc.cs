using System.Globalization;
using System.Windows.Data;

namespace MaxaRemote.App;

/// <summary>Texts of the window in English (default) and Bulgarian.</summary>
public sealed class Loc
{
    public static Loc I { get; } = new();

    public string Language { get; private set; } = "en";

    public void SetLanguage(string language) => Language = language == "bg" ? "bg" : "en";

    /// <summary>For one text in another language (e.g. "the new language is used from the next start").</summary>
    public Loc With(string language)
    {
        SetLanguage(language);
        return this;
    }

    public string this[string key] =>
        Texts.TryGetValue(key, out var t) ? (Language == "bg" ? t.Bg : t.En) : key;

    public static string T(string key) => I[key];

    public static bool Has(string key) => Texts.ContainsKey(key);

    internal static IEnumerable<string> Keys => Texts.Keys;

    private static readonly Dictionary<string, (string En, string Bg)> Texts = new()
    {
        // main window
        ["Computers"] = ("Computers", "Компютри"),
        ["ComputersHelp"] = ("Paired computers whose screen you can open. Double-click or „Connect“.",
                             "Сдвоените компютри, чийто екран можете да отворите. Двойно щракване или „Свържи“."),
        ["Connect"] = ("Connect", "Свържи"),
        ["AddComputer"] = ("Add computer…", "Добави компютър…"),
        ["RemoveComputer"] = ("Remove", "Премахни"),
        ["CheckConnection"] = ("Check connection", "Провери връзката"),
        ["AccessThis"] = ("Access to this computer…", "Достъп до този компютър…"),
        ["Language"] = ("Language", "Език"),
        ["LanguageRestart"] = ("The new language is used from the next start of MaxaRemote.",
                               "Новият език се ползва от следващото пускане на MaxaRemote."),
        ["ColName"] = ("Name", "Име"),
        ["ColAddress"] = ("Address", "Адрес"),
        ["ColPaired"] = ("Paired", "Сдвоен"),
        ["ColLastSeen"] = ("Last connection", "Последна връзка"),
        ["NoComputers"] = ("No computers yet. On the other computer open MaxaRemote → „Access to this computer…“ and show a pairing code, then press „Add computer…“ here.",
                           "Още няма компютри. На другия компютър отворете MaxaRemote → „Достъп до този компютър…“ и покажете код за сдвояване, после натиснете тук „Добави компютър…“."),
        ["SelectComputer"] = ("Select a computer in the list first.", "Първо изберете компютър от списъка."),
        ["ConfirmRemove"] = ("Remove {0} from the list? To connect again it must be paired again with a new code.",
                             "Да махна ли {0} от списъка? За нова връзка трябва ново сдвояване с нов код."),
        ["Checking"] = ("Checking {0}…", "Проверка на {0}…"),
        ["CheckOk"] = ("{0} answers (MaxaRemote {1}).", "{0} отговаря (MaxaRemote {1})."),
        ["ServiceOk"] = ("Service on this computer: running (MaxaRemote {0}). Access from other computers: {1}.",
                         "Услугата на този компютър: работи (MaxaRemote {0}). Достъп от други компютри: {1}."),
        ["AccessOn"] = ("on", "включен"),
        ["AccessOff"] = ("off", "изключен"),
        ["ServiceDown"] = ("Service on this computer: not running – other computers cannot connect here (you can still connect to them).",
                           "Услугата на този компютър: не работи – други компютри не могат да се свържат тук (вие пак можете да се свързвате с тях)."),

        // remote desktop window
        ["DesktopTitle"] = ("{0} – MaxaRemote", "{0} – MaxaRemote"),
        ["DesktopConnecting"] = ("Connecting to {0}…", "Свързване с {0}…"),
        ["DesktopEnded"] = ("The remote desktop session has ended.", "Връзката с отдалечения работен плот приключи."),
        ["DesktopTooOld"] = ("{0} refused the remote desktop.", "{0} отказа отдалечения работен плот."),
        ["Disconnect"] = ("Disconnect", "Прекъсни"),

        // add computer
        ["AddComputerTitle"] = ("Add a computer", "Добавяне на компютър"),
        ["AddComputerHelp"] = ("On the other computer open MaxaRemote → „Access to this computer…“ and press „Show pairing code“. Then type its address and the code here.",
                               "На другия компютър отворете MaxaRemote → „Достъп до този компютър…“ и натиснете „Покажи код за сдвояване“. После въведете тук адреса му и кода."),
        ["Address"] = ("Address (IP or computer name)", "Адрес (IP или име на компютъра)"),
        ["Port"] = ("Port", "Порт"),
        ["PairingCode"] = ("Pairing code", "Код за сдвояване"),
        ["ComputerName"] = ("Name in the list (optional)", "Име в списъка (по избор)"),
        ["Pair"] = ("Pair", "Сдвои"),
        ["Pairing…"] = ("Connecting…", "Свързване…"),
        ["ErrAddress"] = ("Type the address of the computer.", "Въведете адреса на компютъра."),
        ["ErrPort"] = ("Port: a number from 1024 to 65535.", "Порт: число от 1024 до 65535."),
        ["ErrCode"] = ("The code has 6 digits, e.g. 482 913.", "Кодът е от 6 цифри, напр. 482 913."),
        ["Cancel"] = ("Cancel", "Откажи"),

        // access to this computer
        ["RemoteTitle"] = ("Access to this computer", "Достъп до този компютър"),
        ["RemoteIntro"] = ("Other computers with MaxaRemote can see and use the screen of this computer. Only paired computers, only from the local network or a VPN, over an encrypted connection. While someone is connected, a red bar at the top of this screen says who, with a „Disconnect“ button.",
                           "Други компютри с MaxaRemote могат да виждат и ползват екрана на този компютър. Само сдвоени компютри, само от локалната мрежа или през VPN, по криптирана връзка. Докато някой е свързан, горе на този екран има червена лента кой е, с бутон „Прекъсни“."),
        ["RemoteEnable"] = ("Allow connections from other computers", "Разреши връзки от други компютри"),
        ["ApplyPort"] = ("Change port", "Смени порта"),
        ["RemoteListening"] = ("Waiting for connections. Address of this computer: {0}, port {1}.", "Чака връзки. Адрес на този компютър: {0}, порт {1}."),
        ["RemoteOff"] = ("Switched off – no other computer can connect.", "Изключено – никой друг компютър не може да се свърже."),
        ["RemoteStarting"] = ("Starting…", "Включва се…"),
        ["Fingerprint"] = ("Fingerprint of this computer: {0}", "Отпечатък на този компютър: {0}"),
        ["PairingHeader"] = ("Pair a computer", "Сдвояване на компютър"),
        ["PairingHelp"] = ("Press „Show pairing code“ (it also switches access on) and type the code on the other computer in „Add computer…“. The code works once, for 3 days, also after a restart; „Close pairing“ cancels it.",
                           "Натиснете „Покажи код за сдвояване“ (така и включвате достъпа) и въведете кода на другия компютър в „Добави компютър…“. Кодът важи веднъж, 3 дни, и след рестарт; „Затвори сдвояването“ го отменя."),
        ["ShowCode"] = ("Show pairing code", "Покажи код за сдвояване"),
        ["CloseCode"] = ("Close pairing", "Затвори сдвояването"),
        ["CodeValidUntil"] = ("Valid until {0}", "Важи до {0}"),
        ["PairedWith"] = ("Paired with {0}.", "Сдвоено с {0}."),
        ["PairedComputers"] = ("Computers that may connect to this one", "Компютри, които могат да се свързват с този"),
        ["Remove"] = ("Remove", "Премахни"),
        ["Close"] = ("Close", "Затвори"),

        // help, about, donation
        ["Help"] = ("Help", "Упътване"),
        ["Donate"] = ("Support", "Подкрепи"),
        ["DonateText"] = ("MaxaRemote is free. If it is useful to you, you can buy me a coffee via PayPal on maxasoft.app.",
                          "MaxaRemote е безплатна. Ако ви е полезна, можете да почерпите едно кафе чрез PayPal на maxasoft.app."),
        ["About"] = ("About", "Относно"),
        ["AboutText"] = ("MaxaRemote {0} by MaxaSoft. Free and open source (MIT license). No account, no cloud, no ads, no telemetry: the computers talk only to each other.",
                         "MaxaRemote {0} от MaxaSoft. Безплатна, с отворен код (лиценз MIT). Без регистрация, без облак, без реклами и без телеметрия: компютрите говорят само помежду си."),
        ["Website"] = ("Website and help", "Сайт и упътване"),
        ["SourceCode"] = ("Source code (GitHub)", "Изходен код (GitHub)"),

        ["HelpWhat_T"] = ("What MaxaRemote does", "Какво прави MaxaRemote"),
        ["HelpWhat_B"] = ("You see the screen of another of your computers in a window and work on it with your own mouse and keyboard, as if you were sitting in front of it.\nIt works only between computers you have paired, only in your local network or over a VPN, over an encrypted connection. There is no server in between and no account.",
                          "Виждате екрана на друг ваш компютър в прозорец и работите на него с мишката и клавиатурата си – като седнали пред него.\nРаботи само между компютри, които сте сдвоили, само в локалната ви мрежа или през VPN, по криптирана връзка. Няма сървър по средата и няма регистрация."),
        ["HelpInstall_T"] = ("Install it on both computers", "Инсталирайте я на двата компютъра"),
        ["HelpInstall_B"] = ("Install MaxaRemote on the computer you sit at and on the computer you want to reach. The installer adds a small Windows service (“MaxaRemote”), which lets other computers connect, and a firewall rule for port 47812 that allows only the local network and VPN addresses.\nAfter installing, nobody can connect yet: access is off until you switch it on (step 3).",
                             "Инсталирайте MaxaRemote на компютъра, на който седите, и на компютъра, до който искате да стигнете. Инсталаторът добавя малка услуга на Windows („MaxaRemote“), която позволява връзки от други компютри, и правило в защитната стена за порт 47812, само за адреси от локалната мрежа и VPN.\nСлед инсталиране никой още не може да се свърже: достъпът е изключен, докато не го включите (стъпка 3)."),
        ["HelpAccess_T"] = ("Allow access on the computer you want to reach", "Разрешете достъп на компютъра, до който искате да стигнете"),
        ["HelpAccess_B"] = ("At that computer open MaxaRemote → “Access to this computer…” and press “Show pairing code”. This switches access on and shows a code of 6 digits, the address of the computer and the port.\nThe code works once, for 3 days (also after a restart). “Close pairing” cancels it. Access can be switched on only at the computer itself, never from another one.",
                            "На този компютър отворете MaxaRemote → „Достъп до този компютър…“ и натиснете „Покажи код за сдвояване“. Така достъпът се включва и се показват код от 6 цифри, адресът на компютъра и портът.\nКодът важи веднъж, 3 дни (и след рестарт). „Затвори сдвояването“ го отменя. Достъпът се включва само на самия компютър, никога от друг."),
        ["HelpPair_T"] = ("Pair your computer with it (once)", "Сдвоете своя компютър с него (веднъж)"),
        ["HelpPair_B"] = ("On the computer you sit at press “Add computer…”, type the address (IP or computer name) and the code, and press “Pair”. Both computers check that the other one knows the code (with J-PAKE, made for short codes: the code itself never travels over the network and cannot be guessed from what does), and then remember each other's certificate.\nFrom now on the computer is in your list. You do not need a code again unless you remove it.",
                          "На компютъра, на който седите, натиснете „Добави компютър…“, въведете адреса (IP или име на компютъра) и кода и натиснете „Сдвои“. Двата компютъра проверяват, че другият знае кода (с J-PAKE, направен за кратки кодове: самият код не минава по мрежата и не може да се отгатне от това, което минава), и запомнят сертификата един на друг.\nОт тук нататък компютърът е в списъка ви. Нов код трябва само ако го махнете."),
        ["HelpConnect_T"] = ("Connect", "Свържете се"),
        ["HelpConnect_B"] = ("Double-click the computer in the list or press “Connect”. Its screen opens in a window; the picture follows the size of the window, and your mouse and keyboard work on the other computer.\nThe “Ctrl+Alt+Del” button at the top sends Ctrl+Alt+Del (the real key combination always goes to your own computer). Text you copy on one computer can be pasted on the other, both ways.\nWhile you are connected, a red bar at the top of the other screen shows who is connected, with a “Disconnect” button for the person sitting there. Close the window or press “Disconnect” to end the session. Only one session at a time is possible.",
                             "Щракнете два пъти върху компютъра в списъка или натиснете „Свържи“. Екранът му се отваря в прозорец; картината следва размера на прозореца, а мишката и клавиатурата ви работят на другия компютър.\nБутонът „Ctrl+Alt+Del“ горе праща Ctrl+Alt+Del (истинската комбинация от клавиши винаги отива към вашия компютър). Текст, копиран на единия компютър, се поставя на другия – в двете посоки.\nДокато сте свързани, горе на другия екран има червена лента кой е свързан, с бутон „Прекъсни“ за човека пред него. Затворете прозореца или натиснете „Прекъсни“, за да приключите. Възможна е само една връзка наведнъж."),
        ["HelpLogon_T"] = ("Locked screen, sign-in and administrator prompts", "Заключен екран, вход и въпроси за администратор"),
        ["HelpLogon_B"] = ("MaxaRemote keeps working when the other computer is locked: you see the lock screen and can sign in with the password of that computer. The window “Do you want to allow this app to make changes?” (UAC) is shown too and you can answer it.\nThe other computer must be on, with a user signed in or the lock screen showing.",
                           "MaxaRemote работи и когато другият компютър е заключен: виждате заключения екран и можете да влезете с паролата на този компютър. Прозорецът „Искате ли да разрешите на това приложение да прави промени?“ (UAC) също се вижда и можете да отговорите.\nДругият компютър трябва да е включен, с влязъл потребител или със заключен екран."),
        ["HelpSecurity_T"] = ("Security", "Сигурност"),
        ["HelpSecurity_B"] = ("Access is off after installing and can be switched on only at the computer itself. Only paired computers can connect, only from the local network or a VPN, never straight from the internet. The connection is encrypted (TLS), and each side accepts only the certificate it remembered at pairing.\nIn “Access to this computer…” you see the computers that may connect and can remove any of them; switching access off stops all connections. Pairing codes and settings are kept on the computer, protected by Windows (DPAPI).",
                              "След инсталиране достъпът е изключен и се включва само на самия компютър. Свързват се само сдвоени компютри, само от локалната мрежа или през VPN, никога направо от интернет. Връзката е криптирана (TLS) и всяка страна приема само сертификата, който е запомнила при сдвояването.\nВ „Достъп до този компютър…“ виждате компютрите, които могат да се свързват, и можете да махнете всеки от тях; изключването на достъпа спира всички връзки. Кодовете за сдвояване и настройките се пазят на компютъра, защитени от Windows (DPAPI)."),
        ["HelpTrouble_T"] = ("If it does not connect", "Ако не се свързва"),
        ["HelpTrouble_B"] = ("• “Check connection” shows whether the other computer answers.\n• At the bottom of the main window on the other computer it must say that the service is running and access is on.\n• Both computers must be in the same network or connected over a VPN. Another firewall (not the one of Windows) may need port 47812 to be allowed.\n• Some antivirus programs (for example COMODO Auto-Containment) put unknown programs in a container; then allow MaxaRemote there.\n• “Another remote desktop session is open”: someone is already connected to that computer – close the other window first.\n• “A different certificate than at pairing”: MaxaRemote was reinstalled there – remove the computer from the list and pair it again.",
                             "• „Провери връзката“ показва дали другият компютър отговаря.\n• Долу в главния прозорец на другия компютър трябва да пише, че услугата работи и достъпът е включен.\n• Двата компютъра трябва да са в една мрежа или свързани през VPN. Друга защитна стена (не тази на Windows) може да иска разрешение за порт 47812.\n• Някои антивирусни програми (например COMODO Auto-Containment) слагат непознатите програми в контейнер; тогава разрешете MaxaRemote там.\n• „Another remote desktop session is open“: някой вече е свързан с този компютър – първо затворете другия прозорец.\n• „A different certificate than at pairing“: там MaxaRemote е преинсталирана – махнете компютъра от списъка и го сдвоете отново."),
    };
}

/// <summary>Shows a UTC time as local time in a grid.</summary>
public sealed class LocalTimeConverter : IValueConverter
{
    public static readonly LocalTimeConverter I = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is DateTime d ? d.ToLocalTime() : value;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
