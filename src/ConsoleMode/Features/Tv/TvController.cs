namespace ConsoleMode.Features.Tv;

internal sealed class TvController
{
    public async Task TurnOnForConsoleAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        if (!settings.TVControl)
        {
            return;
        }

        var ha = new HomeAssistantClient(settings);

        if (await ha.TurnOnAsync(settings.TVEntity).ConfigureAwait(false))
        {
            await DelayAsync(settings.TVStartupSeconds * 1000, cancellationToken).ConfigureAwait(false);
            AppLogger.Info("TV ready.");
        }
        else
        {
            AppLogger.Warn("Failed to turn on TV - continuing.");
        }

        if (!string.IsNullOrWhiteSpace(settings.TVSource))
        {
            var switched = await ha.SelectSourceAsync(settings.TVEntity, settings.TVSource).ConfigureAwait(false);
            if (!switched && !string.IsNullOrWhiteSpace(settings.TVHdmiUri))
            {
                AppLogger.Info("select_source failed, trying play_media...");
                switched = await ha.PlayMediaAsync(settings.TVEntity, settings.TVHdmiUri).ConfigureAwait(false);
            }

            if (!switched)
            {
                AppLogger.Warn("HDMI switch failed - switch manually.");
            }
        }
        else if (!string.IsNullOrWhiteSpace(settings.TVHdmiUri))
        {
            var switched = await ha.PlayMediaAsync(settings.TVEntity, settings.TVHdmiUri).ConfigureAwait(false);
            if (!switched)
            {
                AppLogger.Warn("HDMI switch failed - switch manually.");
            }
        }

        await DelayAsync(1000, cancellationToken).ConfigureAwait(false);
    }

    public async Task RestoreDesktopAsync(AppSettings settings)
    {
        if (!settings.TVControl)
        {
            return;
        }

        var ha = new HomeAssistantClient(settings);

        if (settings.TVAutoHome)
        {
            if (!await ha.SendRemoteHomeAsync(settings.TVEntity).ConfigureAwait(false))
            {
                AppLogger.Warn("send_command failed - skipping home screen.");
            }
        }

        if (settings.TVAutoOff)
        {
            await ha.TurnOffAsync(settings.TVEntity).ConfigureAwait(false);
        }
    }

    private static async Task DelayAsync(int milliseconds, CancellationToken cancellationToken)
    {
        if (milliseconds <= 0)
        {
            return;
        }

        await Task.Delay(milliseconds, cancellationToken).ConfigureAwait(false);
    }
}
