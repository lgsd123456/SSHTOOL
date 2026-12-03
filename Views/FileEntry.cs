using System;
using System.Collections.Generic;
using System.Linq;
using KiroSSH.Services;

namespace KiroSSH.Views
{
    public class FileEntry
    {
        public string Name { get; set; }
        public bool IsDirectory { get; set; }
        public bool IsSymlink { get; set; }
        public bool IsDrive { get; set; }
        public bool IsParent => Name == "..";
        public long Size { get; set; }
        public DateTime ModifiedTime { get; set; }
        public string FullPath { get; set; }

        // Folders end with "/" so they are easy to tell apart from files.
        public string DisplayName => IsDirectory && !IsParent && !IsDrive ? Name + "/" : Name;
        public string SizeText => IsDirectory ? "" : PathUtil.FormatSize(Size);
        public string Modified => ModifiedTime == DateTime.MinValue ? "" : ModifiedTime.ToString("yyyy-MM-dd HH:mm");

        // ".." first, then folders, then files; each group sorted by key ("Name", "Size", "Modified").
        public static List<FileEntry> Sort(IEnumerable<FileEntry> items, string key, bool descending)
        {
            var list = items.ToList();
            var parent = list.Where(x => x.IsParent).ToList();
            var dirs = list.Where(x => !x.IsParent && x.IsDirectory);
            var files = list.Where(x => !x.IsParent && !x.IsDirectory);
            var result = new List<FileEntry>(parent);
            result.AddRange(Order(dirs, key, descending));
            result.AddRange(Order(files, key, descending));
            return result;
        }

        private static IEnumerable<FileEntry> Order(IEnumerable<FileEntry> items, string key, bool descending)
        {
            IOrderedEnumerable<FileEntry> ordered;
            switch (key)
            {
                case "Size":
                    ordered = descending ? items.OrderByDescending(x => x.Size) : items.OrderBy(x => x.Size);
                    break;
                case "Modified":
                    ordered = descending ? items.OrderByDescending(x => x.ModifiedTime) : items.OrderBy(x => x.ModifiedTime);
                    break;
                default:
                    ordered = descending
                        ? items.OrderByDescending(x => x.Name, StringComparer.OrdinalIgnoreCase)
                        : items.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase);
                    return ordered;
            }
            // Ties keep a stable, readable order by name.
            return ordered.ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase);
        }
    }
}
