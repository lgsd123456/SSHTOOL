using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using KiroSSH.Models;

namespace KiroSSH.Services
{
    public static class SessionImportExport
    {
        // Exports sessions without any secrets (passwords, passphrases, proxy passwords).
        public static void ExportJson(IEnumerable<SessionProfile> sessions, string path)
        {
            var list = sessions.Select(s =>
            {
                var c = s.DeepCopy();
                c.Password = "";
                c.Passphrase = "";
                c.ProxyPassword = "";
                return c;
            }).ToList();
            File.WriteAllText(path, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
        }

        public static List<SessionProfile> ImportJson(string path)
        {
            var list = JsonSerializer.Deserialize<List<SessionProfile>>(File.ReadAllText(path)) ?? new List<SessionProfile>();
            foreach (var p in list)
            {
                // New ids so imported sessions never collide with existing ones.
                p.Id = Guid.NewGuid().ToString("N");
                p.EnsureCollections();
            }
            return list;
        }

        public static List<SessionProfile> ImportXsh(string folderPath)
        {
            var result = new List<SessionProfile>();
            foreach (var file in Directory.GetFiles(folderPath, "*.xsh", SearchOption.AllDirectories))
            {
                try
                {
                    var p = ParseXsh(file);
                    if (p != null) result.Add(p);
                }
                catch
                {
                    // Skip files that cannot be parsed.
                }
            }
            return result;
        }

        private static SessionProfile ParseXsh(string file)
        {
            var p = new SessionProfile { Name = Path.GetFileNameWithoutExtension(file) };
            foreach (var line in File.ReadAllLines(file))
            {
                var kv = line.Split(new[] { '=' }, 2);
                if (kv.Length != 2) continue;
                var key = kv[0].Trim();
                var val = kv[1].Trim();
                if (key.Equals("Host", StringComparison.OrdinalIgnoreCase)) p.Host = val;
                else if (key.Equals("Port", StringComparison.OrdinalIgnoreCase) && int.TryParse(val, out var port)) p.Port = port;
                else if (key.Equals("UserName", StringComparison.OrdinalIgnoreCase)) p.Username = val;
            }
            return string.IsNullOrWhiteSpace(p.Host) ? null : p;
        }
    }
}
