namespace Venera.Infrastructure.Matoi;

public sealed class MatoiOptions
{
    public string BaseUrl { get; set; } = "http://matoi:3000";
    public string? ApiKey { get; set; }
}
