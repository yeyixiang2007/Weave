#nullable enable

using System;
using System.Collections.Concurrent;
using System.IO;

namespace Weave.Editor.Build
{
    public interface IContentPublishStorage
    {
        bool DirectoryExists(string path);

        void CreateDirectory(string path);

        void WriteAllBytes(string path, byte[] bytes);

        void MoveDirectory(string source, string destination);

        void DeleteDirectory(string path);
    }

    public sealed class PhysicalContentPublishStorage : IContentPublishStorage
    {
        public bool DirectoryExists(string path) => Directory.Exists(path);

        public void CreateDirectory(string path) => Directory.CreateDirectory(path);

        public void WriteAllBytes(string path, byte[] bytes)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllBytes(path, bytes);
        }

        public void MoveDirectory(string source, string destination) => Directory.Move(source, destination);

        public void DeleteDirectory(string path) => Directory.Delete(path, true);
    }

    public sealed class AtomicContentPublisher
    {
        private static readonly ConcurrentDictionary<string, object> DestinationLocks =
            new ConcurrentDictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private readonly IContentPublishStorage _storage;

        public AtomicContentPublisher(IContentPublishStorage storage)
        {
            _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        }

        public void Publish(ContentArtifactBuildResult build, string destination)
        {
            if (build == null)
            {
                throw new ArgumentNullException(nameof(build));
            }

            if (string.IsNullOrWhiteSpace(destination))
            {
                throw new ArgumentException("Publish destination is required.", nameof(destination));
            }

            var lockKey = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var destinationLock = DestinationLocks.GetOrAdd(lockKey, _ => new object());
            lock (destinationLock)
            {
                var staging = destination + ".staging";
                var backup = destination + ".backup";
                Recover(destination, staging, backup);
                var destinationMoved = false;
                try
                {
                    _storage.CreateDirectory(staging);
                    foreach (var artifact in build.Artifacts)
                    {
                        _storage.WriteAllBytes(Path.Combine(staging, artifact.RelativePath), artifact.Bytes);
                    }

                    if (_storage.DirectoryExists(destination))
                    {
                        _storage.MoveDirectory(destination, backup);
                        destinationMoved = true;
                    }

                    _storage.MoveDirectory(staging, destination);
                    if (destinationMoved && _storage.DirectoryExists(backup))
                    {
                        DeleteOrThrow(backup);
                    }
                }
                catch (Exception publishException)
                {
                    Exception? recoveryException = null;
                    try
                    {
                        if (destinationMoved && _storage.DirectoryExists(backup) && !_storage.DirectoryExists(destination))
                        {
                            _storage.MoveDirectory(backup, destination);
                        }
                    }
                    catch (Exception exception)
                    {
                        recoveryException = exception;
                    }
                    finally
                    {
                        DeleteOrThrow(staging, publishException);
                    }

                    if (recoveryException != null)
                    {
                        throw new AggregateException("Content publish and recovery both failed.", publishException, recoveryException);
                    }

                    throw;
                }
            }
        }

        private void Recover(string destination, string staging, string backup)
        {
            if (!_storage.DirectoryExists(destination) && _storage.DirectoryExists(backup))
            {
                _storage.MoveDirectory(backup, destination);
            }

            DeleteOrThrow(staging);
            if (_storage.DirectoryExists(destination))
            {
                DeleteOrThrow(backup);
            }
        }

        private void DeleteOrThrow(string path, Exception? primary = null)
        {
            if (!_storage.DirectoryExists(path))
            {
                return;
            }

            try
            {
                _storage.DeleteDirectory(path);
            }
            catch (Exception cleanupException)
            {
                var message = primary == null
                    ? $"Unable to remove publish transaction directory '{path}'."
                    : $"Content publish failed and cleanup of '{path}' also failed.";
                throw new IOException(message, cleanupException);
            }
        }
    }
}
