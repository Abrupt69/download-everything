using System.Windows.Media.Imaging;

namespace YtDlpInterface;

/// <summary>
/// Un logo .ico affiché net. Sans cela, WPF prend la première image du fichier, la 16 × 16, et l'agrandit : le logo
/// paraît pixelisé (constaté le 03/12/2026). Ici on prend la plus petite image au moins deux fois plus grande que la
/// place à remplir (écrans à 150 ou 200 %), réduite ensuite en haute qualité.
/// </summary>
public static class Logo
{
    public static BitmapSource Charger(string chemin, double taille)
    {
        var decodeur = BitmapDecoder.Create(new Uri($"pack://application:,,,/{chemin}"),
                                            BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var images = decodeur.Frames.OrderBy(f => f.PixelWidth).ToList();
        var image = images.FirstOrDefault(f => f.PixelWidth >= taille * 2) ?? images[^1];
        image.Freeze();
        return image;
    }
}
