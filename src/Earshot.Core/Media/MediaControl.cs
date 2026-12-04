using Windows.Media.Control;

namespace Earshot.Core.Media;

/// <summary>Pauses and resumes whatever is playing (Spotify, YouTube in the browser, etc.).</summary>
public static class MediaControl
{
    public static async Task<bool> IsPlayingAsync()
    {
        var session = await CurrentAsync();
        return session?.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
    }

    /// <summary>Pauses if something is playing. Returns true when it paused something.</summary>
    public static async Task<bool> PauseIfPlayingAsync()
    {
        var session = await CurrentAsync();
        if (session?.GetPlaybackInfo().PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            return false;
        return await session.TryPauseAsync();
    }

    public static async Task<bool> PlayAsync()
    {
        var session = await CurrentAsync();
        return session is not null && await session.TryPlayAsync();
    }

    private static async Task<GlobalSystemMediaTransportControlsSession?> CurrentAsync()
    {
        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            return manager.GetCurrentSession();
        }
        catch
        {
            return null;
        }
    }
}
