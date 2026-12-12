using System.Text.Json;
using System.Text.Json.Serialization;
using GoldEngine.Core;

namespace GoldEngine.MarketData;

/// <summary>
/// Strict JSON file format for an <see cref="InstrumentSpecification"/>, so a
/// backtest can reuse the metadata the MT5 terminal reported instead of typing
/// broker values by hand. Unknown fields, wrong types and invalid specifications
/// fail closed. The file holds symbol metadata only, never account data.
/// </summary>
public static class InstrumentSpecificationJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true,
    };

    public static async Task WriteAsync(Stream stream, InstrumentSpecification specification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(specification);
        if (!specification.IsValid)
            throw new ArgumentException("Only a valid instrument specification can be saved.", nameof(specification));

        await JsonSerializer.SerializeAsync(stream, SpecificationFile.From(specification), Options, cancellationToken)
            .ConfigureAwait(false);
    }

    public static async Task<InstrumentSpecification> ReadAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        SpecificationFile? file;
        try
        {
            file = await JsonSerializer.DeserializeAsync<SpecificationFile>(stream, Options, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Instrument specification JSON is invalid: {ex.Message}", ex);
        }

        var specification = file?.ToSpecification()
            ?? throw new InvalidDataException("Instrument specification JSON is empty.");
        if (!specification.IsValid)
            throw new InvalidDataException("Instrument specification JSON is missing required fields or has invalid values.");
        return specification;
    }

    public static async Task WriteFileAsync(string path, InstrumentSpecification specification, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await using var stream = File.Create(path);
        await WriteAsync(stream, specification, cancellationToken).ConfigureAwait(false);
    }

    public static async Task<InstrumentSpecification> ReadFileAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await using var stream = File.OpenRead(path);
        return await ReadAsync(stream, cancellationToken).ConfigureAwait(false);
    }

    private sealed record SpecificationFile(
        string? Symbol,
        decimal ContractSize,
        decimal TickSize,
        decimal TickValue,
        decimal MinimumVolume,
        decimal VolumeStep,
        decimal? StopsLevelPoints,
        string? AccountCurrency,
        decimal? TickValueLoss,
        decimal? MaximumVolume,
        decimal? Point)
    {
        public static SpecificationFile From(InstrumentSpecification s) => new(
            s.Symbol, s.ContractSize, s.TickSize, s.TickValue, s.MinimumVolume, s.VolumeStep,
            s.StopsLevelPoints, s.AccountCurrency, s.TickValueLoss, s.MaximumVolume, s.Point);

        public InstrumentSpecification ToSpecification() => new(
            Symbol ?? string.Empty, ContractSize, TickSize, TickValue, MinimumVolume, VolumeStep,
            StopsLevelPoints, AccountCurrency, TickValueLoss, MaximumVolume, Point);
    }
}
