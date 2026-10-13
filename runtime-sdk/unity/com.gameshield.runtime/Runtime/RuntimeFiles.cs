using System;
using System.IO;

namespace GameShield
{
    internal static class RuntimeFiles
    {
        internal static string BuildRoot(string dataPath, bool macPlayer)
        {
            string parent = Path.GetDirectoryName(Path.GetFullPath(dataPath)) ??
                throw new ArgumentException("Game data must have a parent directory.", nameof(dataPath));
            // Keep signed sidecars outside the app seal so final app signing and
            // manifest generation do not change one another's protected bytes.
            return macPlayer ? Path.GetDirectoryName(parent) ??
                throw new ArgumentException("Mac app must have a parent directory.", nameof(dataPath)) : parent;
        }

        internal static string Resolve(string root, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains("\\") || relative.Contains(":"))
                throw new ArgumentException("Expected a build-relative path using forward slashes.");
            foreach (string part in relative.Split('/'))
                if (part == "." || part == ".." || string.IsNullOrWhiteSpace(part))
                    throw new ArgumentException("Invalid path component.");
            string fullRoot = Path.GetFullPath(root);
            string current = fullRoot;
            RejectLink(current);
            foreach (string part in relative.Split('/')) { current = Path.Combine(current, part); RejectLink(current); }
            return current;
        }

        private static void RejectLink(string path)
        {
            if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("Linked paths are not protected artifacts.");
        }

        internal static byte[] ReadBounded(string path, int maximum)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > maximum) throw new InvalidDataException("File exceeds configured limit.");
            byte[] bytes = new byte[(int)stream.Length];
            int offset = 0;
            while (offset < bytes.Length)
            {
                int count = stream.Read(bytes, offset, bytes.Length - offset);
                if (count == 0) throw new EndOfStreamException();
                offset += count;
            }
            if (stream.ReadByte() != -1) throw new InvalidDataException("File changed while reading.");
            return bytes;
        }

        internal static void WriteAtomic(string path, Action<FileStream> write)
        {
            string destination = Path.GetFullPath(path);
            string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { write(stream); stream.Flush(true); }
                if (File.Exists(destination)) File.Replace(temporary, destination, null);
                else File.Move(temporary, destination);
            }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
