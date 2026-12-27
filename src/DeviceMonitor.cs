namespace EdgeSync.DeviceHealth;

/// <summary>Current signal for a single stream.</summary>
public enum DeviceStatus
{
    /// <summary>No signal received.</summary>
    Unknown,
    /// <summary>Recent heartbeat without a reported fault.</summary>
    Healthy,
    /// <summary>Heartbeat age reached the silence threshold.</summary>
    Silent,
    /// <summary>Explicit disconnect or age at or beyond the offline threshold.</summary>
    Offline,
    /// <summary>A recent heartbeat reports a fault.</summary>
    Faulted
}

/// <summary>Point-in-time assessment. LastHeartbeat and Age are null before the first heartbeat.</summary>
public readonly record struct HealthSnapshot(DeviceStatus Status, DateTimeOffset? LastHeartbeat,
    TimeSpan? Age, bool ExplicitDisconnect, bool LastHeartbeatReportedFault);

/// <summary>Thread-safe monitor for one device session. Use receiver timestamps for every call.</summary>
public sealed class DeviceMonitor
{
    private readonly object _gate = new();
    private readonly TimeSpan _silentAfter, _offlineAfter;
    private DateTimeOffset? _lastSignal, _lastHeartbeat;
    private bool _disconnected, _fault;

    /// <summary>Require zero &lt; silentAfter &lt; offlineAfter. Both durations start at the last heartbeat.</summary>
    public DeviceMonitor(TimeSpan silentAfter, TimeSpan offlineAfter)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(silentAfter, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(offlineAfter, silentAfter);
        _silentAfter = silentAfter;
        _offlineAfter = offlineAfter;
    }

    /// <summary>Record a live heartbeat. Returns false for an older or equal signal time.</summary>
    public bool Heartbeat(DateTimeOffset receivedAt, bool reportedFault = false)
    {
        lock (_gate)
        {
            if (receivedAt <= _lastSignal) return false;
            _lastSignal = _lastHeartbeat = receivedAt;
            _fault = reportedFault;
            _disconnected = false;
            return true;
        }
    }

    /// <summary>Mark a disconnect. Disconnect wins ties with a heartbeat. Older and repeated signals return false.</summary>
    public bool Disconnect(DateTimeOffset receivedAt)
    {
        lock (_gate)
        {
            if (receivedAt < _lastSignal || (_disconnected && receivedAt == _lastSignal)) return false;
            _lastSignal = receivedAt;
            _disconnected = true;
            return true;
        }
    }

    /// <summary>Query without changing state. The query time must be at least the latest signal time.</summary>
    public HealthSnapshot Evaluate(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (now < _lastSignal) throw new ArgumentOutOfRangeException(nameof(now));
            TimeSpan? age = now - _lastHeartbeat;
            var status = _disconnected || age >= _offlineAfter ? DeviceStatus.Offline :
                age is null ? DeviceStatus.Unknown :
                age >= _silentAfter ? DeviceStatus.Silent :
                _fault ? DeviceStatus.Faulted : DeviceStatus.Healthy;
            return new(status, _lastHeartbeat, age, _disconnected, _fault);
        }
    }
}
