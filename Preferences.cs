using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using FilePath = System.IO.Path;

namespace Lyra
{
    internal sealed class Preferences
    {
        public string Font = "Microsoft JhengHei UI";
        public int Size = 34, TextFade = 0, BackFade = 12, Color = 0, Advance = 0;
        public bool Second = true, Minimal = false, Top = true, Ruby = true;
        public string Source = "ask";
        public double? Left, TopEdge;
        public double Width = 710;
        static readonly string file = FilePath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LyraDesktop", "settings.json");
        public static Preferences Load(string path = null)
        {
            try
            {
                var p = new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(path ?? file));
                p.Width = Math.Min(Math.Max(390, p.Width), 4000);
                p.Size = Math.Min(Math.Max(14, p.Size), 76);
                p.TextFade = Math.Min(Math.Max(0, p.TextFade), 90);
                p.BackFade = Math.Min(Math.Max(0, p.BackFade), 100);
                p.Advance = Math.Min(Math.Max(-100, p.Advance), 100);
                if (p.Source != "online" && p.Source != "local") p.Source = "ask";
                if (p.Color < 0 || p.Color >= View.Palette.Length) p.Color = 0;
                if (String.IsNullOrWhiteSpace(p.Font)) p.Font = new Preferences().Font;
                return p;
            }
            catch { return new Preferences(); }
        }
        public void Save(string path = null)
        {
            path = path ?? file;
            Directory.CreateDirectory(FilePath.GetDirectoryName(path));
            File.WriteAllText(path + ".tmp", new JavaScriptSerializer().Serialize(this));
            if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
            else File.Move(path + ".tmp", path);
        }
    }

    internal static class View
    {
        internal static readonly string[] Palette = { "#FFFFFF", "#B7F78C", "#FFDC86", "#FFACC2", "#BFACFF", "#94DFFF", "#18191B" };
        internal static SolidColorBrush Paint(string value)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
            brush.Freeze();
            return brush;
        }
        internal static T Load<T>(string file)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(file))
                return (T)XamlReader.Load(stream);
        }
        internal static T Get<T>(this Window window, string name) where T : class
        {
            var result = window.FindName(name) as T;
            if (result == null) throw new InvalidOperationException(name);
            return result;
        }
        internal static void OnClick(this Window w, string name, Action action)
        {
            w.Get<Button>(name).Click += delegate { action(); };
        }
        internal static void ShowElement(this Window w, string name, bool enabled)
        {
            w.Get<UIElement>(name).Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        }
        internal static void SetText(this Window w, string name, string text)
        {
            w.Get<TextBlock>(name).Text = text;
        }
        internal static void Move(Window w)
        {
            if (Mouse.LeftButton == MouseButtonState.Pressed)
                try { w.DragMove(); } catch (InvalidOperationException) {}
        }
        internal static Rect Area(Window w)
        {
            var source = PresentationSource.FromVisual(w);
            if (source == null) return SystemParameters.WorkArea;
            var bounds = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(w).Handle).WorkingArea;
            return Rect.Transform(new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height), source.CompositionTarget.TransformFromDevice);
        }
        internal static double Clamp(double value, double start, double end)
        {
            return Math.Max(start, Math.Min(value, end));
        }
        internal static void KeepVisible(Window w)
        {
            var area = Area(w);
            w.Left = Clamp(w.Left, area.Left - 9, area.Right - w.Width + 9);
            w.Top = Clamp(w.Top, area.Top - 9, area.Bottom - w.ActualHeight + 9);
        }
    }

    internal sealed class Options
    {
        internal readonly Window Window = View.Load<Window>("Settings.xaml");
        readonly Preferences p;
        readonly Overlay overlay;
        readonly ComboBox fonts;
        readonly Dictionary<string,string> labels = new Dictionary<string,string>();
        bool updating;
        public Options(Overlay host)
        {
            overlay = host;
            p = host.Prefs;
            fonts = Window.Get<ComboBox>("Fonts");
            var languages = new[] { "zh-tw", "zh-hk", "zh-hant", "zh", "zh-cn", "en-us" }.Select(XmlLanguage.GetLanguage).ToArray();
            foreach (var font in Fonts.SystemFontFamilies)
            {
                string name = font.Source;
                foreach (var language in languages)
                    if (font.FamilyNames.ContainsKey(language)) { name = font.FamilyNames[language]; break; }
                if (!labels.ContainsKey(name)) labels.Add(name, font.Source);
            }
            var priority = new[] { "Microsoft JhengHei UI", "Microsoft JhengHei", "Noto Sans TC", "Noto Serif TC", "Noto Sans HK", "PMingLiU", "DFKai-SB", "Segoe UI" };
            fonts.ItemsSource = labels.Keys.OrderBy(name => {
                int i = Array.IndexOf(priority, labels[name]);
                return i >= 0 ? i : 100;
            }).ThenBy(name => name).ToArray();
            var colors = Window.Get<StackPanel>("Colors");
            string[] names = { "白", "綠", "黃", "粉紅", "紫", "藍", "黑" };
            for (int n = 0; n < View.Palette.Length; n++)
            {
                int index = n;
                var ring = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(3), BorderThickness = new Thickness(1.5),
                    Child = new Ellipse { Fill = View.Paint(View.Palette[n]), Stroke = View.Paint("#55FFFFFF") } };
                var swatch = new Button { Content = ring, Background = Brushes.Transparent, Padding = new Thickness(0),
                    Margin = new Thickness(0,0,7,0), ToolTip = names[n] + "色" };
                swatch.Click += delegate { p.Color = index; UpdateAppearance(); };
                colors.Children.Add(swatch);
            }
            fonts.SelectionChanged += delegate {
                if (updating || fonts.SelectedItem == null) return;
                p.Font = labels[(string)fonts.SelectedItem];
                UpdateAppearance();
            };
            foreach (string name in new[] { "Size", "TextFade", "BackFade" })
                Window.Get<Slider>(name).ValueChanged += delegate {
                    if (updating) return;
                    p.Size = (int)Window.Get<Slider>("Size").Value;
                    p.TextFade = (int)Window.Get<Slider>("TextFade").Value;
                    p.BackFade = (int)Window.Get<Slider>("BackFade").Value;
                    UpdateAppearance();
                };
            foreach (string name in new[] { "Second", "Minimal", "Top" })
                Window.Get<CheckBox>(name).Click += delegate {
                    p.Second = Window.Get<CheckBox>("Second").IsChecked == true;
                    p.Minimal = Window.Get<CheckBox>("Minimal").IsChecked == true;
                    p.Top = Window.Get<CheckBox>("Top").IsChecked == true;
                    UpdateAppearance();
                };
            Window.Get<CheckBox>("Web").Click += delegate {
                overlay.SelectSource(Window.Get<CheckBox>("Web").IsChecked == true ? "online" : "local");
            };
            Window.Get<CheckBox>("Ruby").Click += delegate {
                p.Ruby = Window.Get<CheckBox>("Ruby").IsChecked == true;
                overlay.Render(); UpdateAppearance();
            };
            Window.OnClick("Minus", delegate { p.Advance = Math.Max(-100, p.Advance - 1); UpdateAppearance(); });
            Window.OnClick("Plus", delegate { p.Advance = Math.Min(100, p.Advance + 1); UpdateAppearance(); });
            Window.OnClick("Offset", delegate { p.Advance = 0; UpdateAppearance(); });
            Window.OnClick("Reset", delegate {
                var preset = new Preferences();
                p.Font = preset.Font; p.Size = preset.Size; p.Color = preset.Color;
                p.TextFade = preset.TextFade; p.BackFade = preset.BackFade;
                p.Second = preset.Second; p.Minimal = preset.Minimal;
                Refresh(); UpdateAppearance();
            });
            Window.OnClick("Open", overlay.OpenFile);
            Window.OnClick("Preview", overlay.TogglePreview);
            Window.OnClick("Done", Window.Close);
            Window.MouseLeftButtonDown += delegate { View.Move(Window); };
            Window.KeyDown += (s,e) => { if (e.Key == Key.Escape) Window.Close(); };
            Refresh();
        }
        internal void Refresh()
        {
            updating = true;
            fonts.SelectedItem = labels.FirstOrDefault(f => f.Value == p.Font).Key;
            if (fonts.SelectedItem == null) fonts.SelectedItem = labels.FirstOrDefault(f => f.Value == "Microsoft JhengHei UI").Key;
            Window.Get<Slider>("Size").Value = p.Size;
            Window.Get<Slider>("TextFade").Value = p.TextFade;
            Window.Get<Slider>("BackFade").Value = p.BackFade;
            Window.Get<CheckBox>("Second").IsChecked = p.Second;
            Window.Get<CheckBox>("Ruby").IsChecked = p.Ruby;
            Window.Get<CheckBox>("Minimal").IsChecked = p.Minimal;
            Window.Get<CheckBox>("Top").IsChecked = p.Top;
            Window.Get<CheckBox>("Web").IsChecked = p.Source == "online";
            SetLabels();
            updating = false;
        }
        void SetLabels()
        {
            Window.Topmost = p.Top;
            Window.SetText("SizeLabel", p.Size + " px");
            Window.SetText("BackLabel", p.BackFade + "%");
            Window.SetText("TextLabel", p.TextFade + "%");
            Window.Get<Button>("Offset").Content = (p.Advance / 10.0).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " 秒";
            Window.Get<Button>("Preview").Content = overlay.Preview ? "結束預覽" : "預覽歌詞";
            var colors = Window.Get<StackPanel>("Colors").Children;
            for (int n = 0; n < colors.Count; n++)
                ((Border)((Button)colors[n]).Content).BorderBrush = n == p.Color ? Brushes.White : Brushes.Transparent;
        }
        void UpdateAppearance()
        {
            SetLabels();
            overlay.Apply();
        }
    }
}
