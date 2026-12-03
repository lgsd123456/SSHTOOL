using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using KiroSSH.Models;
using KiroSSH.Services;
using KiroSSH.Views;
using Xunit;

namespace KiroSSH.Tests
{
    public class PathUtilTests
    {
        [Theory]
        [InlineData("/a/b", "/a")]
        [InlineData("/a/b/", "/a")]
        [InlineData("/a", "/")]
        [InlineData("/", "/")]
        [InlineData("", "/")]
        public void RemoteParent(string path, string expected) => Assert.Equal(expected, PathUtil.RemoteParent(path));

        [Theory]
        [InlineData("/", "x", "/x")]
        [InlineData("/a", "x", "/a/x")]
        [InlineData("/a/", "x", "/a/x")]
        public void RemoteJoin(string dir, string name, string expected) => Assert.Equal(expected, PathUtil.RemoteJoin(dir, name));

        [Theory]
        [InlineData("/a/./b/../c", "/a/c")]
        [InlineData("/..", "/")]
        [InlineData("a/../..", ".")]
        [InlineData("/home//lg/", "/home/lg")]
        public void NormalizeUnixPath(string path, string expected) => Assert.Equal(expected, PathUtil.NormalizeUnixPath(path));

        [Fact]
        public void MakeUniqueName_PicksFirstFreeNumber()
        {
            var existing = new HashSet<string> { "f.txt", "f (1).txt" };
            Assert.Equal("f (2).txt", PathUtil.MakeUniqueName("f.txt", existing.Contains));
            Assert.Equal("g.txt", PathUtil.MakeUniqueName("g.txt", existing.Contains));
        }

        [Fact]
        public void MakeUniqueName_HandlesDotfiles()
        {
            var existing = new HashSet<string> { ".bashrc" };
            Assert.Equal(".bashrc (1)", PathUtil.MakeUniqueName(".bashrc", existing.Contains));
        }

        [Fact]
        public void MakeUniqueName_ReturnsNullWhenEverythingIsTaken()
        {
            Assert.Null(PathUtil.MakeUniqueName("f.txt", _ => true, maxAttempts: 3));
        }

        [Theory]
        [InlineData("a:b?c", "a_b_c")]
        [InlineData("nul", "_nul")]
        [InlineData("NUL.txt", "_NUL.txt")]
        [InlineData("x. ", "x")]
        [InlineData("...", "_")]
        [InlineData("normal.log", "normal.log")]
        public void SanitizeWindowsFileName(string name, string expected) => Assert.Equal(expected, PathUtil.SanitizeWindowsFileName(name));

        [Fact]
        public void FormatSize_UsesUnits()
        {
            Assert.Equal("500 B", PathUtil.FormatSize(500));
            Assert.EndsWith("KB", PathUtil.FormatSize(2048));
            Assert.EndsWith("MB", PathUtil.FormatSize(5L * 1024 * 1024));
        }
    }

    public class NavigationHistoryTests
    {
        [Fact]
        public void BackForwardAndVisitClearsForward()
        {
            var h = new NavigationHistory();
            h.Visit("a"); h.Visit("b"); h.Visit("c");
            Assert.Equal("b", h.GoBack());
            Assert.Equal("a", h.GoBack());
            Assert.False(h.CanGoBack);
            Assert.Equal("b", h.GoForward());
            h.Visit("d");
            Assert.False(h.CanGoForward);
            Assert.Equal("d", h.Current);
            Assert.Equal("b", h.PeekBack());
        }

        [Fact]
        public void VisitingCurrentPathTwiceAddsNothing()
        {
            var h = new NavigationHistory();
            h.Visit("a"); h.Visit("a");
            Assert.Equal(1, h.Count);
        }

        [Fact]
        public void CapacityDropsOldestEntries()
        {
            var h = new NavigationHistory(3);
            foreach (var p in new[] { "a", "b", "c", "d", "e" }) h.Visit(p);
            Assert.Equal(3, h.Count);
            Assert.Equal("d", h.GoBack());
            Assert.Equal("c", h.GoBack());
            Assert.False(h.CanGoBack);
        }
    }

    public class BatchDecisionsTests
    {
        [Fact]
        public void NothingRemembered_AsksUser()
        {
            var d = new BatchDecisions();
            Assert.Null(d.AutoDecideError(0));
            Assert.Null(d.RememberedConflict);
        }

        [Fact]
        public void SkipForAll_IsAppliedToEveryLaterError()
        {
            var d = new BatchDecisions();
            d.RecordError(ErrorAction.Skip, applyToAll: true);
            Assert.Equal(ErrorAction.Skip, d.AutoDecideError(0));
            Assert.Equal(ErrorAction.Skip, d.AutoDecideError(5));
        }

        [Fact]
        public void RetryForAll_RetriesOnceThenAsks()
        {
            var d = new BatchDecisions();
            d.RecordError(ErrorAction.Retry, applyToAll: true);
            Assert.Equal(ErrorAction.Retry, d.AutoDecideError(0));
            Assert.Null(d.AutoDecideError(1));
        }

        [Fact]
        public void ChoiceWithoutApplyToAll_IsNotRemembered()
        {
            var d = new BatchDecisions();
            d.RecordError(ErrorAction.Skip, applyToAll: false);
            d.RecordConflict(ConflictAction.Replace, applyToAll: false);
            Assert.Null(d.AutoDecideError(0));
            Assert.Null(d.RememberedConflict);
        }

        [Fact]
        public void ConflictChoices_CancelIsNeverRemembered()
        {
            var d = new BatchDecisions();
            d.RecordConflict(ConflictAction.Cancel, applyToAll: true);
            Assert.Null(d.RememberedConflict);
            d.RecordConflict(ConflictAction.Skip, applyToAll: true);
            Assert.Equal(ConflictAction.Skip, d.RememberedConflict);
        }
    }

    public class FileEntrySortTests
    {
        private static FileEntry F(string name, long size = 0, bool dir = false) => new FileEntry { Name = name, Size = size, IsDirectory = dir };

        [Fact]
        public void ParentFirst_ThenFolders_ThenFiles()
        {
            var items = new[] { F("b.txt", 1), F("zdir", dir: true), F(".."), F("a.txt", 2), F("adir", dir: true) };
            var names = FileEntry.Sort(items, "Name", false).Select(x => x.Name).ToArray();
            Assert.Equal(new[] { "..", "adir", "zdir", "a.txt", "b.txt" }, names);
        }

        [Fact]
        public void SizeDescending_SortsFilesBySize()
        {
            var items = new[] { F("small", 1), F("big", 100), F("mid", 50) };
            var names = FileEntry.Sort(items, "Size", true).Select(x => x.Name).ToArray();
            Assert.Equal(new[] { "big", "mid", "small" }, names);
        }
    }

    public class SettingsAndProfileTests
    {
        [Theory]
        [InlineData("#FF0000", 0xFF0000)]
        [InlineData("00ff00", 0x00FF00)]
        [InlineData("#12", -1)]
        [InlineData("zzzzzz", -1)]
        [InlineData(null, -1)]
        public void ParseColor(string text, int expected) => Assert.Equal(expected, AppSettings.ParseColor(text));

        [Fact]
        public void ToHex_FormatsColor() => Assert.Equal("#123456", AppSettings.ToHex(0x123456));

        [Fact]
        public void SettingsClone_IsIndependent()
        {
            var s = new AppSettings();
            s.OpenTabs.Add(new OpenTabInfo { SessionId = "1", Kind = "ssh" });
            var c = s.Clone();
            c.OpenTabs.Clear();
            c.FontSize = 20;
            Assert.Single(s.OpenTabs);
            Assert.Equal(15.0, s.FontSize);
        }

        [Fact]
        public void DeepCopy_KeepsIdAndCopiesTunnels()
        {
            var p = new SessionProfile { Name = "x" };
            p.Tunnels.Add(new PortForward { LocalPort = 1000 });
            var c = p.DeepCopy();
            Assert.Equal(p.Id, c.Id);
            c.Tunnels[0].LocalPort = 2000;
            Assert.Equal(1000, p.Tunnels[0].LocalPort);
        }

        [Fact]
        public void Clone_GetsNewIdAndCopyName()
        {
            var p = new SessionProfile { Name = "web" };
            var c = p.Clone();
            Assert.NotEqual(p.Id, c.Id);
            Assert.Equal("web (Copy)", c.Name);
        }

        [Fact]
        public void EnsureCollections_ReplacesNulls()
        {
            var p = new SessionProfile { Tunnels = null, RemoteBookmarks = null, Group = " " };
            p.EnsureCollections();
            Assert.NotNull(p.Tunnels);
            Assert.NotNull(p.RemoteBookmarks);
            Assert.Equal("Default", p.Group);
        }

        [Fact]
        public void TunnelKey_DistinguishesRules()
        {
            var a = new PortForward { Type = TunnelType.Local, LocalPort = 8080, RemoteHost = "db", RemotePort = 5432 };
            var b = new PortForward { Type = TunnelType.Local, LocalPort = 8080, RemoteHost = "db", RemotePort = 5432 };
            var c = new PortForward { Type = TunnelType.Dynamic, LocalPort = 8080 };
            Assert.Equal(a.Key, b.Key);
            Assert.NotEqual(a.Key, c.Key);
        }
    }

    public class CancellableStreamTests
    {
        [Fact]
        public void ReadsUntilCancelled()
        {
            using (var inner = new MemoryStream(new byte[] { 1, 2, 3, 4 }))
            using (var cts = new CancellationTokenSource())
            using (var s = new CancellableStream(inner, cts.Token))
            {
                var buf = new byte[2];
                Assert.Equal(2, s.Read(buf, 0, 2));
                cts.Cancel();
                Assert.Throws<OperationCanceledException>(() => s.Read(buf, 0, 2));
                Assert.Throws<OperationCanceledException>(() => s.Write(buf, 0, 2));
            }
        }
    }
}
