using Lagrange.Core.Common;
using Lagrange.Core.Common.Entity;
using Lagrange.Core.Common.Interface;
using Lagrange.Core.Events;
using Lagrange.Core.Events.EventArgs;
using Lagrange.Core.Message;
using Lagrange.Core.Message.Entities;
using Lagrange.Milky.Caching;
using Lagrange.Milky.Configurations;
using Lagrange.Milky.Converters;
using Lagrange.Milky.Events;
using Lagrange.Milky.Events.Converters;
using Lagrange.Milky.Models.Messages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

internal static class MilkyMessageChecks
{
    public static async Task<int> RunAsync()
    {
        // No login or QQ traffic: exercise the same event handler that raised the reported exception.
        using var bot = BotFactory.Create(new BotConfig { AutoReconnect = false, AutoReLogin = false });
        var converter = new MilkyConverter(bot, new MessageCache(bot, NullLoggerFactory.Instance), new ResourceConverter());
        var recording = new RecordingConverter(new MessageReceiveConverter(converter));
        await using var services = new ServiceCollection()
            .AddSingleton<IEventConverter<BotMessageEvent>>(recording)
            .BuildServiceProvider();
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        var configuration = new MilkyConfiguration(new MilkyHttpServerConfiguration("127.0.0.1", 0));
        using var ws = new WebSocketEventHandler(scopes, NullLogger<WebSocketEventHandler>.Instance,
            configuration, new MilkyWebSocketEventConfiguration(true), bot);
        using var sse = new SSEEventHandler(scopes, NullLogger<SSEEventHandler>.Instance,
            configuration, new MilkySSEEventConfiguration(true), bot);
        var webhook = new WebHookEventHandler(scopes, NullLogger<WebHookEventHandler>.Instance,
            configuration, new MilkyWebHookEventConfiguration(true, []), bot);

        var category = new BotFriendCategory(0, "synthetic", 0, 0);
        var friend = new BotFriend(123456789, "synthetic", "u_test", "", "", "", category);
        var receiver = new BotFriend(987654321, "synthetic receiver", "u_test_receiver", "", "", "", category);
        var stranger = new BotStranger(123456780, "synthetic stranger", "u_test_temp", "", "", 0,
            BotGender.Unknown, 0, null, 0, "", "", "", null);
        var temporary = new BotMessageEvent(new BotMessage([new TextEntity("synthetic temp")], stranger, receiver, 1700000000), ReadOnlyMemory<byte>.Empty);
        var privateMessage = new BotMessageEvent(new BotMessage([new TextEntity("synthetic friend")], friend, receiver, 1700000000)
            { ClientSequence = 23 }, ReadOnlyMemory<byte>.Empty);
        var groupMessage = new BotMessageEvent(BotMessage.CreateCustomGroup(345678901, 123456789, "synthetic member", 1700000000,
            [new TextEntity("synthetic group")]), ReadOnlyMemory<byte>.Empty);
        groupMessage.Message.Sequence = 42;

        int count = 0;
        foreach (IGenericEventHandler handler in new IGenericEventHandler[] { ws, sse, webhook })
        {
            int before = recording.Messages.Count;
            int rejected = recording.Rejected;
            await handler.OnEvent(bot, temporary);
            Check(recording.Rejected == rejected + 1 && recording.Messages.Count == before,
                "Temporary messages must be filtered before conversion");
            await handler.OnEvent(bot, privateMessage);
            await handler.OnEvent(bot, groupMessage);
            Check(recording.Messages.Count == before + 2, "Valid messages after a temporary message must still convert");
            Check(recording.Messages[before] is FriendIncomingMessage { MessageSeq: 23, PeerId: 123456789 }, "Friend message mapping");
            Check(recording.Messages[before + 1] is GroupIncomingMessage { MessageSeq: 42, PeerId: 345678901 }, "Group message mapping");

            recording.Fail = true;
            try
            {
                await handler.OnEvent(bot, privateMessage);
                throw new Exception("Supported-message conversion errors must not be swallowed");
            }
            catch (InvalidDataException e) when (e.Message == "synthetic conversion failure") { }
            finally { recording.Fail = false; }
            count++;
        }
        return count;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private sealed class RecordingConverter(MessageReceiveConverter inner) : IEventConverter<BotMessageEvent>
    {
        public string Name => inner.Name;
        public int Rejected { get; private set; }
        public bool Fail { get; set; }
        public List<IncomingMessageBase> Messages { get; } = [];

        public bool CanConvert(BotMessageEvent @event)
        {
            bool accepted = inner.CanConvert(@event);
            if (!accepted) Rejected++;
            return accepted;
        }

        public async ValueTask<object> ConvertAsync(BotMessageEvent @event, CancellationToken ct)
        {
            if (Fail) throw new InvalidDataException("synthetic conversion failure");
            var message = await inner.ConvertAsync(@event, ct);
            Messages.Add(message);
            return message;
        }
    }
}
