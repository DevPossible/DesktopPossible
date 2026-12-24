using System;
using System.IO;

namespace Desktop_Frames
{
    /// <summary>Resolves shell targets such as {ProgramFiles GUID}\App\app.exe.</summary>
    public static class ShellParsingPath
    {
        public static string Resolve(string? path, Func<Guid, string?> knownFolderPath)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            if (path[0] != '{') return Path.IsPathFullyQualified(path) ? path : string.Empty;
            if (path.Length < 38 || !Guid.TryParse(path.AsSpan(0, 38), out Guid folderId)) return string.Empty;
            if (path.Length > 38 && path[38] != '\\' && path[38] != '/') return string.Empty;

            string? folder = knownFolderPath(folderId);
            if (string.IsNullOrEmpty(folder) || !Path.IsPathFullyQualified(folder)) return string.Empty;
            string relative = path.Length > 38 ? path.Substring(39) : string.Empty;
            if (Path.IsPathRooted(relative)) return string.Empty;
            return Path.GetFullPath(Path.Combine(folder, relative));
        }
    }
}
