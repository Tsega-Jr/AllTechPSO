using System.Collections.Concurrent;
using System.Threading.Channels;

namespace AllTech.Merchants.Implementation.Services;

public sealed record MerchantRegistrationEvent(
    Guid Id,
    string Name,
    string? LegalName,
    string? TradingName,
    string Status,
    string? Tin,
    DateTime CreatedAtUtc);

public sealed class MerchantRegistrationEventHub
{
    private readonly ConcurrentDictionary<Guid, Channel<MerchantRegistrationEvent>> _subscribers = new();

    public (Guid Id, ChannelReader<MerchantRegistrationEvent> Reader) Subscribe()
    {
        var channel = Channel.CreateBounded<MerchantRegistrationEvent>(new BoundedChannelOptions(32)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });
        var id = Guid.NewGuid();
        _subscribers[id] = channel;
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        if (_subscribers.TryRemove(id, out var channel))
        {
            channel.Writer.TryComplete();
        }
    }

    public void Publish(MerchantRegistrationEvent registrationEvent)
    {
        foreach (var channel in _subscribers.Values)
        {
            channel.Writer.TryWrite(registrationEvent);
        }
    }
}
