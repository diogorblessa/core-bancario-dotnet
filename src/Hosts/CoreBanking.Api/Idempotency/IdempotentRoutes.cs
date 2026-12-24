using CoreBanking.Ledger.Application.Idempotency;

using Microsoft.OpenApi;

namespace CoreBanking.Api.Idempotency;

public static class IdempotentRoutes
{
    // The filter reads the header itself, so the OpenAPI generator does not see it as a parameter. Declaring it here,
    // next to the filter, keeps a write route from having one without the other.
    public static RouteGroupBuilder RequireIdempotencyKey(this RouteGroupBuilder group) =>
        group
            .AddEndpointFilter<IdempotencyFilter>()
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                operation.Parameters ??= [];
                operation.Parameters.Add(new OpenApiParameter
                {
                    Name = IdempotencyFilter.KeyHeader,
                    In = ParameterLocation.Header,
                    Required = true,
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = IdempotencyRecord.MaxKeyLength },
                });

                return Task.CompletedTask;
            });
}
