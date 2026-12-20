using System.Reflection;

[assembly: AssemblyTitle("Loadout")]
[assembly: AssemblyProduct("Loadout")]
[assembly: AssemblyVersion("0.0.0")]

// Remplacé par GitHub Actions à chaque version publiée (voir .github/workflows/release.yml).
// Avec un dépôt vide, la recherche de mise à jour est désactivée.
static class Build
{
    public static readonly string Version = "dev", Repo = "";
}
