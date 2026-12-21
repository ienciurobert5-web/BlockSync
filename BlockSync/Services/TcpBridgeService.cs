
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;

namespace BlockSync.Services
{
    public sealed class TcpBridgeService : IDisposable
    {
        private const int Port = 47653;
        private const int MaxMessageLength = 4_194_304;

        private readonly TcpListener listener =
            new(IPAddress.Loopback, Port);

        private readonly CancellationTokenSource cancellation = new();

        private readonly SemaphoreSlim writeLock = new(1, 1);

        private TcpClient? activeClient;
        private StreamWriter? activeWriter;

        private readonly object clientLock = new();

        private bool started;
        private bool disposed;

        public event Action<string>? ServerAddressReceived;

        public event Action<JsonElement>? MessageReceived;

        public event Action? ClientConnected;

        public event Action? ClientDisconnected;

        public bool IsClientConnected
        {
            get
            {
                lock (clientLock)
                {
                    return activeClient?.Connected == true;
                }
            }
        }

        private bool isStarted;

        public void Start()
        {
            if (isStarted)
                return;

            isStarted = true;

            try
            {
                listener.Start();
                _ = AcceptClientsAsync(cancellation.Token);
            }
            catch
            {
                isStarted = false;
                throw;
            }
        }

        private async Task AcceptClientsAsync(
            CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    TcpClient client =
                        await listener.AcceptTcpClientAsync(token);

                    _ = HandleClientAsync(client, token);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch (SocketException) when (token.IsCancellationRequested)
            {
            }
        }

        private async Task HandleClientAsync(
            TcpClient client,
            CancellationToken token)
        {
            using (client)
            {
                client.NoDelay = true;

                NetworkStream stream = client.GetStream();

                using var reader = new StreamReader(
                    stream,
                    Encoding.UTF8,
                    false,
                    1024,
                    leaveOpen: true);

                using var writer = new StreamWriter(
                    stream,
                    new UTF8Encoding(false),
                    1024,
                    leaveOpen: true)
                {
                    AutoFlush = true,
                    NewLine = "\n"
                };

                lock (clientLock)
                {
                    activeClient = client;
                    activeWriter = writer;
                }

                ClientConnected?.Invoke();

                try
                {
                    while (!token.IsCancellationRequested &&
                           client.Connected)
                    {
                        string? message =
                            await reader.ReadLineAsync(token);

                        if (message == null)
                            break;

                        if (string.IsNullOrWhiteSpace(message) ||
                            message.Length > MaxMessageLength)
                            continue;

                        try
                        {
                            using JsonDocument document =
                                JsonDocument.Parse(message);

                            JsonElement root =
                                document.RootElement;

                            if (root.ValueKind != JsonValueKind.Object)
                                continue;

                            if (!root.TryGetProperty(
                                "type", out JsonElement typeElement))
                                continue;

                            string? type = typeElement.GetString();

                            if (type == "server_joined" &&
                                root.TryGetProperty(
                                    "address", out JsonElement addressElement))
                            {
                                string? address =
                                    addressElement.GetString();

                                if (!string.IsNullOrWhiteSpace(address) &&
                                    address.Length <= 255 &&
                                    !address.Any(char.IsControl))
                                {
                                    ServerAddressReceived?.Invoke(
                                        address.Trim());
                                }
                            }

                            MessageReceived?.Invoke(root.Clone());
                        }
                        catch (JsonException)
                        {
                            // Ignore invalid JSON.
                        }
                    }
                }
                catch (IOException)
                {
                    // Client disconnected unexpectedly.
                }
                catch (OperationCanceledException)
                {
                    // Normal shutdown.
                }
                finally
                {
                    lock (clientLock)
                    {
                        if (ReferenceEquals(activeClient, client))
                        {
                            activeClient = null;
                            activeWriter = null;
                        }
                    }

                    ClientDisconnected?.Invoke();
                }
            }
        }

        public async Task SendMessageAsync<T>(
            T message,
            CancellationToken cancellationToken = default)
        {
            await writeLock.WaitAsync(cancellationToken);

            try
            {
                StreamWriter? writer;

                lock (clientLock)
                {
                    writer = activeWriter;
                }

                if (writer == null)
                    throw new InvalidOperationException(
                        "No BlockSync Companion client is connected.");

                string json = JsonSerializer.Serialize(message);

                if (json.Length > MaxMessageLength)
                    throw new InvalidOperationException(
                        "The outgoing message is too large.");

                await writer.WriteLineAsync(
                    json.AsMemory(),
                    cancellationToken);
            }
            finally
            {
                writeLock.Release();
            }
        }

        public void Dispose()
        {
            if (disposed)
                return;

            disposed = true;

            cancellation.Cancel();
            listener.Stop();

            lock (clientLock)
            {
                activeClient?.Close();
                activeClient = null;
                activeWriter = null;
            }

            writeLock.Dispose();
            cancellation.Dispose();
        }
    }
}
