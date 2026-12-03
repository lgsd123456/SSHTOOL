using System.Text.Json.Serialization;

namespace KiroSSH.Models
{
    public enum TunnelType { Local, Remote, Dynamic }

    // A saved port-forwarding rule.
    //   Local:   127.0.0.1:LocalPort on this PC  -> RemoteHost:RemotePort (reached from the server)
    //   Remote:  RemotePort on the server        -> 127.0.0.1:LocalPort on this PC
    //   Dynamic: SOCKS5 proxy on 127.0.0.1:LocalPort
    public class PortForward
    {
        public TunnelType Type { get; set; } = TunnelType.Local;
        public int LocalPort { get; set; } = 8080;
        public string RemoteHost { get; set; } = "127.0.0.1";
        public int RemotePort { get; set; } = 80;

        // Stable identity used to match saved rules with running forwards.
        [JsonIgnore]
        public string Key => Type + ":" + LocalPort + ":" + (RemoteHost ?? "") + ":" + RemotePort;

        public string Describe()
        {
            switch (Type)
            {
                case TunnelType.Dynamic: return "[D] SOCKS5 127.0.0.1:" + LocalPort;
                case TunnelType.Remote: return "[R] server:" + RemotePort + " -> 127.0.0.1:" + LocalPort;
                default: return "[L] 127.0.0.1:" + LocalPort + " -> " + RemoteHost + ":" + RemotePort;
            }
        }

        public override string ToString() => Describe();
    }
}
