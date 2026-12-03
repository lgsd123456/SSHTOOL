using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using KiroSSH.Services;
using Xunit;

namespace KiroSSH.Tests
{
    public class LangTests
    {
        [Fact]
        public void EveryKeyHasEnglishAndChinese()
        {
            foreach (var key in Lang.Keys)
            {
                Assert.False(string.IsNullOrWhiteSpace(Lang.GetIn(key, "en")), "missing English text: " + key);
                Assert.False(string.IsNullOrWhiteSpace(Lang.GetIn(key, "cn")), "missing Chinese text: " + key);
            }
        }

        [Fact]
        public void FormatPlaceholdersMatchBetweenLanguages()
        {
            var placeholder = new Regex(@"\{(\d+)\}");
            foreach (var key in Lang.Keys)
            {
                var en = placeholder.Matches(Lang.GetIn(key, "en")).Select(m => m.Value).Distinct().OrderBy(x => x);
                var cn = placeholder.Matches(Lang.GetIn(key, "cn")).Select(m => m.Value).Distinct().OrderBy(x => x);
                Assert.True(en.SequenceEqual(cn), "placeholders differ for " + key);
            }
        }

        // Catches typos: every "x.y" key passed to Lang.Get / Lang.F in the source must exist.
        [Fact]
        public void EveryKeyUsedInSourceExists()
        {
            var root = FindRepoRoot();
            var call = new Regex(@"Lang\.(?:Get|F)\(([^;]*)");
            var literal = new Regex("\"([a-z]+\\.[a-z0-9_]+)\"");
            var missing = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                         && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)
                         && !f.Contains(Path.DirectorySeparatorChar + "tests" + Path.DirectorySeparatorChar)
                         && !f.Contains(Path.DirectorySeparatorChar + "_backup" + Path.DirectorySeparatorChar))
                .SelectMany(f => call.Matches(File.ReadAllText(f)).Cast<Match>()
                    .SelectMany(m => literal.Matches(m.Groups[1].Value).Cast<Match>())
                    .Select(m => Path.GetFileName(f) + ": " + m.Groups[1].Value)
                    .Where(x => !Lang.HasKey(x.Substring(x.IndexOf(": ", StringComparison.Ordinal) + 2))))
                .Distinct()
                .ToList();
            Assert.True(missing.Count == 0, "Unknown language keys:\n" + string.Join("\n", missing));
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "KiroSSH.csproj"))) dir = dir.Parent;
            Assert.NotNull(dir);
            return dir.FullName;
        }
    }
}
