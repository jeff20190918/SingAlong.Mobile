namespace SingAlong.Mobile;

internal static class AppVersion
{
    public const string Current = "0.2.58";
    public const int Build = 258;
    public const string RepositoryUrl = "https://github.com/jeff20190918/SingAlong.Mobile";
    public const string ReleasesUrl = RepositoryUrl + "/releases";
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/jeff20190918/SingAlong.Mobile/releases/latest";

    public static bool IsNewer(string candidate, string current)
    {
        return Version.TryParse(candidate.TrimStart('v', 'V'), out var latest)
            && Version.TryParse(current.TrimStart('v', 'V'), out var installed)
            && latest > installed;
    }
}
