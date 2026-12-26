using Mediator;
using Microsoft.AspNetCore.Antiforgery;
using PersonalFinance.Application.Profiles;
using PersonalFinance.Contracts.Profiles;

namespace PersonalFinance.Api.Profiles;
public static class ProfileEndpoints
{
    public static void MapProfileEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/budget-profiles", ListAsync);
        endpoints.MapGet("/api/budget-profiles/{profileId:guid}", GetAsync);
        endpoints.MapGet("/api/budget-profiles/{profileId:guid}/payment-methods", ListPaymentMethodsAsync);
        endpoints.MapPost("/api/budget-profiles", CreateAsync);
        endpoints.MapPost("/api/budget-profiles/{profileId:guid}/payment-methods", SaveCardAsync);
        endpoints.MapPut("/api/budget-profiles/{profileId:guid}/payment-methods/{methodId:guid}", EditPaymentMethodAsync);
        endpoints.MapDelete("/api/budget-profiles/{profileId:guid}/payment-methods/{methodId:guid}", RetireCardAsync);
        endpoints.MapPost("/api/budget-profiles/{profileId:guid}/payment-methods/{methodId:guid}/reveal", RevealCardAsync);
    }

    private static async Task<IResult> EditPaymentMethodAsync(Guid profileId, Guid methodId, EditPaymentMethodRequest request,
        IMediator mediator, ICurrentAccount currentAccount, IAntiforgery antiforgery, HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        try
        {
            if (await currentAccount.GetAccountIdAsync(cancellationToken) is null) throw new UnauthenticatedAccountException();
            try { await antiforgery.ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException)
            { return Results.Problem(statusCode: 400, title: "The request could not be validated. Refresh and try again."); }

            var tags = context.Request.Headers.IfMatch;
            var version = tags.Count == 1 ? ParsePaymentMethodVersion(tags[0]) : null;
            var result = await mediator.Send(new EditPaymentMethodCommand(profileId, methodId, version, request.Number, request.Nickname), cancellationToken);
            return result.Status switch
            {
                PaymentMethodEditStatus.Edited => Results.Ok(ToResponse(result.Method!)),
                PaymentMethodEditStatus.NotFound => Results.NotFound(),
                PaymentMethodEditStatus.Forbidden => Results.Problem(statusCode: 403, title: "You don't have permission to edit payment methods in this profile."),
                PaymentMethodEditStatus.Duplicate => Results.ValidationProblem(new Dictionary<string, string[]> { ["Number"] = ["This card is already saved in this profile."] }, statusCode: 409),
                PaymentMethodEditStatus.Stale => StalePaymentMethod("This payment method changed. Refresh payment methods and review your draft."),
                _ => Results.Problem(statusCode: 503, title: "Payment method editing is temporarily unavailable. Refresh payment methods before retrying.")
            };
        }
        catch (UnauthenticatedAccountException) { return Results.Problem(statusCode: 401, title: "Sign in to edit a payment method."); }
    }

    private static async Task<IResult> RetireCardAsync(Guid profileId, Guid methodId, IMediator mediator, ICurrentAccount currentAccount,
        IAntiforgery antiforgery, HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        try
        {
            if (await currentAccount.GetAccountIdAsync(cancellationToken) is null) throw new UnauthenticatedAccountException();
            try { await antiforgery.ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException)
            { return Results.Problem(statusCode: 400, title: "The request could not be validated. Refresh and try again."); }

            var tags = context.Request.Headers.IfMatch;
            var version = tags.Count == 1 ? ParsePaymentMethodVersion(tags[0]) : null;
            var result = await mediator.Send(new RetireCardCommand(profileId, methodId, version), cancellationToken);
            return result.Status switch
            {
                CardRetirementStatus.Retired => Results.Ok(ToResponse(result.Method!)),
                CardRetirementStatus.NotFound => Results.NotFound(),
                CardRetirementStatus.Forbidden => Results.Problem(statusCode: 403, title: "You don't have permission to retire cards in this profile."),
                CardRetirementStatus.InvalidKind => Results.Problem(statusCode: 400, title: "Only credit cards can be retired."),
                CardRetirementStatus.Stale => StalePaymentMethod("This card changed. Refresh payment methods before trying again."),
                _ => Results.Problem(statusCode: 503, title: "Card retirement is temporarily unavailable. Refresh payment methods before retrying.")
            };
        }
        catch (UnauthenticatedAccountException) { return Results.Problem(statusCode: 401, title: "Sign in to retire a card."); }
    }

    private static IResult StalePaymentMethod(string title) => Results.Problem(statusCode: 409, title: title,
        extensions: new Dictionary<string, object?> { ["code"] = "stale_payment_method" });

    private static byte[]? ParsePaymentMethodVersion(string? header)
    {
        var tag = header?.Trim();
        if (tag is not { Length: 14 } || tag[0] != '"' || tag[^1] != '"') return null;
        var version = new byte[8];
        var encoded = tag.AsSpan(1, 12);
        return Convert.TryFromBase64Chars(encoded, version, out var written) && written == version.Length &&
            encoded.SequenceEqual(Convert.ToBase64String(version)) ? version : null;
    }

    private static async Task<IResult> RevealCardAsync(Guid profileId, Guid methodId, IMediator mediator,
        ICurrentAccount currentAccount, IAntiforgery antiforgery, HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        try
        {
            if (await currentAccount.GetAccountIdAsync(cancellationToken) is null) throw new UnauthenticatedAccountException();
            try { await antiforgery.ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException)
            { return Results.Problem(statusCode: 400, title: "The request could not be validated. Refresh and try again."); }
            var result = await mediator.Send(new RevealCardCommand(profileId, methodId), cancellationToken);
            return result.Status switch
            {
                CardRevealStatus.Revealed => Results.Ok(new RevealedCardResponse(result.Number!)),
                CardRevealStatus.UnavailableMethod => Results.NotFound(),
                CardRevealStatus.Forbidden => Results.Problem(statusCode: 403, title: "You don't have permission to reveal cards in this profile."),
                _ => Results.Problem(statusCode: 503, title: "Card reveal is temporarily unavailable. Please try again.")
            };
        }
        catch (UnauthenticatedAccountException) { return Results.Problem(statusCode: 401, title: "Sign in to reveal a card."); }
    }

    private static async Task<IResult> SaveCardAsync(Guid profileId, SaveCardRequest request, IMediator mediator,
        ICurrentAccount currentAccount, IAntiforgery antiforgery, HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        try
        {
            if (await currentAccount.GetAccountIdAsync(cancellationToken) is null) throw new UnauthenticatedAccountException();
            try { await antiforgery.ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException)
            { return Results.Problem(statusCode: 400, title: "The request could not be validated. Refresh and try again."); }
            var result = await mediator.Send(new SaveCardCommand(profileId, request.Number, request.Nickname), cancellationToken);
            return result.Status switch
            {
                CardSaveStatus.Saved => Results.Created($"/api/budget-profiles/{profileId}/payment-methods/{result.Method!.Id}", ToResponse(result.Method)),
                CardSaveStatus.Restored => Results.Ok(ToResponse(result.Method!)),
                CardSaveStatus.Stale => StalePaymentMethod("This card changed. Refresh payment methods and review your draft."),
                CardSaveStatus.UnavailableProfile => Results.NotFound(),
                CardSaveStatus.Forbidden => Results.Problem(statusCode: 403, title: "You don't have permission to save cards in this profile."),
                CardSaveStatus.Duplicate => Results.ValidationProblem(new Dictionary<string, string[]> { ["Number"] = ["This card is already saved in this profile."] }, statusCode: 409),
                _ => Results.Problem(statusCode: 503, title: "Card saving is temporarily unavailable. Refresh payment methods before retrying.")
            };
        }
        catch (UnauthenticatedAccountException) { return Results.Problem(statusCode: 401, title: "Sign in to save a card."); }
    }

    private static ProfilePaymentMethodDetailsResponse ToResponse(ProfilePaymentMethodDetails method)
        => new(method.Id, method.Kind, method.MaskedIdentifier, method.Version is null ? null : Convert.ToBase64String(method.Version), method.IsRetired, method.Nickname);

    private static async Task<IResult> ListPaymentMethodsAsync(Guid profileId, IMediator mediator, HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        try
        {
            var methods = await mediator.Send(new ListPaymentMethodsQuery(profileId), cancellationToken);
            if (methods is null) return Results.NotFound();
            return Results.Ok(new ProfilePaymentMethodsResponse(methods.ProfileId, methods.ProfileName, methods.Role,
                methods.Methods.Select(ToResponse).ToArray()));
        }
        catch (UnauthenticatedAccountException)
        {
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign in to access this budget profile.");
        }
    }

    private static async Task<IResult> GetAsync(Guid profileId, IMediator mediator, HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        try
        {
            var profile = await mediator.Send(new GetAccessibleProfileQuery(profileId), cancellationToken);
            if (profile is null) return Results.NotFound();
            return Results.Ok(new ProfileDetailsResponse(
                profile.Id,
                profile.Name,
                profile.MainCurrency,
                profile.AdditionalCurrencies,
                profile.Role,
                profile.Categories.Select(category => new ProfileCategoryDetailsResponse(category.Name, category.Kind)).ToArray(),
                profile.PaymentMethods.Select(ToResponse).ToArray(),
                profile.Tags.Select(tag => new ProfileTagDetailsResponse(tag.Name, tag.Role)).ToArray()));
        }
        catch (UnauthenticatedAccountException)
        {
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign in to access this budget profile.");
        }
    }

    private static async Task<IResult> CreateAsync(CreateProfileRequest request, IMediator mediator, ICurrentAccount currentAccount,
        IAntiforgery antiforgery, HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        try
        {
            if (await currentAccount.GetAccountIdAsync(cancellationToken) is null) throw new UnauthenticatedAccountException();
            try { await antiforgery.ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException)
            {
                return Results.Problem(statusCode: 400, title: "The creation request could not be validated. Refresh the page and try again.");
            }
            var id = await mediator.Send(new CreateProfileCommand(request.Name, request.MainCurrency, request.AdditionalCurrencies), cancellationToken);
            return Results.Created($"/api/budget-profiles/{id}", new CreatedProfileResponse(id));
        }
        catch (UnauthenticatedAccountException)
        {
            return Results.Problem(statusCode: 401, title: "Sign in to create a budget profile.");
        }
    }

    private static async Task<IResult> ListAsync(IMediator mediator, HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        try
        {
            var profiles = await mediator.Send(new ListAccessibleProfilesQuery(), cancellationToken);
            return Results.Ok(profiles.Select(profile => new ProfileListItem(profile.Id, profile.Name, profile.MainCurrency, profile.Role)));
        }
        catch (UnauthenticatedAccountException)
        {
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign in to access budget profiles.");
        }
    }
}
