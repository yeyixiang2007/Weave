#nullable enable

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Weave.Tests
{
    public sealed class ArchitectureBoundaryTests
    {
        private static readonly string[] ForbiddenCoreDependencies =
        {
            "UnityEngine",
            "UnityEditor",
            "Unity.InputSystem",
            "VContainer",
            "Cysharp.Threading.Tasks",
            "Weave.Unity."
        };

        [Test]
        public void EngineIndependentSourcesAvoidUnityDependencies()
        {
            var runtimeRoot = FindRuntimeRoot();
            var sourceFiles = Directory.GetFiles(runtimeRoot, "*.cs", SearchOption.AllDirectories)
                .Where(sourceFile => !IsUnityIntegrationSource(runtimeRoot, sourceFile));

            foreach (var sourceFile in sourceFiles)
            {
                var source = File.ReadAllText(sourceFile);
                foreach (var dependency in ForbiddenCoreDependencies)
                {
                    Assert.That(source.Contains(dependency), Is.False, $"{sourceFile} references {dependency}.");
                }
            }
        }

        [Test]
        public void RuntimeAssemblyDefinitionsExcludeEngineReferences()
        {
            var runtimeRoot = FindRuntimeRoot();
            var assemblyDefinitions = Directory.GetFiles(runtimeRoot, "*.asmdef", SearchOption.AllDirectories)
                .Where(assemblyDefinition => !IsUnityIntegrationSource(runtimeRoot, assemblyDefinition))
                .ToArray();

            Assert.That(assemblyDefinitions, Is.Not.Empty);
            foreach (var assemblyDefinition in assemblyDefinitions)
            {
                var json = File.ReadAllText(assemblyDefinition);
                Assert.That(json.Contains("\"noEngineReferences\": true"), Is.True, assemblyDefinition);
            }
        }

        [Test]
        public void EngineIndependentAssembliesDoNotDependOnUnityIntegration()
        {
            var runtimeRoot = FindRuntimeRoot();
            var assemblyDefinitions = Directory.GetFiles(runtimeRoot, "*.asmdef", SearchOption.AllDirectories)
                .Where(assemblyDefinition => !IsUnityIntegrationSource(runtimeRoot, assemblyDefinition));

            foreach (var assemblyDefinition in assemblyDefinitions)
            {
                var json = File.ReadAllText(assemblyDefinition);
                Assert.That(json.Contains("Weave.Unity."), Is.False, assemblyDefinition);
            }
        }

        [Test]
        public void EngineIndependentAssembliesRejectContainerAndInputSystemDependencies()
        {
            var runtimeRoot = FindRuntimeRoot();
            var assemblyDefinitions = Directory.GetFiles(runtimeRoot, "*.asmdef", SearchOption.AllDirectories)
                .Where(assemblyDefinition => !IsUnityIntegrationSource(runtimeRoot, assemblyDefinition));

            foreach (var assemblyDefinition in assemblyDefinitions)
            {
                var json = File.ReadAllText(assemblyDefinition);
                Assert.That(json.Contains("VContainer"), Is.False, assemblyDefinition);
                Assert.That(json.Contains("Unity.InputSystem"), Is.False, assemblyDefinition);
            }
        }

        private static string FindRuntimeRoot()
        {
            var current = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (current != null)
            {
                var candidate = Path.Combine(current.FullName, "Packages", "com.weave.platform", "Runtime");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }

                current = current.Parent;
            }

            throw new DirectoryNotFoundException("Weave runtime sources were not found.");
        }

        private static bool IsUnityIntegrationSource(string runtimeRoot, string sourcePath)
        {
            var unityRoot = Path.Combine(runtimeRoot, "Unity") + Path.DirectorySeparatorChar;
            return sourcePath.StartsWith(unityRoot, StringComparison.OrdinalIgnoreCase);
        }
    }
}
