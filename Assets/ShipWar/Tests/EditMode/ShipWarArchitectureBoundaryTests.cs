#nullable enable

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace ShipWar.Tests
{
    public sealed class ShipWarArchitectureBoundaryTests
    {
        [Test]
        public void AsyncAndTweenDependenciesStayInPresentation()
        {
            var scriptsRoot = Path.Combine(UnityEngine.Application.dataPath, "ShipWar", "Scripts");
            var presentationRoot = Path.Combine(scriptsRoot, "Presentation") + Path.DirectorySeparatorChar;
            var productFiles = Directory.GetFiles(scriptsRoot, "*.*", SearchOption.AllDirectories)
                .Where(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ||
                               path.EndsWith(".asmdef", StringComparison.OrdinalIgnoreCase))
                .Where(path => !path.StartsWith(presentationRoot, StringComparison.OrdinalIgnoreCase));

            foreach (var productFile in productFiles)
            {
                var content = File.ReadAllText(productFile);
                Assert.That(content.Contains("Cysharp.Threading.Tasks"), Is.False, productFile);
                Assert.That(content.Contains("DG.Tweening"), Is.False, productFile);
                Assert.That(content.Contains("\"UniTask\""), Is.False, productFile);
                Assert.That(content.Contains("\"DOTween\""), Is.False, productFile);
            }
        }
    }
}
