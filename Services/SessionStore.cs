using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using KiroSSH.Models;

namespace KiroSSH.Services
{
    public class SessionStore
    {
        private readonly string _path;

        public SessionStore()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KiroSSH");
            Directory.CreateDirectory(dir);
            _path = Path.Combine(dir, "sessions.json");
        }

        public string FilePath => _path;

        public List<SessionProfile> Load()
        {
            if (!File.Exists(_path)) return new List<SessionProfile>();
            try
            {
                var list = JsonSerializer.Deserialize<List<SessionProfile>>(File.ReadAllText(_path)) ?? new List<SessionProfile>();
                foreach (var p in list)
                {
                    p.EnsureCollections();
                    p.Password = CryptoHelper.Decrypt(p.Password);
                    p.Passphrase = CryptoHelper.Decrypt(p.Passphrase);
                    p.ProxyPassword = CryptoHelper.Decrypt(p.ProxyPassword);
                }
                return list;
            }
            catch
            {
                // Keep the unreadable file so the next save does not destroy the user's sessions.
                try { File.Copy(_path, _path + ".bad-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true); } catch { }
                return new List<SessionProfile>();
            }
        }

        public void Save(IEnumerable<SessionProfile> sessions)
        {
            var toSave = new List<SessionProfile>();
            foreach (var p in sessions)
            {
                var copy = p.DeepCopy();
                copy.Password = CryptoHelper.Encrypt(p.Password);
                copy.Passphrase = CryptoHelper.Encrypt(p.Passphrase);
                copy.ProxyPassword = CryptoHelper.Encrypt(p.ProxyPassword);
                toSave.Add(copy);
            }
            var json = JsonSerializer.Serialize(toSave, new JsonSerializerOptions { WriteIndented = true });
            // Write to a temp file first so a crash mid-write cannot truncate the real file.
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, json);
            File.Copy(tmp, _path, true);
            File.Delete(tmp);
        }
    }
}
