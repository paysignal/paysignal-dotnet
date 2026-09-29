using Microsoft.Extensions.DependencyInjection;

namespace PaySignal.AspNetCore;

/// <summary>Registration for PaySignal's admin area.</summary>
public static class PaySignalAdminExtensions
{
    /// <summary>
    /// Turns on the admin area, which <see cref="PaySignalEndpointRouteBuilderExtensions.MapPaySignal"/>
    /// then maps at <c>{prefix}/admin</c>, so there is no second map call. Nothing is mapped until
    /// <see cref="AdminOptions.AllowAccess"/> is called.
    /// </summary>
    /// <param name="builder">The builder returned by <c>AddPaySignal</c>.</param>
    /// <param name="configure">
    /// Names who may see the area, where the page gets its token, and where the delivery log is kept.
    /// </param>
    /// <returns>The same builder, for chaining.</returns>
    public static PaySignalBuilder AddAdmin(this PaySignalBuilder builder, Action<AdminOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        var options = new AdminOptions();
        configure(options);
        options.LogRegistration?.Invoke(builder.Services);
        builder.Services.AddSingleton(options);
        return builder;
    }
}
