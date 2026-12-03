using System.Windows;
using System.Windows.Controls;
using KiroSSH.Services;

namespace KiroSSH.Views
{
    public static class InputBox
    {
        // Returns the entered text, or null when cancelled.
        public static string Show(string title, string prompt, string initial, Window owner)
        {
            var w = new Window
            {
                Title = title,
                Width = 420,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false
            };
            if (owner != null && owner.IsVisible) w.Owner = owner;

            var root = new StackPanel { Margin = new Thickness(12) };
            root.Children.Add(new TextBlock { Text = prompt, Margin = new Thickness(0, 0, 0, 6) });
            var tb = new TextBox { Text = initial ?? "", Margin = new Thickness(0, 0, 0, 12) };
            root.Children.Add(tb);
            var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var ok = new Button { Content = Lang.Get("common.ok"), Width = 80, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var cancel = new Button { Content = Lang.Get("common.cancel"), Width = 80, IsCancel = true };
            string result = null;
            ok.Click += (s, e) => { result = tb.Text; w.DialogResult = true; };
            panel.Children.Add(ok);
            panel.Children.Add(cancel);
            root.Children.Add(panel);
            w.Content = root;
            w.Loaded += (s, e) =>
            {
                tb.Focus();
                // Select the name without the extension, like Explorer does when renaming.
                int dot = tb.Text.LastIndexOf('.');
                if (dot > 0) tb.Select(0, dot); else tb.SelectAll();
            };
            return w.ShowDialog() == true ? result : null;
        }
    }
}
