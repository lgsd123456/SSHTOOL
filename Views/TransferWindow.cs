using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using KiroSSH.Services;

namespace KiroSSH.Views
{
    // Non-modal progress window for one transfer batch. Closing it cancels the batch.
    public class TransferWindow : Window
    {
        private readonly TextBlock _fileLabel;
        private readonly TextBlock _speedLabel;
        private readonly TextBlock _sizeLabel;
        private readonly ProgressBar _fileProgress;
        private readonly ProgressBar _totalProgress;
        private readonly TextBlock _totalLabel;
        private readonly Button _cancelBtn;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly Stopwatch _throttle = Stopwatch.StartNew();
        private bool _closingByCode;

        public CancellationToken Token => _cts.Token;

        public TransferWindow(string title, Window owner)
        {
            Title = title;
            Width = 500;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            if (owner != null && owner.IsVisible) Owner = owner;

            var root = new StackPanel { Margin = new Thickness(16) };
            _fileLabel = new TextBlock { Text = Lang.Get("tw.preparing"), Margin = new Thickness(0, 0, 0, 6), TextTrimming = TextTrimming.CharacterEllipsis };
            root.Children.Add(_fileLabel);

            var sizeRow = new DockPanel();
            _speedLabel = new TextBlock();
            DockPanel.SetDock(_speedLabel, Dock.Right);
            _sizeLabel = new TextBlock();
            sizeRow.Children.Add(_speedLabel);
            sizeRow.Children.Add(_sizeLabel);
            root.Children.Add(sizeRow);

            _fileProgress = new ProgressBar { Height = 18, Margin = new Thickness(0, 6, 0, 8), Maximum = 100 };
            root.Children.Add(_fileProgress);
            _totalLabel = new TextBlock { Margin = new Thickness(0, 0, 0, 2) };
            root.Children.Add(_totalLabel);
            _totalProgress = new ProgressBar { Height = 12, Margin = new Thickness(0, 0, 0, 12), Maximum = 100 };
            root.Children.Add(_totalProgress);

            _cancelBtn = new Button { Content = Lang.Get("tw.cancel"), MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(10, 3, 10, 3), IsCancel = true };
            _cancelBtn.Click += (s, e) => RequestCancel();
            root.Children.Add(_cancelBtn);
            Content = root;

            Closing += (s, e) => { if (!_closingByCode) _cts.Cancel(); };
        }

        private void RequestCancel()
        {
            _cts.Cancel();
            _cancelBtn.IsEnabled = false;
            _cancelBtn.Content = Lang.Get("tw.cancelling");
        }

        public void SetQueued()
        {
            Dispatcher.BeginInvoke((Action)(() => _fileLabel.Text = Lang.Get("tw.queued")));
        }

        public void UpdateFile(string fileName, int index, int total)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                _fileLabel.Text = Lang.F("tw.file", fileName);
                _totalLabel.Text = Lang.F("tw.overall", index, total);
                _totalProgress.Value = total > 0 ? (double)(index - 1) / total * 100 : 0;
                _fileProgress.Value = 0;
                _sizeLabel.Text = "";
                _speedLabel.Text = "";
            }));
        }

        public void UpdateFileProgress(long transferred, long total, DateTime startTime)
        {
            // Progress callbacks can arrive thousands of times per second; refresh at most ~10 times per second.
            bool done = total > 0 && transferred >= total;
            if (!done && _throttle.ElapsedMilliseconds < 100) return;
            _throttle.Restart();
            Dispatcher.BeginInvoke((Action)(() =>
            {
                _fileProgress.Value = total > 0 ? Math.Min(100, (double)transferred / total * 100) : 0;
                _sizeLabel.Text = PathUtil.FormatSize(transferred) + " / " + PathUtil.FormatSize(total);
                var elapsed = DateTime.Now - startTime;
                if (elapsed.TotalSeconds > 0.5)
                    _speedLabel.Text = PathUtil.FormatSize((long)(transferred / elapsed.TotalSeconds)) + "/s";
            }));
        }

        public void Complete()
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                _closingByCode = true;
                try { Close(); } catch (InvalidOperationException) { }
            }));
        }
    }
}
