using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Credit.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddCreditModule(this IServiceCollection services, IConfiguration configuration) =>
        services;
}
