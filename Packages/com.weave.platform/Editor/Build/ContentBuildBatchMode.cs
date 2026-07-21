#nullable enable

using System;
using System.IO;

namespace Weave.Editor.Build
{
    /// <summary>Unity BatchMode entry point. It intentionally delegates all work to ContentBuildRunner.</summary>
    public static class ContentBuildBatchMode
    {
        public static void BuildFromCommandLine()
        {
            var project = Argument("-weaveContentProject");
            var profile = Argument("-weaveContentProfile") ?? "release";
            var output = Argument("-weaveContentOutput");
            if (string.IsNullOrWhiteSpace(project) || string.IsNullOrWhiteSpace(output))
                throw new ArgumentException("Batch content build requires -weaveContentProject <path> and -weaveContentOutput <directory>.");
            var file = new ContentProjectLoader().Load(project!);
            var report = new ContentBuildRunner().BuildPreview(file, profile, output!);
            if (!report.IsValid) throw new ContentBuildRejectedException("Content build failed with validation errors.");
            Console.WriteLine("Weave content build completed: " + Path.GetFullPath(output));
        }

        private static string? Argument(string name)
        {
            var values = Environment.GetCommandLineArgs();
            for (var index = 0; index + 1 < values.Length; index++) if (string.Equals(values[index], name, StringComparison.Ordinal)) return values[index + 1];
            return null;
        }
    }
}
