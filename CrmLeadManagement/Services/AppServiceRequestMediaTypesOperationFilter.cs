using CrmLeadManagement.Controllers.AppApi;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace CrmLeadManagement.Services;

public sealed class AppServiceRequestMediaTypesOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var method = context.ApiDescription.HttpMethod;
        var path = context.ApiDescription.RelativePath?.Split('?')[0].TrimEnd('/');
        var isCreate = string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase) &&
                       string.Equals(path, "api/v1/app/services", StringComparison.OrdinalIgnoreCase);
        var isUpdate = string.Equals(method, "PUT", StringComparison.OrdinalIgnoreCase) &&
                       path?.StartsWith("api/v1/app/services/", StringComparison.OrdinalIgnoreCase) == true;

        if (!isCreate && !isUpdate)
            return;

        var schema = context.SchemaGenerator.GenerateSchema(
            typeof(AppServiceInputModel),
            context.SchemaRepository);
        operation.RequestBody ??= new OpenApiRequestBody();
        operation.RequestBody.Content["application/json"] = new OpenApiMediaType { Schema = schema };
        operation.RequestBody.Content["multipart/form-data"] = new OpenApiMediaType { Schema = schema };
        operation.OperationId = isCreate ? "CreateAppService" : "UpdateAppService";
    }
}
