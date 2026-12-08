namespace VENUS.Application.Providers;

/// <summary>How media bytes are reached: through the Matoi gateway or straight from the upstream host.</summary>
public enum MediaFetchMode
{
    Matoi,
    Direct
}
