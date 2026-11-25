using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace HamerSoft.Pickle.Editor.Reporting
{
    /// <summary>
    /// Writes attachments to "&lt;project&gt;/Logs/pickle-attachments/&lt;feature - scenario&gt;/" immediately, so a run
    /// that crashes later still leaves its screenshots behind.
    /// </summary>
    internal static class AttachmentStore
    {
        private const string DefaultExtension = ".bin";
        private const string DefaultMediaType = "application/octet-stream";

        // Invalid on Windows even where Path.GetInvalidFileNameChars() on the current platform says otherwise,
        // so folder and file names stay portable across the editors Pickle runs in.
        private static readonly char[] PortableInvalidChars = { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };

        private static readonly Dictionary<string, string> ExtensionsByMediaType =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["image/png"] = ".png",
                ["image/jpeg"] = ".jpg",
                ["text/plain"] = ".txt",
            };

        private static readonly Dictionary<string, string> MediaTypesByExtension =
            new(StringComparer.OrdinalIgnoreCase)
            {
                [".png"] = "image/png",
                [".jpg"] = "image/jpeg",
                [".jpeg"] = "image/jpeg",
                [".txt"] = "text/plain",
            };

        /// <summary>Writes <paramref name="data"/> exactly as given and returns a record of where it landed.</summary>
        internal static PickleAttachment Save(string scenarioName, string scope, int index, byte[] data,
            string mediaType, string name)
        {
            return Write(scenarioName, scope, index, data, mediaType, name);
        }

        /// <summary>Reads <paramref name="filePath"/>, infers its media type from its extension, and stores it.</summary>
        internal static PickleAttachment SaveFromFile(string scenarioName, string scope, int index, string filePath,
            string name)
        {
            var data = File.ReadAllBytes(filePath);
            var mediaType = MediaTypeFor(Path.GetExtension(filePath));
            return Write(scenarioName, scope, index, data, mediaType, name);
        }

        private static PickleAttachment Write(string scenarioName, string scope, int index, byte[] data,
            string mediaType, string name)
        {
            var scenarioFolder = Path.Combine(BaseFolder(), Sanitize(scenarioName, "scenario"));
            Directory.CreateDirectory(scenarioFolder);

            var fileName = $"{index:000}-{Sanitize(scope, "scope")}-{Sanitize(name, "attachment")}"
                           + ExtensionFor(mediaType);
            var path = Path.Combine(scenarioFolder, fileName);

            File.WriteAllBytes(path, data);
            return new PickleAttachment(name, mediaType, path);
        }

        private static string BaseFolder() =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "pickle-attachments"));

        /// <summary>
        /// Replaces invalid characters and whitespace with '_'. Falls back when nothing usable is left
        /// (empty, "." or "..").
        /// </summary>
        private static string Sanitize(string value, string fallback)
        {
            if (string.IsNullOrWhiteSpace(value))
                return fallback;

            var invalid = new HashSet<char>(PortableInvalidChars);
            foreach (var c in Path.GetInvalidFileNameChars())
                invalid.Add(c);

            var chars = value.ToCharArray();
            for (var i = 0; i < chars.Length; i++)
            {
                if (invalid.Contains(chars[i]) || char.IsWhiteSpace(chars[i]))
                    chars[i] = '_';
            }

            var sanitized = new string(chars);
            return sanitized is "." or ".." ? fallback : sanitized;
        }

        private static string ExtensionFor(string mediaType)
        {
            if (mediaType == null)
                return DefaultExtension;
            return ExtensionsByMediaType.TryGetValue(mediaType, out var extension) ? extension : DefaultExtension;
        }

        private static string MediaTypeFor(string extension)
        {
            if (extension == null)
                return DefaultMediaType;
            return MediaTypesByExtension.TryGetValue(extension, out var mediaType) ? mediaType : DefaultMediaType;
        }
    }
}
