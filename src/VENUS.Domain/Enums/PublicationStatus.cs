namespace VENUS.Domain.Enums;

public enum PublicationStatus
{
    Queued,
    Scheduled,
    Claimed,
    Sending,
    RetryWait,
    Published,
    FailedPermanent,
    DeliveryUnknown,
    Cancelled
}
