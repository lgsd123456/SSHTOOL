using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KiroSSH.Services
{
    public class HostKeyStore
    {
        private readonly string _path;
        private readonly Dictionary<string, string> _keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public HostKeyStore()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KiroSSH");
            Directory.CreateDirectory(dir);
            _path = Path.Combine(dir, "known_hosts");
            Load();
        }

        private void Load()
        {
            if (!File.Exists(_path)) return;
            foreach (var line in File.ReadAllLines(_path))
            {
                var parts = line.Split(new[] { (char)32 }, 2);
                if (parts.Length == 2) _keys[parts[0]] = parts[1];
            }
        }

        private void SaveAll()
        {
            var lines = _keys.Select(kv => kv.Key + " " + kv.Value).ToList();
            File.WriteAllLines(_path, lines);
        }

        private static string MakeKey(string host, int port) => host + ":" + port;

        public enum VerifyResult { Trusted, Unknown, Changed }

        public VerifyResult Verify(string host, int port, string fingerprint)
        {
            var key = MakeKey(host, port);
            if (!_keys.ContainsKey(key)) return VerifyResult.Unknown;
            return _keys[key] == fingerprint ? VerifyResult.Trusted : VerifyResult.Changed;
        }

        public void Trust(string host, int port, string fingerprint)
        {
            _keys[MakeKey(host, port)] = fingerprint;
            SaveAll();
        }

        public void Remove(string host, int port)
        {
            _keys.Remove(MakeKey(host, port));
            SaveAll();
        }
    }
}
