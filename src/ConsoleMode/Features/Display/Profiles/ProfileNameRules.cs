namespace ConsoleMode.Features.Display.Profiles;

internal static class ProfileNameRules
{
    public static bool TryNormalize(string? rawName, out string name, out string? errorKey)
    {
        name = rawName?.Trim() ?? string.Empty;
        errorKey = null;

        if (name.Length == 0)
        {
            errorKey = "ProfileNameRequired";
            return false;
        }

        if (name.Length > 100 ||
            name is "." or ".." ||
            name.EndsWith(' ') ||
            name.EndsWith('.') ||
            name.Any(char.IsControl))
        {
            errorKey = "ProfileNameInvalid";
            return false;
        }

        return true;
    }
}
