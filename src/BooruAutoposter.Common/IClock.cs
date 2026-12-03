using NodaTime;

namespace Venera.Common;

public interface IClock
{
    Instant Now { get; }
}

public sealed class SystemClock : IClock
{
    public Instant Now => NodaTime.SystemClock.Instance.GetCurrentInstant();
}
