using PTZPadController.DataAccessLayer;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace PTZPadController.Simulation
{
    /// <summary>
    /// TCP endpoint of a virtual camera, listening on the loopback interface only.
    /// The application connects to it with its production socket (<see cref="SocketAutoConnectParser"/>),
    /// so the whole camera chain is exercised: commands, completion messages, disconnection and auto reconnection.
    /// "Unplugging the cable" closes the connections and stops listening until it is plugged again.
    /// </summary>
    public sealed class VirtualViscaServer : IDisposable
    {
        private readonly VirtualPtzCamera m_Camera;
        private readonly object m_Sync = new object();
        private readonly List<TcpClient> m_Clients = new List<TcpClient>();
        private TcpListener m_Listener;
        private CancellationTokenSource m_Cancellation;
        private bool m_Plugged;

        public VirtualViscaServer(VirtualPtzCamera camera)
        {
            m_Camera = camera;
        }

        public VirtualPtzCamera Camera => m_Camera;

        public string Host => IPAddress.Loopback.ToString();

        /// <summary>Port chosen by the system the first time the server is plugged, then kept.</summary>
        public int Port { get; private set; }

        public bool IsPlugged
        {
            get { lock (m_Sync) return m_Plugged; }
        }

        public int ConnectedClients
        {
            get { lock (m_Sync) return m_Clients.Count; }
        }

        public void Plug()
        {
            lock (m_Sync)
            {
                if (m_Plugged)
                    return;

                var listener = new TcpListener(IPAddress.Loopback, Port);
                listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                listener.Start();
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;

                m_Listener = listener;
                m_Cancellation = new CancellationTokenSource();
                m_Plugged = true;

                var token = m_Cancellation.Token;
                _ = Task.Run(() => AcceptLoopAsync(listener, token));
            }
            PTZLogger.Log.Info("Virtual camera {0}: listening on {1}:{2}", m_Camera.Name, Host, Port);
        }

        public void Unplug()
        {
            TcpClient[] clients;
            lock (m_Sync)
            {
                if (!m_Plugged)
                    return;
                m_Plugged = false;
                m_Cancellation.Cancel();
                m_Listener.Stop();
                clients = m_Clients.ToArray();
                m_Clients.Clear();
            }

            // The camera state is left untouched: a camera losing its network keeps executing its last command.
            foreach (var client in clients)
                client.Dispose();

            PTZLogger.Log.Info("Virtual camera {0}: network cable unplugged", m_Camera.Name);
        }

        public void Dispose()
        {
            Unplug();
        }

        private async Task AcceptLoopAsync(TcpListener listener, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                }
                catch (Exception ex) when (token.IsCancellationRequested || ex is ObjectDisposedException)
                {
                    return;
                }
                catch (SocketException ex)
                {
                    PTZLogger.Log.Error(ex, "Virtual camera {0}: accept failed", m_Camera.Name);
                    return;
                }

                client.NoDelay = true;
                lock (m_Sync)
                {
                    if (!m_Plugged)
                    {
                        client.Dispose();
                        return;
                    }
                    m_Clients.Add(client);
                }
                PTZLogger.Log.Info("Virtual camera {0}: client connected", m_Camera.Name);
                _ = Task.Run(() => HandleClientAsync(client, token));
            }
        }

        private async Task HandleClientAsync(TcpClient client, CancellationToken token)
        {
            var pending = new List<byte>();
            var buffer = new byte[256];
            try
            {
                var stream = client.GetStream();
                while (!token.IsCancellationRequested)
                {
                    int read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), token).ConfigureAwait(false);
                    if (read == 0)
                        break;

                    for (int i = 0; i < read; i++)
                        pending.Add(buffer[i]);

                    foreach (var packet in ViscaCommandDecoder.ExtractPackets(pending))
                    {
                        var reply = ViscaCommandDecoder.Execute(m_Camera, packet);
                        await stream.WriteAsync(reply.AsMemory(), token).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException || ex is IOException || ex is ObjectDisposedException || ex is SocketException)
            {
                // connection closed or cable unplugged
            }
            finally
            {
                lock (m_Sync)
                {
                    m_Clients.Remove(client);
                }
                client.Dispose();
                PTZLogger.Log.Info("Virtual camera {0}: client disconnected", m_Camera.Name);
            }
        }
    }
}
