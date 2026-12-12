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
        ["ErrCode"] = ("The code has 12 letters and digits, e.g. ABCD-EFGH-JKLM.", "Кодът е от 12 букви и цифри, напр. ABCD-EFGH-JKLM."),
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
