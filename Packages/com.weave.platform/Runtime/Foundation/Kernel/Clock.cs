#nullable enable

using System;

namespace Weave.Kernel
{
    public interface IClock
    {
        TimeSpan Elapsed { get; }
    }

    public interface IRealClock : IClock
    {
    }

    public interface IPresentationClock : IClock
    {
    }

    public interface ISimulationClock : IClock
    {
    }

    public interface INetworkClock : IClock
    {
    }

    public interface IServerClock : IClock
    {
    }

    public interface IAudioDspClock : IClock
    {
    }
}
