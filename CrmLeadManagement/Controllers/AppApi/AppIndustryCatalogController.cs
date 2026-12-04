using System.Text.Json;
using CrmLeadManagement.Controllers.Api;
using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CrmLeadManagement.Controllers.AppApi;

/// <summary>
/// MOBILE/APP API for the Industry catalog.
/// Base route: /api/v1/app/industry-catalog   (JSON keys in camelCase, like the other app APIs)
/// Auth: "Authorization: Bearer {token}" from /api/v1/app/auth/login.
///
///   GET    meta
///   GET    categories                 GET categories/{id}
///   POST   categories                 (multipart/form-data or application/json)
///   PUT    categories/{id}            (multipart/form-data or application/json)
///   DELETE categories/{id}
///   GET    items?categoryId=&amp;kind=Product|Service|CustomSoftware&amp;search=&amp;type=&amp;status=
///   GET    items/{id}
///   GET    products        GET products/{id}        POST products        PUT products/{id}        DELETE products/{id}
///   GET    services        GET services/{id}        POST services        PUT services/{id}        DELETE services/{id}
///   GET    custom-software GET custom-software/{id} POST custom-software PUT custom-software/{id} DELETE custom-software/{id}
///
/// Images: multipart field "image", or JSON "imageBase64" + "imageFileName".
/// </summary>
[ApiController]
[Route("api/v1/app/industry-catalog")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
public class AppIndustryCatalogController : IndustryCatalogControllerBase
{
    private static readonly JsonSerializerOptions CamelCase = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase
    };

    public AppIndustryCatalogController(AppDbContext db, ILogger<AppIndustryCatalogController> logger,
        IWebHostEnvironment env, IAntiforgery antiforgery)
        : base(db, logger, env, antiforgery)
    {
    }

    protected override IActionResult Send(int statusCode, object body) =>
        new JsonResult(body, CamelCase) { StatusCode = statusCode };
}
