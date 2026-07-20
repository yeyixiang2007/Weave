#nullable enable

using System.Collections.Generic;

namespace Weave.Editor.Core
{
    public interface IContentGraphSource
    {
        IReadOnlyList<ContentGraphDocument> ReadGraphs();
    }
}
