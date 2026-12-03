using Xunit;

namespace YtDlpInterface.Tests;

/// <summary>Les réglages de la version 1.6 : extrait, sous-titres, chapitres, passages sponsorisés, recherche par mots.</summary>
public class OptionsTests
{
    private static readonly Complements AvecFfmpeg = new(@"C:\outils\ffmpeg.exe", null);
    private static readonly Complements SansFfmpeg = new(null, null);

    private static Demande Son(string adresse = "https://www.youtube.com/watch?v=abc") =>
        new(adresse, AudioSeul: true, Format: "mp3", Qualite: "", Dossier: @"C:\Musique", PrefixeDeNom: "");

    private static Demande Video(string format = "mp4") =>
        new("https://www.youtube.com/watch?v=abc", AudioSeul: false, Format: format, Qualite: "720", Dossier: @"C:\Videos", PrefixeDeNom: "");

    private static string Apres(List<string> arguments, string option) => arguments[arguments.IndexOf(option) + 1];

    private static string ModeleDuFichier(List<string> arguments) =>
        arguments.Select((a, i) => (a, i)).Where(x => x.a == "-o" && !arguments[x.i + 1].StartsWith("chapter:")).Select(x => arguments[x.i + 1]).Single();

    // ───────────────────────────── temps

    [Theory]
    [InlineData("90", 90)]
    [InlineData("1:30", 90)]
    [InlineData(" 1:02:03 ", 3723)]
    [InlineData("0:05", 5)]
    [InlineData("12,5", 12.5)]
    [InlineData("1:07.5", 67.5)]
    public void Temps_lisibles(string texte, double secondes)
    {
        Assert.True(YtDlp.LireTemps(texte, out var temps));
        Assert.Equal(secondes, temps!.Value.TotalSeconds, 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Temps_vide_veut_dire_pas_de_limite(string texte)
    {
        Assert.True(YtDlp.LireTemps(texte, out var temps));
        Assert.Null(temps);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1:75")]
    [InlineData("1:2:3:4")]
    [InlineData("-5")]
    [InlineData("1.5:30")]
    public void Temps_illisibles(string texte) => Assert.False(YtDlp.LireTemps(texte, out _));

    [Theory]
    [InlineData(45, "45s")]
    [InlineData(90, "1m30")]
    [InlineData(3723, "1h02m03")]
    public void Temps_dans_un_nom(int secondes, string attendu) => Assert.Equal(attendu, YtDlp.TempsLisible(TimeSpan.FromSeconds(secondes)));

    // ───────────────────────────── extrait

    [Fact]
    public void Sans_reglage_rien_ne_change()
    {
        var arguments = YtDlp.ArgumentsTelechargement(Son(), AvecFfmpeg);
        Assert.DoesNotContain("--download-sections", arguments);
        Assert.DoesNotContain("--split-chapters", arguments);
        Assert.DoesNotContain("--sponsorblock-remove", arguments);
        Assert.DoesNotContain("--write-auto-subs", arguments);
        Assert.Equal("%(artist&{} - |)s%(track,title)s.%(ext)s", ModeleDuFichier(arguments));
    }

    [Fact]
    public void Extrait_du_son()
    {
        var demande = Son() with { Debut = TimeSpan.FromSeconds(90), Fin = TimeSpan.FromSeconds(165) };
        var arguments = YtDlp.ArgumentsTelechargement(demande, AvecFfmpeg);
        Assert.Equal("*90-165", Apres(arguments, "--download-sections"));
        // Le son aussi est recalé au point de coupe : sans cela YouTube rendait 20 secondes au lieu de 10.
        Assert.Contains("--force-keyframes-at-cuts", arguments);
        Assert.EndsWith(" (extrait 1m30-2m45).%(ext)s", ModeleDuFichier(arguments));
    }

    [Fact]
    public void Extrait_de_video_coupe_a_l_image_pres()
    {
        var arguments = YtDlp.ArgumentsTelechargement(Video() with { Debut = TimeSpan.FromSeconds(12.5) }, AvecFfmpeg);
        Assert.Equal("*12.5-inf", Apres(arguments, "--download-sections"));
        Assert.Contains("--force-keyframes-at-cuts", arguments);
        Assert.EndsWith(" (extrait 12s-fin).%(ext)s", ModeleDuFichier(arguments));
    }

    [Fact]
    public void Extrait_jusqu_a_une_fin()
    {
        var arguments = YtDlp.ArgumentsTelechargement(Son() with { Fin = TimeSpan.FromSeconds(30) }, AvecFfmpeg);
        Assert.Equal("*0-30", Apres(arguments, "--download-sections"));
        Assert.EndsWith(" (extrait 0s-30s).%(ext)s", ModeleDuFichier(arguments));
    }

    [Fact]
    public void Sans_ffmpeg_les_options_sont_ignorees_plutot_que_d_echouer()
    {
        var demande = Video() with { Debut = TimeSpan.FromSeconds(5), SousTitres = "fr", SansPubs = true };
        var arguments = YtDlp.ArgumentsTelechargement(demande, SansFfmpeg);
        Assert.DoesNotContain("--download-sections", arguments);
        Assert.DoesNotContain("--write-auto-subs", arguments);
        Assert.DoesNotContain("--sponsorblock-remove", arguments);
    }

    // ───────────────────────────── sous-titres

    [Fact]
    public void Sous_titres_francais_integres_au_mp4()
    {
        var arguments = YtDlp.ArgumentsTelechargement(Video() with { SousTitres = "fr" }, AvecFfmpeg);
        Assert.DoesNotContain("--write-subs", arguments);   // sinon les .vtt restent à côté
        Assert.Contains("--write-auto-subs", arguments);
        Assert.Equal("fr,fr-FR,fr-CA", Apres(arguments, "--sub-langs"));
        Assert.Contains("--embed-subs", arguments);
        // Un refus des sous-titres ne doit pas faire perdre la vidéo.
        Assert.Contains("--ignore-errors", arguments);
    }

    [Fact]
    public void Deux_langues()
    {
        var arguments = YtDlp.ArgumentsTelechargement(Video("mkv") with { SousTitres = "fr,en" }, AvecFfmpeg);
        Assert.Equal("fr,fr-FR,fr-CA,en,en-US,en-GB", Apres(arguments, "--sub-langs"));
        Assert.Contains("--embed-subs", arguments);
    }

    [Theory]
    [InlineData("avi")]
    [InlineData("flv")]
    [InlineData("")]
    public void Sous_titres_a_cote_quand_le_format_ne_les_porte_pas(string format)
    {
        var arguments = YtDlp.ArgumentsTelechargement(Video(format) with { SousTitres = "en" }, AvecFfmpeg);
        Assert.DoesNotContain("--embed-subs", arguments);
        Assert.Contains("--write-subs", arguments);
        Assert.Equal("srt", Apres(arguments, "--convert-subs"));
    }

    [Fact]
    public void Pas_de_sous_titres_pour_un_son()
    {
        var arguments = YtDlp.ArgumentsTelechargement(Son() with { SousTitres = "fr" }, AvecFfmpeg);
        Assert.DoesNotContain("--write-auto-subs", arguments);
        Assert.DoesNotContain("--ignore-errors", arguments);
    }

    [Fact]
    public void La_liste_des_sous_titres_commence_par_aucun() => Assert.Equal("", YtDlp.SousTitres[0].Valeur);

    // ───────────────────────────── chapitres

    [Fact]
    public void Un_fichier_par_chapitre_dans_un_dossier_au_nom_du_son()
    {
        var arguments = YtDlp.ArgumentsTelechargement(Son() with { Chapitres = true }, AvecFfmpeg);
        Assert.Contains("--split-chapters", arguments);
        Assert.Contains("chapter:%(artist&{} - |)s%(track,title)s/%(section_number)02d - %(section_title)s.%(ext)s", arguments);
    }

    [Fact]
    public void Chapitres_d_un_extrait_dans_le_dossier_de_l_extrait()
    {
        var demande = Son() with { Chapitres = true, Fin = TimeSpan.FromSeconds(60) };
        var arguments = YtDlp.ArgumentsTelechargement(demande, AvecFfmpeg);
        Assert.Contains("chapter:%(artist&{} - |)s%(track,title)s (extrait 0s-1m00)/%(section_number)02d - %(section_title)s.%(ext)s", arguments);
    }

    [Fact]
    public void Pas_de_chapitres_en_video()
    {
        var arguments = YtDlp.ArgumentsTelechargement(Video() with { Chapitres = true }, AvecFfmpeg);
        Assert.DoesNotContain("--split-chapters", arguments);
    }

    [Fact]
    public void Les_morceaux_remplacent_le_fichier_entier()
    {
        var dossier = Directory.CreateTempSubdirectory("de-chapitres-").FullName;
        try
        {
            var entier = Path.Combine(dossier, "Album.mp3");
            File.WriteAllText(entier, "x");
            Directory.CreateDirectory(Path.Combine(dossier, "Album"));
            foreach (var n in new[] { "02 - Deux.mp3", "01 - Un.mp3", "01 - Un.jpg" }) File.WriteAllText(Path.Combine(dossier, "Album", n), "x");
            var seul = Path.Combine(dossier, "Sans chapitres.mp3");
            File.WriteAllText(seul, "x");

            var resultat = YtDlp.RemplacerParLesChapitres([entier, seul]);

            Assert.Equal(["01 - Un.mp3", "02 - Deux.mp3", "Sans chapitres.mp3"], resultat.Select(f => Path.GetFileName(f)!).ToArray());
            Assert.False(File.Exists(entier));
            Assert.True(File.Exists(seul));
        }
        finally
        {
            Directory.Delete(dossier, true);
        }
    }

    // ───────────────────────────── passages sponsorisés

    [Fact]
    public void Sans_pubs_en_video()
    {
        var arguments = YtDlp.ArgumentsTelechargement(Video() with { SansPubs = true }, AvecFfmpeg);
        Assert.Equal("sponsor,selfpromo,interaction", Apres(arguments, "--sponsorblock-remove"));
    }

    [Fact]
    public void Sans_pubs_en_son_retire_aussi_les_passages_non_musicaux()
    {
        var arguments = YtDlp.ArgumentsTelechargement(Son() with { SansPubs = true }, AvecFfmpeg);
        Assert.Equal("sponsor,selfpromo,interaction,music_offtopic", Apres(arguments, "--sponsorblock-remove"));
    }

    // ───────────────────────────── recherche par mots

    [Theory]
    [InlineData("daft punk one more time", "daft punk one more time")]
    [InlineData("  Stromae   Alors on danse ", "Stromae Alors on danse")]
    [InlineData("rapport.pdf", "rapport.pdf")]
    public void Des_mots_sont_une_recherche(string texte, string requete)
    {
        Assert.True(YtDlp.EstUneRecherche(texte, out var lue));
        Assert.Equal(requete, lue);
        Assert.Equal("ytsearch1:" + requete, YtDlp.AdresseDeRecherche(lue));
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=abc")]
    [InlineData("regarde https://youtu.be/abc")]
    [InlineData("www.youtube.com/watch?v=abc")]
    [InlineData("ftp://serveur/fichier")]
    [InlineData(@"C:\Users\moi\video.mp4")]
    [InlineData("")]
    [InlineData("a")]
    public void Une_adresse_ou_rien_n_est_pas_une_recherche(string texte) => Assert.False(YtDlp.EstUneRecherche(texte, out _));

    [Fact]
    public void La_recherche_reste_apres_le_separateur_d_options()
    {
        // Des mots qui commencent par un tiret ne doivent jamais être lus comme une option de yt-dlp.
        var arguments = YtDlp.ArgumentsTelechargement(Son(YtDlp.AdresseDeRecherche("--exec calc")), AvecFfmpeg);
        Assert.Equal("--", arguments[^2]);
        Assert.Equal("ytsearch1:--exec calc", arguments[^1]);
    }
}
