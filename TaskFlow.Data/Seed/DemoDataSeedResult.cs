namespace TaskFlow.Data.Seed;

/// <summary>
/// Outcome of a demo-data seed pass. Counts are keyed by entity name so the
/// caller/log can report exactly what was inserted.
/// </summary>
public sealed class DemoDataSeedResult
{
    public bool Skipped { get; set; }

    public bool DatabaseReset { get; set; }

    public Dictionary<string, int> Created { get; } = new(StringComparer.Ordinal);

    public int TotalCreated => Created.Values.Sum();

    public string Summary =>
        Skipped
            ? "Skipped because the database already contains data."
            : string.Join(
                ", ",
                Created.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => $"{pair.Value} {pair.Key}")) +
              (TotalCreated == 0 ? " (nothing to seed)" : string.Empty);

    internal void Add(string entity, int count = 1)
    {
        if (count <= 0)
        {
            return;
        }

        Created[entity] = Created.GetValueOrDefault(entity) + count;
    }
}
