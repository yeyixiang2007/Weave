#nullable enable

using System;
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
                    TryDelete(backup);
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
                    TryDelete(staging);
                }

                if (recoveryException != null)
                {
                    throw new AggregateException("Content publish and recovery both failed.", publishException, recoveryException);
                }

                throw;
            }
        }

        private void Recover(string destination, string staging, string backup)
        {
            if (!_storage.DirectoryExists(destination) && _storage.DirectoryExists(backup))
            {
                _storage.MoveDirectory(backup, destination);
            }

            TryDelete(staging);
            if (_storage.DirectoryExists(destination))
            {
                TryDelete(backup);
            }
        }

        private void TryDelete(string path)
        {
            try
            {
                if (_storage.DirectoryExists(path))
                {
                    _storage.DeleteDirectory(path);
                }
            }
            catch
            {
            }
        }
    }
}
