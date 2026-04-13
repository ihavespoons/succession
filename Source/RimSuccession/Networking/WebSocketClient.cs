using System;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RimSuccession.Networking
{
    /// <summary>
    /// Wraps ClientWebSocket with background receive loop that enqueues messages
    /// into a thread-safe queue for consumption on the Unity main thread.
    /// </summary>
    public class WebSocketClient : IDisposable
    {
        private ClientWebSocket _socket;
        private CancellationTokenSource _cts;
        private Task _receiveTask;
        private readonly ConcurrentQueue<string> _inbound = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> _outbound = new ConcurrentQueue<string>();

        public bool IsConnected => _socket != null && _socket.State == WebSocketState.Open;

        public event Action Connected;
        public event Action<Exception> Disconnected;

        public async Task ConnectAsync(string url, string token)
        {
            Dispose();

            _cts = new CancellationTokenSource();
            _socket = new ClientWebSocket();

            // WebSocket URL: convert http -> ws, https -> wss.
            var uri = new Uri(url + "?token=" + Uri.EscapeDataString(token));

            try
            {
                await _socket.ConnectAsync(uri, _cts.Token);
                Connected?.Invoke();

                _receiveTask = Task.Run(ReceiveLoopAsync);
                _ = Task.Run(SendLoopAsync);
            }
            catch (Exception ex)
            {
                Disconnected?.Invoke(ex);
                throw;
            }
        }

        public void Send(string message)
        {
            _outbound.Enqueue(message);
        }

        /// <summary>
        /// Drain pending incoming messages — call from main thread every frame/tick.
        /// </summary>
        public bool TryDequeue(out string message)
        {
            return _inbound.TryDequeue(out message);
        }

        private async Task ReceiveLoopAsync()
        {
            var buffer = new byte[8192];
            try
            {
                while (_socket != null && _socket.State == WebSocketState.Open && !_cts.IsCancellationRequested)
                {
                    var ms = new System.IO.MemoryStream();
                    WebSocketReceiveResult result;
                    do
                    {
                        result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), _cts.Token);
                        if (result.MessageType == WebSocketMessageType.Close)
                        {
                            await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "", _cts.Token);
                            Disconnected?.Invoke(null);
                            return;
                        }
                        ms.Write(buffer, 0, result.Count);
                    } while (!result.EndOfMessage);

                    var text = Encoding.UTF8.GetString(ms.ToArray());
                    _inbound.Enqueue(text);
                }
            }
            catch (OperationCanceledException) { /* normal shutdown */ }
            catch (Exception ex)
            {
                Disconnected?.Invoke(ex);
            }
        }

        private async Task SendLoopAsync()
        {
            try
            {
                while (_socket != null && !_cts.IsCancellationRequested)
                {
                    if (_outbound.TryDequeue(out var msg))
                    {
                        if (_socket.State != WebSocketState.Open) break;
                        var bytes = Encoding.UTF8.GetBytes(msg);
                        await _socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, _cts.Token);
                    }
                    else
                    {
                        await Task.Delay(50, _cts.Token);
                    }
                }
            }
            catch (OperationCanceledException) { /* normal shutdown */ }
            catch (Exception)
            {
                // Send loop errors trigger receive loop shutdown via socket state.
            }
        }

        public async Task DisconnectAsync()
        {
            if (_socket == null) return;
            try
            {
                if (_socket.State == WebSocketState.Open)
                {
                    _cts?.Cancel();
                    await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
                }
            }
            catch { /* ignore */ }
        }

        public void Dispose()
        {
            try
            {
                _cts?.Cancel();
                _socket?.Dispose();
                _cts?.Dispose();
            }
            catch { /* ignore */ }
            finally
            {
                _socket = null;
                _cts = null;
            }
        }
    }
}
