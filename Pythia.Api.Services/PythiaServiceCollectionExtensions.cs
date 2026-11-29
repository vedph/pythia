using Fusi.Api.DataServices;
using Fusi.Api.DataServices.PgSql;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pythia.Sql.PgSql;
using System;

namespace Pythia.Api.Services;

/// <summary>
/// Extensions to <see cref="IServiceCollection"/> for the Pythia data
/// service.
/// </summary>
public static class PythiaServiceCollectionExtensions
{
    /// <summary>
    /// Gets the Pythia data options from the specified configuration:
    /// the connection string is the template in
    /// <c>ConnectionStrings:Default</c> filled with <c>DatabaseName</c>
    /// (default <c>pythia</c>); the other options come from the <c>Data</c>
    /// section. When <c>Data:InitializationDelaySeconds</c> is not set, the
    /// legacy <c>SeedDelay</c> setting is used.
    /// </summary>
    /// <param name="config">The configuration.</param>
    /// <returns>Options.</returns>
    /// <exception cref="ArgumentNullException">config</exception>
    public static PythiaDataOptions GetPythiaDataOptions(IConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return PgSqlDumpDataOptions.FromConfiguration<PythiaDataOptions>(
            config, "pythia", PythiaDataOptions.SECTION_NAME);
    }

    /// <summary>
    /// Adds the Pythia data service: its status (<see cref="PythiaStatus"/>),
    /// seeder (<see cref="PythiaSeeder"/>), health check, and background
    /// initialization, which creates the database when missing and imports
    /// the dumps in <see cref="PythiaDataOptions.SourceDir"/> into it,
    /// without blocking the startup. This is idempotent.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="options">The options.</param>
    /// <returns>Services.</returns>
    /// <exception cref="ArgumentNullException">services or options</exception>
    public static IServiceCollection AddPythiaDataService(
        this IServiceCollection services, PythiaDataOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        options.Validate();

        return services.AddDataService<PythiaStatus, PythiaSeeder>(options,
            sp => new PythiaSeeder(options.ConnectionString!,
                options.SourceDir,
                sp.GetRequiredService<ILoggerFactory>()
                  .CreateLogger<PythiaSeeder>()));
    }

    /// <summary>
    /// Adds the Pythia data service, reading its options from the specified
    /// configuration (see <see cref="GetPythiaDataOptions"/>).
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="config">The configuration.</param>
    /// <param name="configure">The optional action to customize the options
    /// read from configuration.</param>
    /// <returns>Services.</returns>
    /// <exception cref="ArgumentNullException">services or config</exception>
    public static IServiceCollection AddPythiaDataService(
        this IServiceCollection services, IConfiguration config,
        Action<PythiaDataOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(config);

        PythiaDataOptions options = GetPythiaDataOptions(config);
        configure?.Invoke(options);
        return services.AddPythiaDataService(options);
    }

    /// <summary>
    /// Adds the background seeding of the stock user accounts (from
    /// <c>StockUsers</c> in configuration), which runs once the Pythia data
    /// are ready. Accounts are seeded after the data, because the Pythia
    /// database dumps include the accounts tables. This requires ASP.NET
    /// Core Identity services and the Pythia data service.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>Services.</returns>
    /// <exception cref="ArgumentNullException">services</exception>
    public static IServiceCollection AddPythiaAccountSeeding(
        this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddHostedService<PythiaAccountSeedingService>();
        return services;
    }
}
