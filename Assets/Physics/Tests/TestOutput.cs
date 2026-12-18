using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// Measurement results go to files, not the console (TDD §10.3). One file per test,
    /// overwritten on each run, in outputs/&lt;step&gt;/ — the work-plan step the test belongs to.
    /// </summary>
    static class TestOutput
    {
        public static string FolderFor(string step) =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "outputs", step));

        public static void Write(string step, string name, string body)
        {
            string folder = FolderFor(step);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, name + ".txt"),
                $"# {name}\n# {DateTime.Now:yyyy-MM-dd HH:mm:ss} — Unity EditMode test, headless (no play mode)\n\n{body}");
        }

        /// <summary>Locale-proof number formatting, so a results file reads the same everywhere.</summary>
        public static string F(double value, int digits = 5) =>
            value.ToString("F" + digits, CultureInfo.InvariantCulture);
    }
}
