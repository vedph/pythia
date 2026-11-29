using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Pythia.Api.Services;

/// <summary>
/// Background service seeding the stock user accounts once the Pythia data
/// are ready. Accounts are seeded after the data, because the Pythia
/// database dumps include the accounts tables, so that importing them
/// after seeding accounts would replace them. Seeding is idempotent:
/// existing accounts are just completed with their missing roles.
/// </summary>
public sealed class PythiaAccountSeedingService : BackgroundService
{
    private readonly PythiaStatus _status;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<PythiaAccountSeedingService> _logger;

    /// <summary>
    /// Initializes a new instance of the
    /// <see cref="PythiaAccountSeedingService"/> class.
    /// </summary>
    /// <param name="status">The Pythia data status.</param>
    /// <param name="serviceProvider">The service provider.</param>
    /// <param name="logger">The logger.</param>
    /// <exception cref="ArgumentNullException">any argument</exception>
    public PythiaAccountSeedingService(PythiaStatus status,
        IServiceProvider serviceProvider,
        ILogger<PythiaAccountSeedingService> logger)
    {
        _status = status ?? throw new ArgumentNullException(nameof(status));
        _serviceProvider = serviceProvider
            ?? throw new ArgumentNullException(nameof(serviceProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Waits for the data, and then seeds the accounts.
    /// </summary>
    /// <param name="stoppingToken">The stopping token.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            if (!await _status.WaitUntilReadyAsync(stoppingToken))
            {
                _logger.LogWarning("Pythia data not available ({Status}): " +
                    "user accounts not seeded", _status.Message);
                return;
            }

            _logger.LogInformation("Seeding user accounts...");
            using IServiceScope scope = _serviceProvider.CreateScope();
            ApplicationDatabaseInitializer initializer =
                new(scope.ServiceProvider);
            await initializer.SeedAccountsAsync();
            _logger.LogInformation("User accounts seeded");
        }
        catch (OperationCanceledException) when
            (stoppingToken.IsCancellationRequested)
        {
            // shutting down
        }
        catch (Exception ex)
        {
            // accounts are not essential to read the corpus: log, not stop
            _logger.LogError(ex, "Error seeding user accounts: {Message}",
                ex.Message);
        }
    }
}
