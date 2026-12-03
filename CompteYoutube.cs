using System.Globalization;
using System.IO;
using System.Text;

namespace YtDlpInterface;

/// <summary>Un cookie lu dans le navigateur de connexion, tel que yt-dlp en a besoin.</summary>
/// <param name="Expiration">Null pour un cookie de session, qui disparaît quand le navigateur se ferme.</param>
internal sealed record CookieLu(string Domaine, string Chemin, bool Securise, DateTime? Expiration, string Nom, string Valeur);

/// <summary>
/// Le compte YouTube, pour les vidéos réservées aux adultes. YouTube ne les donne qu'à un compte connecté et majeur :
/// sans lui, yt-dlp s'arrête sur « Sign in to confirm your age ». L'utilisateur se connecte lui-même sur la page de
/// Google, dans une fenêtre de l'application (Windows) ; l'application ne voit jamais le mot de passe, elle garde
/// seulement les cookies de la session de YouTube dans un fichier que yt-dlp lit (« --cookies »).
/// Le compte ne sert qu'à reprendre une vidéo refusée pour son âge : les autres se téléchargent sans lui, comme avant.
/// </summary>
internal static class CompteYoutube
{
    /// <summary>Les cookies de la session, au format Netscape que yt-dlp lit (et réécrit quand YouTube les renouvelle).</summary>
    public static string FichierDeCookies => Path.Combine(YtDlp.DossierOutils, "cookies-youtube.txt");

    /// <summary>Le profil du navigateur de connexion (WebView2), à part de celui d'Edge.</summary>
    public static string DossierDuNavigateur => Path.Combine(YtDlp.DossierOutils, "navigateur");

    /// <summary>La page de connexion de Google pour YouTube, qui revient sur YouTube une fois la connexion faite.</summary>
    public const string PageDeConnexion =
        "https://accounts.google.com/ServiceLogin?service=youtube&continue=https%3A%2F%2Fwww.youtube.com%2Fsignin%3Faction_handle_signin%3Dtrue%26next%3D%252F";

#if PORTABLE
    // Sous Linux, pas de fenêtre de connexion : yt-dlp prend la session de Firefox, qu'il sait lire là-bas.
    public static bool ParFirefox => true;
#else
    /// <summary>
    /// Le compte est pris dans Firefox plutôt que dans la fenêtre de connexion, au choix de l'utilisateur. Firefox est
    /// le seul navigateur dont yt-dlp sait lire la session sous Windows : Chrome et Edge chiffrent désormais leurs
    /// cookies pour eux seuls (« app-bound encryption »).
    /// </summary>
    public static bool ParFirefox => Reglages.Lire("youtube", "") == "firefox";

    public static void PrendreFirefox() => Reglages.Ecrire("youtube", "firefox");

    /// <summary>Vrai quand Firefox est installé pour cet utilisateur (il a un dossier de profils).</summary>
    public static bool FirefoxPresent => Directory.Exists(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mozilla", "Firefox", "Profiles"));
#endif

    public static bool EstConnecte => ParFirefox || File.Exists(FichierDeCookies);

    /// <summary>
    /// Vrai pour une ligne de yt-dlp qui refuse une vidéo pour son âge. Trois formes : « Sign in to confirm your age »
    /// (vue le 03/12/2026), « age-restricted » et « inappropriate for some users », écrites dans le code de yt-dlp.
    /// </summary>
    public static bool EstUneLimiteDAge(string ligne) =>
        ligne.Contains("confirm your age", StringComparison.OrdinalIgnoreCase)
        || ligne.Contains("age-restricted", StringComparison.OrdinalIgnoreCase)
        || ligne.Contains("inappropriate for some users", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Les mêmes arguments, avec le compte. Il se place avant « -- », après lequel tout est lu comme une adresse.
    /// </summary>
    /// <param name="parFirefox">Pour les essais ; sinon le choix enregistré.</param>
    public static List<string> AvecLeCompte(List<string> arguments, bool? parFirefox = null)
    {
        var avec = new List<string>(arguments);
        var separateur = avec.LastIndexOf("--");
        if (separateur < 0) separateur = avec.Count;
        avec.InsertRange(separateur, parFirefox ?? ParFirefox ? ["--cookies-from-browser", "firefox"] : ["--cookies", FichierDeCookies]);
        return avec;
    }

    /// <summary>Vrai quand les cookies sont ceux d'un compte connecté, et pas seulement d'un visiteur.</summary>
    public static bool EstUneConnexion(IEnumerable<CookieLu> cookies) =>
        cookies.Any(c => c.Nom is "LOGIN_INFO" or "SAPISID" or "__Secure-3PAPISID" && c.Valeur.Length > 0);

    /// <summary>
    /// Le fichier de cookies au format Netscape : une ligne par cookie, sept champs séparés par une tabulation
    /// (domaine, sous-domaines compris, chemin, sécurisé, expiration en secondes Unix, nom, valeur).
    /// </summary>
    public static string FormatNetscape(IEnumerable<CookieLu> cookies)
    {
        var texte = new StringBuilder("# Netscape HTTP Cookie File\n# Écrit par Download Everything, à ne pas partager : il ouvre le compte YouTube.\n\n");
        foreach (var c in cookies)
        {
            // Un nom ou une valeur avec une tabulation ou un saut de ligne casserait le fichier ; aucun cookie de Google n'en a.
            if (c.Nom.Length == 0 || $"{c.Domaine}{c.Chemin}{c.Nom}{c.Valeur}".IndexOfAny(['\t', '\r', '\n']) >= 0) continue;
            var sousDomaines = c.Domaine.StartsWith('.') ? "TRUE" : "FALSE";
            var expiration = c.Expiration is { } date ? new DateTimeOffset(date.ToUniversalTime()).ToUnixTimeSeconds() : 0;
            texte.Append(c.Domaine).Append('\t').Append(sousDomaines).Append('\t').Append(c.Chemin.Length > 0 ? c.Chemin : "/")
                 .Append('\t').Append(c.Securise ? "TRUE" : "FALSE").Append('\t').Append(expiration.ToString(CultureInfo.InvariantCulture))
                 .Append('\t').Append(c.Nom).Append('\t').Append(c.Valeur).Append('\n');
        }
        return texte.ToString();
    }

    /// <summary>Garde les cookies de la session pour yt-dlp. Écrits à côté puis mis en place, jamais à moitié.</summary>
    public static void Enregistrer(IEnumerable<CookieLu> cookies)
    {
        Directory.CreateDirectory(YtDlp.DossierOutils);
        var provisoire = FichierDeCookies + ".partiel";
        File.WriteAllText(provisoire, FormatNetscape(cookies), new UTF8Encoding(false));
        File.Move(provisoire, FichierDeCookies, overwrite: true);
    }

    /// <summary>Oublie le compte : le fichier de cookies est effacé. Le navigateur de connexion efface les siens lui-même.</summary>
    public static void Oublier()
    {
#if !PORTABLE
        if (ParFirefox) Reglages.Ecrire("youtube", "");
#endif
        try
        {
            File.Delete(FichierDeCookies);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Le fichier est peut-être ouvert par un yt-dlp en cours ; il ne sert plus qu'à une vidéo refusée pour son âge.
        }
    }
}
