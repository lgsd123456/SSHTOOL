using System;
using System.IO;

namespace KiroSSH.Services
{
    public class SessionLogger : IDisposable
    {
        private StreamWriter _writer;
        private readonly string _path;

        public SessionLogger(string directory, string sessionName)
        {
            if (string.IsNullOrWhiteSpace(directory))
                directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KiroSSH", "logs");
            Directory.CreateDirectory(directory);
            var safe = string.Join("_", sessionName.Split(Path.GetInvalidFileNameChars()));
            var fileName = safe + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log";
            _path = Path.Combine(directory, fileName);
            _writer = new StreamWriter(_path, true, System.Text.Encoding.UTF8);
            _writer.AutoFlush = true;
            _writer.WriteLine("--- Session started: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ---");
        }

        public string FilePath => _path;

        public void Write(string data)
        {
            if (_writer == null) return;
            try { _writer.Write(data); } catch { }
        }

        public void Dispose()
        {
            if (_writer != null)
            {
                try { _writer.WriteLine(); _writer.WriteLine("--- Session ended: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ---"); } catch { }
                _writer.Dispose();
                _writer = null;
            }
        }
    }
}
