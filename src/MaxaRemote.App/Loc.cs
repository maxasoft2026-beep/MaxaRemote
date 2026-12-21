using System.Globalization;
using System.Windows.Data;
using MaxaRemote.Core.Infrastructure;

namespace MaxaRemote.App;

/// <summary>
/// Texts of the window in six languages (Ogi, 19.12.2026): English (default), Bulgarian, German, French,
/// Spanish and Italian. Every text has all six, in this order; the help is in LocHelp.cs.
/// </summary>
public sealed partial class Loc
{
    public static Loc I { get; } = new();

    /// <summary>The languages as they are shown in the list: their own names.</summary>
    public static readonly (string Code, string Name)[] Names =
    {
        ("en", "English"), ("bg", "Български"), ("de", "Deutsch"), ("fr", "Français"), ("es", "Español"), ("it", "Italiano"),
    };

    public string Language { get; private set; } = "en";

    public void SetLanguage(string language) => Language = Languages.Normalize(language);

    /// <summary>For one text in another language (e.g. "the new language is used from the next start").</summary>
    public Loc With(string language)
    {
        SetLanguage(language);
        return this;
    }

    private int Index => Math.Max(0, Array.IndexOf(Languages.All, Language));

    public string this[string key] =>
        Texts.TryGetValue(key, out var t) || HelpTexts.TryGetValue(key, out t) ? t[Index] : key;

    public static string T(string key) => I[key];

    public static bool Has(string key) => Texts.ContainsKey(key) || HelpTexts.ContainsKey(key);

    internal static IEnumerable<string> Keys => Texts.Keys.Concat(HelpTexts.Keys);

    /// <summary>For a check that no text misses a language.</summary>
    internal static IEnumerable<(string Key, string[] Texts)> All => Texts.Concat(HelpTexts).Select(p => (p.Key, p.Value));

    //                                         English, Bulgarian, German, French, Spanish, Italian
    private static readonly Dictionary<string, string[]> Texts = new()
    {
        // main window
        ["Computers"] = new[] { "Computers", "Компютри", "Computer", "Ordinateurs", "Equipos", "Computer" },
        ["ComputersHelp"] = new[]
        {
            "Paired computers whose screen you can open. Double-click or “Connect”.",
            "Сдвоените компютри, чийто екран можете да отворите. Двойно щракване или „Свържи“.",
            "Gekoppelte Computer, deren Bildschirm Sie öffnen können. Doppelklick oder „Verbinden“.",
            "Les ordinateurs associés dont vous pouvez ouvrir l’écran. Double-clic ou « Se connecter ».",
            "Equipos emparejados cuya pantalla puede abrir. Doble clic o «Conectar».",
            "I computer associati di cui puoi aprire lo schermo. Doppio clic o «Connetti».",
        },
        ["Connect"] = new[] { "Connect", "Свържи", "Verbinden", "Se connecter", "Conectar", "Connetti" },
        ["AddComputer"] = new[] { "Add computer…", "Добави компютър…", "Computer hinzufügen…", "Ajouter un ordinateur…", "Añadir equipo…", "Aggiungi computer…" },
        ["RemoveComputer"] = new[] { "Remove", "Премахни", "Entfernen", "Retirer", "Quitar", "Rimuovi" },
        ["CheckConnection"] = new[] { "Check connection", "Провери връзката", "Verbindung prüfen", "Vérifier la connexion", "Comprobar conexión", "Verifica connessione" },
        ["WakeUp"] = new[] { "Wake up", "Събуди", "Aufwecken", "Réveiller", "Despertar", "Risveglia" },
        ["AccessThis"] = new[] { "Access to this computer…", "Достъп до този компютър…", "Zugriff auf diesen Computer…", "Accès à cet ordinateur…", "Acceso a este equipo…", "Accesso a questo computer…" },
        ["Language"] = new[] { "Language", "Език", "Sprache", "Langue", "Idioma", "Lingua" },
        ["LanguageRestart"] = new[]
        {
            "The new language is used from the next start of MaxaRemote.",
            "Новият език се ползва от следващото пускане на MaxaRemote.",
            "Die neue Sprache gilt ab dem nächsten Start von MaxaRemote.",
            "La nouvelle langue s’applique au prochain démarrage de MaxaRemote.",
            "El nuevo idioma se usará a partir del próximo inicio de MaxaRemote.",
            "La nuova lingua verrà usata dal prossimo avvio di MaxaRemote.",
        },
        ["ColName"] = new[] { "Name", "Име", "Name", "Nom", "Nombre", "Nome" },
        ["ColAddress"] = new[] { "Address", "Адрес", "Adresse", "Adresse", "Dirección", "Indirizzo" },
        ["ColPaired"] = new[] { "Paired", "Сдвоен", "Gekoppelt", "Associé", "Emparejado", "Associato" },
        ["ColLastSeen"] = new[] { "Last connection", "Последна връзка", "Letzte Verbindung", "Dernière connexion", "Última conexión", "Ultima connessione" },
        ["NoComputers"] = new[]
        {
            "No computers yet. On the other computer open MaxaRemote → “Access to this computer…” and show a pairing code, then press “Add computer…” here.",
            "Още няма компютри. На другия компютър отворете MaxaRemote → „Достъп до този компютър…“ и покажете код за сдвояване, после натиснете тук „Добави компютър…“.",
            "Noch keine Computer. Öffnen Sie auf dem anderen Computer MaxaRemote → „Zugriff auf diesen Computer…“, lassen Sie einen Kopplungscode anzeigen und drücken Sie dann hier „Computer hinzufügen…“.",
            "Aucun ordinateur pour l’instant. Sur l’autre ordinateur, ouvrez MaxaRemote → « Accès à cet ordinateur… » et affichez un code d’association, puis cliquez ici sur « Ajouter un ordinateur… ».",
            "Todavía no hay equipos. En el otro equipo abra MaxaRemote → «Acceso a este equipo…» y muestre un código de emparejamiento; después pulse aquí «Añadir equipo…».",
            "Nessun computer per ora. Sull’altro computer apri MaxaRemote → «Accesso a questo computer…» e mostra un codice di associazione, poi premi qui «Aggiungi computer…».",
        },
        ["SelectComputer"] = new[] { "Select a computer in the list first.", "Първо изберете компютър от списъка.", "Wählen Sie zuerst einen Computer in der Liste.", "Choisissez d’abord un ordinateur dans la liste.", "Primero elija un equipo de la lista.", "Scegli prima un computer nell’elenco." },
        ["ConfirmRemove"] = new[]
        {
            "Remove {0} from the list? To connect again it must be paired again with a new code.",
            "Да махна ли {0} от списъка? За нова връзка трябва ново сдвояване с нов код.",
            "{0} aus der Liste entfernen? Für eine neue Verbindung ist eine neue Kopplung mit einem neuen Code nötig.",
            "Retirer {0} de la liste ? Pour vous reconnecter, il faudra l’associer à nouveau avec un nouveau code.",
            "¿Quitar {0} de la lista? Para volver a conectar habrá que emparejarlo de nuevo con un código nuevo.",
            "Rimuovere {0} dall’elenco? Per riconnettersi bisognerà associarlo di nuovo con un nuovo codice.",
        },
        ["Checking"] = new[] { "Checking {0}…", "Проверка на {0}…", "{0} wird geprüft…", "Vérification de {0}…", "Comprobando {0}…", "Verifica di {0}…" },
        ["CheckOk"] = new[] { "{0} answers (MaxaRemote {1}).", "{0} отговаря (MaxaRemote {1}).", "{0} antwortet (MaxaRemote {1}).", "{0} répond (MaxaRemote {1}).", "{0} responde (MaxaRemote {1}).", "{0} risponde (MaxaRemote {1})." },
        ["ServiceOk"] = new[]
        {
            "Service on this computer: running (MaxaRemote {0}). Access from other computers: {1}.",
            "Услугата на този компютър: работи (MaxaRemote {0}). Достъп от други компютри: {1}.",
            "Dienst auf diesem Computer: läuft (MaxaRemote {0}). Zugriff von anderen Computern: {1}.",
            "Service sur cet ordinateur : en marche (MaxaRemote {0}). Accès depuis d’autres ordinateurs : {1}.",
            "Servicio en este equipo: en marcha (MaxaRemote {0}). Acceso desde otros equipos: {1}.",
            "Servizio su questo computer: in esecuzione (MaxaRemote {0}). Accesso da altri computer: {1}.",
        },
        ["AccessOn"] = new[] { "on", "включен", "ein", "activé", "activado", "attivo" },
        ["AccessOff"] = new[] { "off", "изключен", "aus", "désactivé", "desactivado", "disattivato" },
        ["ServiceDown"] = new[]
        {
            "Service on this computer: not running – other computers cannot connect here (you can still connect to them).",
            "Услугата на този компютър: не работи – други компютри не могат да се свържат тук (вие пак можете да се свързвате с тях).",
            "Dienst auf diesem Computer: läuft nicht – andere Computer können sich nicht hierher verbinden (Sie selbst können sich weiterhin mit ihnen verbinden).",
            "Service sur cet ordinateur : arrêté – les autres ordinateurs ne peuvent pas s’y connecter (vous pouvez toujours vous connecter à eux).",
            "Servicio en este equipo: detenido; otros equipos no pueden conectarse aquí (usted sí puede seguir conectándose a ellos).",
            "Servizio su questo computer: non in esecuzione – gli altri computer non possono connettersi qui (tu puoi comunque connetterti a loro).",
        },
        ["WakeNoMac"] = new[]
        {
            "The network card of {0} is not known yet. Press “Check connection” or connect once while it is on; after that it can be woken up.",
            "Мрежовата карта на {0} още не е известна. Натиснете „Провери връзката“ или се свържете веднъж, докато е включен; след това може да бъде събуждан.",
            "Die Netzwerkkarte von {0} ist noch nicht bekannt. Drücken Sie „Verbindung prüfen“ oder verbinden Sie sich einmal, solange er eingeschaltet ist; danach kann er aufgeweckt werden.",
            "La carte réseau de {0} n’est pas encore connue. Cliquez sur « Vérifier la connexion » ou connectez-vous une fois pendant qu’il est allumé ; ensuite il pourra être réveillé.",
            "Todavía no se conoce la tarjeta de red de {0}. Pulse «Comprobar conexión» o conéctese una vez mientras esté encendido; después se podrá despertar.",
            "La scheda di rete di {0} non è ancora nota. Premi «Verifica connessione» o connettiti una volta mentre è acceso; dopo potrà essere risvegliato.",
        },
        ["WakeSent"] = new[]
        {
            "Wake-up signal sent to {0}. If it allows it, it starts within a minute – then press “Check connection”.",
            "Сигналът за събуждане е пратен до {0}. Ако го позволява, тръгва до минута – после натиснете „Провери връзката“.",
            "Wecksignal an {0} gesendet. Wenn er es zulässt, startet er innerhalb einer Minute – drücken Sie dann „Verbindung prüfen“.",
            "Signal de réveil envoyé à {0}. S’il l’autorise, il démarre dans la minute – cliquez ensuite sur « Vérifier la connexion ».",
            "Señal de encendido enviada a {0}. Si lo permite, arrancará en un minuto; después pulse «Comprobar conexión».",
            "Segnale di risveglio inviato a {0}. Se lo consente, si avvia entro un minuto – poi premi «Verifica connessione».",
        },

        // versions and updates
        ["VersionNewerThere"] = new[]
        {
            "{0} has MaxaRemote {1}, this computer {2}. The two versions do not work together. Update this computer now (it would also update itself within a day).",
            "{0} е с MaxaRemote {1}, този компютър – с {2}. Двете версии не работят заедно. Обновете този компютър сега (той би се обновил и сам до един ден).",
            "{0} hat MaxaRemote {1}, dieser Computer {2}. Die beiden Versionen arbeiten nicht zusammen. Aktualisieren Sie diesen Computer jetzt (er würde sich auch selbst innerhalb eines Tages aktualisieren).",
            "{0} a MaxaRemote {1}, cet ordinateur {2}. Les deux versions ne fonctionnent pas ensemble. Mettez cet ordinateur à jour maintenant (il se mettrait aussi à jour tout seul d’ici un jour).",
            "{0} tiene MaxaRemote {1} y este equipo {2}. Las dos versiones no funcionan juntas. Actualice este equipo ahora (también se actualizaría solo en el plazo de un día).",
            "{0} ha MaxaRemote {1}, questo computer {2}. Le due versioni non funzionano insieme. Aggiorna ora questo computer (si aggiornerebbe comunque da solo entro un giorno).",
        },
        ["VersionOlderThere"] = new[]
        {
            "{0} has MaxaRemote {1}, this computer {2}. The two versions do not work together. {0} updates itself within a day – try again then.",
            "{0} е с MaxaRemote {1}, този компютър – с {2}. Двете версии не работят заедно. {0} се обновява сам до един ден – опитайте отново тогава.",
            "{0} hat MaxaRemote {1}, dieser Computer {2}. Die beiden Versionen arbeiten nicht zusammen. {0} aktualisiert sich innerhalb eines Tages selbst – versuchen Sie es dann erneut.",
            "{0} a MaxaRemote {1}, cet ordinateur {2}. Les deux versions ne fonctionnent pas ensemble. {0} se met à jour tout seul d’ici un jour – réessayez ensuite.",
            "{0} tiene MaxaRemote {1} y este equipo {2}. Las dos versiones no funcionan juntas. {0} se actualiza solo en el plazo de un día; vuelva a intentarlo entonces.",
            "{0} ha MaxaRemote {1}, questo computer {2}. Le due versioni non funzionano insieme. {0} si aggiorna da solo entro un giorno – riprova allora.",
        },
        ["UpdateNow"] = new[] { "Update now", "Обнови сега", "Jetzt aktualisieren", "Mettre à jour maintenant", "Actualizar ahora", "Aggiorna ora" },
        ["CheckUpdates"] = new[] { "Check for updates", "Провери за обновление", "Nach Updates suchen", "Rechercher une mise à jour", "Buscar actualizaciones", "Cerca aggiornamenti" },
        ["UpdateChecking"] = new[] { "Looking for the new version…", "Търся новата версия…", "Neue Version wird gesucht…", "Recherche de la nouvelle version…", "Buscando la nueva versión…", "Ricerca della nuova versione…" },
        ["Updating"] = new[]
        {
            "The new version is being installed. MaxaRemote closes now – open it again in a minute.",
            "Новата версия се инсталира. MaxaRemote се затваря сега – отворете я отново след минута.",
            "Die neue Version wird installiert. MaxaRemote wird jetzt geschlossen – öffnen Sie es in einer Minute wieder.",
            "La nouvelle version est en cours d’installation. MaxaRemote se ferme maintenant – rouvrez-le dans une minute.",
            "Se está instalando la nueva versión. MaxaRemote se cierra ahora; vuelva a abrirlo dentro de un minuto.",
            "La nuova versione è in installazione. MaxaRemote si chiude ora – riaprilo tra un minuto.",
        },
        ["UpToDate"] = new[] { "MaxaRemote is up to date ({0}).", "MaxaRemote е с последната версия ({0}).", "MaxaRemote ist aktuell ({0}).", "MaxaRemote est à jour ({0}).", "MaxaRemote está actualizado ({0}).", "MaxaRemote è aggiornato ({0})." },
        ["UpdateFailed"] = new[]
        {
            "The new version could not be downloaded now. MaxaRemote tries again by itself within a day.",
            "Новата версия не можа да се изтегли сега. MaxaRemote опитва сама отново до един ден.",
            "Die neue Version konnte jetzt nicht heruntergeladen werden. MaxaRemote versucht es innerhalb eines Tages selbst erneut.",
            "La nouvelle version n’a pas pu être téléchargée pour l’instant. MaxaRemote réessaie tout seul d’ici un jour.",
            "No se ha podido descargar la nueva versión ahora. MaxaRemote lo vuelve a intentar solo en el plazo de un día.",
            "Al momento non è stato possibile scaricare la nuova versione. MaxaRemote riprova da solo entro un giorno.",
        },

        // remote desktop window
        ["DesktopTitle"] = new[] { "{0} – MaxaRemote", "{0} – MaxaRemote", "{0} – MaxaRemote", "{0} – MaxaRemote", "{0} – MaxaRemote", "{0} – MaxaRemote" },
        ["DesktopConnecting"] = new[] { "Connecting to {0}…", "Свързване с {0}…", "Verbindung mit {0}…", "Connexion à {0}…", "Conectando con {0}…", "Connessione a {0}…" },
        ["DesktopEnded"] = new[] { "The remote desktop session has ended.", "Връзката с отдалечения работен плот приключи.", "Die Remotedesktop-Sitzung ist beendet.", "La session de bureau à distance est terminée.", "La sesión de escritorio remoto ha terminado.", "La sessione di desktop remoto è terminata." },
        ["DesktopTooOld"] = new[] { "{0} refused the remote desktop.", "{0} отказа отдалечения работен плот.", "{0} hat den Remotedesktop abgelehnt.", "{0} a refusé le bureau à distance.", "{0} ha rechazado el escritorio remoto.", "{0} ha rifiutato il desktop remoto." },
        ["Disconnect"] = new[] { "Disconnect", "Прекъсни", "Trennen", "Déconnecter", "Desconectar", "Disconnetti" },
        ["Monitor"] = new[] { "Monitor {0}", "Монитор {0}", "Monitor {0}", "Écran {0}", "Monitor {0}", "Monitor {0}" },
        ["MonitorMain"] = new[] { "(main)", "(основен)", "(Haupt)", "(principal)", "(principal)", "(principale)" },
        ["MonitorAll"] = new[] { "All monitors", "Всички монитори", "Alle Monitore", "Tous les écrans", "Todos los monitores", "Tutti i monitor" },
        ["FullScreen"] = new[] { "Full screen", "Цял екран", "Vollbild", "Plein écran", "Pantalla completa", "Schermo intero" },
        ["ExitFullScreen"] = new[] { "Exit full screen", "Изход от цял екран", "Vollbild beenden", "Quitter le plein écran", "Salir de pantalla completa", "Esci da schermo intero" },
        ["SendFiles"] = new[] { "Send files…", "Изпрати файлове…", "Dateien senden…", "Envoyer des fichiers…", "Enviar archivos…", "Invia file…" },
        ["GetFiles"] = new[] { "Get files…", "Вземи файлове…", "Dateien holen…", "Récupérer des fichiers…", "Traer archivos…", "Prendi file…" },
        ["GetFilesHint"] = new[]
        {
            "Choose the files in the window on the other screen.",
            "Изберете файловете в прозореца на другия екран.",
            "Wählen Sie die Dateien im Fenster auf dem anderen Bildschirm.",
            "Choisissez les fichiers dans la fenêtre sur l’autre écran.",
            "Elija los archivos en la ventana de la otra pantalla.",
            "Scegli i file nella finestra sull’altro schermo.",
        },
        ["FileSending"] = new[] { "Sending {0}: {1}%", "Изпращане на {0}: {1}%", "{0} wird gesendet: {1} %", "Envoi de {0} : {1} %", "Enviando {0}: {1} %", "Invio di {0}: {1}%" },
        ["FileReceiving"] = new[] { "Receiving {0}: {1}%", "Получаване на {0}: {1}%", "{0} wird empfangen: {1} %", "Réception de {0} : {1} %", "Recibiendo {0}: {1} %", "Ricezione di {0}: {1}%" },
        ["FileSent"] = new[] { "{0} is on the other computer: {1}", "{0} е на другия компютър: {1}", "{0} ist auf dem anderen Computer: {1}", "{0} est sur l’autre ordinateur : {1}", "{0} está en el otro equipo: {1}", "{0} è sull’altro computer: {1}" },
        ["FileReceived"] = new[] { "{0} saved in Downloads (click to open the folder)", "{0} е запазен в „Изтегляния“ (щракнете, за да отворите папката)", "{0} in „Downloads“ gespeichert (zum Öffnen des Ordners klicken)", "{0} enregistré dans « Téléchargements » (cliquez pour ouvrir le dossier)", "{0} guardado en «Descargas» (haga clic para abrir la carpeta)", "{0} salvato in «Download» (clicca per aprire la cartella)" },
        ["FileFailed"] = new[] { "{0}: not transferred – {1}", "{0}: не е прехвърлен – {1}", "{0}: nicht übertragen – {1}", "{0} : non transféré – {1}", "{0}: no transferido – {1}", "{0}: non trasferito – {1}" },
        ["FolderSkipped"] = new[] { "Folders are not sent – only files.", "Папки не се пращат – само файлове.", "Ordner werden nicht gesendet – nur Dateien.", "Les dossiers ne sont pas envoyés – seulement les fichiers.", "No se envían carpetas, solo archivos.", "Le cartelle non vengono inviate – solo i file." },

        // add computer
        ["AddComputerTitle"] = new[] { "Add a computer", "Добавяне на компютър", "Computer hinzufügen", "Ajouter un ordinateur", "Añadir un equipo", "Aggiungi un computer" },
        ["AddComputerHelp"] = new[]
        {
            "On the other computer open MaxaRemote → “Access to this computer…” and press “Show pairing code”. Then type its address and the code here.",
            "На другия компютър отворете MaxaRemote → „Достъп до този компютър…“ и натиснете „Покажи код за сдвояване“. После въведете тук адреса му и кода.",
            "Öffnen Sie auf dem anderen Computer MaxaRemote → „Zugriff auf diesen Computer…“ und drücken Sie „Kopplungscode anzeigen“. Geben Sie dann hier seine Adresse und den Code ein.",
            "Sur l’autre ordinateur, ouvrez MaxaRemote → « Accès à cet ordinateur… » et cliquez sur « Afficher le code d’association ». Saisissez ensuite ici son adresse et le code.",
            "En el otro equipo abra MaxaRemote → «Acceso a este equipo…» y pulse «Mostrar código de emparejamiento». Después escriba aquí su dirección y el código.",
            "Sull’altro computer apri MaxaRemote → «Accesso a questo computer…» e premi «Mostra codice di associazione». Poi inserisci qui il suo indirizzo e il codice.",
        },
        ["Address"] = new[] { "Address (IP or computer name)", "Адрес (IP или име на компютъра)", "Adresse (IP oder Computername)", "Adresse (IP ou nom de l’ordinateur)", "Dirección (IP o nombre del equipo)", "Indirizzo (IP o nome del computer)" },
        ["Port"] = new[] { "Port", "Порт", "Port", "Port", "Puerto", "Porta" },
        ["PairingCode"] = new[] { "Pairing code (6 digits)", "Код за сдвояване (6 цифри)", "Kopplungscode (6 Ziffern)", "Code d’association (6 chiffres)", "Código de emparejamiento (6 cifras)", "Codice di associazione (6 cifre)" },
        ["ComputerName"] = new[] { "Name in the list (optional)", "Име в списъка (по избор)", "Name in der Liste (optional)", "Nom dans la liste (facultatif)", "Nombre en la lista (opcional)", "Nome nell’elenco (facoltativo)" },
        ["Pair"] = new[] { "Pair", "Сдвои", "Koppeln", "Associer", "Emparejar", "Associa" },
        ["Pairing…"] = new[] { "Connecting…", "Свързване…", "Verbindung wird hergestellt…", "Connexion…", "Conectando…", "Connessione…" },
        ["ErrAddress"] = new[] { "Type the address of the computer.", "Въведете адреса на компютъра.", "Geben Sie die Adresse des Computers ein.", "Saisissez l’adresse de l’ordinateur.", "Escriba la dirección del equipo.", "Inserisci l’indirizzo del computer." },
        ["ErrPort"] = new[] { "Port: a number from 1024 to 65535.", "Порт: число от 1024 до 65535.", "Port: eine Zahl von 1024 bis 65535.", "Port : un nombre de 1024 à 65535.", "Puerto: un número de 1024 a 65535.", "Porta: un numero da 1024 a 65535." },
        ["ErrCode"] = new[] { "The code has 6 digits, e.g. 482 913.", "Кодът е от 6 цифри, напр. 482 913.", "Der Code hat 6 Ziffern, z. B. 482 913.", "Le code comporte 6 chiffres, p. ex. 482 913.", "El código tiene 6 cifras, p. ej. 482 913.", "Il codice ha 6 cifre, ad es. 482 913." },
        ["Cancel"] = new[] { "Cancel", "Откажи", "Abbrechen", "Annuler", "Cancelar", "Annulla" },

        // access to this computer
        ["RemoteTitle"] = new[] { "Access to this computer", "Достъп до този компютър", "Zugriff auf diesen Computer", "Accès à cet ordinateur", "Acceso a este equipo", "Accesso a questo computer" },
        ["RemoteIntro"] = new[]
        {
            "Other computers with MaxaRemote can see and use the screen of this computer. Only paired computers, only from the local network or a VPN, over an encrypted connection. While someone is connected, a red bar at the top of this screen says who, with a “Disconnect” button.",
            "Други компютри с MaxaRemote могат да виждат и ползват екрана на този компютър. Само сдвоени компютри, само от локалната мрежа или през VPN, по криптирана връзка. Докато някой е свързан, горе на този екран има червена лента кой е, с бутон „Прекъсни“.",
            "Andere Computer mit MaxaRemote können den Bildschirm dieses Computers sehen und bedienen. Nur gekoppelte Computer, nur aus dem lokalen Netzwerk oder über ein VPN, über eine verschlüsselte Verbindung. Solange jemand verbunden ist, zeigt ein roter Balken oben auf diesem Bildschirm, wer es ist, mit einer Schaltfläche „Trennen“.",
            "D’autres ordinateurs avec MaxaRemote peuvent voir et utiliser l’écran de cet ordinateur. Uniquement des ordinateurs associés, uniquement depuis le réseau local ou un VPN, par une connexion chiffrée. Tant que quelqu’un est connecté, une barre rouge en haut de cet écran indique qui, avec un bouton « Déconnecter ».",
            "Otros equipos con MaxaRemote pueden ver y usar la pantalla de este equipo. Solo equipos emparejados, solo desde la red local o una VPN, por una conexión cifrada. Mientras alguien esté conectado, una barra roja en la parte superior de esta pantalla indica quién es, con un botón «Desconectar».",
            "Altri computer con MaxaRemote possono vedere e usare lo schermo di questo computer. Solo computer associati, solo dalla rete locale o tramite VPN, con una connessione cifrata. Finché qualcuno è connesso, una barra rossa in alto su questo schermo indica chi è, con un pulsante «Disconnetti».",
        },
        ["RemoteEnable"] = new[] { "Allow connections from other computers", "Разреши връзки от други компютри", "Verbindungen von anderen Computern erlauben", "Autoriser les connexions d’autres ordinateurs", "Permitir conexiones de otros equipos", "Consenti connessioni da altri computer" },
        ["ApplyPort"] = new[] { "Change port", "Смени порта", "Port ändern", "Changer le port", "Cambiar puerto", "Cambia porta" },
        ["RemoteListening"] = new[] { "Waiting for connections. Address of this computer: {0}, port {1}.", "Чака връзки. Адрес на този компютър: {0}, порт {1}.", "Wartet auf Verbindungen. Adresse dieses Computers: {0}, Port {1}.", "En attente de connexions. Adresse de cet ordinateur : {0}, port {1}.", "Esperando conexiones. Dirección de este equipo: {0}, puerto {1}.", "In attesa di connessioni. Indirizzo di questo computer: {0}, porta {1}." },
        ["RemoteOff"] = new[] { "Switched off – no other computer can connect.", "Изключено – никой друг компютър не може да се свърже.", "Ausgeschaltet – kein anderer Computer kann sich verbinden.", "Désactivé – aucun autre ordinateur ne peut se connecter.", "Desactivado: ningún otro equipo puede conectarse.", "Disattivato – nessun altro computer può connettersi." },
        ["RemoteStarting"] = new[] { "Starting…", "Включва се…", "Wird gestartet…", "Démarrage…", "Iniciando…", "Avvio…" },
        ["Fingerprint"] = new[] { "Fingerprint of this computer: {0}", "Отпечатък на този компютър: {0}", "Fingerabdruck dieses Computers: {0}", "Empreinte de cet ordinateur : {0}", "Huella de este equipo: {0}", "Impronta di questo computer: {0}" },
        ["PairingHeader"] = new[] { "Pair a computer", "Сдвояване на компютър", "Computer koppeln", "Associer un ordinateur", "Emparejar un equipo", "Associa un computer" },
        ["PairingHelp"] = new[]
        {
            "Press “Show pairing code” (it also switches access on) and type the 6-digit code on the other computer in “Add computer…”. The code works once, for 3 days, also after a restart; “Close pairing” cancels it.",
            "Натиснете „Покажи код за сдвояване“ (така и включвате достъпа) и въведете 6-цифрения код на другия компютър в „Добави компютър…“. Кодът важи веднъж, 3 дни, и след рестарт; „Затвори сдвояването“ го отменя.",
            "Drücken Sie „Kopplungscode anzeigen“ (dadurch wird auch der Zugriff eingeschaltet) und geben Sie den 6-stelligen Code auf dem anderen Computer unter „Computer hinzufügen…“ ein. Der Code gilt einmal, 3 Tage lang, auch nach einem Neustart; „Kopplung schließen“ hebt ihn auf.",
            "Cliquez sur « Afficher le code d’association » (cela active aussi l’accès) et saisissez le code à 6 chiffres sur l’autre ordinateur dans « Ajouter un ordinateur… ». Le code sert une fois, pendant 3 jours, même après un redémarrage ; « Fermer l’association » l’annule.",
            "Pulse «Mostrar código de emparejamiento» (así también activa el acceso) y escriba el código de 6 cifras en el otro equipo, en «Añadir equipo…». El código vale una vez, durante 3 días, también tras reiniciar; «Cerrar emparejamiento» lo anula.",
            "Premi «Mostra codice di associazione» (attiva anche l’accesso) e inserisci il codice di 6 cifre sull’altro computer in «Aggiungi computer…». Il codice vale una volta, per 3 giorni, anche dopo un riavvio; «Chiudi associazione» lo annulla.",
        },
        ["ShowCode"] = new[] { "Show pairing code", "Покажи код за сдвояване", "Kopplungscode anzeigen", "Afficher le code d’association", "Mostrar código de emparejamiento", "Mostra codice di associazione" },
        ["CloseCode"] = new[] { "Close pairing", "Затвори сдвояването", "Kopplung schließen", "Fermer l’association", "Cerrar emparejamiento", "Chiudi associazione" },
        ["CodeValidUntil"] = new[] { "Valid until {0}", "Важи до {0}", "Gültig bis {0}", "Valable jusqu’au {0}", "Válido hasta {0}", "Valido fino al {0}" },
        ["PairedWith"] = new[] { "Paired with {0}.", "Сдвоено с {0}.", "Gekoppelt mit {0}.", "Associé à {0}.", "Emparejado con {0}.", "Associato a {0}." },
        ["PairedComputers"] = new[] { "Computers that may connect to this one", "Компютри, които могат да се свързват с този", "Computer, die sich mit diesem verbinden dürfen", "Ordinateurs autorisés à se connecter à celui-ci", "Equipos que pueden conectarse a este", "Computer che possono connettersi a questo" },
        ["Remove"] = new[] { "Remove", "Премахни", "Entfernen", "Retirer", "Quitar", "Rimuovi" },
        ["Close"] = new[] { "Close", "Затвори", "Schließen", "Fermer", "Cerrar", "Chiudi" },

        // connection log
        ["ConnectionLog"] = new[] { "Connection log…", "Дневник на връзките…", "Verbindungsprotokoll…", "Journal des connexions…", "Registro de conexiones…", "Registro connessioni…" },
        ["ConnectionLogTitle"] = new[] { "Connection log", "Дневник на връзките", "Verbindungsprotokoll", "Journal des connexions", "Registro de conexiones", "Registro connessioni" },
        ["LogHelp"] = new[]
        {
            "Who connected to this computer and when, newest first (the last 1000 entries).",
            "Кой и кога се е свързвал с този компютър, най-новите най-горе (последните 1000 записа).",
            "Wer sich wann mit diesem Computer verbunden hat, neueste zuerst (die letzten 1000 Einträge).",
            "Qui s’est connecté à cet ordinateur et quand, les plus récents en premier (les 1000 dernières entrées).",
            "Quién se ha conectado a este equipo y cuándo, los más recientes primero (las últimas 1000 entradas).",
            "Chi si è connesso a questo computer e quando, i più recenti per primi (le ultime 1000 voci).",
        },
        ["LogEmpty"] = new[] { "Nobody has connected to this computer yet.", "Още никой не се е свързвал с този компютър.", "Bisher hat sich niemand mit diesem Computer verbunden.", "Personne ne s’est encore connecté à cet ordinateur.", "Nadie se ha conectado todavía a este equipo.", "Nessuno si è ancora connesso a questo computer." },
        ["LogWhen"] = new[] { "When", "Кога", "Wann", "Quand", "Cuándo", "Quando" },
        ["LogWhat"] = new[] { "What", "Какво", "Was", "Quoi", "Qué", "Cosa" },
        ["LogDuration"] = new[] { "Duration", "Времетраене", "Dauer", "Durée", "Duración", "Durata" },
        ["LogDesktop"] = new[] { "Remote desktop", "Отдалечен работен плот", "Remotedesktop", "Bureau à distance", "Escritorio remoto", "Desktop remoto" },
        ["LogPaired"] = new[] { "Paired", "Сдвояване", "Gekoppelt", "Association", "Emparejamiento", "Associazione" },
        ["LogWrongCode"] = new[] { "Wrong pairing code", "Грешен код за сдвояване", "Falscher Kopplungscode", "Code d’association erroné", "Código de emparejamiento erróneo", "Codice di associazione errato" },

        // help, about, donation
        ["Help"] = new[] { "Help", "Упътване", "Hilfe", "Aide", "Ayuda", "Guida" },
        ["Donate"] = new[] { "Support", "Подкрепи", "Unterstützen", "Soutenir", "Apoyar", "Sostieni" },
        ["DonateText"] = new[]
        {
            "MaxaRemote is free. If it is useful to you, you can buy me a coffee via PayPal on maxasoft.app.",
            "MaxaRemote е безплатна. Ако ви е полезна, можете да почерпите едно кафе чрез PayPal на maxasoft.app.",
            "MaxaRemote ist kostenlos. Wenn es Ihnen nützt, können Sie mir über PayPal auf maxasoft.app einen Kaffee spendieren.",
            "MaxaRemote est gratuit. S’il vous est utile, vous pouvez m’offrir un café via PayPal sur maxasoft.app.",
            "MaxaRemote es gratuito. Si le resulta útil, puede invitarme a un café a través de PayPal en maxasoft.app.",
            "MaxaRemote è gratuito. Se ti è utile, puoi offrirmi un caffè tramite PayPal su maxasoft.app.",
        },
        ["About"] = new[] { "About", "Относно", "Über", "À propos", "Acerca de", "Informazioni" },
        ["AboutText"] = new[]
        {
            "MaxaRemote {0} by MaxaSoft. Free and open source (MIT license). No account, no cloud, no ads, no telemetry: the computers talk only to each other. It updates itself; installed or updated on {1}.",
            "MaxaRemote {0} от MaxaSoft. Безплатна, с отворен код (лиценз MIT). Без регистрация, без облак, без реклами и без телеметрия: компютрите говорят само помежду си. Обновява се сама; инсталирана или обновена на {1}.",
            "MaxaRemote {0} von MaxaSoft. Kostenlos und quelloffen (MIT-Lizenz). Kein Konto, keine Cloud, keine Werbung, keine Telemetrie: Die Computer sprechen nur miteinander. Aktualisiert sich selbst; installiert oder aktualisiert am {1}.",
            "MaxaRemote {0} par MaxaSoft. Gratuit et open source (licence MIT). Sans compte, sans cloud, sans publicité, sans télémétrie : les ordinateurs ne parlent qu’entre eux. Se met à jour tout seul ; installé ou mis à jour le {1}.",
            "MaxaRemote {0} de MaxaSoft. Gratuito y de código abierto (licencia MIT). Sin cuenta, sin nube, sin anuncios y sin telemetría: los equipos solo hablan entre sí. Se actualiza solo; instalado o actualizado el {1}.",
            "MaxaRemote {0} di MaxaSoft. Gratuito e open source (licenza MIT). Nessun account, nessun cloud, niente pubblicità né telemetria: i computer parlano solo tra loro. Si aggiorna da solo; installato o aggiornato il {1}.",
        },
        ["Website"] = new[] { "Website and help", "Сайт и упътване", "Website und Hilfe", "Site web et aide", "Sitio web y ayuda", "Sito web e guida" },
        ["SourceCode"] = new[] { "Source code (GitHub)", "Изходен код (GitHub)", "Quellcode (GitHub)", "Code source (GitHub)", "Código fuente (GitHub)", "Codice sorgente (GitHub)" },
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
