using MassTransit;
using MiniRag.Core.Configuration;
using MiniRag.Core.Features.Search.Contracts;
using MiniRag.Core.Features.Tasks.Exceptions;
using MiniRag.Core.Features.Tasks.Models;
using MiniRag.Core.Features.Tasks.Services;
using MiniRag.Infrastructure;
using MiniRag.Infrastructure.Common.Configuration;
using MiniRag.Worker.Features.Tasks.Consumers;
using MiniRag.Worker.Features.Tasks.Maintenance;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = Host.CreateApplicationBuilder(args);

builder.Configuration.AddDockerSecrets();
builder.Services.AddMiniRagInfrastructure(builder.Configuration);

var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] ?? Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");

builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("MiniRag.Worker"))
    .WithTracing(tracing =>
    {
        tracing.AddSource("MassTransit");
        tracing.AddHttpClientInstrumentation();
        if (!string.IsNullOrEmpty(otlpEndpoint))
        {
            tracing.AddOtlpExporter();
        }
    })
    .WithMetrics(metrics =>
    {
        metrics.AddRuntimeInstrumentation();
        metrics.AddMeter("MassTransit");
        if (!string.IsNullOrEmpty(otlpEndpoint))
        {
            metrics.AddOtlpExporter();
        }
    });

builder.Services.AddScoped<FileProcessingHandler>();
builder.Services.AddScoped<DataIndexingHandler>();
builder.Services.AddScoped<ProcessWorkflowHandler>();

builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<ProcessProjectFilesConsumer>();
    x.AddConsumer<ProcessAndPushWorkflowConsumer>();
    x.AddConsumer<IndexDataContentConsumer>();

    x.UsingRabbitMq((context, cfg) =>
    {
        var settings = context.GetRequiredService<AppSettings>();
        cfg.Host(settings.Tasks.BrokerHost, (ushort)settings.Tasks.BrokerPort, settings.Tasks.BrokerVHost, h =>
        {
            h.Username(settings.Tasks.BrokerUser);
            h.Password(settings.Tasks.BrokerPassword);
        });

        var concurrency = Math.Max(1, settings.Tasks.WorkerConcurrency);

        cfg.ReceiveEndpoint(QueueNames.FileProcessing, e =>
        {
            e.PrefetchCount = (ushort)concurrency;
            e.ConcurrentMessageLimit = concurrency;
            e.UseMessageRetry(r =>
            {
                r.Ignore<NonRetryableTaskException>();
                r.Incremental(3, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3));
            });
            e.ConfigureConsumer<ProcessProjectFilesConsumer>(context);
            e.ConfigureConsumer<ProcessAndPushWorkflowConsumer>(context);
        });

        cfg.ReceiveEndpoint(QueueNames.DataIndexing, e =>
        {
            e.PrefetchCount = (ushort)concurrency;
            e.ConcurrentMessageLimit = concurrency;
            e.UseMessageRetry(r =>
            {
                r.Ignore<NonRetryableTaskException>();
                r.Incremental(3, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3));
            });
            e.ConfigureConsumer<IndexDataContentConsumer>(context);
        });
    });
});

builder.Services.AddHostedService<MaintenanceService>();

var host = builder.Build();

using (var scope = host.Services.CreateScope())
{
    var vectorDb = scope.ServiceProvider.GetRequiredService<IVectorDbProvider>();
    await vectorDb.ConnectAsync();
}

host.Run();
