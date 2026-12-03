using System;
using System.Threading;
using System.Windows;
using KiroSSH.Models;
using KiroSSH.Services;
using KiroSSH.Views;

namespace KiroSSH
{
    public partial class App : Application
    {
        private const string MutexName = "KiroSSH_SingleInstance_Mutex";
        private const string ActivateEventName = "KiroSSH_Activate_Event";

        private Mutex _mutex;
        private bool _ownsMutex;
        private EventWaitHandle _activateEvent;
        private RegisteredWaitHandle _activateWait;

        protected override void OnStartup(StartupEventArgs e)
        {
            Lang.Current = AppSettings.Current.Language;
            _mutex = new Mutex(true, MutexName, out _ownsMutex);
            if (!_ownsMutex)
            {
                // Another instance is running: ask it to show its window, then quit.
                try
                {
                    using (var ev = EventWaitHandle.OpenExisting(ActivateEventName)) ev.Set();
                }
                catch
                {
                    MessageBox.Show(Lang.Get("msg.already_running"), "KiroSSH", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                Shutdown();
                return;
            }

            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            _activateWait = ThreadPool.RegisterWaitForSingleObject(_activateEvent, (state, timedOut) =>
            {
                Dispatcher.BeginInvoke(new Action(() => (MainWindow as KiroSSH.Views.MainWindow)?.BringToFront()));
            }, null, Timeout.Infinite, false);

            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { _activateWait?.Unregister(null); } catch { }
            try { _activateEvent?.Dispose(); } catch { }
            if (_mutex != null)
            {
                if (_ownsMutex) { try { _mutex.ReleaseMutex(); } catch { } }
                _mutex.Dispose();
            }
            base.OnExit(e);
        }
    }
}
