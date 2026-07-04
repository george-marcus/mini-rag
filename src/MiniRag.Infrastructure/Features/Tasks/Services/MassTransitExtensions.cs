using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using MiniRag.Core.Configuration;

namespace MiniRag.Infrastructure.Features.Tasks.Services;

public static class MassTransitExtensions
{
    public static IServiceCollection AddMiniRagPublishBus(this IServiceCollection services)
    {
        services.AddMassTransit(x =>
        {
            x.UsingRabbitMq((context, cfg) =>
            {
                var tasks = context.GetRequiredService<AppSettings>().Tasks;
                cfg.Host(tasks.BrokerHost, (ushort)tasks.BrokerPort, tasks.BrokerVHost, h =>
                {
                    h.Username(tasks.BrokerUser);
                    h.Password(tasks.BrokerPassword);
                });
            });
        });

        return services;
    }
}
