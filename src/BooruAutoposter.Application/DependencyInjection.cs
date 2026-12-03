using Microsoft.Extensions.DependencyInjection;

namespace Venera.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        return services;
    }
}
