using GalaSoft.MvvmLight.Messaging;
using NLog;
using PTZPadController.Messages;
using System;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace PTZPadController.DataAccessLayer
{
    /// <summary>
    /// TCP connection to a camera, connected again after a failure until <see cref="Disconnect"/>.
    /// The receive task, the reconnection task and the callers run on different threads: each of them works on
    /// its own copy of the socket, of the cancellation and of the callback, never on fields set to null by
    /// <see cref="Disconnect"/>.
    /// </summary>
    public class SocketAutoConnectParser : ISocketParser
    {
        private string m_Host;
        private int m_Port;
        private string m_Name;
        private bool? m_OldConnectionStatus;
        private bool m_Initialized = false;
        private volatile Socket m_Socket;
        private volatile IClientCallback m_ClientCallback;
        private volatile bool m_FreeSocket = false;
        private CancellationTokenSource m_Cancellation = new CancellationTokenSource();
        private readonly object m_StateLock = new object();

        private const int MAX_RECEIVED_BYTEARRAY_LENGTH = 1024;
        private static readonly TimeSpan ReconnectDelay = TimeSpan.FromMilliseconds(500);

        public bool Connected
        {
            get
            {
                var socket = m_Socket;
                return socket != null && socket.Connected;
            }
        }

        public string SocketName { get { return m_Name; } }

        public void Initialize(string name, string host, int port, IClientCallback callback)
        {
            if (!m_Initialized)
            {
                m_Name = name;
                m_Host = host;
                m_Port = port;
                m_ClientCallback = callback;
                m_Initialized = true;
            }
        }

        public void Connect()
        {
            if (!m_Initialized)
            {
                PTZLogger.Log.Info("{0}, {1}, Unable to OpenChanel, the class is not initialized", m_Name, m_Host);
                return;
            }
            CancellationToken token;
            lock (m_StateLock)
            {
                m_FreeSocket = false;
                if (m_Cancellation.IsCancellationRequested)
                    m_Cancellation = new CancellationTokenSource();
                token = m_Cancellation.Token;
            }
            ConnectOnce(token);
        }

        private void ConnectOnce(CancellationToken token)
        {
            if (m_FreeSocket || token.IsCancellationRequested)
                return;

            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                PTZLogger.Log.Info("{0}, Try connect to {1}:{2}", m_Name, m_Host, m_Port);
                socket.Connect(m_Host, m_Port);
                // Disable the Nagle Algorithm for this tcp socket.
                socket.NoDelay = true;
                PTZLogger.Log.Debug("{0}, {1}, Connected : {2}", m_Name, m_Host, socket.Connected);
            }
            catch (Exception ex)
            {
                PTZLogger.Log.Error(ex, "{0}, Connection error to {1}", m_Name, m_Host);
            }

            bool started = false;
            lock (m_StateLock)
            {
                // Disconnect may have been called during the connection.
                if (socket.Connected && !m_FreeSocket && !token.IsCancellationRequested)
                {
                    m_Socket = socket;
                    started = true;
                }
            }
            if (started)
            {
                NotifyConnectionStatus(true, NotificationSource.SocketConnected);
                PTZLogger.Log.Debug("Socket for {0}, {1}, Start new Task to recieved data.", m_Name, m_Host);
                Task.Factory.StartNew(() => ReceiveData(socket, token), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)
                    .ContinueWith(t => ReceiveEnded(socket, t, token), TaskScheduler.Default);
            }
            else
            {
                CloseSocket(socket);
                NotifyConnectionStatus(false, NotificationSource.SocketConnected);
                ScheduleReconnect(token);
            }
        }

        private void ScheduleReconnect(CancellationToken token)
        {
            if (m_FreeSocket || token.IsCancellationRequested)
                return;
            Task.Delay(ReconnectDelay, token).ContinueWith(t =>
            {
                if (t.IsCanceled || m_FreeSocket)
                    return;
                PTZLogger.Log.Info("{0},{1}, try to re-connect ", m_Name, m_Host);
                ConnectOnce(token);
            }, TaskScheduler.Default);
        }

        private void NotifyConnectionStatus(bool connected, string notification)
        {
            lock (m_StateLock)
            {
                if (m_OldConnectionStatus == connected)
                    return;
                m_OldConnectionStatus = connected;
            }
            Messenger.Default.Send(new NotificationMessage<ISocketParser>(this, notification));
        }

        private static void CloseSocket(Socket socket)
        {
            if (socket == null)
                return;
            try
            {
                if (socket.Connected)
                    socket.Shutdown(SocketShutdown.Both);
            }
            catch (Exception)
            {
                // Already closed by the other side.
            }
            socket.Close();
        }

        public void Disconnect()
        {
            Socket socket;
            lock (m_StateLock)
            {
                m_FreeSocket = true;
                m_Cancellation.Cancel();
                socket = m_Socket;
                m_Socket = null;
            }
            CloseSocket(socket);
            m_ClientCallback = null;
            PTZLogger.Log.Debug("{0},{1}, Socket channel closed", m_Name, m_Host);
        }

        /// <summary>The receive task ended: connected again, unless the socket was freed by <see cref="Disconnect"/>.</summary>
        private void ReceiveEnded(Socket socket, Task task, CancellationToken token)
        {
            if (task.IsFaulted)
                PTZLogger.Log.Error(task.Exception, "{0},{1}, Receive task failed", m_Name, m_Host);
            lock (m_StateLock)
            {
                if (m_Socket == socket)
                    m_Socket = null;
            }
            CloseSocket(socket);
            if (m_FreeSocket || token.IsCancellationRequested)
            {
                PTZLogger.Log.Info("{0},{1}, Socket connection ended.", m_Name, m_Host);
                return;
            }
            PTZLogger.Log.Error("{0},{1}, Socket connection failed", m_Name, m_Host);
            NotifyConnectionStatus(false, "Socket connection failed");
            ScheduleReconnect(token);
        }

        private void ReceiveData(Socket socket, CancellationToken token)
        {
            var received = new byte[MAX_RECEIVED_BYTEARRAY_LENGTH];
            var reader = new ViscaFrameReader();
            while (!m_FreeSocket && !token.IsCancellationRequested)
            {
                int bytesRead;
                try
                {
                    bytesRead = socket.Receive(received, 0, received.Length, SocketFlags.None);
                }
                catch (SocketException exception)
                {
                    if (exception.SocketErrorCode != SocketError.Interrupted && !m_FreeSocket)
                        PTZLogger.Log.Error(exception, "ReceiveData {0},{1}, Error when received data", m_Name, m_Host);
                    return;
                }
                catch (ObjectDisposedException)
                {
                    return;   // closed by Disconnect
                }

                if (bytesRead <= 0)
                {
                    PTZLogger.Log.Info("ReceiveData {0},{1}, The client has disconnected. The socket will be closed.", m_Name, m_Host);
                    return;
                }
                if (PTZLogger.Log.IsEnabled(LogLevel.Debug))
                    PTZLogger.Log.Debug("ReceiveData {0},{1}, Raw msg : {2}", m_Name, m_Host, BitConverter.ToString(received, 0, bytesRead));

                // Every frame of the read; the end of a frame may come with the next read.
                foreach (var frame in reader.Append(received, bytesRead))
                {
                    var callback = m_ClientCallback;
                    if (callback == null)
                        return;
                    try
                    {
                        callback.CompletionMessage(BitConverter.ToString(frame));
                    }
                    catch (Exception ex)
                    {
                        PTZLogger.Log.Error(ex, "ReceiveData {0},{1}, Error when handling {2}", m_Name, m_Host, BitConverter.ToString(frame));
                    }
                }
            }
        }

        public void SendData(byte[] msg)
        {
            if (PTZLogger.Log.IsEnabled(LogLevel.Debug))
                PTZLogger.Log.Debug("Send data {0},{1}, msg:'{2}'", m_Name, m_Host, BitConverter.ToString(msg));
            var socket = m_Socket;
            if (socket == null || !socket.Connected)
                return;
            try
            {
                socket.Send(msg);
            }
            catch (Exception ex) when (ex is SocketException || ex is ObjectDisposedException)
            {
                // The receive task sees the broken connection and connects again.
                PTZLogger.Log.Warn(ex, "Send data {0},{1}, connection lost", m_Name, m_Host);
            }
        }
    }
}
