using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SkinHolderAPI.Utils;
using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace SkinHolderAPI.DTOs.Stats;

public class StatsMarketQuery
{
    internal const string MarketPattern = "^(steam|gamerpay|csfloat|all)$";

    [Required, RegularExpression(MarketPattern)]
    public string Market { get; set; } = "all";
}

public class StatsDateQuery : IValidatableObject
{
    internal const string MaximumRangeError = "The maximum date range is five years.";

    [ModelBinder(BinderType = typeof(StatsDateBinder))]
    public DateOnly? From { get; set; }

    [ModelBinder(BinderType = typeof(StatsDateBinder))]
    public DateOnly? To { get; set; }

    public (DateOnly? From, DateOnly? To) GetBounds() =>
        (From, To ?? (From.HasValue ? DateOnly.FromDateTime(SpainTime.Now) : null));

    public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var (from, to) = GetBounds();
        if (from > to)
            yield return new ValidationResult("From must be on or before to.", [nameof(From), nameof(To)]);
        else if (from is { } start && to is { } end && ExceedsMaximumRange(start, end))
            yield return new ValidationResult(MaximumRangeError, [nameof(From), nameof(To)]);
    }

    internal static bool ExceedsMaximumRange(DateOnly from, DateOnly to) => from.Year <= 9994 && to > from.AddYears(5);
}

public class StatsQuery : StatsDateQuery
{
    [Required, RegularExpression(StatsMarketQuery.MarketPattern)]
    public string Market { get; set; } = "all";
}

public class StatsPageQuery : StatsQuery
{
    [Range(1, int.MaxValue)]
    public int Page { get; set; } = 1;

    [Range(1, 100)]
    public int PageSize { get; set; } = 50;
}

public class StatsEvolutionQuery : StatsQuery
{
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    [RegularExpression("^(day|week|month)$")]
    public string? Granularity { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        Granularity == "" ? base.Validate(validationContext).Append(new ValidationResult("Choose day, week or month.", [nameof(Granularity)]))
            : base.Validate(validationContext);
}

public class StatsMoversQuery : StatsMarketQuery
{
    [Required, RegularExpression("^(1d|7d|30d|90d|1y)$")]
    public string Period { get; set; } = "7d";

    [Range(1, 100)]
    public int Limit { get; set; } = 10;
}

public class StatsDateBinder : IModelBinder
{
    internal static readonly DateOnly MinimumDate = new(1900, 1, 1);

    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var input = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (input == ValueProviderResult.None) return Task.CompletedTask;

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, input);
        if (input.Length == 1 && DateOnly.TryParseExact(input.FirstValue, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) &&
            date >= MinimumDate)
            bindingContext.Result = ModelBindingResult.Success(date);
        else
            bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, "Use a calendar date in yyyy-MM-dd format on or after 1900-01-01.");

        return Task.CompletedTask;
    }
}
