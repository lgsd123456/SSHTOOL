using System.Windows;
using System.Windows.Controls;
using KiroSSH.Services;

namespace KiroSSH.Views
{
    // Asks the user about conflicts and errors during one transfer batch and remembers
    // "do this for all remaining" choices. Called from the transfer worker thread.
    public class TransferResolver
    {
        private readonly Window _owner;
        private readonly BatchDecisions _decisions;

        public TransferResolver(Window owner, BatchDecisions decisions)
        {
            _owner = owner;
            _decisions = decisions;
        }

        public ConflictAction ResolveConflict(string fileName, string destinationFolder)
        {
            if (_decisions.RememberedConflict.HasValue) return _decisions.RememberedConflict.Value;

            ConflictAction result = ConflictAction.Cancel;
            _owner.Dispatcher.Invoke(() =>
            {
                var dlg = new ConflictErrorDialog(
                    Lang.Get("cf.title"),
                    Lang.F("cf.msg", fileName, destinationFolder),
                    new[] { Lang.Get("cf.replace"), Lang.Get("cf.skip"), Lang.Get("cf.rename"), Lang.Get("cf.cancel") },
                    defaultIndex: 1,
                    applyAllLabel: Lang.Get("cf.apply_all"),
                    owner: _owner);
                dlg.ShowDialog();
                switch (dlg.ChosenIndex)
                {
                    case 0: result = ConflictAction.Replace; break;
                    case 1: result = ConflictAction.Skip; break;
                    case 2: result = ConflictAction.Rename; break;
                    default: result = ConflictAction.Cancel; break;
                }
                _decisions.RecordConflict(result, dlg.ApplyToAll);
            });
            return result;
        }

        public ErrorAction AskError(string fileName, string message)
        {
            ErrorAction result = ErrorAction.Abort;
            _owner.Dispatcher.Invoke(() =>
            {
                var dlg = new ConflictErrorDialog(
                    Lang.Get("err.title"),
                    Lang.F("err.msg", fileName, message),
                    new[] { Lang.Get("err.retry"), Lang.Get("err.skip"), Lang.Get("err.abort") },
                    defaultIndex: 1,
                    applyAllLabel: Lang.Get("err.apply_all"),
                    owner: _owner);
                dlg.ShowDialog();
                switch (dlg.ChosenIndex)
                {
                    case 0: result = ErrorAction.Retry; break;
                    case 1: result = ErrorAction.Skip; break;
                    default: result = ErrorAction.Abort; break;
                }
                _decisions.RecordError(result, dlg.ApplyToAll);
            });
            return result;
        }
    }

    // Modal dialog with N action buttons and an "apply to all" checkbox.
    // The last button is the cancel choice (Esc or closing the window selects it).
    public class ConflictErrorDialog : Window
    {
        public int ChosenIndex { get; private set; } = -1;
        public bool ApplyToAll { get; private set; }

        public ConflictErrorDialog(string title, string message, string[] buttons, int defaultIndex, string applyAllLabel, Window owner)
        {
            Title = title;
            Width = 500;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            if (owner != null && owner.IsVisible) Owner = owner;

            var root = new StackPanel { Margin = new Thickness(16) };
            root.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
            var applyAll = new CheckBox { Content = applyAllLabel, Margin = new Thickness(0, 0, 0, 12) };
            root.Children.Add(applyAll);

            var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            for (int i = 0; i < buttons.Length; i++)
            {
                int idx = i;
                var b = new Button
                {
                    Content = buttons[i],
                    MinWidth = 84,
                    Margin = new Thickness(6, 0, 0, 0),
                    Padding = new Thickness(10, 4, 10, 4),
                    IsDefault = i == defaultIndex,
                    IsCancel = i == buttons.Length - 1
                };
                b.Click += (s, e) =>
                {
                    ChosenIndex = idx;
                    ApplyToAll = applyAll.IsChecked == true;
                    DialogResult = true;
                };
                panel.Children.Add(b);
            }
            root.Children.Add(panel);
            Content = root;
        }
    }
}
