#nullable enable

using System;
using UnityEngine;

namespace Weave.Unity.Adapter
{
    [DisallowMultipleComponent]
    public sealed class UnityUnscaledTimeDriver : MonoBehaviour
    {
        private WeavePlayerLoop? _playerLoop;

        public void Bind(WeavePlayerLoop playerLoop)
        {
            if (_playerLoop != null)
            {
                throw new InvalidOperationException("The Unity runtime driver is already bound.");
            }

            _playerLoop = playerLoop ?? throw new ArgumentNullException(nameof(playerLoop));
        }

        private void Update()
        {
            if (_playerLoop == null)
            {
                throw new InvalidOperationException("The Unity runtime driver requires a player loop binding.");
            }

            _playerLoop.Run(TimeSpan.FromSeconds(Time.unscaledDeltaTime));
        }
    }
}
