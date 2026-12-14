namespace TaskFlow.Data.Seed;

/// <summary>
/// Controls the startup demo-data initializer. The section is read from
/// configuration (<c>DemoData</c>) and can be overridden with environment
/// variables such as <c>DemoData__SeedDemoData</c>.
/// </summary>
public sealed class DemoDataOptions
{
    public const string SectionName = "DemoData";

    /// <summary>
    /// Seeds the demo dataset when the database is empty. Existing data is
    /// never modified or deleted when this flag is used on its own.
    /// </summary>
    public bool SeedDemoData { get; set; }

    /// <summary>
    /// Drops and recreates the database from the current migrations before
    /// seeding. This is destructive and is only honoured outside Production.
    /// </summary>
    public bool ResetDemoData { get; set; }

    /// <summary>
    /// Password assigned to every demo account.
    /// </summary>
    public string Password { get; set; } = TaskFlowDemoDataSeeder.DefaultPassword;

    public bool IsEnabled => SeedDemoData || ResetDemoData;
}
