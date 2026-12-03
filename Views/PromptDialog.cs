using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KiroSSH.Services;

namespace KiroSSH.Views
{
    public sealed class PromptResult
    {
        public string Value { get; set; }
        public bool Save { get; set; }
    }

    // Asks for a password or key passphrase at connect time.
    public static class PromptDialog
    {
        public static PromptResult Ask(Window owner, string title, string message, string error, bool allowSave)
        {
            var w = new Window
            {
                Title = title,
                Width = 420,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false
            };
            if (owner != null && owner.IsVisible) w.Owner = owner;

            var root = new StackPanel { Margin = new Thickness(14) };
            if (!string.IsNullOrEmpty(error))
                root.Children.Add(new TextBlock { Text = error, Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            root.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            var box = new PasswordBox { Margin = new Thickness(0, 0, 0, 8) };
            root.Children.Add(box);
            var save = new CheckBox { Content = Lang.Get("pr.save"), Margin = new Thickness(0, 0, 0, 12), Visibility = allowSave ? Visibility.Visible : Visibility.Collapsed };
            root.Children.Add(save);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var ok = new Button { Content = Lang.Get("common.ok"), MinWidth = 80, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var cancel = new Button { Content = Lang.Get("common.cancel"), MinWidth = 80, IsCancel = true };
            ok.Click += (s, e) => w.DialogResult = true;
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            root.Children.Add(buttons);
            w.Content = root;
            w.Loaded += (s, e) => box.Focus();

            if (w.ShowDialog() != true) return null;
            return new PromptResult { Value = box.Password, Save = save.IsChecked == true };
        }
    }
}
