using System.Net;
using System.Text;
using System.Text.Json;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Messages;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Responses;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class MusicAssistantClientTests
{
    [Theory]
    [InlineData("http://10.0.1.20:8095/", "ws://10.0.1.20:8095/ws", "http://10.0.1.20:8095/api", "http://10.0.1.20:8095/info")]
    [InlineData("https://ma.example.com/music/", "wss://ma.example.com/music/ws", "https://ma.example.com/music/api", "https://ma.example.com/music/info")]
    [InlineData("https://ma.example.com", "wss://ma.example.com/ws", "https://ma.example.com/api", "https://ma.example.com/info")]
    public void OptionsConstructor_InitializesCachedUrls_WithSubpathAndTlsSupport(
        string baseUri,
        string expectedWs,
        string expectedRpc,
        string expectedRestInfo)
    {
        using var client = new MusicAssistantClient(new MusicAssistantClientOptions
        {
            BaseUri = new Uri(baseUri)
        });

        Assert.Equal(expectedWs, client.GetWebSocketUrl());
        Assert.Equal(expectedRpc, client.GetRpcUrl());
        Assert.Equal(expectedRestInfo, client.GetRestUrl("info"));
    }

    [Fact]
    public void WsClient_ServerInfoGreeting_PopulatesServerInfo()
    {
        using var client = new MusicAssistantClient("http://10.0.1.20:8095");
        var ws = client.WithWs();

        ws.ProcessIncomingMessage("""{"server_id":"srv-1","server_version":"2.4.0","schema_version":27}""");

        Assert.NotNull(ws.ServerInfo);
        Assert.Equal("srv-1", ws.ServerInfo!.ServerId);
        Assert.Equal("2.4.0", ws.ServerInfo.ServerVersion);
    }

    [Fact]
    public async Task WsClient_SendAsync_RoutesResponseErrorAndPartialChunks()
    {
        using var client = new MusicAssistantClient("http://10.0.1.20:8095");
        var ws = client.WithWs();

        string? lastSentJson = null;
        ws.FrameSenderOverride = json => lastSentJson = json;

        // 1. Standard request/response
        var msg = new Message("players/all") { MessageId = "req-1" };
        var task = ws.SendAsync(msg, MusicAssistantJsonContext.Default.StringResponse);
        Assert.NotNull(lastSentJson);
        Assert.Contains("\"message_id\":\"req-1\"", lastSentJson);

        ws.ProcessIncomingMessage("""{"message_id":"req-1","result":"ok"}""");
        var resp = await task;
        Assert.Equal("ok", resp.Result);

        // 2. Error frame with string details
        var errMsg = new Message("bad/cmd") { MessageId = "req-err-str" };
        var errTask = ws.SendAsync(errMsg, MusicAssistantJsonContext.Default.StringResponse);
        ws.ProcessIncomingMessage("""{"message_id":"req-err-str","error_code":42,"details":"nope"}""");
        var ex1 = await Assert.ThrowsAsync<MusicAssistantException>(() => errTask);
        Assert.Equal(42, ex1.ErrorCode);
        Assert.Equal("nope", ex1.Details);

        // 3. Error frame with non-string JSON details (lazy span decoding path)
        var errObjMsg = new Message("bad/obj") { MessageId = "req-err-obj" };
        var errObjTask = ws.SendAsync(errObjMsg, MusicAssistantJsonContext.Default.StringResponse);
        ws.ProcessIncomingMessage("""{"message_id":"req-err-obj","error_code":500,"details":{"reason":"boom"}}""");
        var ex2 = await Assert.ThrowsAsync<MusicAssistantException>(() => errObjTask);
        Assert.Equal(500, ex2.ErrorCode);
        Assert.Equal("{\"reason\":\"boom\"}", ex2.Details);

        // 4. Chunked partial: true frames accumulate until partial: false
        var chunkMsg = new Message("music/tracks/library_items") { MessageId = "req-partial" };
        var chunkTask = ws.SendAsync(chunkMsg, MusicAssistantJsonContext.Default.StringArrayResponse);
        ws.ProcessIncomingMessage("""{"message_id":"req-partial","partial":true,"result":["a","b"]}""");
        ws.ProcessIncomingMessage("""{"message_id":"req-partial","partial":true,"result":[]}""");
        Assert.False(chunkTask.IsCompleted);
        ws.ProcessIncomingMessage("""{"message_id":"req-partial","partial":false,"result":["c"]}""");
        var chunkResp = await chunkTask;
        Assert.Equal(["a", "b", "c"], chunkResp.Result!);
    }

    [Theory]
    [InlineData("""{"result":true}""", true)]
    [InlineData("""{"result":{"authenticated":true}}""", true)]
    [InlineData("""{"result":false}""", false)]
    [InlineData("""{"result":null}""", false)]
    [InlineData("""{"result":{"authenticated":false}}""", false)]
    [InlineData("", false)]
    [InlineData("{not-json", false)]
    public void WsClient_ParseAuthResult_FailsClosedOnInvalidPayloads(string json, bool expected)
    {
        var result = MusicAssistantClientWs.ParseAuthResult(Encoding.UTF8.GetBytes(json));
        Assert.Equal(expected, result);
    }

    [Fact]
    public void CurrentMedia_ElapsedTime_RaisesPropertyChangedForProgressViaAlsoNotifyFor()
    {
        var media = new CurrentMedia { Duration = 200 };
        var changed = new List<string?>();
        media.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        media.ElapsedTime = 50;

        Assert.Contains(nameof(CurrentMedia.ElapsedTime), changed);
        Assert.Contains(nameof(CurrentMedia.Progress), changed);
        Assert.Equal(25.0, media.Progress, precision: 3);
    }

    private sealed class TrackingNonSeekableStream : Stream
    {
        private readonly byte[] _data;
        private int _pos;

        public TrackingNonSeekableStream(byte[] data) => _data = data;

        public bool FullyRead => _pos >= _data.Length;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var toCopy = Math.Min(count, _data.Length - _pos);
            if (toCopy <= 0)
            {
                return 0;
            }
            Array.Copy(_data, _pos, buffer, offset, toCopy);
            _pos += toCopy;
            return toCopy;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    [Fact]
    public async Task RpcClient_DrainsVoidResponseBody_AndHandlesEmptyNonSeekable200()
    {
        TrackingNonSeekableStream? drainStream = null;
        var callIndex = 0;
        using var handler = new StubHttpHandler(_ =>
        {
            if (callIndex++ == 0)
            {
                drainStream = new TrackingNonSeekableStream(Encoding.UTF8.GetBytes("{\"ok\":true}"));
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(drainStream)
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new TrackingNonSeekableStream([]))
            };
        });
        using var httpClient = new HttpClient(handler);
        using var client = new MusicAssistantClient(new MusicAssistantClientOptions
        {
            BaseUri = new Uri("http://10.0.1.20:8095"),
            HttpClient = httpClient
        });

        var rpc = client.WithRpc();

        // Void command drains response body completely.
        await rpc.SendAsync(new Message("players/cmd/pause"));
        Assert.NotNull(drainStream);
        Assert.True(drainStream!.FullyRead);

        // Typed command returns default on empty non-seekable 200 OK.
        var result = await rpc.SendAsync(new Message("players/get"), MusicAssistantJsonContext.Default.String);
        Assert.Null(result);
    }
}
