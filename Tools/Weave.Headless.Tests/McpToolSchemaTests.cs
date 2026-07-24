#nullable enable

using System.Text.Json;
using NUnit.Framework;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.McpServer;

namespace Weave.Tests
{
    public sealed class McpToolSchemaTests
    {
        [Test]
        public void GeneratedSchemaPreservesEffectiveDescriptorAndAddsProtocolMetadata()
        {
            var descriptor = new EditorToolDescriptor("scene.create-game-object", "1.2.3", "{\"type\":\"object\",\"properties\":{\"name\":{\"type\":\"string\"}},\"required\":[\"name\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.SceneWrite, AutomationRisk.Routine, AutomationMaturity.Qualified, "EditMode", "hash-123");

            var schema = McpToolSchema.FromDescriptor(descriptor);

            Assert.That(schema.GetProperty("type").GetString(), Is.EqualTo("object"));
            Assert.That(schema.GetProperty("properties").GetProperty("name").GetProperty("type").GetString(), Is.EqualTo("string"));
            Assert.That(schema.GetProperty("properties").GetProperty("correlationId").GetProperty("type").GetString(), Is.EqualTo("string"));
            Assert.That(schema.GetProperty("x-weave-tool-id").GetString(), Is.EqualTo(descriptor.ToolId));
            Assert.That(schema.GetProperty("x-weave-tool-version").GetString(), Is.EqualTo(descriptor.ToolVersion));
            Assert.That(schema.GetProperty("x-weave-descriptor-hash").GetString(), Is.EqualTo(descriptor.DescriptorHash));
        }

        [Test]
        public void GeneratedSchemaRejectsNonObjectDescriptorSchema()
        {
            var descriptor = new EditorToolDescriptor("invalid.schema", "1.0.0", "[]", "{\"type\":\"object\"}", AutomationAccess.ReadOnly, AutomationRisk.Routine, AutomationMaturity.Experimental, "Any", "hash");

            Assert.That(() => McpToolSchema.FromDescriptor(descriptor), Throws.TypeOf<System.InvalidOperationException>());
        }
    }
}
