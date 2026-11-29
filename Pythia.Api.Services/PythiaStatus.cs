using Fusi.Api.DataServices;

namespace Pythia.Api.Services;

/// <summary>
/// Status of the Pythia data service, i.e. of the Pythia database.
/// </summary>
public sealed class PythiaStatus : DataServiceStatus
{
    /// <summary>
    /// The data service name.
    /// </summary>
    public const string NAME = "Pythia";

    /// <summary>
    /// Initializes a new instance of the <see cref="PythiaStatus"/> class.
    /// </summary>
    public PythiaStatus() : base(NAME)
    {
    }
}
