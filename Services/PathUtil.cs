using System;
using System.Collections.Generic;
using System.IO;

namespace KiroSSH.Services
{
    // Pure path helpers for remote (Unix-style) paths and unique-name generation.
    public static class PathUtil
    {
        public static string RemoteParent(string path)
        {
            if (string.IsNullOrEmpty(path)) return "/";
            var trimmed = path.TrimEnd('/');
            if (trimmed.Length == 0) return "/";
            int i = trimmed.LastIndexOf('/');
            if (i <= 0) return "/";
            return trimmed.Substring(0, i);
        }

        public static string RemoteJoin(string dir, string name)
        {
            if (string.IsNullOrEmpty(dir)) return name ?? "";
            if (string.IsNullOrEmpty(name)) return dir;
            return dir.EndsWith("/", StringComparison.Ordinal) ? dir + name : dir + "/" + name;
        }

        public static string RemoteFileName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            var trimmed = path.TrimEnd('/');
            int i = trimmed.LastIndexOf('/');
            return i < 0 ? trimmed : trimmed.Substring(i + 1);
        }

        public static string NormalizeUnixPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            bool absolute = path.StartsWith("/", StringComparison.Ordinal);
            var parts = new List<string>();
            foreach (var segment in path.Split('/'))
            {
                if (segment.Length == 0 || segment == ".") continue;
                if (segment == "..")
                {
                    if (parts.Count > 0) parts.RemoveAt(parts.Count - 1);
                    continue;
                }
                parts.Add(segment);
            }
            if (absolute) return "/" + string.Join("/", parts);
            return parts.Count == 0 ? "." : string.Join("/", parts);
        }

        // Returns fileName if it does not exist, otherwise "stem (n).ext" for the first free n.
        // Returns null when no free name is found within maxAttempts.
        public static string MakeUniqueName(string fileName, Func<string, bool> exists, int maxAttempts = 1000)
        {
            if (exists == null) throw new ArgumentNullException(nameof(exists));
            if (!exists(fileName)) return fileName;
            string stem = Path.GetFileNameWithoutExtension(fileName);
            string ext = Path.GetExtension(fileName);
            if (string.IsNullOrEmpty(stem))
            {
                // Dotfiles such as ".bashrc": treat the whole name as the stem.
                stem = fileName;
                ext = "";
            }
            for (int n = 1; n <= maxAttempts; n++)
            {
                string candidate = stem + " (" + n + ")" + ext;
                if (!exists(candidate)) return candidate;
            }
            return null;
        }

        private static readonly HashSet<string> ReservedWindowsNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

        // Makes a remote (Unix) file name usable on Windows: replaces \ / : * ? " < > | and control
        // characters with "_", strips trailing dots/spaces, and prefixes reserved names such as "nul".
        public static string SanitizeWindowsFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "_";
            var chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                if (c < 32 || c == '\\' || c == '/' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|')
                    chars[i] = '_';
            }
            var result = new string(chars).TrimEnd('.', ' ');
            if (result.Length == 0) result = "_";
            var stem = result.Split('.')[0];
            if (ReservedWindowsNames.Contains(stem)) result = "_" + result;
            return result;
        }

        public static string FormatSize(long size)
        {
            if (size < 1024) return size + " B";
            double v = size;
            string[] units = { "KB", "MB", "GB", "TB" };
            int i = -1;
            do { v /= 1024.0; i++; } while (v >= 1024 && i < units.Length - 1);
            return v.ToString("0.0") + " " + units[i];
        }
    }
}
