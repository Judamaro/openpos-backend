// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class PluginCallerTests
{
    [Fact]
    public async Task PostAsync_AnAnswerThatBreaksWhileItsBodyIsRead_ReturnsAFailedOutcomeInsteadOfThrowing()
    {
        var caller = CallerWith(new BrokenBodyHandler());

        var outcome = await caller.PostAsync("http://plugin.test", "/pos/hooks/A/b", "{}", "whsec_x", Guid.NewGuid(), "hook.A.b", CancellationToken.None);

        Assert.False(outcome.Success);
        Assert.False(outcome.TimedOut);
        Assert.Contains("connection reset", outcome.Error);
    }

    [Fact]
    public async Task FlushAsync_KeepsNotifyingTheNextPluginWhenOneCallFails()
    {
        var protector = Substitute.For<ISecretProtector>();
        protector.Unprotect(Arg.Any<string>()).Returns("whsec_x");
        var handler = new CountingBrokenHandler();
        var notifier = new PluginLifecycleNotifier(CallerWith(handler), protector, Microsoft.Extensions.Logging.Abstractions.NullLogger<PluginLifecycleNotifier>.Instance);
        notifier.Enqueue(new PluginNotice("a", "http://a.test", "enc", "installed"));
        notifier.Enqueue(new PluginNotice("b", "http://b.test", "enc", "installed"));

        await notifier.FlushAsync(CancellationToken.None);

        Assert.Equal(2, handler.Calls);
    }

    private static PluginCaller CallerWith(HttpMessageHandler handler)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(handler, disposeHandler: false));
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(DateTimeOffset.UtcNow);
        return new PluginCaller(factory, clock);
    }

    private class BrokenBodyHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new BrokenStream()) });
    }

    private sealed class CountingBrokenHandler : BrokenBodyHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return base.SendAsync(request, cancellationToken);
        }
    }

    private sealed class BrokenStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("connection reset");

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw new IOException("connection reset");

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
