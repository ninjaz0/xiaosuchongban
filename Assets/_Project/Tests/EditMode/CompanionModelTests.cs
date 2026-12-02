using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Xiaosu.CompanionAI.Orchestrator;
using Xiaosu.Core.Companion;

namespace Xiaosu.Tests
{
    public sealed class CompanionModelTests
    {
        private sealed class Loopback : IDisposable
        {
            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            internal readonly string BaseUrl;
            internal readonly TaskCompletionSource<bool> RequestReceived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal Loopback()
            {
                listener.Start();
                BaseUrl = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/v1";
            }

            // Read a single HTTP request (length is bytes, even with a Chinese prompt) and close the connection.
            internal Task<string[]> Serve(string type, string body, string status = "200 OK", int delayMs = 0) => Task.Run(async () =>
            {
                using var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                client.ReceiveTimeout = 5000;
                using var stream = client.GetStream();
                var header = new List<byte>();
                while (header.Count < 16384)
                {
                    int c = stream.ReadByte();
                    if (c < 0) throw new EndOfStreamException();
                    header.Add((byte)c);
                    int n = header.Count;
                    if (n >= 4 && c == 10 && header[n - 2] == 13 && header[n - 3] == 10 && header[n - 4] == 13) break;
                }
                string[] lines = Encoding.ASCII.GetString(header.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                string length = lines.FirstOrDefault(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
                int remaining = length == null ? 0 : int.Parse(length.Substring(length.IndexOf(':') + 1).Trim());
                var buffer = new byte[4096];
                while (remaining > 0)
                {
                    int n = stream.Read(buffer, 0, Math.Min(buffer.Length, remaining));
                    if (n == 0) throw new EndOfStreamException();
                    remaining -= n;
                }
                RequestReceived.TrySetResult(true);
                if (delayMs > 0) await Task.Delay(delayMs).ConfigureAwait(false);
                byte[] bytes = Encoding.UTF8.GetBytes(body);
                byte[] headers = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: " + type +
                    "\r\nContent-Length: " + bytes.Length + "\r\nConnection: close\r\n\r\n");
                try { stream.Write(headers, 0, headers.Length); stream.Write(bytes, 0, bytes.Length); }
                catch (IOException) when (delayMs > 0) { /* Expected client timeout/cancel. */ }
                return lines;
            });

            public void Dispose() => listener.Stop();
        }

        [Test]
        public async Task ConcurrentSettingsEditsAndTogglesPreserveIndependentChoices()
        {
            using var h = new TestHost();
            await h.Hatch();
            await Task.WhenAll(
                h.Service.UpdateSettingsAsync(s => s.QuietWhileFocusing = true, TestHost.CT),
                h.Service.UpdateSettingsAsync(s => s.AvatarScale = 1.25f, TestHost.CT),
                h.Service.ToggleMuteAsync(TestHost.CT), h.Service.ToggleMuteAsync(TestHost.CT));
            var settings = h.Service.GetSnapshot().Settings;
            Assert.That(settings.QuietWhileFocusing, Is.True);
            Assert.That(settings.AvatarScale, Is.EqualTo(1.25f));
            Assert.That(settings.Muted, Is.False);
        }

        [Test]
        public async Task LoopbackModelsAndChatUseRealProviderAndSplitTagParser()
        {
            using var server = new Loopback();
            using var h = new TestHost();
            await h.Hatch();
            Assert.That((await h.Service.CheckModelAsync(TestHost.CT)).Ok, Is.True);
            await h.Settings(s => { s.LlmMode = LlmMode.LocalOpenAiCompatible; s.LocalBaseUrl = server.BaseUrl; s.LocalModel = "fixture"; });
            var listing = server.Serve("application/json", "{\"data\":[{\"id\":\"fixture\"}]}");
            Assert.That((await h.Service.CheckModelAsync(TestHost.CT)).Ok, Is.True);
            var request = await listing;
            Assert.That(request[0], Does.StartWith("GET /v1/models "));
            Assert.That(request.Any(l => l.StartsWith("Authorization:")), Is.False);
            string sse = string.Concat(new[] { "[emo", "tion:happy][action:nod]你", "[action:invalid][emotion:invalid]好。" }.Select(
                part => "data: {\"choices\":[{\"delta\":{\"content\":\"" + part + "\"}}]}\n\n")) + "data: [DONE]\n\n";
            var chat = server.Serve("text/event-stream", sse);
            var events = new List<ChatEvent>();
            var result = await h.Chat("合成测试", events.Add);
            Assert.That((await chat)[0], Does.StartWith("POST /v1/chat/completions "));
            Assert.That(result.Status, Is.EqualTo(ChatTurnStatus.Completed), result.ErrorMessage);
            Assert.That(result.FullText, Is.EqualTo("你好。"));
            Assert.That(events.Where(e => e.Kind == ChatEventKind.Emotion).Select(e => e.TagValue), Is.EqualTo(new[] { "happy" }));
            Assert.That(events.Where(e => e.Kind == ChatEventKind.Action).Select(e => e.TagValue), Is.EqualTo(new[] { "nod" }));
            Assert.That(h.Service.GetSnapshot().Model.Ready, Is.True);
            var absent = server.Serve("application/json", "{\"data\":[]}");
            var missing = await h.Service.CheckModelAsync(TestHost.CT);
            await absent;
            Assert.That(missing.Ok, Is.False);
            Assert.That(missing.Message, Does.Contain("没有所选模型"));
        }

        [Test]
        public async Task FailedProviderShowsChineseErrorAndNeverLeaksServerEchoOrFallsBack()
        {
            using var server = new Loopback();
            using var h = new TestHost();
            await h.Hatch();
            await h.Settings(s => { s.LlmMode = LlmMode.LocalOpenAiCompatible; s.LocalBaseUrl = server.BaseUrl; });
            var reply = server.Serve("application/json", "{\"error\":{\"message\":\"fixture-private-echo\"}}", "503 Unavailable");
            var events = new List<ChatEvent>();
            var result = await h.Chat("测试服务", events.Add);
            await reply;
            Assert.That(result.Status, Is.EqualTo(ChatTurnStatus.Failed));
            Assert.That(result.ErrorMessage, Does.Contain("本地模型").And.Not.Contain("fixture-private-echo"));
            Assert.That(events.Last().Kind, Is.EqualTo(ChatEventKind.Failed));
            Assert.That(events.Any(e => e.Kind == ChatEventKind.TextDelta), Is.False);
            Assert.That(h.Service.GetSnapshot().Settings.LlmMode, Is.EqualTo(LlmMode.LocalOpenAiCompatible));
            server.Dispose();
            var refused = await h.Chat("服务已停止");
            Assert.That(refused.Status, Is.EqualTo(ChatTurnStatus.Failed));
        }

        [Test]
        public async Task LocalModelCheckTimesOutAtThreeSeconds()
        {
            using var server = new Loopback();
            using var h = new TestHost();
            await h.Hatch();
            await h.Settings(s => { s.LlmMode = LlmMode.LocalOpenAiCompatible; s.LocalBaseUrl = server.BaseUrl; });
            var late = server.Serve("application/json", "{}", delayMs: 3450);
            var result = await h.Service.CheckModelAsync(TestHost.CT);
            await late;
            Assert.That(result.Ok, Is.False);
            Assert.That(result.Message, Does.Contain("超时"));
            Assert.That(result.LatencyMs, Is.InRange(2700d, 6000d));
        }

        [Test]
        public async Task ChangingOutOfNetworkModeCancelsAnOutstandingModelCheck()
        {
            using var server = new Loopback();
            using var h = new TestHost();
            await h.Hatch();
            await h.Settings(s => { s.LlmMode = LlmMode.LocalOpenAiCompatible; s.LocalBaseUrl = server.BaseUrl; });
            var reply = server.Serve("application/json", "{}", delayMs: 400);
            var check = h.Service.CheckModelAsync(TestHost.CT);
            Assert.That(await Task.WhenAny(server.RequestReceived.Task, Task.Delay(5000)), Is.SameAs(server.RequestReceived.Task));
            await h.Settings(s => s.LlmMode = LlmMode.OfflineScripted);
            try { await check; Assert.Fail("expected cancellation"); }
            catch (OperationCanceledException) { }
            await reply;
            Assert.That(h.Service.GetSnapshot().Model.Label, Is.EqualTo("离线脚本"));
        }

        [Test]
        public async Task CloudDiagnosticsUseOnlyRuntimeKeyAndGiveMissingKeyExplanation()
        {
            using var server = new Loopback();
            var settings = new CompanionSettings { LlmMode = LlmMode.CloudOpenAiCompatible, CloudBaseUrl = server.BaseUrl, CloudModel = "fixture" };
            // Inject only a synthetic key. Do not access the operator's environment or Keychain during tests.
            using var empty = new ModelGateway(null, () => null);
            var missing = await empty.Check(settings, TestHost.CT);
            Assert.That(missing.Ok, Is.False);
            Assert.That(missing.Message, Does.Contain("密钥"));
            using var configured = new ModelGateway(null, () => "fixture-key");
            var reply = server.Serve("application/json", "{\"data\":[{\"id\":\"fixture\"}]}");
            Assert.That((await configured.Check(settings, TestHost.CT)).Ok, Is.True);
            Assert.That(await reply, Does.Contain("Authorization: Bearer fixture-key"));
        }
    }
}
