using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace YtDlpInterface.Tests;

/// <summary>
/// Les réglages de la 1.6 essayés avec le vrai yt-dlp, le vrai ffmpeg et le vrai Deno du poste (dossier des outils de
/// l'application), sur une vidéo publique de 45 secondes qui a cinq chapitres et des sous-titres anglais.
/// Sans yt-dlp ou sans Internet, chaque essai se termine sans rien vérifier.
/// </summary>
public class EnVraiTests(ITestOutputHelper sortie)
{
    private const string VideoACinqChapitres = "https://www.youtube.com/watch?v=bjJ6hG782Rw";

    private static Complements Outils() => YtDlp.TrouverComplements();

    private async Task<(int Code, List<string> Fichiers)> Lancer(Demande demande)
    {
        var trace = Path.Combine(demande.Dossier, "trace.txt");
        var demarrage = YtDlp.Preparer(YtDlp.Trouver()!, YtDlp.ArgumentsTelechargement(demande, Outils(), trace));
        using var processus = Process.Start(demarrage)!;
        var lecture = processus.StandardOutput.ReadToEndAsync();
        var erreurs = processus.StandardError.ReadToEndAsync();
        await processus.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(4));
        sortie.WriteLine(await lecture);
        sortie.WriteLine(await erreurs);
        return (processus.ExitCode, YtDlp.LireLaTrace(trace));
    }

    private static bool Pret() => YtDlp.Trouver() is not null && Outils().Ffmpeg is not null && Outils().Deno is not null;

    private static string Ffprobe() => Path.Combine(Path.GetDirectoryName(Outils().Ffmpeg)!, "ffprobe.exe");

    /// <summary>Ce que ffprobe dit d'un fichier : la durée, et une ligne par piste (« video », « audio », « subtitle »).</summary>
    private static (double Duree, List<string> Pistes) Examiner(string fichier)
    {
        var demarrage = new ProcessStartInfo(Ffprobe()) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "-v", "error", "-show_entries", "format=duration:stream=codec_type", "-of", "csv=p=0", fichier })
            demarrage.ArgumentList.Add(a);
        using var p = Process.Start(demarrage)!;
        var lignes = p.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        p.WaitForExit();
        var duree = lignes.Select(l => double.TryParse(l, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : -1)
            .FirstOrDefault(d => d >= 0, -1);
        return (duree, lignes.Where(l => !char.IsDigit(l[0])).ToList());
    }

    private static string Dossier() => Directory.CreateTempSubdirectory("de-en-vrai-").FullName;

    [Fact]
    public async Task Un_son_decoupe_en_chapitres()
    {
        if (!Pret()) return;
        var dossier = Dossier();
        var demande = new Demande(VideoACinqChapitres, true, "mp3", "", dossier, "") { Chapitres = true, SansPubs = true };
        var (code, fichiers) = await Lancer(demande);
        if (code != 0 && fichiers.Count == 0) return;   // pas de réseau, ou YouTube qui refuse : rien à juger

        var morceaux = YtDlp.RemplacerParLesChapitres(fichiers);
        Assert.Equal(5, morceaux.Count);
        Assert.StartsWith("01 - Introduction", Path.GetFileName(morceaux[0]));
        Assert.All(morceaux, m => Assert.Equal(".mp3", Path.GetExtension(m)));
        Assert.False(File.Exists(fichiers[0]));
        Assert.InRange(Examiner(morceaux[0]).Duree, 2, 4.5);
        Directory.Delete(dossier, true);
    }

    [Fact]
    public async Task Un_extrait_de_son()
    {
        if (!Pret()) return;
        var dossier = Dossier();
        var demande = new Demande(VideoACinqChapitres, true, "mp3", "", dossier, "") { Debut = TimeSpan.FromSeconds(10), Fin = TimeSpan.FromSeconds(20) };
        var (code, fichiers) = await Lancer(demande);
        if (code != 0 && fichiers.Count == 0) return;

        var fichier = Assert.Single(fichiers);
        Assert.EndsWith("(extrait 10s-20s).mp3", fichier);
        Assert.InRange(Examiner(fichier).Duree, 9, 11.5);
        Directory.Delete(dossier, true);
    }

    [Fact]
    public async Task Une_video_avec_ses_sous_titres_dedans()
    {
        if (!Pret()) return;
        var dossier = Dossier();
        var demande = new Demande(VideoACinqChapitres, false, "mp4", "360", dossier, "") { SousTitres = "en" };
        var (code, fichiers) = await Lancer(demande);
        if (code != 0 && fichiers.Count == 0) return;

        var fichier = Assert.Single(fichiers);
        var (_, pistes) = Examiner(fichier);
        Assert.Contains("video", pistes);
        Assert.Contains("subtitle", pistes);
        // Intégrés, ils ne traînent pas à côté.
        Assert.Empty(Directory.GetFiles(dossier, "*.vtt"));
        Directory.Delete(dossier, true);
    }

    [Fact]
    public async Task Des_mots_a_la_place_d_une_adresse()
    {
        if (!Pret()) return;
        var dossier = Dossier();
        // Cinq secondes seulement : quel que soit le premier résultat, l'essai reste court.
        var demande = new Demande(YtDlp.AdresseDeRecherche("Create Video Chapters Timestamps Timecodes In Under 45 Seconds"), true, "mp3", "", dossier, "")
            { Fin = TimeSpan.FromSeconds(5) };
        var (code, fichiers) = await Lancer(demande);
        if (code != 0 && fichiers.Count == 0) return;

        var fichier = Assert.Single(fichiers);
        Assert.InRange(Examiner(fichier).Duree, 4, 6.5);
        Directory.Delete(dossier, true);
    }
}
