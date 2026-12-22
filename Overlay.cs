using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Lyra
{
    internal static class App
    {
        [STAThread]
        static void Main()
        {
            bool first;
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\LyraDesktop.Show.1", out first))
            {
                if (!first) { signal.Set(); return; }
                try
                {
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                    app.Resources = View.Load<ResourceDictionary>("Theme.xaml");
                    var overlay = new Overlay(Preferences.Load());
                    var wait = ThreadPool.RegisterWaitForSingleObject(signal,
                        (s, timedOut) => app.Dispatcher.BeginInvoke(new Action(overlay.Restore)), null, -1, false);
                    overlay.Start();
                    app.Run(overlay.Window);
                    wait.Unregister(null);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.GetBaseException().Message, "Lyra · 程式錯誤", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }

    internal sealed class Overlay
    {
        public readonly Window Window = View.Load<Window>("Overlay.xaml");
        public readonly Preferences Prefs;
        public bool Preview { get; private set; }
        readonly SpotifyReader reader = new SpotifyReader();
        readonly SongClock clock = new SongClock();
        readonly Sheet sample = Sheet.Demo();
        readonly Stopwatch demo = new Stopwatch();
        readonly DispatcherTimer ticks = new DispatcherTimer();
        readonly DispatcherTimer polling = new DispatcherTimer();
        readonly DispatcherTimer saving = new DispatcherTimer();
        readonly TextBlock current, next;
        readonly Border card, fill;
        readonly Grid progress;
        readonly StackPanel meter;
        bool meterMoving;
        readonly Run title, artist;
        Options options;
        VersionPicker picker;
        Forms.NotifyIcon tray;
        Forms.ToolStripMenuItem passMenu, previewMenu, pinMenu;
        CancellationTokenSource lookup;
        Track track;
        Sheet sheet;
        string state, error;
        bool busy, stopped, localFile, passthrough, started, failSave;
        int displayed = -2;
        string lastTime;
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int flags);

        public Overlay(Preferences prefs)
        {
            Prefs = prefs;
            card = Window.Get<Border>("Card");
            current = Window.Get<TextBlock>("Current");

            next = Window.Get<TextBlock>("Next");
            fill = Window.Get<Border>("Fill");
            progress = Window.Get<Grid>("Progress");
            meter = Window.Get<StackPanel>("Meter");
            foreach (FrameworkElement bar in meter.Children)
            {
                bar.RenderTransformOrigin = new Point(.5, .5);
                bar.RenderTransform = new ScaleTransform();
            }
            meter.IsVisibleChanged += delegate { UpdateMeter(); };
            title = Window.Get<Run>("Title");
            artist = Window.Get<Run>("Artist");
            Window.Width = prefs.Width;
            Window.OnClick("Settings", ShowSettings);
            Window.OnClick("Exit", Window.Close);
            Window.OnClick("Hide", delegate { if (options != null) options.Window.Close(); Window.Hide(); });
            Window.OnClick("Pin", ToggleTop);
            Window.OnClick("Online", delegate { SelectSource("online"); });
            Window.OnClick("Local", delegate { SelectSource("local"); });
            Window.OnClick("Start", delegate {
                try { Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true }); }
                catch { Alert("請從開始功能表開啟 Spotify 桌面版。"); }
            });
            Window.OnClick("Try", TogglePreview);
            Window.OnClick("Import", OpenFile);
            Window.OnClick("Retry", Fetch);
            Window.OnClick("Choose", ChooseVersion);
            Window.OnClick("Versions", ChooseVersion);
            Window.MouseLeftButtonDown += (s, e) => {
                if (e.ClickCount == 2) { if (Preview) TogglePreview(); else ShowSettings(); }
                else View.Move(Window);
            };
            Window.MouseRightButtonUp += delegate { ShowSettings(); };
            Window.MouseEnter += delegate { UpdateChrome(); };
            Window.MouseLeave += delegate { UpdateChrome(); };
            Window.KeyDown += (s,e) => {
                if (e.Key == Key.Escape && Preview) TogglePreview();
                if (e.Key == Key.F2) ShowSettings();
            };
            Window.LocationChanged += delegate { ScheduleSave(); };
            Window.SizeChanged += delegate {
                if (started && Window.IsLoaded) { View.KeepVisible(Window); ScheduleSave(); }
            };
            ResizeFrom(Window.Get<Border>("LeftEdge"), true);
            ResizeFrom(Window.Get<Border>("RightEdge"), false);
            saving.Interval = TimeSpan.FromMilliseconds(400);
            saving.Tick += delegate { Save(); };
            Apply(); Render();
        }

        public void Start()
        {
            if (Prefs.Left.HasValue && Prefs.TopEdge.HasValue)
            {
                Window.Left = Prefs.Left.Value; Window.Top = Prefs.TopEdge.Value;
            }
            else Center();
            Window.Loaded += delegate {
                var area = View.Area(Window);
                Window.Width = Math.Min(Window.Width, area.Width);
                View.KeepVisible(Window);
                CreateTray();
                started = true;
                ticks.Interval = TimeSpan.FromMilliseconds(80);
                ticks.Tick += delegate { if (Window.IsVisible) Tick(); };
                ticks.Start();
                polling.Interval = TimeSpan.FromMilliseconds(850);
                polling.Tick += delegate { Poll(); };
                polling.Start();
                Poll();
            };
            Window.Closed += delegate {
                stopped = true;
                polling.Stop(); ticks.Stop(); CancelLookup(); Save();
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
            };
        }
        void Center()
        {
            var area = SystemParameters.WorkArea;
            Window.Left = area.Left + (area.Width - Window.Width) * .5;
            Window.Top = area.Bottom - (Window.ActualHeight > 0 ? Window.ActualHeight : 245) - 48;
        }
        void ResizeFrom(Border edge, bool left)
        {
            double start = 0, width = 0, x = 0, scale = 1;
            Rect area = Rect.Empty;
            edge.MouseLeftButtonDown += (s,e) => {
                start = Window.PointToScreen(e.GetPosition(Window)).X;
                width = Window.Width; x = Window.Left;
                scale = PresentationSource.FromVisual(Window).CompositionTarget.TransformFromDevice.M11;
                area = View.Area(Window);
                edge.CaptureMouse(); e.Handled = true;
            };
            edge.MouseMove += (s,e) => {
                if (!edge.IsMouseCaptured) return;
                double change = (Window.PointToScreen(e.GetPosition(Window)).X - start) * scale;
                double limit = left ? x + width - area.Left : area.Right - x;
                double target = View.Clamp(width + (left ? -change : change), Window.MinWidth, limit + 9);
                if (left) Window.Left = x + width - target;
                Window.Width = target;
            };
            edge.MouseLeftButtonUp += delegate { edge.ReleaseMouseCapture(); };
        }
        void CreateTray()
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("顯示歌詞", null, delegate { Restore(); });
            menu.Items.Add("歌詞設定", null, delegate { Restore(); ShowSettings(); });
            previewMenu = new Forms.ToolStripMenuItem("預覽歌詞", null, delegate { Restore(); TogglePreview(); });
            menu.Items.Add(previewMenu);
            menu.Items.Add("載入本機歌詞…", null, delegate { Restore(); OpenFile(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            pinMenu = new Forms.ToolStripMenuItem("保持最上層", null, delegate { ToggleTop(); }) { Checked = Prefs.Top };
            menu.Items.Add(pinMenu);
            passMenu = new Forms.ToolStripMenuItem("滑鼠穿透", null, delegate { SetPassthrough(!passthrough); });
            menu.Items.Add(passMenu);
            menu.Items.Add("移回主螢幕", null, delegate { Restore(); Center(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("結束 Lyra", null, delegate { Window.Close(); });
            tray = new Forms.NotifyIcon {
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),
                Text = "Lyra · Spotify 桌面歌詞", ContextMenuStrip = menu, Visible = true
            };
            tray.MouseClick += (s,e) => { if (e.Button == Forms.MouseButtons.Left) Restore(); };
        }
        public void Restore()
        {
            SetPassthrough(false);
            Window.Show(); View.KeepVisible(Window); Window.Activate();
        }
        void SetPassthrough(bool enable)
        {
            if (passthrough == enable) return;
            IntPtr hwnd = new WindowInteropHelper(Window).Handle;
            int flags = GetWindowLong(hwnd, -20);
            SetWindowLong(hwnd, -20, enable ? (flags | 0x20) : (flags & ~0x20));
            passthrough = passMenu.Checked = enable;
            UpdateChrome();
        }
        void ToggleTop()
        {
            Prefs.Top = !Prefs.Top;
            Apply();
            if (options != null) options.Refresh();
        }
        void ScheduleSave()
        {
            if (!started || stopped) return;
            saving.Stop(); saving.Start();
        }
        void Save()
        {
            saving.Stop();
            Prefs.Left = Window.Left; Prefs.TopEdge = Window.Top; Prefs.Width = Window.Width;
            try { Prefs.Save(); }
            catch (Exception ex)
            {
                if (!failSave && !stopped) Alert("無法儲存設定。\n" + ex.Message);
                failSave = true;
            }
        }
        void Alert(string message)
        {
            MessageBox.Show(options != null ? options.Window : Window, message, "Lyra", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        internal void ShowSettings()
        {
            if (options != null) { options.Window.Activate(); return; }
            options = new Options(this);
            var panel = options.Window;
            panel.Owner = Window;
            var area = View.Area(Window);
            panel.MaxHeight = area.Height;
            panel.Left = Window.Left;
            panel.Top = Window.Top;
            panel.Loaded += delegate {
                double height = panel.ActualHeight;
                double above = Window.Top - height + 4;
                panel.Left = Window.Left + Window.Width - panel.Width;
                panel.Top = above >= area.Top ? above : Window.Top + Window.ActualHeight - 4;
                if (panel.Top + height > area.Bottom && above < area.Top)
                {
                    if (Window.Left + Window.Width + panel.Width <= area.Right) panel.Left = Window.Left + Window.Width;
                    else if (Window.Left >= area.Left + panel.Width) panel.Left = Window.Left - panel.Width;
                    panel.Top = area.Top + (area.Height - height) * .5;
                }
                View.KeepVisible(panel);
            };
            panel.Closed += delegate { options = null; if (Preview) TogglePreview(); else UpdateChrome(); };
            if (!Preview && state != "Lyrics" && state != "Unsynced") TogglePreview();
            panel.Show();
        }
        public void Apply()
        {
            var font = new FontFamily(Prefs.Font + ", Microsoft JhengHei UI, Segoe UI");
            var plain = Window.Get<TextBlock>("Plain");
            plain.FontFamily = current.FontFamily = next.FontFamily = font;
            plain.FontSize = current.FontSize = Prefs.Size;

            next.FontSize = Math.Max(13, Math.Round(Prefs.Size * .64));
            plain.Foreground = current.Foreground = next.Foreground = View.Paint(View.Palette[Prefs.Color]);
            var shadowColor = Prefs.Color == 6 ? Colors.White : Colors.Black;
            foreach (var label in new[] { current, next, plain })
            {
                var shadow = label.Effect as System.Windows.Media.Effects.DropShadowEffect;
                if (shadow == null || shadow.Color != shadowColor)
                    label.Effect = new System.Windows.Media.Effects.DropShadowEffect {
                        BlurRadius = 5, ShadowDepth = Prefs.Color == 6 ? 0 : 1.3,
                        Color = shadowColor, Opacity = .8
                    };
            }
            plain.Opacity = current.Opacity = 1 - Prefs.TextFade * .01;
            Furigana.Resize(current); Furigana.Resize(plain);
            next.Opacity = current.Opacity * .60;
            Window.ShowElement("Next", Prefs.Second);
            Window.Topmost = Prefs.Top;
            Window.Get<Button>("Pin").Foreground = (Brush)Application.Current.Resources[Prefs.Top ? "Mint" : "Sub"];
            Window.Get<Button>("Pin").ToolTip = Prefs.Top ? "取消最上層" : "保持最上層";
            if (pinMenu != null) pinMenu.Checked = Prefs.Top;
            UpdateChrome(); Tick(); ScheduleSave();
        }

        // Scale about each bar's center so the title and controls never move.
        void UpdateMeter()
        {
            bool play = meter.IsVisible && (Preview || (track != null && track.Playing));
            if (play == meterMoving) return;
            meterMoving = play;
            int[][] heights = {
                new[] { 10, 16,  8, 13,  7, 19, 11,  6, 10 },
                new[] { 22, 12, 19,  9, 18, 13, 22, 15, 22 },
                new[] { 16, 21, 11, 18,  8, 16, 10, 21, 16 },
                new[] {  8,  6, 14,  8, 17,  9, 15, 11,  8 }
            };
            for (int i = 0; i < meter.Children.Count; i++)
            {
                var bar = (FrameworkElement)meter.Children[i];
                var scale = (ScaleTransform)bar.RenderTransform;
                DoubleAnimationUsingKeyFrames motion = null;
                if (play)
                {
                    motion = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
                    for (int j = 0; j < heights[i].Length; j++)
                        motion.KeyFrames.Add(new SplineDoubleKeyFrame(heights[i][j] / bar.Height,
                            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(j * 230)), new KeySpline(.37, 0, .63, 1)));
                    Timeline.SetDesiredFrameRate(motion, 30);
                }
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, motion);
            }
        }
        void UpdateChrome()
        {
            bool lyrics = state == "Lyrics" || state == "Unsynced";
            bool hovering = Window.IsMouseOver && !passthrough;
            bool clean = state == "Lyrics" && (Prefs.Minimal || Prefs.BackFade == 100) && !hovering;
            Window.Get<DockPanel>("Header").Visibility = clean ? Visibility.Hidden : Visibility.Visible;
            UpdateMeter();
            progress.Visibility = !clean && (Preview || (track != null && track.Duration > 0 && Prefs.Source != "ask")) ?
                Visibility.Visible : Visibility.Hidden;
            int opacity = lyrics ? 100 - Prefs.BackFade : 96;
            if (hovering && lyrics) opacity = Math.Max(64, opacity);
            card.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Max(1, Math.Round(opacity * 2.55)), 17, 23, 24));
            card.BorderBrush = new SolidColorBrush(Color.FromArgb((byte)(opacity * .39), 255,255,255));
            card.Effect = opacity < 10 ? null : new System.Windows.Media.Effects.DropShadowEffect {
                BlurRadius = 16, ShadowDepth = 3, Color = Colors.Black, Opacity = opacity * .0025
            };
        }
        public void SelectSource(string source)
        {
            if (picker != null) picker.Window.Close();
            Prefs.Source = source; Preview = false; demo.Reset();
            CancelLookup();
            if (!localFile) { sheet = null; error = null; }
            ScheduleSave();
            if (options != null) options.Refresh();
            if (!localFile && source == "online" && track != null) Fetch();
            else Render();
        }
        public void TogglePreview()
        {
            Preview = !Preview;
            if (Preview) demo.Restart(); else demo.Reset();
            if (options != null) options.Refresh();
            Render();
        }
        void ChooseVersion()
        {
            if (Prefs.Source != "online" || track == null) return;
            if (picker != null) { picker.Window.Activate(); return; }
            picker = new VersionPicker(Window, track, lyrics => {
                CancelLookup(); localFile = false; sheet = lyrics; error = null;
                Preview = false; demo.Reset();
                if (options != null) options.Refresh();
                Render();
            });
            picker.Window.Closed += delegate { picker = null; };
            picker.Window.Show();
        }
        public void OpenFile()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog {
                Title = "載入本機歌詞", Filter = "歌詞檔 (*.lrc;*.txt)|*.lrc;*.txt", CheckFileExists = true
            };
            if (dialog.ShowDialog(options != null ? options.Window : Window) != true) return;
            try
            {
                if (new FileInfo(dialog.FileName).Length > 1024 * 1024) throw new IOException("請選擇 1 MB 以內的 LRC 或 TXT 檔。");
                var text = File.ReadAllText(dialog.FileName, new UTF8Encoding(false, true));
                var lyrics = Sheet.Parse(text, null);
                if (!lyrics.Available) throw new IOException("檔案裡沒有歌詞。");
                UseLocal(lyrics);
            }
            catch (DecoderFallbackException) { Alert("請先將檔案儲存為 UTF-8 編碼。"); }
            catch (Exception ex) { Alert("無法讀取檔案。\n" + ex.Message); }
        }

        internal void UseLocal(Sheet lyrics)
        {
            CancelLookup();
            if (Prefs.Source == "ask") { Prefs.Source = "local"; ScheduleSave(); }
            localFile = true; sheet = lyrics; error = null; Preview = false; demo.Reset();
            if (options != null) options.Refresh();
            Render();
        }

        async void Poll()
        {
            if (busy || stopped) return;
            busy = true;
            Track value;
            try { value = await Task.Run(() => reader.ReadAsync()); }
            catch
            {
                if (!stopped && !localFile && Prefs.Source != "ask")
                {
                    CancelLookup(); track = null; sheet = null; error = "無法讀取 Windows 媒體資訊";
                    Render();
                }
                return;
            }
            finally { busy = false; }
            if (!stopped) Accept(value);
        }
        internal void Accept(Track value)
        {
            bool changed = value == null ? track != null : track == null || track.Key != value.Key;
            bool newLength = !changed && value != null && Math.Abs(value.Duration - track.Duration) > 2;
            bool refresh = changed || (value != null && (value.Playing != track.Playing ||
                (value.Duration > 0) != (track.Duration > 0)));
            bool attach = localFile && track == null && value != null;
            track = value;
            if (value != null) clock.Update(value, DateTimeOffset.UtcNow);
            if (changed && !attach)
            {
                if (picker != null) picker.Window.Close();
                CancelLookup(); sheet = null; error = null; localFile = false;
                if (track != null && Prefs.Source == "online") { Fetch(); return; }
            }
            if (newLength && !localFile && Prefs.Source == "online" && sheet != null && !sheet.Available)
            { Fetch(); return; }
            if (track == null && error != null) { error = null; refresh = true; }
            if (refresh) Render();
        }
        void CancelLookup()
        {
            if (lookup == null) return;
            lookup.Cancel(); lookup.Dispose(); lookup = null;
        }
        async void Fetch()
        {
            if (track == null || Prefs.Source != "online") return;
            CancelLookup();
            var active = lookup = new CancellationTokenSource();
            var token = active.Token;
            sheet = null; localFile = false; error = null;
            Render();
            try
            {
                await Task.Delay(350, token);
                token.ThrowIfCancellationRequested();
                var result = await LyricsClient.GetAsync(track, token);
                if (active == lookup) sheet = result;
            }
            catch (SlowDownException) { if (active == lookup) error = "歌詞服務忙碌中，請稍後再試"; }
            catch (Exception) { if (active == lookup) error = "暫時無法連線至 LRCLIB"; }
            finally
            {
                if (active == lookup) { lookup = null; active.Dispose(); Render(); }
            }
        }
        void Display(string name)
        {
            state = name;
            foreach (string id in new[] { "Consent", "Status", "Lyrics", "Unsynced" })
                Window.ShowElement(id, id == name);
            UpdateChrome();
        }
        void Status(string message, string hint, params string[] buttons)
        {
            Display("Status");
            Window.SetText("Message", message);
            Window.SetText("Hint", hint);
            Window.ShowElement("Hint", hint.Length > 0);
            Window.ShowElement("Actions", buttons.Length > 0);
            foreach (string button in new[] { "Start", "Retry", "Import", "Try", "Choose" })
                Window.ShowElement(button, buttons.Contains(button));
        }
        internal void Render()
        {
            displayed = -2; lastTime = null;
            if (previewMenu != null) previewMenu.Text = Preview ? "結束預覽" : "預覽歌詞";
            bool info = track != null && Prefs.Source != "ask";
            Window.ShowElement("Versions", info && Prefs.Source == "online" && !Preview);
            title.Text = Preview ? "晚風" : info ? track.Title : "Lyra";
            string subtitle = Preview ? "歌詞預覽  ·  雙擊結束" :
                info ? track.Artist + (track.Playing ? "" : "   ·   已暫停") : "Spotify 桌面歌詞";
            artist.Text = subtitle.Trim().Length == 0 ? "" : "   ·   " + subtitle;
            if (Preview) Display("Lyrics");
            else if (Prefs.Source == "ask") Display("Consent");
            else if (error != null)
            {
                if (track == null) Status(error, "請確認 Spotify 已在這台電腦播放。", "Start", "Try");
                else Status(error, "你也可以載入本機 LRC 或 TXT 歌詞。", "Retry", "Import");
            }
            else if (!localFile && track == null && Prefs.Source == "local")
                Status("等待 Spotify 播放", "可先載入本機歌詞，播放後會跟隨進度。", "Import", "Start", "Try");
            else if (!localFile && track == null)
                Status("等待 Spotify 播放", "在這台電腦開啟 Spotify 桌面版並播放歌曲。", "Start", "Try");
            else if (lookup != null) Status("正在查詢歌詞…", "");
            else if (sheet != null && sheet.Instrumental) Status("純音樂", "此曲沒有歌詞。", "Import");
            else if (sheet == null || !sheet.Available)
            {
                if (Prefs.Source == "local") Status("選擇這首歌的歌詞", "可載入帶時間戳的 LRC 或純文字 TXT。", "Import", "Try");
                else Status("沒有自動匹配的歌詞", "試試只用曲名搜尋，或載入自己的歌詞檔。", "Choose", "Retry", "Import");
            }
            else if (sheet.Lines.Length > 0 && track != null && track.Duration > 0) Display("Lyrics");
            else
            {
                Display("Unsynced");
                Window.SetText("PlainHint", sheet.Lines.Length == 0 ? "未附時間戳  ·  可手動捲動" : "等待播放進度  ·  可手動捲動");
                var text = sheet.Plain.Length > 0 ? sheet.Plain : String.Join("\n", sheet.Lines.Select(l => l.Text));
                var plain = Window.Get<TextBlock>("Plain");
                Furigana.Display(plain, sheet, text, Prefs.Ruby && text.Length < 32000);
                Window.Get<ScrollViewer>("Scroll").ScrollToTop();
            }
            Tick();
        }
        static string Time(double seconds)
        {
            return ((int)seconds / 60) + ":" + ((int)seconds % 60).ToString("00");
        }
        internal void Tick()
        {
            bool info = track != null && Prefs.Source != "ask";
            double duration = Preview ? 27 : info ? track.Duration : 0;
            double position = Preview ? demo.Elapsed.TotalSeconds % 27 : info ? clock.PositionAt(DateTimeOffset.UtcNow) : 0;
            string time = duration > 0 && Window.Width >= 500 ? Time(position) + "  /  " + Time(duration) : "";
            if (time != lastTime) { Window.SetText("Time", time); lastTime = time; }
            if (duration > 0)
            {
                double width = Math.Round(progress.ActualWidth * View.Clamp(position / duration, 0, 1));
                if (fill.Width != width) fill.Width = width;
            }
            if (state != "Lyrics") return;
            var lyrics = Preview ? sample : sheet;
            int index = lyrics.IndexAt(position + Prefs.Advance * .1);
            if (displayed == index) return;
            displayed = index;
            string text = index >= 0 ? lyrics.Lines[index].Text : "";
            Furigana.Display(current, lyrics, text.Length > 0 ? text : "♪", Prefs.Ruby);
            next.Text = lyrics.After(index);
            if (started && !stopped)
                current.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation {
                        Duration = TimeSpan.FromMilliseconds(135),
                        From = (1 - Prefs.TextFade * .01) * .48, To = 1 - Prefs.TextFade * .01,
                        FillBehavior = FillBehavior.Stop
                    });
        }
    }
}
