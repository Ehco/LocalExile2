using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Reflection;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;

namespace GameServer.Gateway.Tests;

[CollectionDefinition("Gateway connection", DisableParallelization = true)]
public sealed class GatewayConnectionCollection { }

[Collection("Gateway connection")]   // sets the control channel's port and the table for the process
public class LatencyPoe2Tests
{
    // A whole connection on localhost: the opening, then three latency ticks. Without answers the client's F1 network
    // graph climbs.
    [Fact]
    public async Task The_gateway_answers_every_latency_tick_of_a_connection()
    {
        const string PortVariable = "Game_AUTH_CONTROL_PORT";
        byte[] mask = [.. Enumerable.Range(0, 64).Select(i => (byte)(i * 29 + 11))];
        var ids = Poe2Build.Is101 ? Poe2WireIds.Client101 : Poe2Build.Is100 ? Poe2WireIds.Client100 : Poe2WireIds.Client055f;
        var keyring = InstanceKeyring.Random();
        const uint ticket = 0x01020304;
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        using var noAuth = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        noAuth.Start();
        int closedPort = ((IPEndPoint)noAuth.LocalEndpoint).Port;
        noAuth.Stop();   // nobody there: the Gateway enters its test character
        string? port = Environment.GetEnvironmentVariable(PortVariable);
        byte[]? before = Program.Poe2LatencyMask;
        Environment.SetEnvironmentVariable(PortVariable, $"{closedPort}");
        Program.Poe2LatencyMask = mask;
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, limit.Token);
            var handle = typeof(Program).GetMethod("HandlePoe2Async", BindingFlags.NonPublic | BindingFlags.Static)!;
            var served = (Task)handle.Invoke(null, [await listener.AcceptTcpClientAsync(limit.Token), keyring, limit.Token])!;
            var stream = client.GetStream();
            var ciphers = new ConnectionCiphers(keyring.Key(ticket), isClient: true);
            await stream.WriteAsync(new LoginWriter().U16(Poe2Build.Opening(InstanceProtocol.TicketId)).U32(ticket)
                .U16(Poe2Build.Opening(InstanceProtocol.HelloId)).Bytes(new byte[8]).U32(0).U32(0).U32(0).U8(4).ToArray(), limit.Token);
            byte[] plain = new byte[InstanceProtocolPoe2.StartEncryption().Length];
            await stream.ReadExactlyAsync(plain, limit.Token);
            Assert.Equal(InstanceProtocolPoe2.StartEncryption(), plain);

            // The first four encrypted zeros of the client's side channel, as its writer packs them.
            byte[] idle = new byte[4];
            new ConnectionCiphers(Poe2LatencyAnswers.CarrierKey(keyring.Key(ticket), mask), isClient: true).Send.Process(idle);
            byte[] plainTick = new LoginWriter().U16(Poe2LatencyAnswers.TickId).U8(0)
                .U32(BitOperations.RotateLeft(BinaryPrimitives.ReadUInt32LittleEndian(idle), 14)).ToArray();
            byte[] tick = ids.ToWire(plainTick);
            byte[] ticks = [.. tick, .. tick, .. tick];
            ciphers.Send.Process(ticks);
            await stream.WriteAsync(ticks, limit.Token);

            // Nothing follows the answers: the client has not entered the area yet.
            var expected = new Poe2LatencyAnswers(keyring.Key(ticket), mask);
            byte[] answers = [.. Enumerable.Range(0, 3).SelectMany(_ => ids.ToWire(expected.Answer(plainTick)!))];
            var received = new List<byte>();
            byte[] buffer = new byte[8192];
            while (received.Count < answers.Length || !received[^answers.Length..].SequenceEqual(answers))
            {
                int got = await stream.ReadAsync(buffer, limit.Token);
                Assert.NotEqual(0, got);
                byte[] chunk = buffer[..got];
                ciphers.Receive.Process(chunk);
                received.AddRange(chunk);
            }
            Assert.Equal([0xffff, 0, 0], Enumerable.Range(0, 3).Select(i => (int)BinaryPrimitives.ReadUInt16BigEndian(answers.AsSpan(10 * i + 4))));

            client.Close();
            await served.WaitAsync(limit.Token);
        }
        finally
        {
            Environment.SetEnvironmentVariable(PortVariable, port);
            Program.Poe2LatencyMask = before;
        }
    }
}
