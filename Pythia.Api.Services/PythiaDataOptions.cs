using Fusi.Api.DataServices.PgSql;

namespace Pythia.Api.Services;

/// <summary>
/// Options for the Pythia data service. In configuration, they are read
/// from the <c>Data</c> section (e.g. <c>Data:SourceDir</c>), while the
/// connection string is built from the template in
/// <c>ConnectionStrings:Default</c> and the database name in
/// <c>DatabaseName</c>.
/// </summary>
public class PythiaDataOptions : PgSqlDumpDataOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SECTION_NAME = "Data";
}
