using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PuckPhone;

// WebSocket connection to the relay. Runs its socket on background tasks and hands every
// message, log line and connect/disconnect to the main thread through queues, since Unity
// logging and game APIs are not safe off the main thread.
public sealed class RelayClient : IDisposable
{
    public const string CONNECTED = "_connected";
    public const string DISCONNECTED = "_disconnected";

    readonly ConcurrentQueue<JObject> inbox = new ConcurrentQueue<JObject>();
    readonly ConcurrentQueue<byte[]> binaryInbox = new ConcurrentQueue<byte[]>();
    int pendingBinarySends;
    readonly ConcurrentQueue<string> logs = new ConcurrentQueue<string>();
    readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);
    readonly CancellationTokenSource cts = new CancellationTokenSource();
    readonly string url;
    ClientWebSocket socket;

    public bool IsConnected => socket != null && socket.State == WebSocketState.Open;

    public RelayClient(string url)
    {
        this.url = url;
    }

    public void Start()
    {
        Task.Run(RunLoop);
    }

    // False when there is no open connection; the message is dropped, not queued.
    public bool Send(JObject message)
    {
        ClientWebSocket current = socket;
        if (current == null || current.State != WebSocketState.Open)
        {
            return false;
        }
        byte[] bytes = Encoding.UTF8.GetBytes(message.ToString(Formatting.None));
        Task.Run(async () =>
        {
            await sendLock.WaitAsync(cts.Token).ConfigureAwait(false);
            try
            {
                await current.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cts.Token).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                logs.Enqueue($"Send failed: {e.Message}");
            }
            finally
            {
                sendLock.Release();
            }
        });
        return true;
    }

    // Video frames. Dropped instead of queued when the previous one has not gone out yet,
    // so a slow connection lowers the frame rate rather than adding delay.
    public bool SendBinary(byte[] data)
    {
        ClientWebSocket current = socket;
        if (current == null || current.State != WebSocketState.Open)
        {
            return false;
        }
        if (Interlocked.Increment(ref pendingBinarySends) > 1)
        {
            Interlocked.Decrement(ref pendingBinarySends);
            return false;
        }
        Task.Run(async () =>
        {
            await sendLock.WaitAsync(cts.Token).ConfigureAwait(false);
            try
            {
                await current.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Binary, true, cts.Token).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                logs.Enqueue($"Video send failed: {e.Message}");
            }
            finally
            {
                sendLock.Release();
                Interlocked.Decrement(ref pendingBinarySends);
            }
        });
        return true;
    }

    // Voice packets: small, never dropped for backpressure (unlike video).
    public bool SendBinaryReliable(byte[] data)
    {
        ClientWebSocket current = socket;
        if (current == null || current.State != WebSocketState.Open)
        {
            return false;
        }
        Task.Run(async () =>
        {
            await sendLock.WaitAsync(cts.Token).ConfigureAwait(false);
            try
            {
                await current.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Binary, true, cts.Token).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                logs.Enqueue($"Voice send failed: {e.Message}");
            }
            finally
            {
                sendLock.Release();
            }
        });
        return true;
    }

    // Main thread.
    public void Pump(Action<JObject> handler, Action<byte[]> binaryHandler, Action<string> log)
    {
        while (logs.TryDequeue(out string line))
        {
            log(line);
        }
        while (inbox.TryDequeue(out JObject message))
        {
            handler(message);
        }
        while (binaryInbox.TryDequeue(out byte[] frame))
        {
            binaryHandler(frame);
        }
    }

    async Task RunLoop()
    {
        int backoffMs = 1000;
        while (!cts.IsCancellationRequested)
        {
            ClientWebSocket ws = new ClientWebSocket();
            try
            {
                await ws.ConnectAsync(new Uri(url), cts.Token).ConfigureAwait(false);
                socket = ws;
                backoffMs = 1000;
                logs.Enqueue($"Connected to {url}");
                inbox.Enqueue(new JObject { ["type"] = CONNECTED });
                await ReceiveLoop(ws).ConfigureAwait(false);
            }
            catch (Exception e) when (!cts.IsCancellationRequested)
            {
                logs.Enqueue($"Relay connection failed: {e.Message}");
            }
            catch
            {
                // Cancelled during shutdown.
            }

            bool wasOpen = socket == ws;
            socket = null;
            ws.Dispose();
            if (wasOpen)
            {
                inbox.Enqueue(new JObject { ["type"] = DISCONNECTED });
            }
            if (cts.IsCancellationRequested)
            {
                return;
            }
            try
            {
                await Task.Delay(backoffMs, cts.Token).ConfigureAwait(false);
            }
            catch
            {
                return;
            }
            backoffMs = Math.Min(backoffMs * 2, 30000);
        }
    }

    async Task ReceiveLoop(ClientWebSocket ws)
    {
        byte[] buffer = new byte[64 * 1024];
        MemoryStream message = new MemoryStream();
        while (ws.State == WebSocketState.Open && !cts.IsCancellationRequested)
        {
            WebSocketReceiveResult result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), cts.Token).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return;
            }
            message.Write(buffer, 0, result.Count);
            if (!result.EndOfMessage)
            {
                continue;
            }
            if (result.MessageType == WebSocketMessageType.Text)
            {
                string text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                try
                {
                    inbox.Enqueue(JObject.Parse(text));
                }
                catch (Exception e)
                {
                    logs.Enqueue($"Bad relay message: {e.Message}");
                }
            }
            else if (result.MessageType == WebSocketMessageType.Binary)
            {
                // Voice must not be dropped; video only needs the newest couple of frames.
                byte[] data = message.ToArray();
                if (data.Length > 0 && data[0] != CallAudio.FRAME_KIND_VOICE && binaryInbox.Count > 8)
                {
                    message.SetLength(0);
                    continue;
                }
                binaryInbox.Enqueue(data);
            }
            message.SetLength(0);
        }
    }

    public void Dispose()
    {
        cts.Cancel();
        ClientWebSocket current = socket;
        socket = null;
        try
        {
            current?.Abort();
            current?.Dispose();
        }
        catch
        {
            // Already closed.
        }
    }
}
