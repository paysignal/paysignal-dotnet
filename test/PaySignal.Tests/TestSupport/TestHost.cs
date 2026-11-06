using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace PaySignal.Tests.TestSupport;

/// <summary>Builds a service provider with PaySignal registered, the way an app's Program.cs would.</summary>
internal static class TestHost
{
    public static ServiceProvider Build(
        Action<PaySignalBuilder> configure,
        Action<IServiceCollection>? beforePaySignal = null,
        params KeyValuePair<string, string?>[] settings)
    {
        var services = new ServiceCollection();
        var logs = new CapturedLogs();
        services.AddSingleton(logs);
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs.Provider));
        services.AddSingleton<HandledSignals>();
        services.AddSingleton<RequestCancellation>();

        // Anything the test registers first wins over PaySignal's defaults, as it would for an app.
        beforePaySignal?.Invoke(services);

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        configure(services.AddPaySignal(configuration));

        return services.BuildServiceProvider();
    }

    public static PaySignalBuilder WithProviders(this PaySignalBuilder builder, params IPaymentProvider[] providers)
    {
        // Registered as instances so a test keeps hold of what was called.
        foreach (var provider in providers)
            builder.Services.AddScoped<IPaymentProvider>(_ => provider);

        return builder;
    }
}
