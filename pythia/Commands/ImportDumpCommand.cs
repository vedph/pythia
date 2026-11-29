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
/// Imports the binary table dumps (as written by <c>bulk-write</c>) into
/// a Pythia database, creating it if missing, in a single transaction.
/// This is the same seeding used by the API: unless forced, the import is
/// skipped when the database already has documents.
/// </summary>
internal sealed class ImportDumpCommand : AsyncCommand<ImportDumpCommandSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context,
        ImportDumpCommandSettings settings, CancellationToken cancel)
    {
        AnsiConsole.MarkupLine("[red underline]IMPORT DUMP[/]");
        AnsiConsole.MarkupLine($"Input dir: [cyan]{settings.InputDir}[/]");
        AnsiConsole.MarkupLine($"Database: [cyan]{settings.DbName}[/]");
        AnsiConsole.MarkupLine($"Force: [cyan]{settings.IsForced}[/]");

        try
        {
            PythiaSeeder seeder = new(
                string.Format(CultureInfo.InvariantCulture,
                    CliAppContext.Configuration.GetConnectionString("Default")!,
                    settings.DbName),
                settings.InputDir,
                new ConsoleLogger(CliAppContext.Logger))
            {
                ReplaceExisting = settings.IsForced
            };

            string? unavailable = seeder.GetSeedingUnavailableReason();
            if (unavailable != null)
            {
                AnsiConsole.MarkupLine(
                    $"[red]Cannot import:[/] {Markup.Escape(unavailable)}");
                return 2;
            }
            if (seeder.GetDumpFiles() is not { Count: > 0 })
            {
                AnsiConsole.MarkupLine("[red]No dump files (NNNNN_table.bin) " +
                    $"found in {Markup.Escape(settings.InputDir!)}[/]");
                return 2;
            }

            if (!settings.IsForced)
            {
                DataReadiness readiness = await seeder.CheckAsync(cancel);
                if (readiness.IsReady)
                {
                    AnsiConsole.MarkupLine("[green]Data already ready:[/] " +
                        $"{Markup.Escape(readiness.Message ?? "")}. " +
                        "Use --force to import anyway");
                    return 0;
                }
            }

            DataReadiness result = await seeder.SeedAsync(cancel);
            AnsiConsole.MarkupLine(result.IsReady
                ? $"[green]{Markup.Escape(result.Message ?? "Completed")}[/]"
                : $"[red]{Markup.Escape(result.Message ?? "Not ready")}[/]");
            return result.IsReady ? 0 : 1;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex.ToString());
            AnsiConsole.WriteException(ex);
            return 1;
        }
    }
}

internal class ImportDumpCommandSettings : CommandSettings
{
    [Description("The directory with the dump files (NNNNN_table.bin)")]
    [CommandArgument(0, "<INPUT_DIR>")]
    public string? InputDir { get; set; }

    [Description("The database name")]
    [CommandOption("-d|--db <NAME>")]
    [DefaultValue("pythia")]
    public string DbName { get; set; }

    [Description("Import even if the database already has documents, " +
        "replacing the content of the dumped tables")]
    [CommandOption("-f|--force")]
    public bool IsForced { get; set; }

    public ImportDumpCommandSettings()
    {
        DbName = "pythia";
    }
}
