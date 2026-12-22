using Kaleido.Queryable;
using Kaleido.Samples.PriorAuth.CodeSet.Data;
using Kaleido.Samples.PriorAuth.CodeSet.Queryable.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Kaleido.Samples.PriorAuth.CodeSet.Queryable.ContextSources;

[QuerySource(
    DisplayName = "Procedure Codes",
    Description = "Procedure codes active today, searchable by code and description.",
    Source = "Prior Authorization Code Set",
    DefaultSortField = nameof(ProcedureCodeQueryContext.CodeValue))]
[Pageable(DefaultSize = 25, MaxSize = 100)]
internal sealed class ProcedureCodeQueryContextSource(CodeSetDbContext dbContext)
    : IQuerySource<ProcedureCodeQueryContext>
{
    public IQueryable<ProcedureCodeQueryContext> CreateQuery(QueryExecutionContext executionContext) =>
        ProcedureCodeQueries.ForDate(dbContext, DateOnly.FromDateTime(DateTime.UtcNow));
}

internal static class ProcedureCodeQueries
{
    public static IQueryable<ProcedureCodeQueryContext> ForDate(CodeSetDbContext dbContext, DateOnly date) =>
        from code in dbContext.ProcedureCodes.AsNoTracking()
        from validity in dbContext.ProcedureCodeValidities.AsNoTracking()
            .Where(x => x.ProcedureCodeId == code.ProcedureCodeId && x.ValidFrom <= date &&
                        (x.ValidThrough == null || x.ValidThrough >= date))
        from revision in dbContext.ProcedureCodeRevisions.AsNoTracking()
            .Where(x => x.ProcedureCodeId == code.ProcedureCodeId && x.EffectiveFrom <= date &&
                        (x.EffectiveThrough == null || x.EffectiveThrough >= date))
        select new ProcedureCodeQueryContext
        {
            ProcedureCodeId = code.ProcedureCodeId,
            CodeValue = code.CodeValue,
            CodeSystem = code.CodeSystem,
            ShortDescription = revision.ShortDescription,
            LongDescription = revision.LongDescription,
            RequiresAuthorization = code.RequiresAuthorization,
            EffectiveDate = validity.ValidFrom,
            TerminationDate = validity.ValidThrough,
            IsValidityInferred = validity.IsInferred,
            DescriptionEffectiveDate = revision.EffectiveFrom,
            SourceRelease = revision.SourceRelease
        };
}
