using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Desktop_Frames;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class MonitoringBoundaryTests
{
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("my-phone")]
    [Trait("Scenario", "F-001-11")]
    public async Task Pushbullet_TargetAndAuthenticationAreExplicit(string? device)
    {
        using var http = new HttpClient(new Handler(async request =>
        {
            request.Method.ShouldBe(HttpMethod.Post);
            request.RequestUri!.AbsoluteUri.ShouldBe("https://api.pushbullet.com/v2/pushes");
            request.Headers.GetValues("Access-Token").ShouldHaveSingleItem().ShouldBe("test-token");
            var json = JObject.Parse(await request.Content!.ReadAsStringAsync());
            ((string?)json["device_iden"]).ShouldBe(device);
            json["type"]!.Value<string>().ShouldBe("note");
            json["guid"]!.Value<string>().ShouldBe("event-id");
            json["body"]!.Value<string>().ShouldBe("line one\n\"quoted\"");
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        await new PushbulletAlertClient(http).SendAsync("test-token", device, "Alert", "line one\n\"quoted\"", "event-id", CancellationToken.None);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(429)]
    [InlineData(500)]
    public async Task Pushbullet_FailureDoesNotLeakTokenOrServerBodyOrRetryOtherActions(int code)
    {
        int calls = 0;
        using var http = new HttpClient(new Handler(_ =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)code) { Content = new StringContent("secret-server-content") });
        }));
        var exception = await Should.ThrowAsync<InvalidOperationException>(() => new PushbulletAlertClient(http).SendAsync(
            "secret-token", "device", "title", "body", "event", CancellationToken.None));
        exception.Message.ShouldContain(code.ToString());
        exception.Message.ShouldNotContain("secret");
        calls.ShouldBe(1);
    }

    [Fact]
    public async Task Pushbullet_EnumeratesActiveDevicesAcrossPagesWithoutDuplicates()
    {
        int calls = 0;
        using var http = new HttpClient(new Handler(request =>
        {
            calls++;
            if (calls == 2) request.RequestUri!.Query.ShouldContain("cursor=next");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(calls == 1
                    ? "{\"devices\":[{\"iden\":\"a\",\"active\":true,\"nickname\":\"Phone\"},{\"iden\":\"deleted\",\"active\":false}],\"cursor\":\"next\"}"
                    : "{\"devices\":[{\"iden\":\"a\",\"active\":true},{\"iden\":\"b\",\"active\":true,\"model\":\"Tablet\"}]}" )
            });
        }));
        var devices = await new PushbulletAlertClient(http).DevicesAsync("token", CancellationToken.None);
        devices.Select(d => d.Id).ShouldBe(new[] { "a", "b" });
        devices[1].Name.ShouldBe("Tablet");
        calls.ShouldBe(2);
    }

    [Fact]
    public async Task Pushbullet_RejectsMissingCredentialsBeforeNetworkAccess()
    {
        using var http = new HttpClient(new Handler(_ => throw new Exception("Network must not be used")));
        await Should.ThrowAsync<InvalidOperationException>(() => new PushbulletAlertClient(http).DevicesAsync("", CancellationToken.None));
    }

    [Fact]
    public async Task Pushbullet_RejectsCyclicPagination()
    {
        int calls = 0;
        using var http = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"devices\":[],\"cursor\":\"" + (++calls % 2 == 1 ? "a" : "b") + "\"}")
        })));
        await Should.ThrowAsync<InvalidOperationException>(() => new PushbulletAlertClient(http).DevicesAsync("token", CancellationToken.None));
        calls.ShouldBe(3);
    }

    [Fact]
    public async Task ActionQueue_BoundsBacklogAndCancelsPendingWork()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var canceled = new CancellationTokenSource();
        await using var queue = new MonitorActionQueue(_ => { }, capacity: 2, concurrency: 1);
        queue.TryEnqueue(async token => { started.SetResult(); await release.Task.WaitAsync(token); }, CancellationToken.None).ShouldBeTrue();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        int unwanted = 0;
        queue.TryEnqueue(_ => { Interlocked.Increment(ref unwanted); return Task.CompletedTask; }, canceled.Token).ShouldBeTrue();
        queue.TryEnqueue(_ => { completed.SetResult(); return Task.CompletedTask; }, CancellationToken.None).ShouldBeTrue();
        queue.TryEnqueue(_ => Task.CompletedTask, CancellationToken.None).ShouldBeFalse();
        canceled.Cancel(); release.SetResult();
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        unwanted.ShouldBe(0);
        queue.TryEnqueue(_ => Task.CompletedTask, canceled.Token).ShouldBeFalse();
    }

    [Fact]
    public async Task ActionQueue_ContinuesAfterFailureAndStopsRunningActionsOnDispose()
    {
        var error = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var queue = new MonitorActionQueue(ex => error.TrySetResult(ex), concurrency: 1);
        queue.TryEnqueue(_ => throw new IOException("fake failure"), CancellationToken.None).ShouldBeTrue();
        (await error.Task.WaitAsync(TimeSpan.FromSeconds(5))).ShouldBeOfType<IOException>();
        queue.TryEnqueue(async token => { started.SetResult(); await Task.Delay(Timeout.Infinite, token); }, CancellationToken.None).ShouldBeTrue();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await queue.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        queue.TryEnqueue(_ => Task.CompletedTask, CancellationToken.None).ShouldBeFalse();
        Should.Throw<ArgumentOutOfRangeException>(() => new MonitorActionQueue(_ => { }, capacity: 0));
    }

    [Fact]
    public async Task SensorProtocol_RejectsOversizedWritesAndHonorsCancellation()
    {
        using var stream = new MemoryStream();
        await Should.ThrowAsync<InvalidDataException>(() => SensorHostProtocol.WriteAsync(stream,
            new SensorHostMessage { Status = new string('x', SensorHostProtocol.MaximumMessageBytes) }, CancellationToken.None));
        stream.Length.ShouldBe(0);
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        await Should.ThrowAsync<OperationCanceledException>(() => SensorHostProtocol.ReadAsync(stream, canceled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => SensorHostProtocol.WriteAsync(stream, new SensorHostMessage(), canceled.Token));
    }

    [Fact]
    [Trait("Scenario", "F-001-12")]
    public void ArgumentExpansionPreservesUntrustedTextAsArgumentDataAndRejectsUnknownTokens()
    {
        var monitor = new HardwareMonitorDefinition { Name = "CPU \" & calc.exe", Sensor = new HardwareSensor("key", "CPU", "°C", "fake") };
        var rule = new MonitorRule { Threshold = 90.5 };
        var alert = new MonitorAlertEvent("monitor", "rule", 1, MonitorEventKind.Triggered, 95.25, DateTimeOffset.UtcNow);
        MonitorArgumentTemplate.Expand("{sensor}|{value}|{unit}|{threshold}", monitor, rule, alert).ShouldBe("CPU \" & calc.exe|95.25|°C|90.5");
        Should.Throw<ArgumentException>(() => MonitorArgumentTemplate.Expand("{unknown}", monitor, rule, alert));
        MonitorArgumentTemplate.Expand("{value}", monitor, rule, alert with { Value = null }).ShouldBe("Unavailable");
    }

    private sealed class ProcessHandle : IMonitorProcess
    {
        public bool HasExited { get; set; }
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    [Fact]
    public void ProcessGuard_SkipsOverlapAndReleasesAfterExitOrFailedStart()
    {
        using var guard = new MonitorProcessGuard();
        var first = new ProcessHandle();
        guard.TryLaunch("rule-a", () => first).ShouldBeTrue();
        guard.TryLaunch("rule-a", () => throw new Exception("Must not launch twice")).ShouldBeFalse();
        guard.TryLaunch("rule-b", () => new ProcessHandle()).ShouldBeTrue();
        first.HasExited = true;
        Should.Throw<IOException>(() => guard.TryLaunch("rule-a", () => throw new IOException("failed")));
        first.Disposed.ShouldBeTrue();
        guard.TryLaunch("rule-a", () => new ProcessHandle()).ShouldBeTrue();
    }

    [Fact]
    public async Task ProcessGuard_AllowsExactlyOneConcurrentLaunchAndDisposesHandles()
    {
        var guard = new MonitorProcessGuard();
        var process = new ProcessHandle();
        int launches = 0;
        var attempts = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => guard.TryLaunch("same", () =>
        { Interlocked.Increment(ref launches); return process; }))));
        attempts.Count(result => result).ShouldBe(1);
        launches.ShouldBe(1);
        guard.Dispose(); guard.Dispose();
        process.Disposed.ShouldBeTrue();
        Should.Throw<ObjectDisposedException>(() => guard.TryLaunch("same", () => process));
    }

    [Fact]
    [Trait("Scenario", "F-001-13")]
    public async Task SensorProtocol_RoundTripsAndRejectsTruncatedOrOversizedMessages()
    {
        using var stream = new MemoryStream();
        await SensorHostProtocol.WriteAsync(stream, new SensorHostMessage { Operation = "read", Readings = { ["fan"] = new MonitorReading(0) } }, CancellationToken.None);
        stream.Position = 0;
        var message = await SensorHostProtocol.ReadAsync(stream, CancellationToken.None);
        message.Readings["fan"].Value.ShouldBe(0);
        using var shortStream = new MemoryStream(new byte[] { 10, 0, 0, 0, 1 });
        await Should.ThrowAsync<EndOfStreamException>(() => SensorHostProtocol.ReadAsync(shortStream, CancellationToken.None));
        using var largeStream = new MemoryStream(BitConverter.GetBytes(SensorHostProtocol.MaximumMessageBytes + 1));
        await Should.ThrowAsync<InvalidDataException>(() => SensorHostProtocol.ReadAsync(largeStream, CancellationToken.None));
        using var negativeStream = new MemoryStream(BitConverter.GetBytes(-1));
        await Should.ThrowAsync<InvalidDataException>(() => SensorHostProtocol.ReadAsync(negativeStream, CancellationToken.None));
    }

    [Theory]
    [InlineData("{\"Version\":2}")]
    [InlineData("{\"Keys\":null}")]
    [InlineData("null")]
    public async Task SensorProtocol_RejectsIncompatibleEnvelopes(string body)
    {
        using var stream = new MemoryStream();
        byte[] bytes = Encoding.UTF8.GetBytes(body);
        stream.Write(BitConverter.GetBytes(bytes.Length)); stream.Write(bytes); stream.Position = 0;
        await Should.ThrowAsync<InvalidDataException>(() => SensorHostProtocol.ReadAsync(stream, CancellationToken.None));
    }

    [Fact]
    public void ChartProjectionBoundsOutputAndPreservesExtremaWithoutBridgingMissingData()
    {
        var epoch = DateTimeOffset.UnixEpoch;
        var data = Enumerable.Range(0, 28800).Select(i => new MonitorSample(epoch.AddSeconds(i), i == 500 ? 1000 : i % 10)).ToArray();
        var result = MonitorChartProjection.Project(data, 200);
        result.Length.ShouldBeLessThanOrEqualTo(800);
        result.Max(p => p.Value).ShouldBe(1000);
        result.Select(p => p.Timestamp).ShouldBe(result.Select(p => p.Timestamp).OrderBy(t => t));
        data[0] = new MonitorSample(epoch, null);
        MonitorChartProjection.Project(data, 200)[0].Value.ShouldBeNull();
        Should.Throw<ArgumentOutOfRangeException>(() => MonitorChartProjection.Project(data, 0));
        MonitorChartProjection.Project(Array.Empty<MonitorSample>(), 1).ShouldBeEmpty();
    }

    [Fact]
    public void HourlyChartRetainsPartialStatisticsButBreaksLinesAcrossGaps()
    {
        var epoch = DateTimeOffset.UnixEpoch;
        var first = new MonitorHour(epoch, 2, 30, 10, 20, 0, epoch, epoch.AddMinutes(30));
        var second = new MonitorHour(epoch.AddHours(3), 1, 100, 100, 100, 1, epoch.AddHours(3), epoch.AddHours(3).AddMinutes(30));
        var points = MonitorChartProjection.ProjectHours(new[] { first, second }, h => h.Average);
        points.Select(p => p.Value).ShouldBe(new double?[] { 15, null, null, 100, null });
        points[1].Timestamp.ShouldBe(epoch.AddHours(1));
        MonitorChartProjection.ProjectHours(new[] { first }, h => h.Maximum).ShouldHaveSingleItem().Value.ShouldBe(20);
        MonitorChartProjection.ProjectHours(Array.Empty<MonitorHour>(), h => h.Average).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("windows/cpu/total", "\\Processor Information(_Total)\\% Processor Time")]
    [InlineData("windows/cpu/2/3", "\\Processor Information(2,3)\\% Processor Time")]
    [InlineData("windows/cpu/-1/0", null)]
    [InlineData("windows/cpu/a/b", null)]
    [InlineData("anything", null)]
    public void WindowsCounterPathsPreserveProcessorGroupIdentity(string key, string? expected) => WindowsSensorProvider.CounterPath(key).ShouldBe(expected);
}
