#nullable enable

using System;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.Tests
{
    public sealed class CoreContractTests
    {
        [Test]
        public void ContentIdentifierNormalizesText()
        {
            var contentId = new ContentId("  Units.Archer  ");
            var equivalentContentId = new ContentId("units.archer");

            Assert.That(contentId.Value, Is.EqualTo("units.archer"));
            Assert.That(contentId.GetHashCode(), Is.EqualTo(equivalentContentId.GetHashCode()));
        }

        [Test]
        public void FailedResultRequiresExplicitHandling()
        {
            var error = new Error("content.missing", ErrorCategory.NotFound, "Content is missing.", true);
            var result = Result<ContentId>.Failure(error);

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error, Is.EqualTo(error));
            Assert.That(() => _ = result.Value, Throws.InvalidOperationException);
        }

        [Test]
        public void StrongIdentifiersPreserveTheirValues()
        {
            var entityId = new EntityId(42);
            var commandValue = Guid.Parse("d17de3c2-f12a-4a9d-8aab-e5486a2ac983");
            var commandId = new CommandId(commandValue);

            Assert.That(entityId.Value, Is.EqualTo(42));
            Assert.That(commandId.Value, Is.EqualTo(commandValue));
        }
    }
}
