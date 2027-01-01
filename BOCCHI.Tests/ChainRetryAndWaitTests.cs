using System.Collections.Concurrent;
using System.Numerics;
using BOCCHI.Common.Services.Paths;
using Microsoft.Extensions.DependencyInjection;
using Ocelot.Chain;
using Ocelot.Chain.Extensions;
using Ocelot.Chain.Middleware.Chain;
using Ocelot.Chain.Middleware.Step;
using Ocelot.Chain.Thread;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Services.Logger;
using Xunit;

namespace BOCCHI.Tests;

public class ChainRetryAndWaitTests
{
    [Fact]
    public async Task RetrySucceedsOnThirdAttempt()
    {
        using FakeMainThread main = new();
        ChainContext context = new("retry", new ServiceProvider(main));
        int attempts = 0;
        IChain chain = new Chain("retry", context.ServiceProvider)
            .UseMiddleware(new RetryChainMiddleware(new QuietLog<ChainRetryAndWaitTests>()) { MaxAttempts = 3, DelayMs = 1 })
            .Then(() => ++attempts < 3 ? StepResult.Failure("retry") : StepResult.Success(), "transient");

        ChainResult result = await chain.ExecuteAsync(context);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, attempts);
        Assert.Equal(3, context.GetData<int>("ChainAttempt"));
    }

    [Fact]
    public async Task RetryFailsAtMaximumAttempts()
    {
        using FakeMainThread main = new();
        ChainContext context = new("retry", new ServiceProvider(main));
        int attempts = 0;
        IChain chain = new Chain("retry", context.ServiceProvider)
            .UseMiddleware(new RetryChainMiddleware(new QuietLog<ChainRetryAndWaitTests>()) { MaxAttempts = 2, DelayMs = 1 })
            .Then(() =>
            {
                attempts++;
                return StepResult.Failure("still failing");
            }, "persistent");

        ChainResult result = await chain.ExecuteAsync(context);

        Assert.True(result.IsError);
        Assert.Equal("still failing", result.ErrorMessage);
        Assert.Equal(2, attempts);
        Assert.Equal(2, context.GetData<int>("ChainAttempt"));
    }

    [Fact]
    public async Task WaitUntilSucceedsWhenPredicateTurnsTrue()
    {
        using FakeMainThread main = new();
        int checks = 0;
        bool allChecksOnMain = true;
        IChain chain = new Chain("wait", new ServiceProvider(main))
            .WaitUntil(_ =>
            {
                allChecksOnMain &= main.IsMainThread;
                return new ValueTask<bool>(++checks == 3);
            }, TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(1));

        ChainResult result = await chain.ExecuteAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(3, checks);
        Assert.True(allChecksOnMain);
    }

    [Fact]
    public async Task WaitUntilFailsAfterTimeout()
    {
        using FakeMainThread main = new();
        IChain chain = new Chain("wait", new ServiceProvider(main))
            .WaitUntil(_ => new ValueTask<bool>(false), TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(1));

        ChainResult result = await chain.ExecuteAsync();

        Assert.True(result.IsError);
        Assert.Contains("WaitUntil timed out", result.ErrorMessage);
    }

    [Fact]
    public async Task WaitUntilWithZeroTimeoutChecksOnceAndFails()
    {
        using FakeMainThread main = new();
        int checks = 0;
        IChain chain = new Chain("wait", new ServiceProvider(main))
            .WaitUntil(_ =>
            {
                checks++;
                return new ValueTask<bool>(false);
            }, TimeSpan.Zero, TimeSpan.FromMilliseconds(1));

        ChainResult result = await chain.ExecuteAsync();

        Assert.True(result.IsError);
        Assert.Equal(1, checks);
    }

    [Fact]
    public async Task WaitUntilCancellationCancelsChain()
    {
        using FakeMainThread main = new();
        using CancellationTokenSource cancellation = new();
        TaskCompletionSource<bool> evaluated = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool ranAfter = false;
        IChain chain = new Chain("wait", new ServiceProvider(main))
            .WaitUntil(_ =>
            {
                evaluated.TrySetResult(true);
                return new ValueTask<bool>(false);
            }, TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(1))
            .Then(() => ranAfter = true, "after");

        Task<ChainResult> execution = chain.ExecuteAsync(cancellation.Token);
        await evaluated.Task.WaitAsync(TimeSpan.FromSeconds(2));
        cancellation.Cancel();
        ChainResult result = await execution;

        Assert.True(result.IsCanceled);
        Assert.False(ranAfter);
    }

    [Fact]
    public async Task StepExceptionKeepsOriginalExceptionAndStepName()
    {
        using FakeMainThread main = new();
        InvalidOperationException exception = new("original failure");
        IChain chain = new Chain("exception", new ServiceProvider(main))
            .Then((Action)(() => throw exception), "named failing step");

        ChainResult result = await chain.ExecuteAsync();

        Assert.True(result.IsError);
        Assert.Contains("named failing step", result.ErrorMessage);
        Assert.Contains("original failure", result.ErrorMessage);
        Assert.Same(exception, Assert.IsType<InvalidOperationException>(result.Exception).InnerException);
    }

    [Theory]
    [InlineData("canceled", "PathToArea")]
    [InlineData("Could not reach ground within 5 yalms", "PathToArea,PathToAllowPartial")]
    [InlineData("Step 2/3 (Use Aethernet): The Aethernet menu did not open for crystal 2014664.", "PathToArea")]
    public async Task ARouteIsAskedForAgainOnlyWhenThatCanHelp(string outcome, string expected)
    {
        using FakeMainThread main = new();
        using Microsoft.Extensions.DependencyInjection.ServiceProvider services = new ServiceCollection()
            .AddSingleton<IMainThread>(main)
            .AddSingleton<ILogger>(new QuietLog<ChainRetryAndWaitTests>())
            .AddTransient<LogChainMiddleware>()
            .AddTransient<RunOnMainThreadMiddleware>()
            .BuildServiceProvider();
        Task Ended() => outcome == "canceled"
            ? Task.FromCanceled(new CancellationToken(true))
            : Task.FromException(new InvalidOperationException(outcome));
        List<MovementOptions?> options = [];
        IMappingTheRealmIpc mtr = StandIn.For<IMappingTheRealmIpc>(m => m
            .Answers("get_IsAvailable", true)
            .Answers("IsMeshReady", true)
            .Answers("PathToArea", args =>
            {
                options.Add(args.OfType<MovementOptions>().SingleOrDefault());
                return Ended();
            })
            .Answers("PathToAllowPartial", _ => Ended()));
        List<string> Asked() => ((StandIn)(object)mtr).Calls.Where(c => c.StartsWith("PathTo", StringComparison.Ordinal)).ToList();
        IChain chain = MappingTheRealmRoute.Build(
            new Chain("route", services), mtr, new QuietLog<ChainRetryAndWaitTests>(), 1252, new Vector3(500f, 0f, 500f), 5f, MovementOptions.OnFoot, partialWithin: 15f);

        System.Diagnostics.Stopwatch took = System.Diagnostics.Stopwatch.StartNew();
        ChainResult result = await chain.ExecuteAsync();

        // Callers ask again as soon as a trip fails.
        Assert.Equal(outcome != "canceled", took.ElapsedMilliseconds >= 450);

        Assert.All(options, o => Assert.Equal((true, true), (o?.StayInZone, o?.QueueIfBusy)));
        Assert.Equal(expected, string.Join(",", Asked()));
        Assert.Equal(outcome == "canceled", result.IsCanceled);
        Assert.False(result.IsSuccess);
    }

    public class FakeGates : System.Reflection.DispatchProxy
    {
        private Dictionary<string, Func<object?>> answers = [];

        private string name = string.Empty;

        public static T For<T>(Dictionary<string, Func<object?>> answers) where T : class
        {
            T proxy = Create<T, FakeGates>();
            ((FakeGates)(object)proxy).answers = answers;
            return proxy;
        }

        protected override object? Invoke(System.Reflection.MethodInfo? method, object?[]? args)
        {
            if (method!.Name == "GetIpcSubscriber")
            {
                object gate = Create(method.ReturnType, typeof(FakeGates));
                ((FakeGates)gate).answers = answers;
                ((FakeGates)gate).name = (string)args![0]!;
                return gate;
            }

            return method.Name == "get_HasFunction" ? true : answers[name]();
        }
    }

    [Fact]
    public async Task AReplacedTripNeverStopsTheOneThatReplacesIt()
    {
        using FakeMainThread main = new();
        List<TaskCompletionSource> routes = [];
        MappingTheRealmIpc mtr = new(FakeGates.For<Dalamud.Plugin.IDalamudPluginInterface>(new()
        {
            ["MappingTheRealm.IsPathingForCaller"] = () => routes.Any(route => !route.Task.IsCompleted),
            ["MappingTheRealm.PathToArea"] = () =>
            {
                routes.Add(new TaskCompletionSource());
                return routes[^1].Task;
            },
            ["MappingTheRealm.Stop"] = () =>
            {
                routes.ForEach(route => route.TrySetCanceled());
                return null;
            },
        }));
        using CancellationTokenSource first = new();
        Task? old = null;
        await main.InvokeAsync(() =>
        {
            old = mtr.PathToArea(1252, Vector3.Zero, 15f, true, first.Token);
            return Task.CompletedTask;
        });
        await main.InvokeAsync(() =>
        {
            first.Cancel();
            _ = mtr.PathToArea(1252, Vector3.One, 1f, true, CancellationToken.None);
            return Task.CompletedTask;
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => old!);
        Assert.Equal([true, false], routes.Select(route => route.Task.IsCanceled));
    }

    private sealed class ServiceProvider(IMainThread main) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IMainThread) ? main : null;
    }

    private sealed class FakeMainThread : IMainThread, IDisposable
    {
        private readonly BlockingCollection<Action> queue = new();

        private readonly Thread thread;

        public FakeMainThread()
        {
            thread = new Thread(() =>
            {
                foreach (Action action in queue.GetConsumingEnumerable())
                {
                    action();
                }
            }) { IsBackground = true };
            thread.Start();
        }

        public bool IsMainThread => Thread.CurrentThread == thread;

        public Task SwitchAsync(CancellationToken ct = default) => InvokeAsync(() => Task.CompletedTask, ct);

        public Task<T> InvokeAsync<T>(Func<Task<T>> func, CancellationToken ct = default)
        {
            if (IsMainThread)
            {
                return func();
            }

            TaskCompletionSource<Task<T>> started = new();
            queue.Add(() => started.SetResult(func()));
            return started.Task.Unwrap();
        }

        public Task InvokeAsync(Func<Task> func, CancellationToken ct = default)
            => InvokeAsync(async () =>
            {
                await func();
                return true;
            }, ct);

        public void Post(Action action) => queue.Add(action);

        public void Dispose() => queue.CompleteAdding();
    }
}
