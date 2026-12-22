using System;
using System.Linq;
using System.Threading.Tasks;
using Windows.Media.Control;
using Windows.Foundation;

namespace Lyra
{
    internal sealed class Track
    {
        public string Title = "", Artist = "", Album = "";
        public double Duration, Position, Rate = 1;
        public DateTimeOffset Timestamp;
        public bool Playing;
        public string Key { get { return Title + "\n" + Artist + "\n" + Album; } }
    }

    internal sealed class SpotifyReader
    {
        private GlobalSystemMediaTransportControlsSessionManager manager;

        public static bool IsSpotify(string id)
        {
            return !String.IsNullOrEmpty(id) &&
                (id.StartsWith("SpotifyAB.SpotifyMusic_", StringComparison.OrdinalIgnoreCase)
                || String.Equals(id, "Spotify", StringComparison.OrdinalIgnoreCase)
                || String.Equals(id, "Spotify.exe", StringComparison.OrdinalIgnoreCase)
                || id.EndsWith(@"\Spotify.exe", StringComparison.OrdinalIgnoreCase));
        }

        private static Task<T> Complete<T>(IAsyncOperation<T> operation)
        {
            var source = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            operation.Completed = delegate(IAsyncOperation<T> sender, AsyncStatus status) {
                try { source.TrySetResult(sender.GetResults()); }
                catch (Exception error) { source.TrySetException(error); }
            };
            return source.Task;
        }

        public async Task<Track> ReadAsync()
        {
            try
            {
                if (manager == null)
                    manager = await Complete(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                var session = manager.GetSessions()
                    .Where(s => IsSpotify(s.SourceAppUserModelId))
                    .OrderByDescending(s => s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    .FirstOrDefault();
                return session == null ? null : await ReadSessionAsync(session);
            }
            catch { manager = null; throw; }
        }

        internal static async Task<Track> ReadSessionAsync(GlobalSystemMediaTransportControlsSession session)
        {
            var meta = await Complete(session.TryGetMediaPropertiesAsync());
            if (meta == null || String.IsNullOrWhiteSpace(meta.Title)) return null;
            var info = session.GetPlaybackInfo();
            var time = session.GetTimelineProperties();
            return new Track {
                Title = meta.Title.Trim(), Artist = (meta.Artist ?? "").Trim(), Album = (meta.AlbumTitle ?? "").Trim(),
                Playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                Rate = info.PlaybackRate.GetValueOrDefault(1),
                Duration = (time.EndTime - time.StartTime).TotalSeconds,
                Position = Math.Max(0, (time.Position - time.StartTime).TotalSeconds),
                Timestamp = time.LastUpdatedTime
            };
        }
    }

    // Spotify can leave the same position sample in place across many polls.
    internal sealed class SongClock
    {
        Track last;
        double anchor;
        DateTimeOffset readAt;
        public double PositionAt(DateTimeOffset now)
        {
            if (last == null) return 0;
            double position = anchor;
            if (last.Playing) position += Math.Max(0, (now - readAt).TotalSeconds) * last.Rate;
            return last.Duration > 0 ? Math.Min(position, last.Duration) : position;
        }
        public void Update(Track track, DateTimeOffset now)
        {
            bool same = last != null && track.Key == last.Key;
            bool fresh = !same || track.Timestamp != last.Timestamp || track.Position != last.Position;
            double elapsed = (now - track.Timestamp).TotalSeconds;
            if (fresh)
            {
                anchor = track.Position;
                if (track.Playing && elapsed >= 0 && elapsed < 86400 &&
                    (track.Duration <= 0 || elapsed + anchor <= track.Duration + 2))
                    anchor += elapsed * track.Rate;
            }
            else anchor = PositionAt(now);
            readAt = now;
            last = track;
        }
    }
}
