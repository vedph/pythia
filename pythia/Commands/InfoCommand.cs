using Fusi.Api.DataServices;
using Microsoft.Extensions.Configuration;
using Pythia.Cli.Services;
using Pythia.Sql.PgSql;
using Spectre.Console;
using Spectre.Console.Cli;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace Pythia.Cli.Commands;

/// <summary>
/// Shows whether a Pythia database is ready, with the same check used by
/// the API. Exit code: 0=ready, 3=not ready, 1=error.
/// </summary>
internal sealed class InfoCommand : AsyncCommand<InfoCommandSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context,
        InfoCommandSettings settings, CancellationToken cancel)
    {
        AnsiConsole.MarkupLine("[green underline]INFO[/]");
        AnsiConsole.MarkupLine($"Database: [cyan]{settings.DbName}[/]");

        try
        {
            PythiaSeeder seeder = new(
                string.Format(CultureInfo.InvariantCulture,
                    CliAppContext.Configuration.GetConnectionString("Default")!,
                    settings.DbName),
                settings.InputDir,
                CliAppContext.Logger);
            AnsiConsole.MarkupLine(Markup.Escape(seeder.Describe()));

            DataReadiness readiness = await seeder.CheckAsync(cancel);
            AnsiConsole.MarkupLine(readiness.IsReady
                ? $"[green]Ready:[/] {Markup.Escape(readiness.Message ?? "")}"
                : $"[yellow]Not ready:[/] {Markup.Escape(readiness.Message ?? "")}");
            return readiness.IsReady ? 0 : 3;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex.ToString());
            AnsiConsole.WriteException(ex);
            return 1;
        }
    }
}

internal class InfoCommandSettings : CommandSettings
{
    [Description("The database name")]
    [CommandOption("-d|--db <NAME>")]
    [DefaultValue("pythia")]
    public string DbName { get; set; }

    [Description("The optional directory with the dump files to import " +
        "(as for the API Data:SourceDir)")]
    [CommandOption("-i|--input <DIR>")]
    public string? InputDir { get; set; }

    public InfoCommandSettings()
    {
        DbName = "pythia";
    }
}
