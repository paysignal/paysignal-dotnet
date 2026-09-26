using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace PaySignal;

/// <summary>
/// What <c>AddPaySignal</c> returns, for registering providers and handlers. Provider packages
/// add their own extension methods to it, such as <c>AddPaddle</c>.
/// </summary>
public sealed class PaySignalBuilder
{
    /// <summary>Creates a builder over the app's services and configuration.</summary>
    public PaySignalBuilder(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        Services = services;
        Configuration = configuration;
    }

    /// <summary>The app's service collection.</summary>
    public IServiceCollection Services { get; }

    /// <summary>The app's configuration, for provider packages to read their settings from.</summary>
    public IConfiguration Configuration { get; }

    /// <summary>
    /// Registers a handler for a signal. Register as many as you like for one signal; they run in
    /// the order registered. One class may handle several signals by being registered for each.
    /// </summary>
    /// <typeparam name="TSignal">The signal the handler reacts to.</typeparam>
    /// <typeparam name="THandler">The handler. Resolved per request, so it may take scoped services.</typeparam>
    public PaySignalBuilder AddHandler<TSignal, THandler>()
        where TSignal : PaymentSignal
        where THandler : class, IPaymentHandler<TSignal>
    {
        Services.AddScoped<IPaymentHandler<TSignal>, THandler>();
        return this;
    }

    /// <summary>Registers a provider. Called by provider packages, not by apps.</summary>
    /// <typeparam name="TProvider">The provider implementation.</typeparam>
    public PaySignalBuilder AddProvider<TProvider>()
        where TProvider : class, IPaymentProvider
    {
        Services.TryAddEnumerable(ServiceDescriptor.Scoped<IPaymentProvider, TProvider>());
        return this;
    }
}
