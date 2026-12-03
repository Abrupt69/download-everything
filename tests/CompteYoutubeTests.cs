using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace YtDlpInterface.Tests;

/// <summary>Le compte YouTube de la version 1.7, pour les vidéos réservées aux adultes.</summary>
public class CompteYoutubeTests
{
    [Theory]
    // La ligne exacte relevée le 03/12/2026 sur une vidéo à limite d'âge.
    [InlineData("ERROR: [youtube] Tq92D6wQ1mg: Sign in to confirm your age. This video may be inappropriate for some users. Use --cookies-from-browser or --cookies for the authentication.", true)]
    [InlineData("ERROR: [youtube] abc: This video is age-restricted and only available on YouTube.", true)]
    [InlineData("ERROR: [youtube] abc: Sign in to confirm you’re not a bot. Use --cookies-from-browser or --cookies for the authentication.", false)]
    [InlineData("ERROR: [youtube] K7_7DYwP6rk: This video is unavailable", false)]
    [InlineData("[download] Destination: Page de garde.mp4", false)]
    public void La_limite_d_age_est_reconnue(string ligne, bool attendu) => Assert.Equal(attendu, CompteYoutube.EstUneLimiteDAge(ligne));

    [Fact]
    public void Le_compte_passe_avant_l_adresse()
    {
        var arguments = new List<string> { "--ignore-config", "-f", "b", "--", "https://www.youtube.com/watch?v=abc" };
        var avec = CompteYoutube.AvecLeCompte(arguments, parFirefox: false);
        Assert.Equal(["--ignore-config", "-f", "b", "--cookies", CompteYoutube.FichierDeCookies, "--", "https://www.youtube.com/watch?v=abc"], avec);
        // La liste de départ n'est pas touchée : elle sert encore pour un autre essai.
        Assert.Equal(5, arguments.Count);

        var parFirefox = CompteYoutube.AvecLeCompte(arguments, parFirefox: true);
        Assert.Equal(["--cookies-from-browser", "firefox"], parFirefox.Skip(3).Take(2));
        Assert.Equal("https://www.youtube.com/watch?v=abc", parFirefox[^1]);
    }

    [Fact]
    public void Sans_separateur_le_compte_va_a_la_fin()
    {
        var avec = CompteYoutube.AvecLeCompte(["-s"], parFirefox: false);
        Assert.Equal(["-s", "--cookies", CompteYoutube.FichierDeCookies], avec);
    }

    [Fact]
    public void Le_fichier_de_cookies_suit_le_format_netscape()
    {
        var expiration = new DateTime(2027, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var texte = CompteYoutube.FormatNetscape(
        [
            new CookieLu(".youtube.com", "/", true, expiration, "SAPISID", "abc/def"),
            new CookieLu("www.youtube.com", "", false, null, "PREF", "hl=fr"),
            new CookieLu(".youtube.com", "/", true, null, "CASSE", "une\ttabulation"),
        ]);
        var lignes = texte.Split('\n');
        Assert.Equal("# Netscape HTTP Cookie File", lignes[0]);
        Assert.Contains(".youtube.com\tTRUE\t/\tTRUE\t1811851200\tSAPISID\tabc/def", lignes);
        // Un cookie propre à l'hôte ne vaut pas pour les sous-domaines ; un cookie de session expire à 0.
        Assert.Contains("www.youtube.com\tFALSE\t/\tFALSE\t0\tPREF\thl=fr", lignes);
        Assert.DoesNotContain(lignes, l => l.Contains("CASSE"));
    }

    [Fact]
    public void Seul_un_compte_connecte_compte()
    {
        Assert.False(CompteYoutube.EstUneConnexion([new CookieLu(".youtube.com", "/", true, null, "VISITOR_INFO1_LIVE", "x")]));
        Assert.False(CompteYoutube.EstUneConnexion([new CookieLu(".youtube.com", "/", true, null, "LOGIN_INFO", "")]));
        Assert.True(CompteYoutube.EstUneConnexion([new CookieLu(".youtube.com", "/", true, null, "LOGIN_INFO", "AFmmF2sw")]));
        Assert.True(CompteYoutube.EstUneConnexion([new CookieLu(".youtube.com", "/", true, null, "SAPISID", "x")]));
    }
}

/// <summary>Avec le vrai yt-dlp du poste. Demande Internet ; se saute de lui-même sans yt-dlp ou sans réseau.</summary>
public class CompteYoutubeEnVraiTests(ITestOutputHelper sortie)
{
    // Vidéo réservée aux adultes, refusée sans compte (relevé le 03/12/2026), et courte vidéo publique ordinaire.
    private const string VideoAvecLimiteDAge = "https://www.youtube.com/watch?v=Tq92D6wQ1mg";
    private const string VideoOrdinaire = "https://www.youtube.com/watch?v=bjJ6hG782Rw";

    private async Task<(int Code, string Sortie)> Simuler(IEnumerable<string> arguments)
    {
        var demarrage = YtDlp.Preparer(YtDlp.Trouver()!, arguments);
        using var processus = Process.Start(demarrage)!;
        var lecture = processus.StandardOutput.ReadToEndAsync();
        var erreurs = processus.StandardError.ReadToEndAsync();
        await processus.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(2));
        var tout = await lecture + await erreurs;
        sortie.WriteLine(tout);
        return (processus.ExitCode, tout);
    }

    private static List<string> Base(string adresse)
    {
        var arguments = new List<string> { "--ignore-config", "--simulate", "--encoding", "utf-8" };
        if (YtDlp.TrouverComplements().Deno is { } deno) arguments.AddRange(["--js-runtimes", $"deno:{deno}"]);
        arguments.AddRange(["--", adresse]);
        return arguments;
    }

    [Fact]
    public async Task Le_refus_de_youtube_est_reconnu_comme_une_limite_d_age()
    {
        if (YtDlp.Trouver() is null) return;
        var (code, texte) = await Simuler(Base(VideoAvecLimiteDAge));
        if (code == 0 || texte.Contains("Unable to download", StringComparison.Ordinal)) return;   // pas de réseau, ou vidéo devenue libre
        Assert.Contains(texte.Split('\n'), CompteYoutube.EstUneLimiteDAge);
    }

    [Fact]
    public async Task Yt_dlp_lit_le_fichier_de_cookies_ecrit_par_l_application()
    {
        if (YtDlp.Trouver() is null) return;
        var dossier = Directory.CreateTempSubdirectory("de-cookies-").FullName;
        try
        {
            var fichier = Path.Combine(dossier, "cookies.txt");
            File.WriteAllText(fichier, CompteYoutube.FormatNetscape(
            [
                new CookieLu(".youtube.com", "/", true, DateTime.UtcNow.AddDays(30), "PREF", "hl=fr&tz=Europe.Paris"),
                new CookieLu("www.youtube.com", "/", false, null, "ESSAI", "1"),
            ]));
            var arguments = Base(VideoOrdinaire);
            arguments.InsertRange(arguments.IndexOf("--"), ["--cookies", fichier]);
            var (code, texte) = await Simuler(arguments);
            if (code != 0 && texte.Contains("Unable to download", StringComparison.Ordinal)) return;   // pas de réseau
            Assert.Equal(0, code);
            Assert.DoesNotContain("invalid Netscape format cookies file", texte, StringComparison.OrdinalIgnoreCase);
            // yt-dlp réécrit le fichier en partant : il reste au format attendu.
            Assert.StartsWith("# Netscape HTTP Cookie File", File.ReadAllText(fichier));
        }
        finally
        {
            Directory.Delete(dossier, true);
        }
    }
}
