using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lyra;

internal static class Tests
{
    static int count;
    static void Check(bool result, string label)
    {
        if (!result) throw new Exception(label);
        count++;
    }
    static void Capture(Window w, string name)
    {
        var root = (FrameworkElement)w.Content;
        root.UpdateLayout();
        if (!w.IsVisible)
        {
            root.Measure(new Size(w.Width, 1400));
            root.Arrange(new Rect(0,0,w.Width,root.DesiredSize.Height));
        }
        else w.UpdateLayout();
        int height = (int)Math.Ceiling(root.ActualHeight + root.Margin.Top + root.Margin.Bottom);
        var image = new RenderTargetBitmap((int)w.Width, height, 96,96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen())
        {
            draw.DrawRectangle(View.Paint("#454E53"), null, new Rect(0,0,w.Width,height));
            draw.DrawRectangle(new VisualBrush(root) { AutoLayoutContent=false, Stretch = Stretch.None, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center }, null, new Rect(0,0,w.Width,height));
        }
        image.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using (var stream = File.Create(name + ".png")) encoder.Save(stream);
    }
    [STAThread]
    static int Main(string[] args)
    {
        try {
            if (args.Contains("--jp"))
            {
                foreach (Track test in new [] {
                    new Track { Title = "夜中のキスミ", Artist="ZUTOMAYO", Duration=263.1, Album="伸び仕草懲りて暇乞い" },

                    new Track { Title = "秒針を噛む", Artist="ZUTOMAYO", Duration=249.0, Album="潜潜話" },
                    new Track { Title = "正しくなれない", Artist="ZUTOMAYO", Duration=228.0, Album="ぐされ" },
                    new Track { Title = "あいつら全員同窓会", Artist="ZUTOMAYO", Duration=243.0, Album="沈香学" },
                    new Track { Title = "残機", Artist="ZUTOMAYO", Duration=218.0, Album="沈香学" },
                    new Track { Title = "勘冴えて悔しいわ", Artist="ZUTOMAYO", Duration=225.0, Album="今は今で誓いは笑みで" }
                }) {
                    var songLyrics = LyricsClient.GetAsync(test,CancellationToken.None).GetAwaiter().GetResult();
                    var jp = songLyrics.Lines.Where(l => Furigana.HasKanji(l.Text)).ToArray();
                    Console.WriteLine(test.Title + " timed records: " + songLyrics.Lines.Length + " readings " + jp.Count(l=>songLyrics.Parts(l.Text).Length>0) + "/" + jp.Length);
                    Check(songLyrics.Lines.Length > 1 && jp.Length > 0, "timed Japanese");
                }
                return 0;
            }
            if (args.Contains("--media"))
            {
                var reader = new SpotifyReader();
                var result = Task.Run(async delegate { return await reader.ReadAsync(); }).GetAwaiter().GetResult();
                Console.WriteLine("Windows media query OK. Spotify detected = " + (result != null));
                return 0;
            }
            var lrc = Sheet.Parse("[ar:singer]\n[offset:+100]\n[00:01.20][00:04.250]first\n[00:02.3]second\n[00:02.3]translation\n[00:05.00]", "");
            Check(lrc.Lines.Length == 4, "multistamp");
            Check(lrc.IndexAt(1) == -1 && lrc.After(-1) == "first", "intro");
            Check(lrc.IndexAt(1.15) == 0, "offset");
            Check(lrc.Lines[1].Text == "second\ntranslation", "translation");
            Check(lrc.IndexAt(4.149) == 1 && lrc.IndexAt(4.151) == 2, "millisecond timing");
            Check(lrc.IndexAt(6) == 3 && lrc.Lines[3].Text == "", "instrumental gap");
            Check(Sheet.Parse(null, "plain").Plain == "plain", "plain");
            Check(Sheet.Parse("plain", null).Plain == "plain", "txt");
            Check(Sheet.Parse("", "").Available == false, "empty");
            Check(SpotifyReader.IsSpotify("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify") && SpotifyReader.IsSpotify("Spotify.exe") && !SpotifyReader.IsSpotify("chrome.exe"), "app id");
            var now = DateTimeOffset.UtcNow;
            var clock = new SongClock();
            var playing = new Track { Title = "雲", Artist = "海, 風", Duration = 150, Position = 10, Timestamp = now.AddSeconds(-2), Playing = true };
            clock.Update(playing, now);
            Check(Math.Abs(clock.PositionAt(now.AddSeconds(1)) - 13) < .01, "timeline");
            clock.Update(playing, now.AddSeconds(1));
            Check(Math.Abs(clock.PositionAt(now.AddSeconds(2)) - 14) < .01, "repeat timeline");
            clock.Update(new Track { Title = "雲", Artist = "海, 風", Duration = 150, Position = 10, Timestamp = playing.Timestamp }, now.AddSeconds(2));
            Check(Math.Abs(clock.PositionAt(now.AddSeconds(10)) - 14) < .01, "pause");
            clock.Update(playing, now.AddSeconds(10));
            Check(Math.Abs(clock.PositionAt(now.AddSeconds(11)) - 15) < .01, "resume");
            clock.Update(new Track { Title = "雲", Artist = "海, 風", Duration = 150, Position = 6, Timestamp = now.AddSeconds(12), Playing = true }, now.AddSeconds(12));
            Check(Math.Abs(clock.PositionAt(now.AddSeconds(13)) - 7) < .01, "seek");
            Check(clock.PositionAt(now.AddSeconds(666)) == 150, "clamp");
            var good = new LyricRecord { trackName = "云", artistName = "海", duration = 152, syncedLyrics = "[00:00]a" };
            var wrong = new LyricRecord { trackName = "雲", artistName = "海", duration = 165, syncedLyrics = "[00:00]b" };
            Check(LyricsClient.Match(playing, new[] {wrong,good}) == good,"traditional/simplified, artist, duration");
            Check(LyricsClient.Match(playing, new[] {wrong}) == null,"reject mismatch");
            var kanji = Furigana.Analyze("今日は空を見上げて、君は笑った");
            Check(kanji[0].Count == 2 && kanji[0].Reading == "きょう", "compound reading");
            Check(kanji.All(k=>System.Text.RegularExpressions.Regex.IsMatch(k.Reading,"^[ぁ-ゖー]+$")), "hiragana");
            Check(Furigana.Analyze("キット こうちゃ コーヒー Hello!").Length == 0, "no kana or English labels");
            var okuri = Furigana.Analyze("食べる");
            if (okuri.Length != 1 || okuri[0].Count != 1 || okuri[0].Reading != "た")
            {
                Console.OutputEncoding = System.Text.Encoding.UTF8;
                foreach (string sample in new[] { "食べる", "夜空に星が光る", "静かな街を歩こう" })
                    Console.WriteLine("Windows readings: " + string.Join(", ", Windows.Globalization.JapanesePhoneticAnalyzer.GetWords(sample, true)
                        .Select(word => word.DisplayText + "=" + word.YomiText)));
            }
            Check(okuri.Length == 1 && okuri[0].Count == 1 && okuri[0].Reading == "た", "skip okurigana");
            var grouped = Furigana.ReadWord("食べる", "タベル", 3);
            Check(grouped != null && grouped.Start == 3 && grouped.Count == 1 && grouped.Reading == "た", "grouped okurigana");
            Check(Furigana.ReadWord("食べる", "たべ", 0) == null, "do not label unmatched kana");
            var target = new Track { Title = "夜中のキスミ", Artist = "ZUTOMAYO", Duration = 263 };
            var japanese = new LyricRecord { trackName = target.Title, artistName = "ずっと真夜中でいいのに。", duration = 275, syncedLyrics = "[00:01]青い空" };
            var latin = new LyricRecord { trackName = target.Title, artistName = "ZUTOMAYO", duration = 263, syncedLyrics = "[00:01]aoi sora" };
            Check(LyricsClient.Match(target, new[] {latin,japanese}) == japanese, "Japanese alias, 12 second difference, native script priority");

            var app = new Application();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            app.Resources = View.Load<ResourceDictionary>("Theme.xaml");
            var prefs = new Preferences();
            var overlay = new Overlay(prefs);
            var w = overlay.Window;
            Check(View.Load<Window>("Versions.xaml").Get<Button>("Search") != null, "version search window");
            bool live = args.Contains("--windows");
            if (live)
            {
                w.Opacity = 0; w.ShowActivated = false; w.Left = 0; w.Top = 0;
                w.Show();
                var meter = w.Get<StackPanel>("Meter");
                var bars = meter.Children.Cast<FrameworkElement>().Select(b => (ScaleTransform)b.RenderTransform).ToArray();
                Check(bars.Length == 4 && bars.All(b => !b.HasAnimatedProperties), "idle meter");
                overlay.Accept(playing);
                Check(bars.All(b => b.HasAnimatedProperties), "playing meter");
                var motionFrame = new DispatcherFrame();
                var sample = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                var samples = 0;
                bool varied = false;
                sample.Tick += delegate {
                    if (bars.Any(b => b.ScaleY > 1.1) && bars.Any(b => b.ScaleY < .9)) varied = true;
                    if (++samples >= 10) motionFrame.Continue = false;
                };
                sample.Start();
                Dispatcher.PushFrame(motionFrame);
                sample.Stop();
                Check(varied, "bars animate in different directions");
                w.Hide();
                Check(bars.All(b => !b.HasAnimatedProperties), "hidden meter stops");
                w.Show();
                Check(bars.All(b => b.HasAnimatedProperties), "visible meter resumes");
                overlay.Accept(new Track { Title = playing.Title, Artist = playing.Artist, Duration = playing.Duration });
                Check(bars.All(b => !b.HasAnimatedProperties && b.ScaleY == 1), "pause restores icon");
                overlay.Accept(null);
            }
            Check(w.Get<StackPanel>("Consent").Visibility == Visibility.Visible, "opt-in");
            Capture(w, "first-run");
            overlay.SelectSource("local");
            Capture(w, "idle");
            overlay.Accept(playing);
            Check(w.Get<Button>("Import").Visibility == Visibility.Visible, "local load");
            overlay.Accept(new Track { Title = "夜風", Artist = "Lyra", Duration = 162, Position = 71, Timestamp = now });
            overlay.UseLocal(Sheet.Parse("[00:00]夜中のキスミ\n[01:10]夜空に星が光る\n[01:15]静かな街を歩こう", null));
            var active = w.Get<TextBlock>("Current");
            Func<StackPanel[]> annotations = () => active.Inlines.OfType<InlineUIContainer>().Select(b => (StackPanel)b.Child).ToArray();
            Check(annotations().Length == 4 && ((TextBlock)annotations()[0].Children[0]).Text == "よ", "kanji aligned annotations");
            Check(annotations().All(g => Math.Abs(((TextBlock)g.Children[0]).FontSize - 23.8) < .001), "70 percent on first display");
            prefs.Size = 40;
            overlay.Apply();
            var firstRuby = (TextBlock)annotations()[0].Children[0];
            Check(firstRuby.FontSize == 28, "70 percent size");
            Capture(w, "furigana");
            Check(firstRuby.TranslatePoint(new Point(0,0),annotations()[0].Children[1]).Y < 0, "above kanji");
            prefs.Size = 51;
            overlay.Apply();
            Check(Math.Abs(firstRuby.FontSize - 35.7) < .001, "fractional size");
            var wrapped = new TextBlock { FontSize = 39, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            Furigana.Display(wrapped, Sheet.Parse(null, "かな"), "夜空に星が光る静かな街を歩こう", true);
            wrapped.Measure(new Size(270, double.PositiveInfinity));
            wrapped.Arrange(new Rect(0, 0, 270, wrapped.DesiredSize.Height));
            var groups = wrapped.Inlines.OfType<InlineUIContainer>().Select(b => (StackPanel)b.Child).ToArray();
            Check(groups.Last().TranslatePoint(new Point(),wrapped).Y > groups.First().TranslatePoint(new Point(),wrapped).Y, "wrap long lyrics");
            Check(groups.All(g => {
                var reading = (TextBlock)g.Children[0];
                var kanjiText = (TextBlock)g.Children[1];
                double left = g.TranslatePoint(new Point(),wrapped).X;
                double shift = reading.TranslatePoint(new Point(reading.ActualWidth / 2,0),kanjiText).X;
                return Math.Abs(reading.FontSize-27.3) < .001 && Math.Abs(shift-kanjiText.ActualWidth/2) <= 1 &&
                       left >= -1 && left + g.ActualWidth <= 271;
            }), "wrapped readings centered and in bounds");
            prefs.Advance = 42;
            overlay.Apply();
            Check(((TextBlock)annotations()[0].Children[0]).Text == "しず", "seek changes reading");
            prefs.Ruby = false; overlay.Render();
            Check(annotations().Length == 0 && active.Text == "静かな街を歩こう", "disable reading");
            prefs.Ruby = true; prefs.Size = 34; prefs.Advance = 0; overlay.Apply();
            var song = new Track { Title = "晚風", Artist = "Lyra", Duration = 27, Position = 10.7, Timestamp = now };
            overlay.Accept(song);
            overlay.UseLocal(Sheet.Demo());
            Check(w.Get<TextBlock>("Current").Text == "城市慢慢安靜下來", "sync");
            Check(annotations().Length == 0, "no Japanese reading on Chinese song");
            Check(w.Get<TextBlock>("Next").Text == "我聽見海浪的節拍", "next line");
            prefs.Advance = 30;
            overlay.Apply();
            Check(w.Get<TextBlock>("Current").Text == "我聽見海浪的節拍", "user offset");
            prefs.Advance = 0;
            overlay.Apply();
            overlay.Accept(new Track { Title = "晚風", Artist = "Lyra", Duration = 27, Position = 5.1, Timestamp = now });
            overlay.Tick();
            Check(w.Get<TextBlock>("Current").Text == "讓星光落在你的窗邊", "seek to previous line");
            overlay.Accept(playing);
            Check(w.Get<Button>("Import").Visibility == Visibility.Visible, "old lyrics cleared");
            overlay.UseLocal(Sheet.Parse("line one\nline two",null));
            Check(w.Get<TextBlock>("Plain").Text == "line one\nline two", "unsynced lyrics");
            overlay.TogglePreview();
            Check(w.Get<TextBlock>("Current").Text == "把晚風寫進一首歌", "demo");
            Capture(w, "preview");
            var panel = new Options(overlay).Window;
            if (live)
            {
                panel.Opacity = 0; panel.ShowActivated = false; panel.Top = 0; panel.Left = 0;
                panel.Show();
                Console.WriteLine("Window {0}x{1}, settings {2}x{3}",w.ActualWidth,w.ActualHeight,panel.ActualWidth,panel.ActualHeight);
                Check(w.ActualWidth == w.Width && w.ActualHeight > 100 && panel.ActualHeight > 400, "native window sizes");
            }
            Capture(panel, "settings");
            panel.Get<Slider>("Size").Value = 45;
            panel.Get<Slider>("TextFade").Value = 15;
            panel.Get<Slider>("BackFade").Value = 100;
            Check(w.Get<TextBlock>("Current").FontSize == 45, "font size");
            Check(w.Get<TextBlock>("Current").Opacity == .85, "text transparency");
            Check(((SolidColorBrush)w.Get<Border>("Card").Background).Color.A <= 1, "background transparency");
            var font = panel.Get<ComboBox>("Fonts");
            Check(font.SelectedIndex >= 0 && font.Items.Count > 1, "font list");
            font.SelectedIndex = font.SelectedIndex == 0 ? 1 : 0;
            Check(w.Get<TextBlock>("Current").FontFamily.Source.StartsWith(prefs.Font), "font change");
            Capture(w, "transparent");
            var path = Path.Combine(Path.GetTempPath(), "Lyra-test-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                prefs.Save(path);
                prefs.Left = -50;
                prefs.Save(path);
                var loaded = Preferences.Load(path);
                Check(loaded.Size == 45 && loaded.Font == prefs.Font && loaded.BackFade == 100 && loaded.TextFade == 15, "save and load");
                Check(loaded.Left == -50 && loaded.Source == "local", "position and lyric source");
                File.WriteAllText(path,"{");
                Check(Preferences.Load(path).Source == "ask", "broken settings default to offline");
            }
            finally { File.Delete(path); }
            overlay.TogglePreview();
            overlay.Accept(null);
            Check(w.Get<Button>("Start").Visibility == Visibility.Visible, "disconnected");
            if (args.Contains("--web"))
            {
                // Public LRCLIB documentation fixture only. This overlay never polls the OS.
                var example = new Track { Title = "I Want to Live", Artist = "Borislav Slavov", Album = "Baldur's Gate 3 (Original Game Soundtrack)", Duration = 233, Position = 45 };
                overlay.Accept(example);
                overlay.SelectSource("online");
                var frame = new DispatcherFrame();
                var timeout = DateTime.UtcNow.AddSeconds(30);
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
                timer.Tick += delegate {
                    if (w.Get<StackPanel>("Lyrics").Visibility == Visibility.Visible ||
                        w.Get<Button>("Retry").Visibility == Visibility.Visible || DateTime.UtcNow > timeout) frame.Continue = false;
                };
                timer.Start();
                Dispatcher.PushFrame(frame);
                timer.Stop();
                Check(w.Get<StackPanel>("Lyrics").Visibility == Visibility.Visible && w.Get<TextBlock>("Current").Text.Length > 1, "LRCLIB to overlay");
                string first = w.Get<TextBlock>("Current").Text;
                overlay.Accept(new Track { Title = example.Title, Artist = example.Artist, Album = example.Album, Duration = 233, Position = 83 });
                overlay.Tick();
                Check(first != w.Get<TextBlock>("Current").Text, "LRCLIB seek");
                Console.WriteLine("Public LRCLIB example loaded, displayed and advanced.");
            }
            if (live) { panel.Close(); w.Close(); }
            Console.WriteLine("Passed {0} checks", count);
            return 0;
        } catch (Exception ex) { Console.WriteLine(ex); return 1; }
    }
}
