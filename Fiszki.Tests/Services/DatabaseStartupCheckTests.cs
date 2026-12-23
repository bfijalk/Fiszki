using FluentAssertions;
using Fiszki.Services.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Xunit;

namespace Fiszki.Tests.Services;

/// <summary>
/// Spec observability, "Start does not wait for the database" (change move-database-to-azure-sql, design D5).
/// </summary>
public class DatabaseStartupCheckTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly FakeLogCollector _logs = new();
    private readonly FakeLifetime _lifetime = new();

    [Fact]
    public async Task DatabaseThatAnswersOnTheThirdAttempt_IsLoggedAsReachable_AndNeverAsUnreachable()
    {
        var probe = new FakeProbe(false, false, true);
        var check = CreateCheck(probe, window: TimeSpan.FromSeconds(5));

        await check.StartAsync(CancellationToken.None);
        _lifetime.Start();
        await check.ExecuteTask!.WaitAsync(Timeout);

        probe.Calls.Should().Be(3);
        Events().Should().Equal(("DatabaseReachable", LogLevel.Information));
    }

    [Fact]
    public async Task DatabaseThatNeverAnswersWithinTheWindow_IsLoggedOnceAsUnreachable_AtError()
    {
        var probe = new FakeProbe(false);
        var check = CreateCheck(probe, window: TimeSpan.FromMilliseconds(300));

        await check.StartAsync(CancellationToken.None);
        _lifetime.Start();
        await check.ExecuteTask!.WaitAsync(Timeout);

        probe.Calls.Should().BeGreaterThan(1, "the check retries until the window is over");
        Events().Should().Equal(("DatabaseUnreachable", LogLevel.Error));
    }

    [Fact]
    public async Task AttemptThatThrows_CountsAsAFailedOne()
    {
        var probe = new FakeProbe(false, true) { ThrowOnFirstCall = true };
        var check = CreateCheck(probe, window: TimeSpan.FromSeconds(5));

        await check.StartAsync(CancellationToken.None);
        _lifetime.Start();
        await check.ExecuteTask!.WaitAsync(Timeout);

        Events().Should().Equal(("DatabaseReachable", LogLevel.Information));
    }

    [Fact]
    public async Task Check_DoesNotRunBeforeTheApplicationHasStarted_AndDoesNotHoldUpTheStart()
    {
        var probe = new FakeProbe(true);
        var check = CreateCheck(probe, window: TimeSpan.FromSeconds(5));

        var start = check.StartAsync(CancellationToken.None);
        start.IsCompleted.Should().BeTrue("the host's start does not wait for the check");
        await Task.Delay(200);
        probe.Calls.Should().Be(0, "the check waits until the server listens");

        _lifetime.Start();
        await check.ExecuteTask!.WaitAsync(Timeout);

        probe.Calls.Should().Be(1);
        Events().Should().Equal(("DatabaseReachable", LogLevel.Information));
    }

    [Fact]
    public async Task StoppingBeforeTheStart_LogsNothing()
    {
        var probe = new FakeProbe(true);
        var check = CreateCheck(probe, window: TimeSpan.FromSeconds(5));

        await check.StartAsync(CancellationToken.None);
        await check.StopAsync(CancellationToken.None);

        probe.Calls.Should().Be(0);
        Events().Should().BeEmpty();
    }

    private DatabaseStartupCheck CreateCheck(IDatabaseProbe probe, TimeSpan window) => new(
        probe,
        _lifetime,
        Options.Create(new DatabaseStartupCheckOptions
        {
            Window = window,
            FirstDelay = TimeSpan.FromMilliseconds(10),
            MaxDelay = TimeSpan.FromMilliseconds(50),
        }),
        TimeProvider.System,
        new FakeLogger<DatabaseStartupCheck>(_logs));

    private List<(string? Name, LogLevel Level)> Events() =>
        _logs.GetSnapshot().Select(r => (r.Id.Name, r.Level)).ToList();

    /// <summary>Answers each call with the next result; the last result repeats.</summary>
    private sealed class FakeProbe(params bool[] results) : IDatabaseProbe
    {
        private int _calls;

        public bool ThrowOnFirstCall { get; init; }

        public int Calls => Volatile.Read(ref _calls);

        public Task<bool> CanConnectAsync(CancellationToken ct)
        {
            var call = Interlocked.Increment(ref _calls);
            if (ThrowOnFirstCall && call == 1)
            {
                throw new InvalidOperationException("connection refused");
            }
            return Task.FromResult(results[Math.Min(call, results.Length) - 1]);
        }
    }

    private sealed class FakeLifetime : IHostApplicationLifetime
    {
        private readonly CancellationTokenSource _started = new();

        public CancellationToken ApplicationStarted => _started.Token;

        public CancellationToken ApplicationStopping => CancellationToken.None;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void Start() => _started.Cancel();

        public void StopApplication()
        {
        }
    }
}
