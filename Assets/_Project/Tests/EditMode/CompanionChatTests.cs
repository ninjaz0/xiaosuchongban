using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Xiaosu.CompanionAI.LLM;
using Xiaosu.Core.Companion;

namespace Xiaosu.Tests
{
    public sealed class CompanionChatTests
    {
        [Test]
        public async Task A06_ScriptStreamsSmallUnicodeChunksAndEveryCallbackUsesDispatcher()
        {
            using var h = new TestHost();
            await h.Hatch();
            var events = new List<ChatEvent>();
            int callbacks = 0;
            bool dispatched = true;
            h.Service.StateChanged += () => { callbacks++; dispatched &= TestDispatcher.IsDispatching; };
            var result = await h.Chat("以后叫我📕小禾", e => { dispatched &= TestDispatcher.IsDispatching; events.Add(e); });
            Assert.That(result.Status, Is.EqualTo(ChatTurnStatus.Completed));
            Assert.That(dispatched && callbacks > 0, Is.True);
            Assert.That(events.Select(e => e.TurnId).Distinct().Single(), Is.EqualTo(result.TurnId));
            Assert.That(events.Take(3).Select(e => e.Kind), Is.EqualTo(new[] { ChatEventKind.Started, ChatEventKind.Emotion, ChatEventKind.Action }));
            var chunks = events.Where(e => e.Kind == ChatEventKind.TextDelta).Select(e => e.Text).ToArray();
            Assert.That(chunks.Length, Is.GreaterThan(1));
            Assert.That(chunks.All(s => s.Length > 0 && !char.IsLowSurrogate(s[0]) && !char.IsHighSurrogate(s[s.Length - 1])
                && s.Count(c => !char.IsLowSurrogate(c)) <= 3), Is.True);
            Assert.That(string.Concat(chunks), Is.EqualTo(result.FullText));
            Assert.That(events.Last().Kind, Is.EqualTo(ChatEventKind.Completed));
            Assert.That((await h.Chat("  ")).Status, Is.EqualTo(ChatTurnStatus.Rejected));
        }

        [Test]
        public async Task A06_ExplicitCancellationStopsScriptInsideFirstDeltaAndNextTurnCanComplete()
        {
            using var h = new TestHost();
            await h.Hatch();
            using var cts = new CancellationTokenSource();
            var seen = new List<ChatEventKind>();
            var first = await h.Chat("我想说谢谢", e =>
            {
                seen.Add(e.Kind);
                if (e.Kind == ChatEventKind.TextDelta) cts.Cancel();
            }, cts.Token);
            Assert.That(first.Status, Is.EqualTo(ChatTurnStatus.Cancelled));
            Assert.That(seen.Last(), Is.EqualTo(ChatEventKind.Cancelled));
            Assert.That(seen.Count(e => e == ChatEventKind.TextDelta), Is.EqualTo(1));
            Assert.That((await h.Chat("你好")).FullText, Is.EqualTo("嗨。"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task A06_QueuedEventsOfSupersededOrDisposedProviderNeverReachObserver(bool dispose)
        {
            using var h = new TestHost();
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var lateExit = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var slow = new TestProvider { Handle = async (req, emit, token) =>
            {
                emit(new LlmStreamEvent { EventType = LlmEventType.EmotionTag, TagValue = "happy" });
                emit(new LlmStreamEvent { EventType = LlmEventType.TextDelta, Text = "旧" });
                started.TrySetResult(true);
                await release.Task.ConfigureAwait(false);
                emit(new LlmStreamEvent { EventType = LlmEventType.ActionTag, TagValue = "hop" });
                emit(new LlmStreamEvent { EventType = LlmEventType.TextDelta, Text = "迟到" });
                lateExit.TrySetResult(token.IsCancellationRequested);
                return new LlmStreamResult { IsSuccess = true };
            } };
            int calls = 0;
            h.Factory = _ => ++calls == 1 ? slow : new TestProvider { Handle = (r, e, t) => TestProvider.Say(e, "新的。") };
            await h.Hatch(new OnboardingAnswers { ProactiveEnabled = true });
            await h.Settings(s => s.LlmMode = LlmMode.LocalOpenAiCompatible);
            h.StartFocus(4, 1);
            h.Dispatcher.QueueCallbacks = true;
            var oldEvents = new List<ChatEvent>();
            var old = h.Chat("消息甲", oldEvents.Add);
            try
            {
                Assert.That(await Task.WhenAny(started.Task, Task.Delay(5000)), Is.SameAs(started.Task));
                Assert.That(h.Tick(2).Any(c => c.Reaction.HasLine), Is.False);
                if (dispose) h.Service.Dispose();
                else Assert.That((await h.Chat("消息乙")).FullText, Is.EqualTo("新的。"));
                Assert.That(await Task.WhenAny(old, Task.Delay(2000)), Is.SameAs(old));
                Assert.That(slow.Disposed, Is.True);
            }
            finally { release.TrySetResult(true); }
            Assert.That((await old).Status, Is.EqualTo(ChatTurnStatus.Cancelled));
            Assert.That(await lateExit.Task, Is.True);
            h.Dispatcher.Drain();
            Assert.That(oldEvents.Select(e => e.Kind), Is.EqualTo(new[] { ChatEventKind.Cancelled }));
        }

        [Test]
        public async Task CallerCanStopQueuedTextEvenAfterProducerHasFinished()
        {
            using var h = new TestHost();
            await h.Hatch();
            using var stop = new CancellationTokenSource();
            h.Dispatcher.QueueCallbacks = true;
            var seen = new List<ChatEvent>();
            var result = await h.Chat("你好", seen.Add, stop.Token);
            Assert.That(result.Status, Is.EqualTo(ChatTurnStatus.Completed));
            Assert.That(seen, Is.Empty);
            stop.Cancel();
            h.Dispatcher.Drain();
            Assert.That(seen.Any(e => e.Kind == ChatEventKind.Action || e.Kind == ChatEventKind.Emotion || e.Kind == ChatEventKind.TextDelta), Is.False);
        }

        [Test]
        public async Task A16_ModelUsesTenCompletedPairsFilteredMemoryAndNoSafetyInput()
        {
            using var h = new TestHost();
            LlmChatRequest last = null;
            h.Factory = _ => new TestProvider { Handle = (r, e, t) => { last = r; return TestProvider.Say(e); } };
            await h.Hatch();
            await h.Settings(s => s.LlmMode = LlmMode.LocalOpenAiCompatible);
            var saved = await h.Chat("记住雪松画稿");
            await h.Chat("以后叫我小莓");
            for (int n = 0; n < 12; n++) await h.Chat("合成轮次" + n.ToString("00"));
            await h.Chat("想消失。虚拟标记乙");
            var result = await h.Chat("画稿完成了");
            Assert.That(result.Status, Is.EqualTo(ChatTurnStatus.Completed));
            Assert.That(last.Messages.Count, Is.EqualTo(22)); // system, 10 pairs, current user
            Assert.That(last.Messages[1].Content, Is.EqualTo("合成轮次02"));
            Assert.That(last.Messages.Last().Content, Is.EqualTo("画稿完成了"));
            string prompt = last.Messages[0].Content;
            Assert.That(prompt, Does.Contain("夹具人设").And.Contain("小莓").And.Contain("雪松画稿").And.Contain("[emotion:x][action:y]").And.Contain("安全"));
            Assert.That(last.Messages.All(m => !m.Content.Contains("虚拟标记乙")), Is.True);
            await h.Service.DeleteMemoryAsync(saved.MemorySaved.Id, TestHost.CT);
            await h.Chat("画稿怎么样");
            Assert.That(last.Messages.Count, Is.EqualTo(2));
            Assert.That(last.Messages[0].Content, Does.Not.Contains("雪松画稿"));
            Assert.That(h.Documents().Values.All(v => !v.Contains("合成轮次")), Is.True);
            var longText = string.Concat(Enumerable.Repeat("📘", 501));
            await h.Chat(longText);
            Assert.That(last.Messages.Last().Content, Is.EqualTo(string.Concat(Enumerable.Repeat("📘", 500))));
        }

        [Test]
        public async Task A07_ModelCannotStreamAQuestionAcrossSplitFramesAfterStop()
        {
            using var h = new TestHost();
            h.Factory = _ => new TestProvider { Handle = (r, emit, t) =>
            {
                foreach (string piece in new[] { "进度", "如何", "？", "我陪", "着。", "要不要一起" })
                    emit(new LlmStreamEvent { EventType = LlmEventType.TextDelta, Text = piece });
                return Task.FromResult(new LlmStreamResult { IsSuccess = true, FullCleanText = "进度如何？我陪着。要不要一起" });
            } };
            await h.Hatch();
            await h.Settings(s => s.LlmMode = LlmMode.LocalOpenAiCompatible);
            await h.Chat("先别问我");
            var events = new List<ChatEvent>();
            var reply = await h.Chat("坐一会儿", events.Add);
            Assert.That(reply.FullText, Is.EqualTo("我陪着。"));
            Assert.That(string.Concat(events.Where(e => e.Kind == ChatEventKind.TextDelta).Select(e => e.Text)), Is.EqualTo(reply.FullText));
        }
    }
}
