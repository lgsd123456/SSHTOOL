using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KiroSSH.Models
{
    public class SessionProfile
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "New Session";
        public string Host { get; set; } = "";
        public int Port { get; set; } = 22;
        public string Username { get; set; } = "";
        public AuthMethod Auth { get; set; } = AuthMethod.Password;
        public string Password { get; set; } = "";
        public string PrivateKeyPath { get; set; } = "";
        public string Passphrase { get; set; } = "";
        public string Group { get; set; } = "Default";
        public int ConnectionTimeout { get; set; } = 20;
        public int KeepAliveInterval { get; set; } = 10;
        public string ProxyType { get; set; } = "None";
        public string ProxyHost { get; set; } = "";
        public int ProxyPort { get; set; } = 1080;
        public string ProxyUsername { get; set; } = "";
        public string ProxyPassword { get; set; } = "";

        // Commands sent to the shell after login, one per line.
        public string StartupCommand { get; set; } = "";
        public bool AutoReconnect { get; set; }
        public List<PortForward> Tunnels { get; set; } = new List<PortForward>();
        public List<string> RemoteBookmarks { get; set; } = new List<string>();

        [JsonIgnore]
        public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Host : Name;

        [JsonIgnore]
        public string Endpoint => (string.IsNullOrEmpty(Username) ? "" : Username + "@") + Host + (Port == 22 ? "" : ":" + Port);

        // Full copy that keeps the same Id (used for runtime connection copies and storage).
        public SessionProfile DeepCopy()
        {
            var copy = JsonSerializer.Deserialize<SessionProfile>(JsonSerializer.Serialize(this));
            copy.EnsureCollections();
            return copy;
        }

        // Copy for "Duplicate session": new Id and a "(Copy)" name.
        public SessionProfile Clone()
        {
            var copy = DeepCopy();
            copy.Id = Guid.NewGuid().ToString("N");
            copy.Name = string.IsNullOrWhiteSpace(Name) ? "New Session (Copy)" : Name.TrimEnd() + " (Copy)";
            return copy;
        }

        public void EnsureCollections()
        {
            if (Tunnels == null) Tunnels = new List<PortForward>();
            if (RemoteBookmarks == null) RemoteBookmarks = new List<string>();
            if (string.IsNullOrWhiteSpace(Group)) Group = "Default";
        }

        public override string ToString() => DisplayName;
    }
}
