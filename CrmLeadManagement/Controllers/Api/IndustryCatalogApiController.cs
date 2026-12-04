using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CrmLeadManagement.Controllers.Api;

/// <summary>
/// WEB API for the dynamic Industry Management page.
/// Base route: /api/industry-catalog   (JSON keys in PascalCase, like the other web APIs)
///
///   GET  meta
///   GET  categories | categories/{id}            POST/PUT (multipart or JSON)  DELETE
///   GET  items?categoryId=&amp;kind=&amp;search=&amp;type=&amp;status=   GET items/{id}
///   GET  products | products/{id}                POST/PUT (multipart or JSON)  DELETE
///   GET  services | services/{id}                POST/PUT (multipart or JSON)  DELETE
///   GET  custom-software | custom-software/{id}  POST/PUT (multipart or JSON)  DELETE
///
/// All logic lives in <see cref="IndustryCatalogControllerBase"/>; the App API uses the same code.
/// The older /api/industry (demo links) API is unchanged.
/// </summary>
[ApiController]
[Route("api/industry-catalog")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme + "," + BearerTokenAuthenticationHandler.SchemeName)]
public class IndustryCatalogApiController : IndustryCatalogControllerBase
{
    public IndustryCatalogApiController(AppDbContext db, ILogger<IndustryCatalogApiController> logger,
        IWebHostEnvironment env, IAntiforgery antiforgery)
        : base(db, logger, env, antiforgery)
    {
    }
}
