# EdgeSync.DeviceHealth

A device can stop sending heartbeats while its gateway keeps delivering old readings. EdgeSync.DeviceHealth tracks live heartbeats, explicit disconnects and device-reported faults in .NET 8. It stores one session in memory and starts no timers or background tasks.

## Install

For a published version, run this command inside a .NET 8 console project.

```sh
dotnet add package EdgeSync.DeviceHealth --version 1.0.0
```

For a local build, run `dotnet pack src -c Release -o packages` in the repository root. In your consumer project, append `--source "/absolute/path/to/packages"` to the install command above.

## Simulate an outage in seconds

Replace Program.cs with this example and run `dotnet run`. The example advances a fixed clock so you can see the full sequence without waiting.

```csharp
using System;
using EdgeSync.DeviceHealth;

var sensor = new DeviceMonitor(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(90));
var t = DateTimeOffset.UnixEpoch;
sensor.Heartbeat(t);
foreach (int seconds in new[] { 0, 30, 90 })
    Console.WriteLine(sensor.Evaluate(t.AddSeconds(seconds)).Status);
sensor.Heartbeat(t.AddSeconds(95), reportedFault: true);
Console.WriteLine(sensor.Evaluate(t.AddSeconds(95)).Status);
sensor.Heartbeat(t.AddSeconds(100));
Console.WriteLine(sensor.Evaluate(t.AddSeconds(100)).Status);
```

Expected output:

```text
Healthy
Silent
Offline
Faulted
Healthy
```

## Operational guide

For a heartbeat every ten seconds, the example allows three missed intervals before reporting silence. After nine missed intervals it reports offline. Tune both thresholds to the actual reporting cadence. Poll Evaluate from your scheduler and compare snapshots to alert on transitions.

| Signal | Result |
| --- | --- |
| No observations | Unknown until a heartbeat or disconnect arrives |
| Recent heartbeat | Healthy unless the device explicitly reports a fault |
| Age reaches silentAfter | Silent, with the previous fault flag retained |
| Age reaches offlineAfter | Offline, measured from the same heartbeat |
| Disconnect(t) | Offline immediately, even before the first heartbeat |
| Newer live heartbeat | Clears disconnect and replaces the fault flag |

Use strictly increasing receiver timestamps for heartbeats. Older updates are ignored, and disconnect wins equal-time ties. Evaluate rejects a time earlier than the latest accepted signal. Serialize timestamp capture with updates when polling concurrently. A rollback in receiver time can delay recovery.

**Replay safety.** A buffered reading can arrive minutes after a device stopped responding. Keep a separate live heartbeat channel. Use EdgeSync.SequenceGuard for sequence classification and EdgeSync.Buffer for offline data. Never treat replayed telemetry as evidence that a device is currently online. Scope monitors to device and boot session, and retire old sessions.

Offline is an inference unless ExplicitDisconnect is true. Faulted reflects an explicit signal only. DeviceHealth does not diagnose hardware faults, persist history or send alerts. Keep a separate onboarding deadline for devices that never check in.

## MQTT integration with SequenceGuard

Run the sample from the repository root with the .NET 8 SDK. It starts a temporary broker on loopback, uses two MQTT clients and advances receiver timestamps without waiting for the timeout periods.

```sh
dotnet run --project integration -c Release
```

| Receiver time | Message | Result |
| --- | --- | --- |
| 1 s | Retained heartbeat | Unknown |
| 2 s | Live ID 2 | Healthy |
| 4 s | Duplicate ID 2 | Healthy, heartbeat time stays at 2 s |
| 32 s | Stale ID 99 | Silent |
| 92 s | Out-of-order ID 1 | Offline |
| 93 s | ID 3 reporting a fault | Faulted |
| 95 s | Duplicate after an explicit disconnect | Offline |
| 96 s | Fresh ID 4 | Healthy |

The sample rejects retained, future-dated and over-ten-second-old messages before checking their IDs with [EdgeSync.SequenceGuard](https://github.com/rambudithe/EdgeSync.SequenceGuard). It assumes synchronized clocks and a fresh boot-specific topic. Adapt the age tolerance to your devices. The caller supplies these filters. The library alone has no MQTT or sequence dependency.

## Verify

Run `bash verify.sh` from the extracted folder with the .NET 8 SDK, Bash, awk and diff. It rebuilds the package, runs the README in an isolated consumer and exercises timeout boundaries, fault recovery, disconnects, ordering and concurrency.

The integration project restores MQTTnet and SequenceGuard from NuGet.org and needs a free loopback port. The test uses synthetic readings and does not require physical sensors.
