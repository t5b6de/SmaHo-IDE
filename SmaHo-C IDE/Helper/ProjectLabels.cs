using System.IO;

namespace SmaHo_C_IDE.Helper
{
    /// <summary>Kurze, unterscheidbare Bezeichnungen für Projektdateien. Arbeitet nur mit den Pfaden, nie mit den Dateien.</summary>
    public static class ProjectLabels
    {
        /// <summary>
        /// Dateinamen in der Reihenfolge der Pfade. Gleiche Dateinamen erhalten so viele übergeordnete Ordner, wie zur
        /// Unterscheidung nötig sind.
        /// </summary>
        public static IReadOnlyList<string> Create(IReadOnlyList<string> paths)
        {
            var labels = new string[paths.Count];
            foreach (var group in Enumerable.Range(0, paths.Count).GroupBy(i => Path.GetFileName(paths[i]), StringComparer.OrdinalIgnoreCase))
            {
                var indexes = group.ToList();
                if (indexes.Count == 1)
                {
                    labels[indexes[0]] = Path.GetFileName(paths[indexes[0]]);
                    continue;
                }

                var folders = indexes.Select(i => GetFolders(paths[i])).ToList();
                int depth = 1;
                while (depth < folders.Max(f => f.Length)
                    && folders.Select(f => GetEnd(f, depth)).Distinct(StringComparer.OrdinalIgnoreCase).Count() < folders.Count)
                    depth++;

                for (int i = 0; i < indexes.Count; i++)
                    labels[indexes[i]] = $"{Path.GetFileName(paths[indexes[i]])} ({GetEnd(folders[i], depth)})";
            }

            return labels;
        }

        private static string[] GetFolders(string path) => (Path.GetDirectoryName(path) ?? string.Empty)
            .Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);

        private static string GetEnd(string[] folders, int depth) =>
            string.Join(Path.DirectorySeparatorChar, folders.TakeLast(depth));
    }
}
