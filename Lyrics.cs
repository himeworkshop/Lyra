using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Lyra
{
    internal sealed class Verse
    {
        public double At;
        public string Text;
    }

    internal sealed class Sheet
    {
        public Verse[] Lines = new Verse[0];
        public string Plain = "";
        public bool Instrumental;
        public bool IsJapanese;
        public bool Available { get { return Lines.Length != 0 || Plain.Length > 0 || Instrumental; } }
        readonly Dictionary<string,RubyPart[]> readings = new Dictionary<string,RubyPart[]>();
        public RubyPart[] Parts(string text)
        {
            RubyPart[] result;
            if (!readings.TryGetValue(text, out result)) readings[text] = result = Furigana.Analyze(text);
            return result;
        }
        static readonly Regex Stamp = new Regex(@"\[(\d{1,3}):([0-5]?\d)(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);
        static readonly Regex Shift = new Regex(@"\[offset:\s*([+-]?\d{1,7})\s*\]", RegexOptions.IgnoreCase);
        static readonly Regex WordTime = new Regex(@"<\d{1,3}:\d{1,2}(?:\.\d{1,3})?>");
        public static Sheet Parse(string lrc, string plain)
        {
            lrc = (lrc ?? "").TrimStart('\uFEFF');
            var offset = Shift.Match(lrc);
            double correction = offset.Success ? int.Parse(offset.Groups[1].Value) * .001 : 0;
            var lines = new List<Verse>();
            foreach (string raw in lrc.Split('\n'))
            {
                var times = Stamp.Matches(raw);
                if (times.Count == 0) continue;
                string text = WordTime.Replace(Stamp.Replace(raw, ""), "").Trim();
                foreach (Match time in times)
                {
                    double at = int.Parse(time.Groups[1].Value) * 60 + int.Parse(time.Groups[2].Value)
                        + int.Parse(time.Groups[3].Value.PadRight(3, '0')) * .001 - correction;
                    lines.Add(new Verse { At = at, Text = text });
                }
            }
            var output = new Sheet { Plain = (plain ?? "").Trim(), IsJapanese = Furigana.HasKana(lrc) || Furigana.HasKana(plain) };
            if (lines.Any(line => line.Text.Length > 0))
            {
                output.Lines = lines.OrderBy(l => l.At).GroupBy(l => l.At).Select(g =>
                    new Verse { At = g.Key, Text = String.Join("\n", g.Select(l => l.Text).Where(t => t.Length > 0).Distinct()) }).ToArray();
            }
            else if (output.Plain.Length == 0 && lines.Count == 0) output.Plain = lrc.Trim();
            return output;
        }

        public int IndexAt(double seconds)
        {
            int lo = 0, hi = Lines.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (Lines[mid].At <= seconds) lo = mid + 1;
                else hi = mid;
            }
            return lo - 1;
        }

        public string After(int index)
        {
            for (int i = index + 1; i < Lines.Length; i++)
                if (Lines[i].Text.Length > 0) return Lines[i].Text;
            return "";
        }

        public static Sheet Demo()
        {
            return Parse("[00:00.00]把晚風寫進一首歌\n[00:04.50]讓星光落在你的窗邊\n[00:09.00]城市慢慢安靜下來\n[00:13.50]我聽見海浪的節拍\n[00:18.00]月亮停在屋頂的那一端\n[00:22.50]陪你等天亮", "");
        }
    }

    internal sealed class LyricRecord
    {
        public string trackName { get; set; }
        public string artistName { get; set; }
        public string albumName { get; set; }
        public double? duration { get; set; }
        public bool instrumental { get; set; }
        public string syncedLyrics { get; set; }
        public string plainLyrics { get; set; }
        public Sheet ToSheet()
        {
            var sheet = Sheet.Parse(syncedLyrics, plainLyrics);
            sheet.Instrumental = instrumental && sheet.Lines.Length == 0;
            return sheet;
        }
    }

    internal sealed class SlowDownException : Exception { }

    internal sealed class LyricsClient
    {
        static readonly HttpClient http = CreateClient();
        static readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        static DateTime nextRequest, limitedUntil;
        static HttpClient CreateClient()
        {
            var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.Deflate | DecompressionMethods.GZip };
            var client = new HttpClient(handler) {
                BaseAddress = new Uri("https://lrclib.net/api/"),
                Timeout = TimeSpan.FromSeconds(9), MaxResponseContentBufferSize = 4 * 1024 * 1024
            };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "LyraDesktop/" +
                typeof(LyricsClient).Assembly.GetName().Version.ToString(3) + " (Windows; https://github.com/himeworkshop/Lyra)");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
            return client;
        }

        static async Task<T> Request<T>(string path, CancellationToken token) where T : class
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (limitedUntil > DateTime.UtcNow) throw new SlowDownException();
                var delay = nextRequest - DateTime.UtcNow;
                if (delay.TotalMilliseconds > 0) await Task.Delay(delay, token).ConfigureAwait(false);
                using (var response = await http.GetAsync(path, token).ConfigureAwait(false))
                {
                    if ((int)response.StatusCode == 429 || (int)response.StatusCode == 503)
                    {
                        var retry = response.Headers.RetryAfter;
                        double seconds = 30;
                        if (retry != null && retry.Delta.HasValue) seconds = retry.Delta.Value.TotalSeconds;
                        else if (retry != null && retry.Date.HasValue) seconds = (retry.Date.Value - DateTimeOffset.UtcNow).TotalSeconds;
                        limitedUntil = DateTime.UtcNow.AddSeconds(Math.Max(1, seconds) * (1.02 + new Random().NextDouble() * .18));
                        throw new SlowDownException();
                    }
                    if (response.StatusCode == HttpStatusCode.NotFound || response.StatusCode == HttpStatusCode.BadRequest) return null;
                    response.EnsureSuccessStatusCode();
                    var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    return new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.Deserialize<T>(json);
                }
            }
            finally { nextRequest = DateTime.UtcNow.AddMilliseconds(300); gate.Release(); }
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        static extern int LCMapStringEx(string locale, uint flags, string src, int length, StringBuilder dest, int size, IntPtr version, IntPtr reserved, IntPtr sort);
        static string Simplify(string s)
        {
            var text = new StringBuilder(s.Length + 4);
            return LCMapStringEx("zh-CN", 0x02000000, s, -1, text, text.Capacity, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) > 0 ? text.ToString() : s;
        }
        static string Normalize(string s)
        {
            return Regex.Replace(Simplify(s ?? "").Normalize(NormalizationForm.FormKC).ToLowerInvariant(), @"[\s\p{P}]+", "");
        }
        static string Lead(string artist)
        {
            return Regex.Split(artist ?? "", @"[,，;、]|\s+(?:feat\.?|ft\.?|&|x)\s+", RegexOptions.IgnoreCase)[0].Trim();
        }
        static string ArtistKey(string artist)
        {
            string name = Normalize(Lead(artist));
            return name == Normalize("ずっと真夜中でいいのに。") ? "zutomayo" : name;
        }
        static string TitleKey(string title)
        {
            return Normalize(Regex.Replace(title ?? "", @"\s*[\(\[]\s*(?:feat\.?|ft\.?)\s+.*?[\)\]]\s*$", "", RegexOptions.IgnoreCase));
        }
        static bool WantsJapanese(Track track)
        {
            return Furigana.HasKana(track.Title) || Furigana.HasKana(track.Artist) || Furigana.HasKana(track.Album) ||
                ArtistKey(track.Artist) == "zutomayo";
        }
        internal static LyricRecord Match(Track track, IEnumerable<LyricRecord> records)
        {
            string title = TitleKey(track.Title), artist = ArtistKey(track.Artist);
            bool japanese = WantsJapanese(track);
            // Some Spotify timelines end up to 12 seconds before the catalog length.
            double tolerance = Math.Min(14, Math.Max(4, track.Duration * .08));
            Func<LyricRecord, double> difference = r => track.Duration <= 0 ? 0 :
                r.duration.HasValue ? Math.Abs(r.duration.Value - track.Duration) : tolerance;
            return records.Where(r => r != null && TitleKey(r.trackName) == title &&
                ArtistKey(r.artistName) == artist && artist.Length > 0 &&
                difference(r) <= tolerance &&
                (r.instrumental || !String.IsNullOrWhiteSpace(r.syncedLyrics) || !String.IsNullOrWhiteSpace(r.plainLyrics)))
                .OrderByDescending(r => !String.IsNullOrWhiteSpace(r.syncedLyrics))
                .ThenByDescending(r => japanese && Furigana.HasKana(r.syncedLyrics))
                .ThenBy(r => difference(r) <= 3 ? 0 : 1)
                .ThenByDescending(r => Normalize(r.albumName) == Normalize(track.Album))
                .ThenBy(difference)
                .FirstOrDefault();
        }
        public static Task<LyricRecord[]> SearchAsync(string title, string artist, CancellationToken token)
        {
            string path = "search?track_name=" + Uri.EscapeDataString(title);
            if (!String.IsNullOrWhiteSpace(artist)) path += "&artist_name=" + Uri.EscapeDataString(artist);
            return Request<LyricRecord[]>(path, token);
        }
        public static async Task<Sheet> GetAsync(Track track, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(track.Title) || String.IsNullOrWhiteSpace(track.Artist)) return new Sheet();
            string query = "track_name=" + Uri.EscapeDataString(track.Title) + "&artist_name=" + Uri.EscapeDataString(track.Artist);
            if (track.Duration >= 1 && track.Duration <= 3600)
                query += "&duration=" + Math.Round(track.Duration).ToString(CultureInfo.InvariantCulture);
            if (!String.IsNullOrEmpty(track.Album)) query += "&album_name=" + Uri.EscapeDataString(track.Album);
            var record = await Request<LyricRecord>("get?" + query, token).ConfigureAwait(false);
            var exact = record != null ? record.ToSheet() : new Sheet();
            var japanese = WantsJapanese(track);
            if (exact.Lines.Length > 0 && (!japanese || exact.IsJapanese) || exact.Instrumental) return exact;
            string lead = Lead(track.Artist);
            var pairs = new[] { new[] {track.Title, lead}, new[] {track.Title, ""}, new[] {Simplify(track.Title), Simplify(lead)} };
            var previous = new HashSet<string>();
            foreach (var pair in pairs)
            {
                if (!previous.Add(pair[0] + "\n" + pair[1])) continue;
                LyricRecord[] records;
                try { records = await SearchAsync(pair[0], pair[1], token).ConfigureAwait(false); }
                catch (Exception)
                {
                    token.ThrowIfCancellationRequested();
                    if (exact.Available) return exact;
                    throw;
                }
                var best = records == null ? null : Match(track, records);
                if (best == null) continue;
                var sheet = best.ToSheet();
                if (sheet.Lines.Length > 0 && (!japanese || sheet.IsJapanese) || sheet.Instrumental) return sheet;
                if (!exact.Available || sheet.Lines.Length > 0) exact = sheet;
            }
            return exact;
        }
    }
}

