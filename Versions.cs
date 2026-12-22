using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Lyra
{
    internal sealed class VersionPicker
    {
        public readonly Window Window = View.Load<Window>("Versions.xaml");
        readonly Action<Sheet> apply;
        readonly Track track;
        readonly TextBox query;
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        bool closed;
        public VersionPicker(Window owner, Track current, Action<Sheet> selected)
        {
            track = current;
            apply = selected;
            query = Window.Get<TextBox>("Query");
            query.Text = current.Title;
            Window.Owner = owner;
            Window.Topmost = owner.Topmost;
            var area = View.Area(owner);
            Window.Left = owner.Left + (owner.Width - Window.Width) / 2;
            Window.Top = area.Top + (area.Height - Window.Height) / 2;
            Window.OnClick("Done", Window.Close);
            Window.OnClick("Search", Search);
            Window.MouseLeftButtonDown += delegate { View.Move(Window); };
            Window.KeyDown += (s,e) => { if (e.Key == Key.Escape) Window.Close(); };
            Window.Closed += delegate { closed = true; stop.Cancel(); stop.Dispose(); };
            Window.Loaded += delegate { View.KeepVisible(Window); query.SelectAll(); query.Focus(); Search(); };
        }
        async void Search()
        {
            string term = query.Text.Trim();
            if (term.Length == 0) return;
            var choices = Window.Get<StackPanel>("Choices");
            var search = Window.Get<Button>("Search");
            if (!search.IsEnabled) return;
            choices.Children.Clear();
            search.IsEnabled = false;
            Window.SetText("Report", "正在向 LRCLIB 查詢曲名…");
            try
            {
                var rows = await LyricsClient.SearchAsync(term, "", stop.Token);
                if (closed) return;
                foreach (var record in (rows ?? new LyricRecord[0])
                    .Where(r => r != null && (!String.IsNullOrWhiteSpace(r.syncedLyrics) || !String.IsNullOrWhiteSpace(r.plainLyrics)))
                    .OrderByDescending(r => !String.IsNullOrWhiteSpace(r.syncedLyrics))
                    .ThenBy(r => Math.Abs((r.duration ?? 0) - track.Duration)))
                {
                    string kind = !String.IsNullOrWhiteSpace(record.syncedLyrics) ? "同步" : "純文字";
                    if (Furigana.HasKana(record.syncedLyrics ?? record.plainLyrics)) kind += " · 日文";
                    int length = (int)Math.Round(record.duration ?? 0);
                    var content = new StackPanel { Width = 382 };
                    content.Children.Add(new TextBlock { Text = record.trackName + "   ·   " + record.artistName, TextTrimming = TextTrimming.CharacterEllipsis });
                    content.Children.Add(new TextBlock {
                        Text = kind + "    " + (length / 60) + ":" + (length % 60).ToString("00") + "    " + record.albumName,
                        TextTrimming = TextTrimming.CharacterEllipsis, Foreground = View.Paint("#BBCEBD"),
                        FontSize = 12, Margin = new Thickness(0,5,0,0)
                    });
                    var button = new Button { Content = content, Margin = new Thickness(0,0,6,7),
                        ToolTip = record.trackName + "\n" + record.artistName + "\n" + record.albumName };
                    button.Click += delegate { apply(record.ToSheet()); Window.Close(); };
                    choices.Children.Add(button);
                }
                Window.Get<ScrollViewer>("List").ScrollToTop();
                Window.SetText("Report", choices.Children.Count == 0 ? "找不到歌詞，可改用原文曲名或移除版本標示。" :
                    "選擇適用的版本。Spotify 曲長 " + (int)track.Duration/60 + ":" + ((int)track.Duration%60).ToString("00"));
            }
            catch (SlowDownException) { if (!closed) Window.SetText("Report", "查詢頻率過高，請稍後再試。"); }
            catch (Exception) { if (!closed) Window.SetText("Report", "無法查詢 LRCLIB，請檢查網路連線。"); }
            finally { if (!closed) search.IsEnabled = true; }
        }
    }
}
