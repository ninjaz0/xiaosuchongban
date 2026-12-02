using System;
using System.Threading;
using Xiaosu.Core.Companion;

namespace Xiaosu.CompanionAI.Orchestrator
{
    // A worker can finish posting before Unity drains its queue. Check both the turn generation
    // and the cancellation token in the dispatched callback, including for tagging events.
    internal sealed class ChatDelivery : IDisposable
    {
        private readonly object delivery = new object();
        private readonly CancellationTokenSource source;
        private readonly CancellationToken callerToken;
        private readonly Func<bool> current;
        private readonly Action<ChatEvent> observer;
        private readonly ICompanionDispatcher dispatcher;
        private CancellationTokenRegistration registration;
        private ChatEventKind? terminal;

        internal readonly string Id = Guid.NewGuid().ToString("N");
        internal CancellationToken Token { get; }
        internal ChatDelivery(CancellationTokenSource source, CancellationToken callerToken, ICompanionDispatcher dispatcher, Action<ChatEvent> observer, Func<bool> current)
        {
            this.source = source;
            this.callerToken = callerToken;
            Token = source.Token;
            this.dispatcher = dispatcher;
            this.observer = observer;
            this.current = current;
        }

        internal void Listen() => registration = Token.Register(() => End(ChatEventKind.Cancelled));
        internal void Cancel()
        {
            try { source.Cancel(); }
            catch (ObjectDisposedException) { /* The turn completed while it was being superseded. */ }
        }
        internal void Check()
        {
            Token.ThrowIfCancellationRequested();
            if (!current()) throw new OperationCanceledException(Token);
        }

        internal void Emit(ChatEventKind kind, string text = "", string tag = "", SafetyNoticeView safety = null)
        {
            if (observer == null || !current() || Token.IsCancellationRequested) return;
            lock (delivery) { if (terminal.HasValue) return; }
            dispatcher.Post(() =>
            {
                lock (delivery)
                {
                    if (terminal == ChatEventKind.Cancelled || Token.IsCancellationRequested || callerToken.IsCancellationRequested || !current()) return;
                    observer(new ChatEvent { TurnId = Id, Kind = kind, Text = text, TagValue = tag, Safety = safety });
                }
            });
        }

        internal ChatEventKind End(ChatEventKind kind, string error = "")
        {
            lock (delivery)
            {
                if (terminal.HasValue) return terminal.Value;
                if (Token.IsCancellationRequested || !current()) kind = ChatEventKind.Cancelled;
                terminal = kind;
            }
            if (observer != null) dispatcher.Post(() => observer(new ChatEvent { TurnId = Id, Kind = kind,
                Text = kind == ChatEventKind.Failed ? error : "" }));
            return kind;
        }

        public void Dispose() { registration.Dispose(); source.Dispose(); }
    }
}
