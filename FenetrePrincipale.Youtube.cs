using System.Windows;

namespace YtDlpInterface;

/// <summary>
/// Le compte YouTube dans la fenêtre principale (Windows seulement, version 1.7) : le bouton du pied, et la fenêtre de
/// connexion qui s'ouvre d'elle-même après une vidéo refusée pour son âge. La version Linux n'a pas ce fichier : elle
/// prend la session de Firefox, sans fenêtre (voir <see cref="CompteYoutube"/>).
/// </summary>
public partial class FenetrePrincipale
{
    private void MontrerLeCompteYoutube(object? sender = null, RoutedEventArgs? e = null) =>
        BoutonCompteYoutube.Content = !CompteYoutube.EstConnecte ? "Compte _YouTube"
            : CompteYoutube.ParFirefox ? "Compte _YouTube, par Firefox"
            : "Compte _YouTube, connecté";

    private async void OuvrirLeCompteYoutube(object sender, RoutedEventArgs e)
    {
        if (_occupe) return;
        var connecte = ConnexionYoutube.Ouvrir(this, null);
        MontrerLeCompteYoutube();
        if (connecte) Ecrire("Compte YouTube connecté. Il ne sert qu'aux vidéos réservées aux adultes.");
        await Task.CompletedTask;
    }

    /// <summary>
    /// Après un téléchargement refusé pour l'âge de la vidéo : la fenêtre de connexion s'ouvre, et une fois connecté,
    /// ce qui a été refusé repart tout seul (la vidéo seule, ou les manquants de la liste).
    /// </summary>
    private async Task ProposerLaConnexionAYoutubeAsync()
    {
        if (!_proposerLaConnexion || _occupe) return;
        _proposerLaConnexion = false;
        var raison = _limitesDAge > 1 ? $"{_limitesDAge} vidéos ont été refusées pour leur âge."
                   : "Cette vidéo a été refusée pour son âge.";
        var connecte = ConnexionYoutube.Ouvrir(this, raison);
        MontrerLeCompteYoutube();
        if (!connecte) return;
        Ecrire("Compte YouTube connecté. Nouvel essai de ce qui a été refusé.");
        // Laisse la fenêtre de connexion finir de se fermer avant de relancer.
        await Task.Yield();
        if (_aReprendre.Count > 0) ReprendreLesManquants(this, new RoutedEventArgs());
        else Telecharger(this, new RoutedEventArgs());
    }
}
