#nullable enable

using System;
using Weave.Contracts;

namespace Weave.GameData
{
    public abstract class Definition
    {
        protected Definition(ContentId id)
        {
            if (string.IsNullOrWhiteSpace(id.Value))
            {
                throw new ArgumentException("Definition content identifier is required.", nameof(id));
            }

            Id = id;
        }

        public ContentId Id { get; }
    }
}
