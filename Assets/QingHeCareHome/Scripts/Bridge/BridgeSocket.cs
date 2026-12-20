using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace QingHeCareHome.Bridge
{
    internal sealed class BridgeSocket : IDisposable
    {
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly ConcurrentQueue<string> incoming = new ConcurrentQueue<string>();
        private readonly object gate = new object();
        private readonly Task worker;
        private Outbox active;
        private bool disposed;

        private sealed class Outbox : IDisposable
        {
            internal readonly ConcurrentQueue<string> Queue = new ConcurrentQueue<string>();
            internal readonly SemaphoreSlim Signal = new SemaphoreSlim(0);
            public void Dispose() => Signal.Dispose();
        }

        internal BridgeSocket(Uri endpoint)
        {
            worker = Task.Run(() => Run(endpoint, lifetime.Token));
        }

        internal bool TryReceive(out string json) => incoming.TryDequeue(out json);

        internal bool Send(string json)
        {
            lock (gate)
            {
                if (disposed || active == null) return false;
                active.Queue.Enqueue(json);
                active.Signal.Release();
                return true;
            }
        }

        private async Task Run(Uri endpoint, CancellationToken token)
        {
            int delay = 1;
            try
            {
                while (!token.IsCancellationRequested)
                {
                    using (var socket = new ClientWebSocket())
                    using (var session = CancellationTokenSource.CreateLinkedTokenSource(token))
                    using (var outbox = new Outbox())
                    {
                        Task sender = null;
                        try
                        {
                            socket.Options.Proxy = null;
                            session.CancelAfter(TimeSpan.FromSeconds(4));
                            await socket.ConnectAsync(endpoint, session.Token).ConfigureAwait(false);
                            lock (gate) active = outbox;
                            sender = SendLoop(socket, outbox, session);
                            await ReceiveLoop(socket, session, () => delay = 1).ConfigureAwait(false);
                        }
                        catch (Exception ex) when (ex is WebSocketException || ex is IOException || ex is InvalidDataException || ex is OperationCanceledException ||
                            ex is ObjectDisposedException || ex is InvalidOperationException || ex is DecoderFallbackException)
                        {
                            // Only the main thread announces transport state.
                        }
                        finally
                        {
                            lock (gate) active = null;
                            session.Cancel();
                            socket.Abort();
                            if (sender != null) await sender.ConfigureAwait(false);
                        }
                    }
                    if (token.IsCancellationRequested) break;
                    incoming.Enqueue("@fallback");
                    await Task.Delay(TimeSpan.FromSeconds(delay), token).ConfigureAwait(false);
                    delay = Math.Min(10, delay * 2);
                    incoming.Enqueue("@reconnecting");
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        }

        private async Task ReceiveLoop(ClientWebSocket socket, CancellationTokenSource session, Action received)
        {
            var buffer = new byte[16384];
            var utf8 = new UTF8Encoding(false, true);
            using (var stream = new MemoryStream())
            {
                while (!session.IsCancellationRequested)
                {
                    var chunk = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), session.Token).ConfigureAwait(false);
                    if (chunk.MessageType == WebSocketMessageType.Close) return;
                    if (chunk.MessageType != WebSocketMessageType.Text || stream.Length + chunk.Count > 8 * 1024 * 1024)
                        throw new InvalidDataException("Invalid WebSocket envelope.");
                    stream.Write(buffer, 0, chunk.Count);
                    if (!chunk.EndOfMessage) continue;
                    if (incoming.Count >= 512) throw new InvalidDataException("WebSocket receiver exceeded its queue limit.");
                    incoming.Enqueue(utf8.GetString(stream.GetBuffer(), 0, (int)stream.Length));
                    stream.SetLength(0);
                    session.CancelAfter(Timeout.Infinite);
                    received();
                }
            }
        }

        private static async Task SendLoop(ClientWebSocket socket, Outbox outbox, CancellationTokenSource session)
        {
            try
            {
                while (!session.IsCancellationRequested)
                {
                    await outbox.Signal.WaitAsync(session.Token).ConfigureAwait(false);
                    if (!outbox.Queue.TryDequeue(out var text)) continue;
                    var data = new ArraySegment<byte>(Encoding.UTF8.GetBytes(text));
                    await socket.SendAsync(data, WebSocketMessageType.Text, true, session.Token).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is WebSocketException || ex is OperationCanceledException || ex is ObjectDisposedException || ex is InvalidOperationException)
            {
                session.Cancel();
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
            }
            lifetime.Cancel();
            worker.ContinueWith(t => lifetime.Dispose(), TaskScheduler.Default);
        }
    }
}
