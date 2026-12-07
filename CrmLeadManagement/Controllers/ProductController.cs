using CrmLeadManagement.Models;
using CrmLeadManagement.Security;
using CrmLeadManagement.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CrmLeadManagement.Controllers;

[Authorize]
public class ProductController : Controller
{
    private const int DefaultPageSize = 10;
    private static readonly string[] AllowedImageExtensions = { ".jpg", ".jpeg", ".png", ".webp" };
    private const long MaxImageSize = 2 * 1024 * 1024; // 2 MB

    private readonly AppDbContext _db;
    private readonly ILogger<ProductController> _logger;
    private readonly IWebHostEnvironment _env;

    public ProductController(AppDbContext db, ILogger<ProductController> logger, IWebHostEnvironment env)
    {
        _db = db;
        _logger = logger;
        _env = env;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? search, int page = 1)
    {
        if (!HasPermission("View")) return AccessDenied();

        page = Math.Max(page, 1);
        var currentUser = CurrentUser();
        var query = ProductDataScope.Products(_db, currentUser)
            .AsNoTracking()
            .Include(p => p.Plans)
            .ThenInclude(pl => pl.Pricings)
            .AsSplitQuery();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(p => p.Name.Contains(term) ||
                                     (p.ProductCode != null && p.ProductCode.Contains(term)) ||
                                     (p.Category != null && p.Category.Contains(term)) ||
                                     (p.PlanType != null && p.PlanType.Contains(term)) ||
                                     p.Plans.Any(pl => pl.PlanName.Contains(term) || pl.Description.Contains(term)) ||
                                     (p.ServiceType != null && p.ServiceType.Contains(term)) ||
                                     p.Description.Contains(term) ||
                                     p.Features.Contains(term));
        }

        var totalCount = await query.CountAsync();
        var totalPages = (int)Math.Ceiling(totalCount / (double)DefaultPageSize);
        page = totalPages == 0 ? 1 : Math.Min(page, totalPages);

        var products = await query.OrderByDescending(p => p.Id)
            .Skip((page - 1) * DefaultPageSize)
            .Take(DefaultPageSize)
            .ToListAsync();

        // Ensure ShareToken exists for any saved product (backfills older rows seamlessly)
        var missingTokenIds = products.Where(p => string.IsNullOrWhiteSpace(p.ShareToken)).Select(p => p.Id).ToList();
        if (missingTokenIds.Count > 0)
        {
            var toBackfill = await _db.Products.Where(p => missingTokenIds.Contains(p.Id)).ToListAsync();
            foreach (var p in toBackfill)
            {
                p.ShareToken = ProductLookupHelper.GenerateShareToken();
                var item = products.FirstOrDefault(x => x.Id == p.Id);
                if (item != null) item.ShareToken = p.ShareToken;
            }
            await _db.SaveChangesAsync();
        }

        var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(_db, currentUser);
        var plans = await ProductLookupHelper.GetDynamicPlansAsync(_db, currentUser);
        var serviceTypes = await ProductLookupHelper.GetDynamicServiceTypesAsync(_db, currentUser);
        var taxes = await ProductLookupHelper.GetDynamicProductTaxesAsync(_db, currentUser);

        ViewData["Title"] = "Product Management";
        ViewData["ActivePage"] = "PortfolioProduct";
        ViewData["CanCreateProduct"] = HasPermission("Create");
        ViewData["CanEditProduct"] = HasPermission("Edit");
        ViewData["CanDeleteProduct"] = HasPermission("Delete");
        ViewData["CurrentUserEntry"] = currentUser;
        ViewData["Categories"] = categories;
        ViewData["Plans"] = plans;
        ViewData["ServiceTypes"] = serviceTypes;
        ViewData["ProductTaxes"] = taxes;

        if (TempData["ShareProductId"] is int savedId)
        {
            var savedProduct = await ProductDataScope.Products(_db, currentUser)
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == savedId);
            if (savedProduct != null)
            {
                ViewData["JustSavedProduct"] = savedProduct;
                ViewData["JustSavedShareUrl"] = BuildShareUrl(savedProduct);
            }
        }

        return View(new ProductListViewModel
        {
            Products = products,
            Search = search?.Trim() ?? "",
            Page = page,
            PageSize = DefaultPageSize,
            TotalCount = totalCount,
            TotalPages = totalPages,
            Input = new ProductInputModel { Date = DateTime.Today },
            Categories = categories,
            Plans = plans,
            ServiceTypes = serviceTypes,
            Taxes = taxes
        });
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        if (!HasPermission("Create")) return AccessDenied();
        await SetLookupViewDataAsync();
        SetPageState();
        return View(new ProductInputModel { Date = DateTime.Today });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ProductInputModel input)
    {
        if (!HasPermission("Create")) return AccessDenied();

        var user = CurrentUser();
        var imageError = ValidateImage(input.Image);
        if (imageError != null) ModelState.AddModelError(nameof(input.Image), imageError);

        var pdfError = PortfolioImageHelper.ValidatePdf(input.PdfFile);
        if (pdfError != null) ModelState.AddModelError(nameof(input.PdfFile), pdfError);

        var (taxOk, taxError, resolvedTax) = await ProductLookupHelper.ResolveProductTaxAsync(
            _db, user, input.TaxId, input.TaxType, input.TaxRate);
        if (!taxOk)
        {
            ModelState.AddModelError(nameof(input.TaxId), taxError ?? "Invalid tax selection.");
        }

        if (!ModelState.IsValid)
        {
            await SetLookupViewDataAsync();
            SetPageState();
            return View(input);
        }

        string? imagePath = input.Image is { Length: > 0 }
            ? await SaveImageAsync(input.Image)
            : null;
        string? pdfPath = input.PdfFile is { Length: > 0 }
            ? await PortfolioImageHelper.SavePdfAsync(_env, "products/pdfs", input.PdfFile)
            : null;

        var categoryName = await ProductLookupHelper.EnsureCategoryAsync(_db, user, input.Category);
        var serviceTypeName = await ProductLookupHelper.EnsureServiceTypeAsync(_db, user, input.ServiceType);
        var product = new Product
        {
            AdminId = PermissionChecker.IsSuperAdmin(user) ? null : user?.GetEffectiveAdminId(),
            Name = input.Name.Trim(),
            Date = ProductLookupHelper.NormalizeProductDate(input.Date),
            Category = categoryName,
            ServiceType = serviceTypeName,
            ProductCode = string.IsNullOrWhiteSpace(input.ProductCode) ? null : input.ProductCode.Trim(),
            Description = (input.Description ?? "").Trim(),
            Features = (input.Features ?? "").Trim(),
            Url = NormalizeUrl(input.Url),
            ImagePath = imagePath,
            PdfPath = pdfPath,
            ShareToken = ProductLookupHelper.GenerateShareToken()
        };
        await ProductLookupHelper.SyncProductPlansAsync(_db, user, product, input.PlanItems, input.PlanDetailsJson, input.PlanType);
        product.Price = ProductLookupHelper.GetStartingPrice(product);
        ProductLookupHelper.ApplyTax(product, resolvedTax);
        _db.Products.Add(product);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _db.Entry(product).State = EntityState.Detached;
            DeleteImage(imagePath);
            PortfolioImageHelper.DeleteImage(_env, pdfPath);
            _logger.LogError(ex, "Failed to save new product '{ProductName}'", product.Name);
            ModelState.AddModelError(string.Empty, "Product could not be saved to the database. Please try again or contact support.");
            await SetLookupViewDataAsync();
            SetPageState();
            return View(input);
        }

        TempData["SuccessMessage"] = "Product added successfully.";
        TempData["ShareProductId"] = product.Id;
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        if (!HasPermission("View")) return AccessDenied();
        var product = await FindProduct(id);
        if (product == null) return ProductNotFound();

        if (string.IsNullOrWhiteSpace(product.ShareToken))
        {
            product.ShareToken = ProductLookupHelper.GenerateShareToken();
            await _db.SaveChangesAsync();
        }

        var ownsProduct = ProductDataScope.CanModify(CurrentUser(), product.AdminId);
        ViewData["CanEditProduct"] = ownsProduct && HasPermission("Edit");
        ViewData["CanDeleteProduct"] = ownsProduct && HasPermission("Delete");
        var currentUser = CurrentUser();
        ViewData["CanCreateProductLead"] =
            PermissionChecker.IsAdmin(User, currentUser) ||
            PermissionChecker.IsSuperAdmin(User, currentUser) ||
            PermissionChecker.HasModulePermission(_db, currentUser, "Lead List", "Create") ||
            PermissionChecker.HasModulePermission(_db, currentUser, "Assigned Leads", "Create");
        ViewData["ShareUrl"] = BuildShareUrl(product);
        ViewData["ShowQuickShare"] = TempData["ShowQuickShare"] is true;

        SetPageState();
        return View(product);
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> Share(int id, string? token = null)
    {
        var product = await _db.Products
            .AsNoTracking()
            .Include(p => p.Plans)
            .ThenInclude(pl => pl.Pricings)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id);
        if (product == null) return NotFound();

        bool hasValidToken = !string.IsNullOrWhiteSpace(token) &&
                             !string.IsNullOrWhiteSpace(product.ShareToken) &&
                             string.Equals(product.ShareToken, token.Trim(), StringComparison.OrdinalIgnoreCase);

        bool canViewAuthenticated = User?.Identity?.IsAuthenticated == true &&
                                    HasPermission("View") &&
                                    await ProductDataScope.Products(_db, CurrentUser()).AnyAsync(p => p.Id == id);

        if (!hasValidToken && !canViewAuthenticated)
        {
            return NotFound();
        }

        ViewData["Title"] = string.IsNullOrWhiteSpace(product.Name) ? "Product Details" : product.Name;
        ViewData["ShareUrl"] = BuildShareUrl(product);
        return View(product);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddCategory([FromForm] string? name)
    {
        if (!HasPermission("Create") && !HasPermission("Edit"))
            return Forbid();

        var trimmed = name?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            return BadRequest(new { success = false, message = "Category name is required." });

        var user = CurrentUser();
        var savedName = await ProductLookupHelper.EnsureCategoryAsync(_db, user, trimmed);
        var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(_db, user);
        return Ok(new { success = true, category = savedName, categories });
    }

    [HttpGet]
    public async Task<IActionResult> Categories()
    {
        if (!HasPermission("View")) return Forbid();
        var categories = await ProductLookupHelper.GetDynamicCategoriesAsync(_db, CurrentUser());
        return Ok(new { success = true, categories });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddPlan([FromForm] string? name)
    {
        if (!HasPermission("Create") && !HasPermission("Edit"))
            return Forbid();

        var trimmed = name?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            return BadRequest(new { success = false, message = "Plan name is required." });

        var user = CurrentUser();
        var savedName = await ProductLookupHelper.EnsurePlanAsync(_db, user, trimmed);
        var plans = await ProductLookupHelper.GetDynamicPlansAsync(_db, user);
        return Ok(new { success = true, value = savedName, options = plans });
    }

    [HttpGet]
    public async Task<IActionResult> Plans()
    {
        if (!HasPermission("View")) return Forbid();
        var plans = await ProductLookupHelper.GetDynamicPlansAsync(_db, CurrentUser());
        return Ok(new { success = true, plans });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddServiceType([FromForm] string? name)
    {
        if (!HasPermission("Create") && !HasPermission("Edit"))
            return Forbid();

        var trimmed = name?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            return BadRequest(new { success = false, message = "Product service type is required." });

        var user = CurrentUser();
        var savedName = await ProductLookupHelper.EnsureServiceTypeAsync(_db, user, trimmed);
        var serviceTypes = await ProductLookupHelper.GetDynamicServiceTypesAsync(_db, user);
        return Ok(new { success = true, value = savedName, options = serviceTypes });
    }

    [HttpGet]
    public async Task<IActionResult> ServiceTypes()
    {
        if (!HasPermission("View")) return Forbid();
        var serviceTypes = await ProductLookupHelper.GetDynamicServiceTypesAsync(_db, CurrentUser());
        return Ok(new { success = true, serviceTypes });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        if (!HasPermission("Edit")) return AccessDenied();
        var product = await FindEditableProduct(id);
        if (product == null) return ProductNotFound();

        await SetLookupViewDataAsync(product.Category, product.PlanType, product.ServiceType);
        SetPageState();
        ViewData["ProductId"] = id;
        ViewData["ImagePath"] = product.ImagePath;
        ViewData["PdfPath"] = product.PdfPath;
        return View(new ProductInputModel
        {
            Name = product.Name,
            Date = product.Date?.ToLocalTime().Date ?? DateTime.Today,
            Category = product.Category,
            PlanType = product.PlanType,
            PlanDetailsJson = product.PlanDetailsJson,
            PlanItems = ProductLookupHelper.GetProductPlans(product),
            ServiceType = product.ServiceType,
            ProductCode = product.ProductCode,
            Description = product.Description,
            Features = product.Features,
            TaxId = product.TaxId,
            TaxType = product.TaxType,
            TaxRate = product.TaxRate,
            Url = product.Url
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, ProductInputModel input)
    {
        if (!HasPermission("Edit")) return AccessDenied();
        var product = await FindEditableProduct(id);
        if (product == null) return ProductNotFound();

        var user = CurrentUser();
        var imageError = ValidateImage(input.Image);
        if (imageError != null) ModelState.AddModelError(nameof(input.Image), imageError);

        var pdfError = PortfolioImageHelper.ValidatePdf(input.PdfFile);
        if (pdfError != null) ModelState.AddModelError(nameof(input.PdfFile), pdfError);

        var (taxOk, taxError, resolvedTax) = await ProductLookupHelper.ResolveProductTaxAsync(
            _db, user, input.TaxId, input.TaxType, input.TaxRate);
        if (!taxOk)
        {
            ModelState.AddModelError(nameof(input.TaxId), taxError ?? "Invalid tax selection.");
        }

        if (!ModelState.IsValid)
        {
            await SetLookupViewDataAsync(input.Category, input.PlanType, input.ServiceType);
            SetPageState();
            ViewData["ProductId"] = id;
            ViewData["ImagePath"] = product.ImagePath;
            ViewData["PdfPath"] = product.PdfPath;
            return View(input);
        }

        var categoryName = await ProductLookupHelper.EnsureCategoryAsync(_db, user, input.Category);
        await ProductLookupHelper.SyncProductPlansAsync(_db, user, product, input.PlanItems, input.PlanDetailsJson, input.PlanType);
        var serviceTypeName = await ProductLookupHelper.EnsureServiceTypeAsync(_db, user, input.ServiceType);
        product.Name = input.Name.Trim();
        product.Date = ProductLookupHelper.NormalizeProductDate(input.Date);
        product.Category = categoryName;
        product.ServiceType = serviceTypeName;
        product.ProductCode = string.IsNullOrWhiteSpace(input.ProductCode) ? null : input.ProductCode.Trim();
        product.Description = (input.Description ?? "").Trim();
        product.Features = (input.Features ?? "").Trim();
        product.Price = ProductLookupHelper.GetStartingPrice(product);
        ProductLookupHelper.ApplyTax(product, resolvedTax);
        product.Url = NormalizeUrl(input.Url);
        if (string.IsNullOrWhiteSpace(product.ShareToken))
        {
            product.ShareToken = ProductLookupHelper.GenerateShareToken();
        }

        if (input.Image is { Length: > 0 })
        {
            var oldImage = product.ImagePath;
            product.ImagePath = await SaveImageAsync(input.Image);
            DeleteImage(oldImage);
        }

        if (input.PdfFile is { Length: > 0 })
        {
            var oldPdf = product.PdfPath;
            product.PdfPath = await PortfolioImageHelper.SavePdfAsync(_env, "products/pdfs", input.PdfFile);
            PortfolioImageHelper.DeleteImage(_env, oldPdf);
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Failed to update product #{ProductId}", id);
            ModelState.AddModelError(string.Empty, "Changes could not be saved. Please try again.");
            await SetLookupViewDataAsync(input.Category, input.PlanType, input.ServiceType);
            SetPageState();
            ViewData["ProductId"] = id;
            ViewData["ImagePath"] = product.ImagePath;
            ViewData["PdfPath"] = product.PdfPath;
            return View(input);
        }

        TempData["SuccessMessage"] = "Product updated successfully.";
        TempData["ShareProductId"] = product.Id;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (!HasPermission("Delete")) return AccessDenied();
        var product = await FindEditableProduct(id);
        if (product == null) return ProductNotFound();

        var imagePath = product.ImagePath;
        var pdfPath = product.PdfPath;
        _db.Products.Remove(product);
        await _db.SaveChangesAsync();
        DeleteImage(imagePath);
        PortfolioImageHelper.DeleteImage(_env, pdfPath);

        TempData["SuccessMessage"] = "Product deleted successfully.";
        return RedirectToAction(nameof(Index));
    }

    // ─── Helpers ───

    private UserRoleEntry? CurrentUser() => PermissionChecker.GetCurrentUser(_db, User);

    private bool HasPermission(string action) =>
        PermissionChecker.CanPerformAction(_db, User, "Product", action);

    private async Task<Product?> FindProduct(int id) =>
        await ProductDataScope.Products(_db, CurrentUser())
            .Include(p => p.Plans)
            .ThenInclude(pl => pl.Pricings)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id);

    // Only the owning company (or Super Admin) may change a product; global
    // Super Admin products are read-only in the tenant panel.
    private async Task<Product?> FindEditableProduct(int id) =>
        await ProductDataScope.EditableProducts(_db, CurrentUser())
            .Include(p => p.Plans)
            .ThenInclude(pl => pl.Pricings)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id);

    private IActionResult AccessDenied()
    {
        TempData["ErrorMessage"] = "Access Denied: You do not have permission to manage Products.";
        return RedirectToAction("Index", "Home");
    }

    private IActionResult ProductNotFound()
    {
        TempData["ErrorMessage"] = "Product not found or you do not have access to it.";
        return RedirectToAction(nameof(Index));
    }

    private void SetPageState()
    {
        ViewData["Title"] = "Product Management";
        ViewData["ActivePage"] = "PortfolioProduct";
    }

    private async Task SetLookupViewDataAsync(
        string? currentCategory = null,
        string? currentPlan = null,
        string? currentServiceType = null)
    {
        var user = CurrentUser();
        var categories = (await ProductLookupHelper.GetDynamicCategoriesAsync(_db, user)).ToList();
        MergeOption(categories, currentCategory);

        var plans = (await ProductLookupHelper.GetDynamicPlansAsync(_db, user)).ToList();
        MergeOption(plans, currentPlan);

        var serviceTypes = (await ProductLookupHelper.GetDynamicServiceTypesAsync(_db, user)).ToList();
        MergeOption(serviceTypes, currentServiceType);

        ViewData["Categories"] = categories;
        ViewData["Plans"] = plans;
        ViewData["ServiceTypes"] = serviceTypes;
        ViewData["ProductTaxes"] = await ProductLookupHelper.GetDynamicProductTaxesAsync(_db, user);
    }

    private static void MergeOption(List<string> options, string? currentValue)
    {
        if (!string.IsNullOrWhiteSpace(currentValue) &&
            !options.Contains(currentValue.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            options.Add(currentValue.Trim());
        }
    }

    private string BuildShareUrl(Product product) =>
        Url.Action(nameof(Share), "Product", new { id = product.Id, token = product.ShareToken }, Request.Scheme)
        ?? $"{Request.Scheme}://{Request.Host}/Product/Share/{product.Id}?token={Uri.EscapeDataString(product.ShareToken ?? "")}";

    private static string? NormalizeUrl(string? url) =>
        string.IsNullOrWhiteSpace(url) ? null : url.Trim();

    private static string? ValidateImage(IFormFile? file)
    {
        if (file == null || file.Length == 0) return null;

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedImageExtensions.Contains(ext))
            return "Only JPG, PNG or WEBP images are allowed.";
        if (file.Length > MaxImageSize)
            return "Image size must be under 2 MB.";
        return null;
    }

    private async Task<string> SaveImageAsync(IFormFile file)
    {
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        var fileName = $"{Guid.NewGuid():N}{ext}";
        var folder = Path.Combine(_env.WebRootPath, "uploads", "products");
        Directory.CreateDirectory(folder);

        await using var stream = new FileStream(Path.Combine(folder, fileName), FileMode.Create);
        await file.CopyToAsync(stream);

        return $"/uploads/products/{fileName}";
    }

    private void DeleteImage(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath)) return;

        var fullPath = Path.Combine(_env.WebRootPath,
            imagePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (System.IO.File.Exists(fullPath)) System.IO.File.Delete(fullPath);
    }
}
