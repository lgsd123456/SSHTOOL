using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Renci.SshNet;

namespace KiroSSH.Services
{
    // Downloads a remote file to a temp folder, opens it with the default program,
    // and uploads it back every time the local copy is saved.
    public class RemoteFileEditor : IDisposable
    {
        private sealed class Entry
        {
            public string RemotePath;
            public string LocalPath;
            public FileSystemWatcher Watcher;
            public Timer Debounce;
            public DateTime LastUploadedWrite;
            public int Uploading;
        }

        private readonly SftpClient _sftp;
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly object _lock = new object();
        private bool _disposed;

        // Raised on a background thread: (remote path, size text)
        public event Action<string, string> Uploaded;
        // Raised on a background thread: (remote path, error message)
        public event Action<string, string> UploadFailed;

        public RemoteFileEditor(SftpClient sftp)
        {
            _sftp = sftp;
        }

        public async Task OpenAsync(string remotePath)
        {
            var dir = Path.Combine(Path.GetTempPath(), "KiroSSH", "edit", Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            var local = Path.Combine(dir, PathUtil.RemoteFileName(remotePath));

            await Task.Run(() =>
            {
                using (var fs = File.Create(local)) _sftp.DownloadFile(remotePath, fs);
            });

            var entry = new Entry
            {
                RemotePath = remotePath,
                LocalPath = local,
                LastUploadedWrite = File.GetLastWriteTimeUtc(local)
            };
            entry.Debounce = new Timer(_ => UploadIfChanged(entry), null, Timeout.Infinite, Timeout.Infinite);
            entry.Watcher = new FileSystemWatcher(dir, Path.GetFileName(local))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName
            };
            FileSystemEventHandler onChange = (s, e) => Schedule(entry);
            entry.Watcher.Changed += onChange;
            entry.Watcher.Created += onChange;
            entry.Watcher.Renamed += (s, e) => Schedule(entry);
            entry.Watcher.EnableRaisingEvents = true;

            lock (_lock) _entries.Add(entry);

            Process.Start(new ProcessStartInfo(local) { UseShellExecute = true });
        }

        private void Schedule(Entry entry)
        {
            if (_disposed) return;
            // Editors often write a file in several steps; wait until writes settle.
            try { entry.Debounce.Change(800, Timeout.Infinite); } catch (ObjectDisposedException) { }
        }

        private void UploadIfChanged(Entry entry)
        {
            if (_disposed || Interlocked.Exchange(ref entry.Uploading, 1) == 1) return;
            try
            {
                if (!File.Exists(entry.LocalPath)) return;
                var write = File.GetLastWriteTimeUtc(entry.LocalPath);
                if (write == entry.LastUploadedWrite) return;

                Exception last = null;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    try
                    {
                        // The editor may still hold the file open; share access instead of locking it.
                        using (var fs = new FileStream(entry.LocalPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        {
                            _sftp.UploadFile(fs, entry.RemotePath, true);
                            entry.LastUploadedWrite = write;
                            Uploaded?.Invoke(entry.RemotePath, PathUtil.FormatSize(fs.Length));
                        }
                        return;
                    }
                    catch (IOException ex)
                    {
                        last = ex;
                        Thread.Sleep(500);
                    }
                }
                if (last != null) throw last;
            }
            catch (Exception ex)
            {
                UploadFailed?.Invoke(entry.RemotePath, ex.Message);
            }
            finally
            {
                Interlocked.Exchange(ref entry.Uploading, 0);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            lock (_lock)
            {
                foreach (var e in _entries)
                {
                    try { e.Watcher.EnableRaisingEvents = false; e.Watcher.Dispose(); } catch { }
                    try { e.Debounce.Dispose(); } catch { }
                }
                _entries.Clear();
            }
        }
    }
}
