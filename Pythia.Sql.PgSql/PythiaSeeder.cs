using Fusi.Api.DataServices.PgSql;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;

namespace Pythia.Sql.PgSql;

/// <summary>
/// Seeder of a Pythia PostgreSQL database (see <see cref="PgSqlDumpSeeder"/>).
/// Seeding creates the database with its schema when it does not exist, and
/// imports into it the binary table dumps (<c>NNNNN_table.bin</c>, as
/// written by <c>pythia bulk-write</c>) found in the data directory, if any,
/// when its corpus has no documents. The import happens in a single
/// transaction, so that a failed import leaves no partial data, and is just
/// retried at the next start.
/// <para>Readiness: the database exists with the Pythia schema, and either
/// has documents, or has no dumps to import (an empty corpus is a valid
/// state, e.g. for a database to be filled by indexing). A database
/// containing tables not belonging to Pythia is never changed.</para>
/// </summary>
public sealed class PythiaSeeder : PgSqlDumpSeeder
{
    private static readonly Lazy<string> _schema =
        new(() => new PgSqlIndexRepository().GetSchema());

    /// <summary>
    /// Initializes a new instance of the <see cref="PythiaSeeder"/> class.
    /// </summary>
    /// <param name="connectionString">The connection string to the Pythia
    /// database (not a template: it must include the database name).</param>
    /// <param name="dataDirectory">The optional directory with the binary
    /// table dumps to import into a new database.</param>
    /// <param name="logger">The optional logger.</param>
    /// <exception cref="ArgumentNullException">connectionString</exception>
    /// <exception cref="ArgumentException">no database name in connection
    /// string</exception>
    public PythiaSeeder(string connectionString, string? dataDirectory,
        ILogger? logger = null) : base(connectionString, dataDirectory, logger)
    {
    }

    /// <summary>
    /// The service name.
    /// </summary>
    protected override string ServiceName => "Pythia";

    /// <summary>
    /// The main table.
    /// </summary>
    protected override string MainTable => "document";

    /// <summary>
    /// The name of the data items.
    /// </summary>
    protected override string DataName => "documents";

    /// <summary>
    /// Gets the database schema (corpus, index, and accounts).
    /// </summary>
    /// <returns>SQL.</returns>
    protected override string GetSchema() => _schema.Value;

    /// <summary>
    /// Gets the names of the tables of a Pythia database, as defined by its
    /// schema (corpus, index, and accounts).
    /// </summary>
    /// <returns>Names (case insensitive).</returns>
    public static IReadOnlySet<string> GetPythiaTables() =>
        new PythiaSeeder("Host=localhost;Database=pythia", null)
            .GetOwnTables();
}
