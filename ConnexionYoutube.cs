using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace YtDlpInterface;

/// <summary>
/// La fenêtre de connexion à YouTube (Windows seulement, version 1.7). La page de Google s'y affiche dans WebView2, le
/// moteur d'Edge présent sur Windows ; on y tape soi-même son adresse et son mot de passe, que l'application ne voit
/// jamais. Une fois revenue sur YouTube connectée, la fenêtre garde les cookies de la session pour yt-dlp et se ferme.
/// Son navigateur a son propre profil, dans le dossier des outils, à part de celui d'Edge.
/// </summary>
internal sealed class ConnexionYoutube : Window
{
    private static readonly Brush Fond = new SolidColorBrush(Color.FromRgb(0x1B, 0x1B, 0x1B));
    private static readonly Brush Texte = new SolidColorBrush(Color.FromRgb(0xED, 0xED, 0xED));
    private static readonly Brush TexteDoux = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A));
    private static readonly Brush Ambre = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x00));

    private readonly WebView2 _vue;
    private readonly TextBlock _etat = new() { TextWrapping = TextWrapping.Wrap, Foreground = Ambre, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _deconnecter;
    private bool _connecteAuDepart;

    /// <summary>Vrai quand une connexion vient d'être faite ici : le téléchargement refusé peut repartir.</summary>
    public bool NouvelleConnexion { get; private set; }

    /// <summary>Ouvre la fenêtre devant la fenêtre principale. Rend vrai si l'on s'est connecté.</summary>
    /// <param name="raison">Ce qui l'a ouverte, dit en tête (une vidéo refusée), ou null quand on l'ouvre soi-même.</param>
    public static bool Ouvrir(Window parent, string? raison)
    {
        var fenetre = new ConnexionYoutube(raison) { Owner = parent };
        fenetre.ShowDialog();
        return fenetre.NouvelleConnexion;
    }

    private ConnexionYoutube(string? raison)
    {
        Title = "Connexion à YouTube – Download Everything";
        Width = 560;
        Height = 760;
        MinWidth = 420;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Fond;
        Foreground = Texte;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;

        var tete = new StackPanel { Margin = new Thickness(20, 16, 20, 12) };
        tete.Children.Add(new TextBlock
        {
            Text = "CONNEXION À YOUTUBE", FontFamily = new FontFamily("Bahnschrift"), FontStretch = FontStretches.SemiCondensed,
            FontWeight = FontWeights.SemiBold, FontSize = 15, Foreground = Ambre,
        });
        tete.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
            Text = (raison is null ? "" : raison + " ")
                   + "YouTube ne donne les vidéos réservées aux adultes qu'à un compte connecté et majeur. Connectez-vous ci-dessous, "
                   + "sur la page de Google : le mot de passe ne passe que par elle, Download Everything ne le voit jamais. "
                   + "Il garde seulement la session, sur ce PC, et ne s'en sert que pour ces vidéos-là.",
        });
        tete.Children.Add(_etat);

        _vue = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x1B, 0x1B, 0x1B) };

        var pied = new DockPanel { Margin = new Thickness(12, 8, 12, 10), LastChildFill = false };
        _deconnecter = Bouton("Se déconnecter", Deconnecter);
        _deconnecter.Visibility = Visibility.Collapsed;
        pied.Children.Add(_deconnecter);
        if (CompteYoutube.FirefoxPresent)
        {
            var firefox = Bouton("Prendre plutôt la connexion de Firefox", PrendreFirefox);
            firefox.ToolTip = "Si Google refuse la connexion dans cette fenêtre : connectez-vous à YouTube dans Firefox, puis cliquez ici";
            pied.Children.Add(firefox);
        }
        var fermer = Bouton("Fermer", (_, _) => Close());
        fermer.IsCancel = true;
        DockPanel.SetDock(fermer, Dock.Right);
        pied.Children.Add(fermer);

        var mise = new DockPanel();
        DockPanel.SetDock(tete, Dock.Top);
        DockPanel.SetDock(pied, Dock.Bottom);
        mise.Children.Add(tete);
        mise.Children.Add(pied);
        mise.Children.Add(new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x2E, 0x2E)), BorderThickness = new Thickness(0, 1, 0, 1), Child = _vue });
        Content = mise;

        Loaded += async (_, _) =>
        {
            // Les boutons prennent le dessin de ceux de la fenêtre principale (texte seul), qui n'est connu qu'une fois
            // la fenêtre posée devant elle.
            if (Owner?.TryFindResource("BoutonTexte") is Style style)
                foreach (var bouton in pied.Children.OfType<Button>())
                {
                    bouton.Style = style;
                    bouton.ClearValue(BackgroundProperty);
                    bouton.ClearValue(BorderBrushProperty);
                    bouton.ClearValue(PaddingProperty);
                }
            await DemarrerAsync();
        };
    }

    private static Button Bouton(string texte, RoutedEventHandler clic)
    {
        var bouton = new Button
        {
            Content = texte, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0),
            Background = Brushes.Transparent, Foreground = Texte, BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3A)),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        bouton.Click += clic;
        return bouton;
    }

    private void Montrer(string message) => _etat.Text = message;

    private async Task DemarrerAsync()
    {
        try
        {
            var environnement = await CoreWebView2Environment.CreateAsync(null, CompteYoutube.DossierDuNavigateur);
            await _vue.EnsureCoreWebView2Async(environnement);
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or IOException or UnauthorizedAccessException or InvalidOperationException
                                       or System.Runtime.InteropServices.COMException)
        {
            Montrer("Le moteur WebView2 de Windows ne répond pas sur ce PC (" + e.Message + "). "
                    + (CompteYoutube.FirefoxPresent ? "Connectez-vous plutôt à YouTube dans Firefox, puis cliquez sur « Prendre plutôt la connexion de Firefox »."
                                                    : "Il s'installe depuis le site de Microsoft (« WebView2 Runtime »)."));
            return;
        }

        var web = _vue.CoreWebView2;
        web.Settings.AreDevToolsEnabled = false;
        web.Settings.IsStatusBarEnabled = false;
        // Une page qui veut ouvrir une autre fenêtre (l'aide de Google, un second compte) s'ouvre ici même.
        web.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            web.Navigate(e.Uri);
        };
        web.NavigationCompleted += async (_, _) => await VerifierAsync();

        var cookies = await LireAsync();
        _connecteAuDepart = CompteYoutube.EstUneConnexion(cookies);
        if (_connecteAuDepart)
        {
            // Déjà connecté dans cette fenêtre. Le fichier de yt-dlp est refait à neuf, au cas où il aurait été perdu.
            NouvelleConnexion = !File.Exists(CompteYoutube.FichierDeCookies) && !CompteYoutube.ParFirefox;
            Enregistrer(cookies);
            _deconnecter.Visibility = Visibility.Visible;
            Montrer("Ce PC est connecté à YouTube. Si une vidéo reste refusée, YouTube ne tient pas ce compte pour majeur : "
                    + "« Se déconnecter » permet d'en prendre un autre.");
            web.Navigate("https://www.youtube.com/");
        }
        else
        {
            Montrer(CompteYoutube.ParFirefox ? "La connexion de Firefox est utilisée en ce moment. Une connexion faite ici la remplacera." : "");
            web.Navigate(CompteYoutube.PageDeConnexion);
        }
    }

    /// <summary>Après chaque page : revenu sur YouTube avec une session, on la garde et la fenêtre se ferme.</summary>
    private async Task VerifierAsync()
    {
        if (_connecteAuDepart || NouvelleConnexion || _vue.CoreWebView2 is not { } web) return;
        if (!Uri.TryCreate(web.Source, UriKind.Absolute, out var adresse)
            || !adresse.Host.EndsWith("youtube.com", StringComparison.OrdinalIgnoreCase)) return;
        var cookies = await LireAsync();
        if (!CompteYoutube.EstUneConnexion(cookies)) return;
        Enregistrer(cookies);
        NouvelleConnexion = true;
        _deconnecter.Visibility = Visibility.Visible;
        Montrer("Connecté. La fenêtre se ferme, le téléchargement repart.");
        await Task.Delay(1500);
        Close();
    }

    private async Task<List<CookieLu>> LireAsync()
    {
        if (_vue.CoreWebView2 is not { } web) return [];
        var cookies = await web.CookieManager.GetCookiesAsync("https://www.youtube.com");
        return cookies.Select(c => new CookieLu(c.Domain, c.Path, c.IsSecure, c.IsSession ? null : c.Expires, c.Name, c.Value)).ToList();
    }

    private void Enregistrer(List<CookieLu> cookies)
    {
        try
        {
            CompteYoutube.Enregistrer(cookies);
            // Une connexion faite ici passe avant celle de Firefox.
            if (CompteYoutube.ParFirefox) Reglages.Ecrire("youtube", "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Montrer($"La session n'a pas pu être gardée sur ce PC. {e.Message}");
        }
    }

    private void Deconnecter(object sender, RoutedEventArgs e)
    {
        _vue.CoreWebView2?.CookieManager.DeleteAllCookies();
        CompteYoutube.Oublier();
        _connecteAuDepart = false;
        NouvelleConnexion = false;
        _deconnecter.Visibility = Visibility.Collapsed;
        Montrer("Déconnecté : la session est effacée de ce PC. Vous pouvez vous connecter avec un autre compte.");
        _vue.CoreWebView2?.Navigate(CompteYoutube.PageDeConnexion);
    }

    private void PrendreFirefox(object sender, RoutedEventArgs e)
    {
        CompteYoutube.PrendreFirefox();
        NouvelleConnexion = true;
        Close();
    }
}
