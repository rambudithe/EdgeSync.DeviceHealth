using EdgeSync.DeviceHealth;
using static EdgeSync.DeviceHealth.DeviceStatus;
var start = DateTimeOffset.UnixEpoch;
DateTimeOffset At(int seconds) => start.AddSeconds(seconds);
TimeSpan S(int seconds) => TimeSpan.FromSeconds(seconds);
int checks = 0;
void Check(bool ok)
{
    if (!ok) throw new Exception($"Failed check {checks + 1}");
    checks++;
}
void Reject(Action test)
{
    try { test(); }
    catch (ArgumentOutOfRangeException) { checks++; return; }
    throw new Exception("Expected invalid argument");
}
Reject(() => new DeviceMonitor(S(0),S(90)));
Reject(() => new DeviceMonitor(S(30),S(30)));
Reject(() => new DeviceMonitor(S(30),S(20)));
var m = new DeviceMonitor(S(30),S(90));
Check(m.Evaluate(start) == new HealthSnapshot(Unknown,null,null,false,false));
Check(m.Disconnect(start) && m.Evaluate(start).Status == Offline);
Check(!m.Heartbeat(start));
Check(m.Heartbeat(At(1)));
Check(m.Evaluate(At(31).AddTicks(-1)).Status == Healthy);
Check(m.Evaluate(At(31)).Status == Silent);
Check(m.Evaluate(At(91).AddTicks(-1)).Status == Silent);
Check(m.Evaluate(At(91)).Status == Offline && !m.Evaluate(At(91)).ExplicitDisconnect);
Check(m.Heartbeat(At(100),true) && m.Evaluate(At(101)).Status == Faulted);
Check(!m.Heartbeat(At(100)) && !m.Disconnect(At(99)));
Check(m.Evaluate(At(130)).Status == Silent && m.Evaluate(At(130)).LastHeartbeatReportedFault);
Check(m.Heartbeat(At(140)) && m.Evaluate(At(140)).Status == Healthy);
Check(m.Disconnect(At(140)) && m.Evaluate(At(140)).ExplicitDisconnect);
Check(!m.Disconnect(At(140)) && !m.Heartbeat(At(139)));
Reject(() => m.Evaluate(At(139)));
Parallel.For(0,10000,i => m.Heartbeat(At(200+i)));
Check(m.Evaluate(At(10200)) == new HealthSnapshot(Healthy,At(10199),S(1),false,false));
Console.WriteLine($"PASS: {checks} checks, including 10,000 concurrent updates.");
