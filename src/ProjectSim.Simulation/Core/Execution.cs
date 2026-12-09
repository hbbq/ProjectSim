namespace ProjectSim.Core;

public sealed class SimulationClock(double tickSeconds)
{
    public double TickSeconds { get; } = double.IsFinite(tickSeconds) && tickSeconds > 0
        ? tickSeconds : throw new ArgumentOutOfRangeException(nameof(tickSeconds));
    public long Tick { get; private set; }
    public double SimulatedSeconds => Tick * TickSeconds;
    public void Advance() => Tick = checked(Tick + 1);
    internal void Restore(long tick) => Tick = tick;
}

/// <summary>Specified SplitMix64 sequence; independent of System.Random runtime changes.</summary>
public sealed class DeterministicRandom(int seed)
{
    internal ulong State { get; set; } = unchecked((ulong)(long)seed);
    public double NextDouble()
    {
        State = unchecked(State + 0x9E3779B97F4A7C15UL);
        var z = State;
        z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
        z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
        return ((z ^ (z >> 31)) >> 11) * (1.0 / (1UL << 53));
    }
    public int NextInclusive(int minimum, int maximum) =>
        minimum + (int)(NextDouble() * ((long)maximum - minimum + 1));
}

public interface ISimulation : IDisposable { bool TryStep(); }

/// <summary>Speed is simulated seconds per wall-clock second. A blocked single step remains pending.</summary>
public sealed class SimulationSession<T>(Func<T> factory) : IDisposable where T : ISimulation
{
    public T Simulation { get; private set; } = factory();
    public bool IsRunning { get; private set; }
    public bool StepPending { get; private set; }
    public double Speed { get; private set; } = 1;
    public void Start() { IsRunning = true; StepPending = false; }
    public void Pause() { IsRunning = false; StepPending = false; }
    public void SetSpeed(double speed)
    {
        if (!double.IsFinite(speed) || speed < 0.1 || speed > 100) throw new ArgumentOutOfRangeException(nameof(speed));
        Speed = speed;
    }
    public void Step() { IsRunning = false; StepPending = true; Pump(); }
    public bool Pump()
    {
        if (!IsRunning && !StepPending) return false;
        if (!Simulation.TryStep()) return false;
        StepPending = false; return true;
    }
    public void Reset() { Simulation.Dispose(); Simulation = factory(); IsRunning = false; StepPending = false; }
    public void Dispose() => Simulation.Dispose();
}
