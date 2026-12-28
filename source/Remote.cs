using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ReplayLite
{
    sealed class RemoteServer : IDisposable
    {
        internal const string PipeName = "ReplayLite.Control"; const int MaximumClients = 4, MaximumLine = 1024, MaximumQueue = 32;
        sealed class Client { public NamedPipeServerStream Pipe; public readonly Queue<string> Pending = new Queue<string>(); public bool Writing; }
        readonly object gate = new object(); readonly List<Client> clients = new List<Client>(); readonly CancellationTokenSource stop = new CancellationTokenSource(); readonly SemaphoreSlim slots = new SemaphoreSlim(MaximumClients, MaximumClients);
        readonly string name; readonly Func<string> hello; readonly Action<string> command; bool disposed; NamedPipeServerStream waiting;
        internal int Count { get { lock (gate) return clients.Count; } }
        internal static string Json(Dictionary<string, object> values)
        {
            var text = new StringBuilder("{");
            foreach (var pair in values)
            {
                if (text.Length > 1) text.Append(','); text.Append('"').Append(pair.Key).Append("\":");
                if (pair.Value is bool) text.Append((bool)pair.Value ? "true" : "false"); else if (pair.Value is int || pair.Value is double) text.Append(Convert.ToString(pair.Value, CultureInfo.InvariantCulture));
                else { text.Append('"'); foreach (char item in Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? "") { if (item == '"' || item == '\\') text.Append('\\').Append(item); else if (item < ' ' || char.IsSurrogate(item)) text.Append("\\u").Append(((int)item).ToString("x4", CultureInfo.InvariantCulture)); else text.Append(item); } text.Append('"'); }
            }
            return text.Append('}').ToString();
        }
        internal RemoteServer(string name, Func<string> hello, Action<string> command) { this.name = name; this.hello = hello; this.command = command; Task.Run(() => Accept()); }
        NamedPipeServerStream Create()
        {
            var security = new PipeSecurity(); security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            using (var user = WindowsIdentity.GetCurrent()) security.AddAccessRule(new PipeAccessRule(user.User, PipeAccessRights.FullControl, AccessControlType.Allow));
            return new NamedPipeServerStream(name, PipeDirection.InOut, MaximumClients, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096, security);
        }
        async Task Accept()
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    await slots.WaitAsync(stop.Token); NamedPipeServerStream pipe = null; bool accepted = false;
                    try { pipe = Create(); lock (gate) { if (disposed) return; waiting = pipe; } await pipe.WaitForConnectionAsync(stop.Token); lock (gate) { waiting = null; accepted = !disposed; } }
                    catch (IOException) { if (pipe == null) return; } catch (UnauthorizedAccessException) { return; }
                    finally { if (!accepted) { if (pipe != null) pipe.Dispose(); slots.Release(); } }
                    if (accepted) { var ignored = Serve(new Client { Pipe = pipe }); }
                }
            }
            catch (OperationCanceledException) { } catch (ObjectDisposedException) { }
        }
        async Task Serve(Client client)
        {
            try
            {
                lock (gate) { if (disposed) return; clients.Add(client); } Send(client, hello());
                var block = new byte[256]; var line = new List<byte>(); int count;
                while ((count = await client.Pipe.ReadAsync(block, 0, block.Length, stop.Token).ConfigureAwait(false)) > 0)
                    for (int i = 0; i < count; i++)
                    {
                        if (block[i] != '\n') { if (line.Count >= MaximumLine) return; line.Add(block[i]); continue; }
                        string text = Encoding.UTF8.GetString(line.ToArray()).Trim(); line.Clear(); if (text.Length > 0) command(text);
                    }
            }
            catch (IOException) { } catch (OperationCanceledException) { } catch (ObjectDisposedException) { } catch (InvalidOperationException) { }
            finally { lock (gate) clients.Remove(client); client.Pipe.Dispose(); try { slots.Release(); } catch (ObjectDisposedException) { } }
        }
        internal void Publish(string line) { Client[] targets; lock (gate) targets = clients.ToArray(); foreach (var client in targets) Send(client, line); }
        void Send(Client client, string line)
        {
            lock (client.Pending)
            {
                if (client.Pending.Count >= MaximumQueue) { client.Pipe.Dispose(); return; }
                client.Pending.Enqueue(line); if (client.Writing) return; client.Writing = true;
            }
            Task.Run(() => Drain(client));
        }
        async Task Drain(Client client)
        {
            while (true)
            {
                string line; lock (client.Pending) { if (client.Pending.Count == 0) { client.Writing = false; return; } line = client.Pending.Dequeue(); }
                try
                {
                    var bytes = Encoding.UTF8.GetBytes(line + "\n"); var write = client.Pipe.WriteAsync(bytes, 0, bytes.Length, stop.Token);
                    if (await Task.WhenAny(write, Task.Delay(3000)).ConfigureAwait(false) != write) { var observed = write.ContinueWith(task => { var error = task.Exception; }, TaskScheduler.Default); client.Pipe.Dispose(); return; }
                    await write.ConfigureAwait(false);
                }
                catch (IOException) { return; } catch (OperationCanceledException) { return; } catch (ObjectDisposedException) { return; } catch (InvalidOperationException) { return; }
            }
        }
        public void Dispose()
        { Client[] targets; NamedPipeServerStream open; lock (gate) { if (disposed) return; disposed = true; targets = clients.ToArray(); open = waiting; waiting = null; } stop.Cancel(); if (open != null) open.Dispose(); foreach (var client in targets) client.Pipe.Dispose(); }
    }
}
