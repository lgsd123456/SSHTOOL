using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KiroSSH.Models;
using KiroSSH.Services;

namespace KiroSSH.Views
{
    public class SettingsDialog : Window
    {
        private static readonly string[] MonospaceFonts =
        {
            "Consolas", "Cascadia Mono", "Cascadia Code", "Courier New", "Lucida Console",
            "JetBrains Mono", "Sarasa Mono SC", "NSimSun"
        };

        private readonly AppSettings _source;
        private readonly ComboBox _fontFamily, _language;
        private readonly TextBox _fontSize, _fgColor, _bgColor, _cursorColor, _scrollback, _logDir;
        private readonly CheckBox _logEnabled, _restoreTabs;

        public AppSettings Result { get; private set; }

        public SettingsDialog(AppSettings s)
        {
            _source = s;
            Title = Lang.Get("st.title");
            Width = 520;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;

            var grid = new Grid { Margin = new Thickness(14) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _fontFamily = new ComboBox { IsEditable = true };
            foreach (var f in MonospaceFonts) _fontFamily.Items.Add(f);
            _fontFamily.Text = s.FontFamily;
            _fontSize = new TextBox { Text = s.FontSize.ToString() };
            _fgColor = new TextBox { Text = s.ForegroundColor };
            _bgColor = new TextBox { Text = s.BackgroundColor };
            _cursorColor = new TextBox { Text = s.CursorColor };
            _scrollback = new TextBox { Text = s.ScrollbackLines.ToString() };
            _logEnabled = new CheckBox { Content = Lang.Get("st.log"), IsChecked = s.LogSessions };
            _logDir = new TextBox { Text = s.LogDirectory, ToolTip = Lang.Get("st.logdir_hint") };
            _language = new ComboBox();
            _language.Items.Add("English");
            _language.Items.Add("中文");
            _language.SelectedIndex = s.Language == "cn" ? 1 : 0;
            _restoreTabs = new CheckBox { Content = Lang.Get("st.restore_tabs"), IsChecked = s.RestoreTabs };

            int r = 0;
            AddRow(grid, r++, Lang.Get("st.font_family"), _fontFamily);
            AddRow(grid, r++, Lang.Get("st.font_size"), _fontSize);
            AddRow(grid, r++, Lang.Get("st.fg"), ColorRow(_fgColor));
            AddRow(grid, r++, Lang.Get("st.bg"), ColorRow(_bgColor));
            AddRow(grid, r++, Lang.Get("st.cursor"), ColorRow(_cursorColor));
            AddRow(grid, r++, Lang.Get("st.scrollback"), _scrollback);
            AddRow(grid, r++, "", _logEnabled);
            var logRow = new DockPanel();
            var browse = new Button { Content = Lang.Get("common.browse"), Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(8, 1, 8, 1) };
            browse.Click += (ss, ee) => BrowseLogDir();
            DockPanel.SetDock(browse, Dock.Right);
            logRow.Children.Add(browse);
            logRow.Children.Add(_logDir);
            AddRow(grid, r++, Lang.Get("st.logdir"), logRow);
            AddRow(grid, r++, Lang.Get("st.language"), _language);
            AddRow(grid, r++, "", _restoreTabs);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var ok = new Button { Content = Lang.Get("common.ok"), Width = 90, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var cancel = new Button { Content = Lang.Get("common.cancel"), Width = 90, IsCancel = true };
            ok.Click += (ss, ee) => OnOk();
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(buttons, r);
            Grid.SetColumnSpan(buttons, 2);
            grid.Children.Add(buttons);
            Content = grid;
        }

        // A text box with a small swatch that previews the color as you type.
        private static UIElement ColorRow(TextBox box)
        {
            var swatch = new Border { Width = 22, Height = 18, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Margin = new Thickness(6, 0, 0, 0) };
            void Update()
            {
                int rgb = AppSettings.ParseColor(box.Text);
                swatch.Background = rgb < 0
                    ? Brushes.Transparent
                    : new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            }
            box.TextChanged += (s, e) => Update();
            Update();
            var row = new DockPanel();
            DockPanel.SetDock(swatch, Dock.Right);
            row.Children.Add(swatch);
            row.Children.Add(box);
            return row;
        }

        private static void AddRow(Grid grid, int row, string label, UIElement control)
        {
            while (grid.RowDefinitions.Count <= row) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var lbl = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4) };
            Grid.SetRow(lbl, row);
            grid.Children.Add(lbl);
            if (control is FrameworkElement fe) fe.Margin = new Thickness(0, 4, 0, 4);
            Grid.SetRow(control, row);
            Grid.SetColumn(control, 1);
            grid.Children.Add(control);
        }

        private void BrowseLogDir()
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog();
            if (!string.IsNullOrWhiteSpace(_logDir.Text) && System.IO.Directory.Exists(_logDir.Text)) dlg.InitialDirectory = _logDir.Text;
            if (dlg.ShowDialog(this) == true) _logDir.Text = dlg.FolderName;
        }

        private void Warn(string message) => MessageBox.Show(this, message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);

        private void OnOk()
        {
            if (!double.TryParse(_fontSize.Text.Trim(), out var fs) || fs < 6 || fs > 72) { Warn(Lang.Get("st.font_size_range")); return; }
            if (!int.TryParse(_scrollback.Text.Trim(), out var sb) || sb < 100 || sb > 200000) { Warn(Lang.Get("st.scrollback_min")); return; }
            foreach (var box in new[] { _fgColor, _bgColor, _cursorColor })
            {
                if (AppSettings.ParseColor(box.Text) < 0) { Warn(Lang.F("st.invalid_color", box.Text)); return; }
            }

            var result = _source.Clone();
            result.FontFamily = string.IsNullOrWhiteSpace(_fontFamily.Text) ? "Consolas" : _fontFamily.Text.Trim();
            result.FontSize = fs;
            result.ForegroundColor = _fgColor.Text.Trim();
            result.BackgroundColor = _bgColor.Text.Trim();
            result.CursorColor = _cursorColor.Text.Trim();
            result.ScrollbackLines = sb;
            result.LogSessions = _logEnabled.IsChecked == true;
            result.LogDirectory = _logDir.Text.Trim();
            result.Language = _language.SelectedIndex == 1 ? "cn" : "en";
            result.RestoreTabs = _restoreTabs.IsChecked == true;
            Result = result;
            DialogResult = true;
        }
    }
}
