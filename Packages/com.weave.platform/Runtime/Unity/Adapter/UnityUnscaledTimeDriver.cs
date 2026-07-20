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

        public void Unbind(WeavePlayerLoop playerLoop)
        {
            if (ReferenceEquals(_playerLoop, playerLoop))
            {
                _playerLoop = null;
            }
        }

        private void Update()
        {
            if (_playerLoop == null)
            {
                return;
            }

            _playerLoop.Run(TimeSpan.FromSeconds(Time.unscaledDeltaTime));
        }
    }
}
