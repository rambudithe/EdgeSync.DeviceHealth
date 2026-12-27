using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Channels;
using EdgeSync.DeviceHealth;
using EdgeSync.SequenceGuard;
using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Protocol;
using MQTTnet.Server;

using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
var token = timeout.Token;
var factory = new MqttFactory();
using var reservation = new TcpListener(IPAddress.Loopback, 0);
reservation.Start();
var port = ((IPEndPoint)reservation.LocalEndpoint).Port;
reservation.Stop();
var options = new MqttServerOptionsBuilder().WithDefaultEndpoint()
    .WithDefaultEndpointBoundIPAddress(IPAddress.Loopback)
    .WithDefaultEndpointBoundIPV6Address(IPAddress.IPv6Loopback)
    .WithDefaultEndpointPort(port).Build();
using var broker = factory.CreateMqttServer(options);
using var publisher = factory.CreateMqttClient();
using var receiver = factory.CreateMqttClient();
const string topic = "sample/sensor-1/boot-1/heartbeat";
var inbox = Channel.CreateUnbounded<(Beat beat, bool retained)>();
receiver.ApplicationMessageReceivedAsync += args =>
{
    var message = args.ApplicationMessage;
    inbox.Writer.TryWrite((JsonSerializer.Deserialize<Beat>(message.PayloadSegment.AsSpan())!, message.Retain));
    return Task.CompletedTask;
};
MqttClientOptions Client(string name) => new MqttClientOptionsBuilder()
    .WithClientId(name).WithTcpServer("127.0.0.1", port).Build();
var clock = DateTimeOffset.UnixEpoch;
var monitor = new DeviceMonitor(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(90));
var guard = new SequenceGuard(64, TimeSpan.FromSeconds(10));
async Task Send(int id, int sent, bool retained = false, bool fault = false)
{
    var message = new MqttApplicationMessageBuilder().WithTopic(topic)
        .WithPayload(JsonSerializer.SerializeToUtf8Bytes(new Beat(id, clock.AddSeconds(sent), fault)))
        .WithRetainFlag(retained).WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce).Build();
    var ack = await publisher.PublishAsync(message, token);
    if (!ack.IsSuccess) throw new IOException("Publish failed.");
}
async Task Expect(int second, DeviceStatus expected, bool accepted)
{
    var now = clock.AddSeconds(second);
    var (beat, retained) = await inbox.Reader.ReadAsync(token);
    bool changed = false;
    // Reject old messages before they can move the sequence window forward.
    if (!retained && beat.Sent <= now && now - beat.Sent <= guard.DelayThreshold)
    {
        var observation = guard.Observe(beat.Id, beat.Sent, now);
        if (observation.Status is SequenceStatus.First or SequenceStatus.InOrder or SequenceStatus.Gap)
            changed = monitor.Heartbeat(now, beat.Fault);
    }
    var state = monitor.Evaluate(now);
    Console.WriteLine($"t={second} ID={beat.Id} retained={retained} accepted={changed} state={state.Status}");
    if (changed != accepted || state.Status != expected) throw new InvalidOperationException("Unexpected heartbeat.");
}
await broker.StartAsync();
try
{
    await publisher.ConnectAsync(Client("sender"),token);
    await Send(1,0,retained:true);
    await receiver.ConnectAsync(Client("listener"),token);
    await receiver.SubscribeAsync(new MqttClientSubscribeOptionsBuilder()
        .WithTopicFilter(f => f.WithTopic(topic).WithAtLeastOnceQoS()).Build(),token);
    await Expect(1,DeviceStatus.Unknown,false);
    await Send(2,2); await Expect(2,DeviceStatus.Healthy,true);
    await Send(2,4); await Expect(4,DeviceStatus.Healthy,false);
    await Send(99,1); await Expect(32,DeviceStatus.Silent,false);
    await Send(1,92); await Expect(92,DeviceStatus.Offline,false);
    await Send(3,93,fault:true); await Expect(93,DeviceStatus.Faulted,true);
    monitor.Disconnect(clock.AddSeconds(94));
    await Send(3,95); await Expect(95,DeviceStatus.Offline,false);
    await Send(4,96); await Expect(96,DeviceStatus.Healthy,true);
    Console.WriteLine("PASS: MQTT replay filtering, timeout, fault, disconnect and recovery.");
}
finally
{
    await broker.StopAsync();
}

record Beat(int Id, DateTimeOffset Sent, bool Fault);
