using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Kaleido.Samples.PriorAuth.CodeSet.Data.Entities;

namespace Kaleido.Samples.PriorAuth.Seeder.CodeSet;

internal sealed record HcpcsSnapshot(
    string CodeValue,
    string ShortDescription,
    string LongDescription,
    DateOnly AddedDate,
    DateOnly ActionEffectiveDate,
    DateOnly? TerminationDate,
    string ActionCode,
    DateOnly ReleaseDate);

internal static class HcpcsHistory
{
    public static List<ProcedureCode> Load(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        var manifest = archive.GetEntry("manifest.json") ?? throw new InvalidDataException("HCPCS seed manifest is missing.");
        Dictionary<DateOnly, int> releaseCounts;
        using (var stream = manifest.Open())
        {
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.GetProperty("SchemaVersion").GetInt32() != 1 ||
                document.RootElement.GetProperty("Releases").GetArrayLength() != 13)
            {
                throw new InvalidDataException("Unsupported HCPCS seed manifest.");
            }

            releaseCounts = document.RootElement.GetProperty("Releases").EnumerateArray()
                .ToDictionary(x => DateOnly.ParseExact(x.GetProperty("ReleaseDate").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                    x => x.GetProperty("ProcedureCount").GetInt32());
        }

        var data = archive.GetEntry("procedures.jsonl") ?? throw new InvalidDataException("HCPCS seed records are missing.");
        using var reader = new StreamReader(data.Open());
        var snapshots = new List<HcpcsSnapshot>();
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            snapshots.Add(JsonSerializer.Deserialize<HcpcsSnapshot>(line) ?? throw new InvalidDataException("Invalid HCPCS seed record."));
        }

        var actualCounts = snapshots.GroupBy(x => x.ReleaseDate).ToDictionary(x => x.Key, x => x.Count());
        if (actualCounts.Count != releaseCounts.Count ||
            releaseCounts.Any(x => !actualCounts.TryGetValue(x.Key, out var count) || count != x.Value))
        {
            throw new InvalidDataException("HCPCS seed records do not match the release manifest.");
        }

        return Build(snapshots);
    }

    public static List<ProcedureCode> Build(IEnumerable<HcpcsSnapshot> snapshots)
    {
        var result = new List<ProcedureCode>();
        foreach (var group in snapshots.GroupBy(x => x.CodeValue, StringComparer.Ordinal))
        {
            var rows = group.OrderBy(x => x.ReleaseDate).ToArray();
            if (rows.Length == 0 || rows.GroupBy(x => x.ReleaseDate).Any(x => x.Count() != 1))
            {
                throw new InvalidDataException($"Duplicate HCPCS release for {group.Key}.");
            }

            var first = rows[0];
            var code = new ProcedureCode
            {
                ProcedureCodeId = Guid.NewGuid(),
                CodeSystem = ProcedureCodeSystem.Hcpcs,
                CodeValue = group.Key,
                AddedDate = first.AddedDate
            };
            var baseline = rows[0].ReleaseDate;
            var validity = AddValidity(code, first.AddedDate, first.TerminationDate, baseline);
            var revision = AddRevision(code, first, first.AddedDate);
            for (var i = 1; i < rows.Length; i++)
            {
                var row = rows[i];
                if (row.ReleaseDate <= rows[i - 1].ReleaseDate)
                {
                    throw new InvalidDataException($"Inconsistent HCPCS chronology for {group.Key}.");
                }

                if (row.AddedDate < code.AddedDate)
                {
                    code.AddedDate = row.AddedDate;
                }

                if (validity.ValidThrough != row.TerminationDate)
                {
                    if (validity.ValidThrough is null)
                    {
                        if (row.TerminationDate < validity.ValidFrom)
                        {
                            code.ValidityPeriods.Remove(validity);
                            validity = code.ValidityPeriods.LastOrDefault()
                                ?? throw new InvalidDataException($"Invalid termination for {group.Key}.");
                            if (row.TerminationDate < validity.ValidFrom)
                            {
                                throw new InvalidDataException($"Invalid termination for {group.Key}.");
                            }
                        }
                        validity.ValidThrough = row.TerminationDate;
                    }
                    else if (row.TerminationDate is null || row.TerminationDate > validity.ValidThrough)
                    {
                        var reopened = row.ActionEffectiveDate > validity.ValidThrough
                            ? row.ActionEffectiveDate
                            : validity.ValidThrough.Value.AddDays(1);
                        validity = AddValidity(code, reopened, row.TerminationDate, baseline);
                    }
                    else
                    {
                        validity.ValidThrough = row.TerminationDate;
                    }
                }

                if (revision.ShortDescription != row.ShortDescription || revision.LongDescription != row.LongDescription)
                {
                    var effective = row.ActionEffectiveDate > revision.EffectiveFrom
                        ? row.ActionEffectiveDate
                        : row.ReleaseDate;
                    if (effective <= revision.EffectiveFrom)
                    {
                        throw new InvalidDataException($"Overlapping HCPCS description revisions for {group.Key}.");
                    }
                    revision.EffectiveThrough = effective.AddDays(-1);
                    revision = AddRevision(code, row, effective);
                }
            }

            result.Add(code);
        }

        return result;
    }

    private static ProcedureCodeValidity AddValidity(ProcedureCode code, DateOnly from, DateOnly? through, DateOnly baseline)
    {
        if (through < from)
        {
            throw new InvalidDataException($"Invalid HCPCS validity for {code.CodeValue}.");
        }

        if (from < baseline && (through is null || through >= baseline))
        {
            code.ValidityPeriods.Add(new ProcedureCodeValidity
            {
                ProcedureCodeValidityId = Guid.NewGuid(),
                ValidFrom = from,
                ValidThrough = baseline.AddDays(-1),
                IsInferred = true
            });
            from = baseline;
        }

        var period = new ProcedureCodeValidity
        {
            ProcedureCodeValidityId = Guid.NewGuid(),
            ValidFrom = from,
            ValidThrough = through,
            IsInferred = from < baseline
        };
        code.ValidityPeriods.Add(period);
        return period;
    }

    private static ProcedureCodeRevision AddRevision(ProcedureCode code, HcpcsSnapshot row, DateOnly from)
    {
        var revision = new ProcedureCodeRevision
        {
            ProcedureCodeRevisionId = Guid.NewGuid(),
            EffectiveFrom = from,
            ShortDescription = row.ShortDescription,
            LongDescription = row.LongDescription,
            ActionCode = row.ActionCode,
            SourceRelease = row.ReleaseDate
        };
        code.Revisions.Add(revision);
        return revision;
    }
}
