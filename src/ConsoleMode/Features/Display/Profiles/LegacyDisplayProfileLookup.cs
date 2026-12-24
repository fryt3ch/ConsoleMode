namespace ConsoleMode.Features.Display.Profiles;

internal static class LegacyDisplayProfileLookup
{
    public static DisplayModeModel? FindMode(
        DisplayProfileFile profile,
        uint index,
        uint id,
        uint infoType)
    {
        if (index < profile.Modes.Count)
        {
            var byIndex = profile.Modes[(int)index];
            if (byIndex.InfoType == infoType)
            {
                return byIndex;
            }
        }

        return profile.Modes.FirstOrDefault(mode => mode.InfoType == infoType && mode.Id == id);
    }
}
