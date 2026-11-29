using Fusi.Api.DataServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Pythia.Sql.PgSql;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Pythia.Api.Services.Test;

public sealed class PythiaServiceCollectionExtensionsTest
{
    private const string CST = "User ID=postgres;Password=postgres;" +
        "Host=localhost;Port=5432;Database={0};";

    private static IConfiguration GetConfig(
        Dictionary<string, string?>? settings = null)
    {
        Dictionary<string, string?> all = new()
        {
            ["ConnectionStrings:Default"] = CST
        };
        foreach (var p in settings ?? []) all[p.Key] = p.Value;
        return new ConfigurationBuilder().AddInMemoryCollection(all).Build();
    }

    [Fact]
    public void GetOptions_Defaults()
    {
        PythiaDataOptions options =
            PythiaServiceCollectionExtensions.GetPythiaDataOptions(GetConfig());

        Assert.Equal(string.Format(CST, "pythia"), options.ConnectionString);
        Assert.Null(options.SourceDir);
        Assert.True(options.EnableAutoInitialization);
        Assert.Equal(0, options.InitializationDelaySeconds);
        Assert.True(options.StopOnInitializationFailure);
    }

    [Fact]
    public void GetOptions_LegacySettings_AreHonored()
    {
        PythiaDataOptions options =
            PythiaServiceCollectionExtensions.GetPythiaDataOptions(GetConfig(
            new()
            {
                ["DatabaseName"] = "minerva",
                ["Data:SourceDir"] = "/opt/dump/",
                ["SeedDelay"] = "30"
            }));

        Assert.Equal(string.Format(CST, "minerva"), options.ConnectionString);
        Assert.Equal("/opt/dump/", options.SourceDir);
        Assert.Equal(30, options.InitializationDelaySeconds);
    }

    [Fact]
    public void GetOptions_DataSection_OverridesLegacyDelay()
    {
        PythiaDataOptions options =
            PythiaServiceCollectionExtensions.GetPythiaDataOptions(GetConfig(
            new()
            {
                ["SeedDelay"] = "30",
                ["Data:InitializationDelaySeconds"] = "0",
                ["Data:StopOnInitializationFailure"] = "false",
                ["Data:SourceDir"] = " "
            }));

        Assert.Equal(0, options.InitializationDelaySeconds);
        Assert.False(options.StopOnInitializationFailure);
        Assert.Null(options.SourceDir);
    }

    [Fact]
    public void GetOptions_ExplicitConnectionString_WinsOverTemplate()
    {
        PythiaDataOptions options =
            PythiaServiceCollectionExtensions.GetPythiaDataOptions(GetConfig(
            new()
            {
                ["Data:ConnectionString"] = string.Format(CST, "other")
            }));

        Assert.Equal(string.Format(CST, "other"), options.ConnectionString);
    }

    [Fact]
    public void Add_NoConnectionString_Throws()
    {
        IConfiguration config = new ConfigurationBuilder().Build();

        Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AddPythiaDataService(config));
    }

    [Fact]
    public void Add_RegistersStatusSeederAndInitialization_Idempotently()
    {
        ServiceCollection services = new();
        services.AddLogging();

        services.AddPythiaDataService(GetConfig());
        services.AddPythiaDataService(GetConfig());

        Assert.Single(services, d => d.ServiceType == typeof(PythiaStatus));
        Assert.Single(services, d => d.ServiceType == typeof(PythiaSeeder));
        Assert.Single(services, d => d.ServiceType == typeof(IHostedService) &&
            d.ImplementationFactory != null);

        using ServiceProvider provider = services.BuildServiceProvider();
        PythiaStatus status = provider.GetRequiredService<PythiaStatus>();
        Assert.Equal(PythiaStatus.NAME, status.Name);
        Assert.Equal(DataServiceState.Initializing, status.State);
        Assert.Same(status, provider.GetServices<DataServiceStatus>().Single());
    }

    [Fact]
    public void Add_AutoInitializationDisabled_IsReadyWithoutInitialization()
    {
        ServiceCollection services = new();
        services.AddLogging();

        services.AddPythiaDataService(GetConfig(new()
        {
            ["Data:EnableAutoInitialization"] = "false"
        }));

        Assert.DoesNotContain(services,
            d => d.ServiceType == typeof(IHostedService) &&
            d.ImplementationFactory != null);
        using ServiceProvider provider = services.BuildServiceProvider();
        Assert.True(provider.GetRequiredService<PythiaStatus>().IsReady);
    }
}
