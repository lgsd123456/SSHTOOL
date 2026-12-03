using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Threading;
using KiroSSH.Models;
using Renci.SshNet;

namespace KiroSSH.Services
{
    public class HostKeyInfo
    {
        public string Host { get; set; }
        public int Port { get; set; }
        public string KeyType { get; set; }
        public string Md5 { get; set; }
        public string Sha256 { get; set; }
    }

    public class SshSession : IDisposable
    {
        private static readonly TimeSpan WatchdogInterval = TimeSpan.FromSeconds(5);

        private readonly SessionProfile _profile;
        private readonly object _directoryLock = new object();
        private readonly object _tunnelLock = new object();
        private readonly Dictionary<string, ForwardedPort> _forwards = new Dictionary<string, ForwardedPort>();
        private Func<HostKeyInfo, bool> _hostKeyCallback;
        private SshClient _ssh;
        private SftpClient _sftp;
        private ShellStream _shell;
        private string _currentDirectory;
        private string _previousDirectory;
        private string _homeDirectory;
        private Timer _watchdog;
        private bool _disposed;

        public event Action ConnectionLost;

        public SshSession(SessionProfile profile)
        {
            _profile = profile;
        }

        public SessionProfile Profile => _profile;
        public SshClient Ssh => _ssh;
        public SftpClient Sftp => _sftp;
        public ShellStream Shell => _shell;
        public bool IsConnected => (_ssh != null && _ssh.IsConnected) || (_sftp != null && _sftp.IsConnected);

        public string CurrentDirectory
        {
            get { lock (_directoryLock) return _currentDirectory; }
        }

        public string HomeDirectory
        {
            get { lock (_directoryLock) return string.IsNullOrEmpty(_homeDirectory) ? GuessHomeDirectory() : _homeDirectory; }
        }

        public void SetHostKeyCallback(Func<HostKeyInfo, bool> callback) { _hostKeyCallback = callback; }

        public static ConnectionInfo BuildConnectionInfo(SessionProfile p)
        {
            AuthenticationMethod auth;
            if (p.Auth == AuthMethod.PrivateKey && !string.IsNullOrWhiteSpace(p.PrivateKeyPath))
            {
                var key = string.IsNullOrEmpty(p.Passphrase)
                    ? new PrivateKeyFile(p.PrivateKeyPath)
                    : new PrivateKeyFile(p.PrivateKeyPath, p.Passphrase);
                auth = new PrivateKeyAuthenticationMethod(p.Username, key);
            }
            else
            {
                auth = new PasswordAuthenticationMethod(p.Username, p.Password ?? "");
            }

            ConnectionInfo info;
            var proxyType = (p.ProxyType ?? "None").Trim().ToUpperInvariant();
            bool hasProxy = !string.IsNullOrWhiteSpace(p.ProxyHost);
            if (hasProxy && (proxyType == "SOCKS5" || proxyType == "SOCKS4" || proxyType == "HTTP"))
            {
                var type = proxyType == "SOCKS5" ? ProxyTypes.Socks5 : proxyType == "SOCKS4" ? ProxyTypes.Socks4 : ProxyTypes.Http;
                info = new ConnectionInfo(p.Host, p.Port, p.Username, type, p.ProxyHost, p.ProxyPort,
                    p.ProxyUsername ?? "", p.ProxyPassword ?? "", auth);
            }
            else
            {
                info = new ConnectionInfo(p.Host, p.Port, p.Username, auth);
            }
            info.Timeout = TimeSpan.FromSeconds(p.ConnectionTimeout > 0 ? p.ConnectionTimeout : 20);
            return info;
        }

        // Connects, logs in and disconnects. Returns a short description of the server.
        public static string TestConnection(SessionProfile p)
        {
            var info = BuildConnectionInfo(p);
            string keyType = null, sha = null;
            using (var client = new SshClient(info))
            {
                client.HostKeyReceived += (s, e) =>
                {
                    keyType = e.HostKeyName;
                    sha = e.FingerPrintSHA256;
                    e.CanTrust = true;
                };
                client.Connect();
                var server = client.ConnectionInfo.ServerVersion;
                client.Disconnect();
                return "Server: " + server + "\nHost key: " + keyType + "  SHA256:" + sha;
            }
        }

        private void HookHostKey(BaseClient client)
        {
            if (_hostKeyCallback == null) return;
            client.HostKeyReceived += (sender, e) =>
            {
                var info = new HostKeyInfo
                {
                    Host = _profile.Host,
                    Port = _profile.Port,
                    KeyType = e.HostKeyName ?? "unknown",
                    Md5 = BitConverter.ToString(e.FingerPrint).Replace("-", ":").ToLowerInvariant(),
                    Sha256 = e.FingerPrintSHA256
                };
                e.CanTrust = _hostKeyCallback(info);
            };
        }

        private TimeSpan KeepAlive => TimeSpan.FromSeconds(_profile.KeepAliveInterval > 0 ? _profile.KeepAliveInterval : 10);

        public void ConnectShell()
        {
            var info = BuildConnectionInfo(_profile);
            _ssh = new SshClient(info);
            HookHostKey(_ssh);
            _ssh.Connect();
            _ssh.KeepAliveInterval = KeepAlive;

            string home = null;
            try
            {
                using (var cmd = _ssh.CreateCommand("echo $HOME"))
                {
                    var output = (cmd.Execute() ?? "").Trim();
                    if (output.StartsWith("/", StringComparison.Ordinal)) home = output;
                }
            }
            catch
            {
                // Some restricted shells refuse exec channels; fall back to a guess.
            }
            lock (_directoryLock)
            {
                _homeDirectory = home ?? GuessHomeDirectory();
                if (string.IsNullOrEmpty(_currentDirectory)) _currentDirectory = _homeDirectory;
            }
        }

        // Standalone SFTP connection (no shell).
        public void ConnectSftp()
        {
            var info = BuildConnectionInfo(_profile);
            _sftp = new SftpClient(info);
            HookHostKey(_sftp);
            _sftp.Connect();
            _sftp.KeepAliveInterval = KeepAlive;
        }

        // Opens SFTP over the existing SSH connection, so no second login is needed.
        public void EnsureSftpChannel()
        {
            if (_sftp != null && _sftp.IsConnected) return;
            if (_ssh == null || !_ssh.IsConnected) throw new InvalidOperationException("SSH not connected");

            var sftp = new SftpClient(_ssh.ConnectionInfo);
            var sessionProperty = typeof(BaseClient).GetProperty("Session", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var sshSession = sessionProperty?.GetValue(_ssh);
            if (sshSession == null) throw new InvalidOperationException("SSH session unavailable");
            sessionProperty.SetValue(sftp, sshSession);
            var onConnected = typeof(SftpClient).GetMethod("OnConnected", BindingFlags.Instance | BindingFlags.NonPublic);
            onConnected?.Invoke(sftp, null);
            if (!sftp.IsConnected) throw new InvalidOperationException("SFTP channel unavailable");
            _sftp = sftp;
        }

        private string GuessHomeDirectory()
        {
            return _profile.Username == "root" ? "/root" : "/home/" + _profile.Username;
        }

        public ShellStream OpenShell(int cols, int rows)
        {
            if (_shell != null) return _shell;
            _shell = _ssh.CreateShellStream("xterm-256color", (uint)cols, (uint)rows, 0, 0, 65536);
            StartConnectionMonitor();
            return _shell;
        }

        public void ResizePty(int cols, int rows)
        {
            try
            {
                if (_shell != null && _ssh != null && _ssh.IsConnected)
                    _shell.ChangeWindowSize((uint)cols, (uint)rows, 0, 0);
            }
            catch
            {
                // Resize is best effort; the connection may be closing.
            }
        }

        // ---------- Port forwarding ----------

        public bool IsTunnelActive(PortForward t)
        {
            lock (_tunnelLock) return _forwards.TryGetValue(t.Key, out var f) && f.IsStarted;
        }

        public void StartTunnel(PortForward t)
        {
            if (_ssh == null || !_ssh.IsConnected) throw new InvalidOperationException("SSH not connected");
            StopTunnel(t);
            ForwardedPort fwd;
            switch (t.Type)
            {
                case TunnelType.Remote:
                    fwd = new ForwardedPortRemote((uint)t.RemotePort, "127.0.0.1", (uint)t.LocalPort);
                    break;
                case TunnelType.Dynamic:
                    // Bind to loopback only so the proxy is not exposed to the local network.
                    fwd = new ForwardedPortDynamic("127.0.0.1", (uint)t.LocalPort);
                    break;
                default:
                    fwd = new ForwardedPortLocal("127.0.0.1", (uint)t.LocalPort, t.RemoteHost, (uint)t.RemotePort);
                    break;
            }
            _ssh.AddForwardedPort(fwd);
            try
            {
                fwd.Start();
            }
            catch
            {
                try { _ssh.RemoveForwardedPort(fwd); } catch { }
                throw;
            }
            lock (_tunnelLock) _forwards[t.Key] = fwd;
        }

        public void StopTunnel(PortForward t)
        {
            ForwardedPort fwd;
            lock (_tunnelLock)
            {
                if (!_forwards.TryGetValue(t.Key, out fwd)) return;
                _forwards.Remove(t.Key);
            }
            try { if (fwd.IsStarted) fwd.Stop(); } catch { }
            try { _ssh?.RemoveForwardedPort(fwd); } catch { }
            try { (fwd as IDisposable)?.Dispose(); } catch { }
        }

        // Starts every rule; returns one message per rule that failed.
        public List<string> StartTunnels(IEnumerable<PortForward> tunnels)
        {
            var errors = new List<string>();
            if (tunnels == null) return errors;
            foreach (var t in tunnels)
            {
                try { StartTunnel(t); }
                catch (Exception ex) { errors.Add(t.Describe() + ": " + ex.Message); }
            }
            return errors;
        }

        private void StopAllTunnels()
        {
            List<ForwardedPort> all;
            lock (_tunnelLock)
            {
                all = new List<ForwardedPort>(_forwards.Values);
                _forwards.Clear();
            }
            foreach (var f in all)
            {
                try { if (f.IsStarted) f.Stop(); } catch { }
                try { (f as IDisposable)?.Dispose(); } catch { }
            }
        }

        // ---------- Connection monitoring ----------

        private void StartConnectionMonitor()
        {
            StopConnectionMonitor();
            _watchdog = new Timer(_ => CheckConnection(), null, WatchdogInterval, WatchdogInterval);
        }

        private void StopConnectionMonitor()
        {
            var w = _watchdog;
            _watchdog = null;
            try { w?.Dispose(); } catch { }
        }

        private void CheckConnection()
        {
            try
            {
                if (_ssh == null || !_ssh.IsConnected || (_shell != null && !_shell.CanRead)) NotifyConnectionLost();
            }
            catch
            {
                NotifyConnectionLost();
            }
        }

        private void NotifyConnectionLost()
        {
            StopConnectionMonitor();
            try { _shell?.Close(); } catch { }
            ConnectionLost?.Invoke();
        }

        // ---------- Working directory tracking (for opening SFTP at the shell's folder) ----------

        public void ApplyShellCommand(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return;
            var trimmed = command.Trim();
            if (!trimmed.StartsWith("cd", StringComparison.Ordinal)) return;
            if (trimmed.Length > 2 && !char.IsWhiteSpace(trimmed[2])) return;

            var argument = ParseCdArgument(trimmed.Substring(2));
            if (argument == null) return;

            string previous, current, home;
            lock (_directoryLock)
            {
                previous = _previousDirectory;
                current = _currentDirectory;
                home = string.IsNullOrEmpty(_homeDirectory) ? GuessHomeDirectory() : _homeDirectory;
            }

            if (argument == "-")
            {
                if (!string.IsNullOrEmpty(previous)) SetCurrentDirectory(previous);
                return;
            }

            string candidate;
            if (argument.Length == 0 || argument == "~") candidate = home;
            else if (argument.StartsWith("~/", StringComparison.Ordinal)) candidate = PathUtil.RemoteJoin(home, argument.Substring(2));
            else if (argument.StartsWith("/", StringComparison.Ordinal)) candidate = argument;
            else candidate = PathUtil.RemoteJoin(string.IsNullOrEmpty(current) ? home : current, argument);

            SetCurrentDirectory(PathUtil.NormalizeUnixPath(candidate));
        }

        private void SetCurrentDirectory(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            lock (_directoryLock)
            {
                if (_currentDirectory == path) return;
                _previousDirectory = _currentDirectory;
                _currentDirectory = path;
            }
        }

        private static string ParseCdArgument(string text)
        {
            text = text.TrimStart();
            if (text.Length == 0) return "";
            var result = new StringBuilder();
            char quote = '\0';
            bool escaped = false;
            foreach (var ch in text)
            {
                if (escaped) { result.Append(ch); escaped = false; continue; }
                if (ch == '\\') { escaped = true; continue; }
                if (quote != '\0')
                {
                    if (ch == quote) quote = '\0';
                    else result.Append(ch);
                    continue;
                }
                if (ch == '\'' || ch == '"') { quote = ch; continue; }
                if (char.IsWhiteSpace(ch)) break;
                result.Append(ch);
            }
            return result.ToString();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StopConnectionMonitor();
            StopAllTunnels();
            try { _shell?.Dispose(); } catch { }
            try { if (_sftp != null) { if (_sftp.IsConnected) _sftp.Disconnect(); _sftp.Dispose(); } } catch { }
            try { if (_ssh != null) { if (_ssh.IsConnected) _ssh.Disconnect(); _ssh.Dispose(); } } catch { }
        }
    }
}
