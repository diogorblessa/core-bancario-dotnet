using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CoreBanking.Hosting.OpenApi;

// Completes the schemas with what the generator cannot see, so the document matches the JSON the hosts send.
public sealed class ContractSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        var type = context.JsonTypeInfo.Type;
        var valueType = Nullable.GetUnderlyingType(type) ?? type;
        var nullable = valueType == type ? default : JsonSchemaType.Null;

        // The generator does not look inside TwoDecimalPlacesConverter and leaves the amount without a type.
        if (valueType == typeof(decimal))
        {
            schema.Type = JsonSchemaType.Number | nullable;
            schema.Format = null;
            schema.MultipleOf = 0.01m;
        }

        // The web defaults also read numbers sent as text, and the generator describes "integer or string".
        // The hosts always write a number.
        else if (valueType == typeof(int) || valueType == typeof(long))
        {
            schema.Type = JsonSchemaType.Integer | nullable;
            schema.Pattern = null;
        }

        // Every 4xx carries a code (see the hosts' exception handlers). It is an extension, so the type does not show it.
        else if (type == typeof(ProblemDetails))
        {
            schema.Properties ??= new Dictionary<string, IOpenApiSchema>();
            schema.Properties["code"] = new OpenApiSchema { Type = JsonSchemaType.String };
        }

        return Task.CompletedTask;
    }
}
